using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using RightKit.Core;

namespace RightKit;

internal sealed partial record ExplorerTarget
{
    private sealed record SelectionSnapshot(string[] Paths, Scene Scene, string Extension);

    // The on-demand editor sample must never hold up a live popup rule.
    // Give each one reusable STA, with at most one pending request. Never
    // cache a selection by HWND: a new popup can refer to a different file.
    private static readonly Lazy<BlockingCollection<Action>> samples = new(StartReader);
    private static readonly Lazy<BlockingCollection<Action>> rules = new(StartReader);

    // Prepare COM on the background STA once, when the first position rule
    // becomes active. Do not enumerate windows or cache a user's selection.
    internal static void PrepareOrderReader()
    {
        if (rules.IsValueCreated) return;
        _ = Task.Run(() =>
        {
            try
            {
                rules.Value.TryAdd(() =>
                {
                    try { Release(new ShellWindows()); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { /* Explorer may still be starting. */ }
                });
            }
            catch (ThreadStateException) { /* A request can still time out safely. */ }
        });
    }

    private static BlockingCollection<Action> StartReader()
    {
        var work = new BlockingCollection<Action>(1);
        var worker = new Thread(() =>
        {
            foreach (var read in work.GetConsumingEnumerable()) read();
        }) { IsBackground = true, Name = "RightKit Explorer selection" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return work;
    }

    internal static async Task<(Scene Scene, string Extension)?> SelectedScopeAsync(
        nint explorerRoot, uint pid, int maxItems, CancellationToken cancel)
    {
        var selection = await QueryAsync(rules, explorerRoot, pid, maxItems, 120, cancel).ConfigureAwait(false);
        return selection == null ? null : (selection.Scene, selection.Extension);
    }

    internal static async Task<string[]?> SamplePathsAsync(
        nint explorerRoot, uint pid, int maxItems, Scene scene, CancellationToken cancel)
    {
        Scene? background = scene is Scene.Desktop or Scene.Background ? scene : null;
        var sample = await QueryAsync(samples, explorerRoot, pid, maxItems, 500, cancel, background).ConfigureAwait(false);
        // A validated directory or drive identifies the containing view only
        // when this explicit request checked that the selection was empty.
        if (background != null) return sample?.Scene is Scene.Folder or Scene.Drive ? sample.Paths : null;
        return sample?.Scene == (scene == Scene.Extension ? Scene.File : scene) ? sample.Paths : null;
    }

    private static async Task<SelectionSnapshot?> QueryAsync(Lazy<BlockingCollection<Action>> reader,
        nint explorerRoot, uint pid, int maxItems, int timeoutMs, CancellationToken cancel, Scene? background = null)
    {
        if (explorerRoot == 0 || pid == 0 || pid == Environment.ProcessId || cancel.IsCancellationRequested ||
            maxItems is < 1 or > MaxItems) return null;

        var result = new TaskCompletionSource<SelectionSnapshot?>(TaskCreationOptions.RunContinuationsAsynchronously);
        long start = Stopwatch.GetTimestamp();
        var budget = TimeSpan.FromMilliseconds(timeoutMs);
        bool TimedOut() => cancel.IsCancellationRequested || Stopwatch.GetElapsedTime(start) >= budget;
        void Read()
        {
            SelectionSnapshot? snapshot = null;
            try { if (!TimedOut()) snapshot = ReadSelection(explorerRoot, pid, maxItems, TimedOut, background); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* The tab may have closed. */ }
            result.TrySetResult(TimedOut() ? null : snapshot);
        }
        try
        {
            // Keep even first-use STA startup off the WinEvent/UI thread.
            if (!reader.IsValueCreated) await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            if (TimedOut() || !reader.Value.TryAdd(Read)) return null;
            var remaining = budget - Stopwatch.GetElapsedTime(start);
            if (remaining <= TimeSpan.Zero) return null;
            var selection = await result.Task.WaitAsync(remaining, cancel).ConfigureAwait(false);
            return TimedOut() ? null : selection;
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or ThreadStateException) { return null; }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();

    private static SelectionSnapshot? ReadSelection(nint root, uint pid, int maxItems, Func<bool> timedOut, Scene? background)
    {
        var rootClass = ClassName(root);
        bool desktop = rootClass is "Progman" or "WorkerW";
        if (!desktop && rootClass is not ("CabinetWClass" or "ExploreWClass")) return null;
        if (background != null && (background == Scene.Desktop) != desktop) return null;

        bool Current(nint hwnd)
        {
            if (timedOut() || !IsWindowVisible(hwnd) ||
                GetWindowThreadProcessId(hwnd, out var owner) == 0 || owner != pid) return false;
            var parent = GetAncestor(hwnd, 2);
            // Explorer can put the icon view in WorkerW and own the menu
            // from Progman. Neither is an ordinary folder tab.
            return parent == root || desktop && ClassName(parent) is ("Progman" or "WorkerW");
        }

        bool Foreground()
        {
            var window = GetForegroundWindow();
            if (Current(window)) return true;
            // A classic popup can temporarily own the foreground. Require
            // the same Explorer process and root owner in that case too.
            return GetWindowThreadProcessId(window, out var owner) != 0 && owner == pid &&
                ClassName(window) == "#32768" && Current(GetAncestor(window, 3 /* GA_ROOTOWNER */));
        }

        if (!Current(root) || !Foreground()) return null;
        var windows = (IShellWindows)new ShellWindows();
        try
        {
            int count = desktop ? 1 : windows.Count();
            nint selectedView = 0;
            string[]? paths = null;
            for (int i = 0; i < count && Current(root); i++)
            {
                object? dispatch = null;
                IShellBrowser? browser = null;
                IShellView? view = null;
                IShellItemArray? items = null;
                try
                {
                    if (desktop)
                    {
                        object location = 0; // CSIDL_DESKTOP
                        object? empty = null;
                        dispatch = windows.FindWindowSW(ref location, ref empty, 8, out _, 1);
                    }
                    else
                    {
                        dispatch = windows.Item(i);
                        if (dispatch is not IWebBrowserApp app || app.Hwnd != root.ToInt64()) continue;
                    }
                    if (dispatch is not IServiceProvider provider) continue;
                    browser = provider.QueryService(BrowserService, typeof(IShellBrowser).GUID);
                    view = browser.ActiveView();
                    // Background tabs share the same top-level Explorer HWND.
                    nint hwnd = view.GetWindow();
                    if (!Current(hwnd) || hwnd == selectedView || view is not IFolderView folder) continue;
                    if (selectedView != 0 || !Foreground()) return null;
                    selectedView = hwnd;
                    int length = folder.ItemCount(Selection);
                    if (background != null)
                    {
                        // Only the bounded editor capture can inspect a view
                        // without a selection. Never borrow a selected item's
                        // parent or treat an Explorer tab as the desktop.
                        if (length != 0) return null;
                        paths = desktop
                            ? [Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory,
                                Environment.SpecialFolderOption.DoNotVerify)]
                            : ReadFolder(folder)?.Paths;
                        if (paths == null || timedOut() || folder.ItemCount(Selection) != 0 ||
                            view.GetWindow() != hwnd || !Current(hwnd)) return null;
                        continue;
                    }
                    if (length < 1 || length > maxItems) return null;
                    items = folder.Items(Selection | ViewOrder, typeof(IShellItemArray).GUID);
                    if (items.GetCount() != length) return null;
                    paths = new string[length];
                    for (int j = 0; j < length; j++)
                    {
                        if (timedOut()) return null;
                        var item = items.ItemAt(j);
                        try { paths[j] = item.GetDisplayName(FileSystemPath); }
                        finally { Release(item); }
                    }
                    if (folder.ItemCount(Selection) != length || view.GetWindow() != hwnd || !Current(hwnd)) return null;
                }
                catch (COMException) when (selectedView == 0) { /* A different tab may have closed. */ }
                finally { Release(items); Release(view); Release(browser); Release(dispatch); }
            }
            if (paths == null || !Current(selectedView)) return null;
            var snapshot = ValidateSelection(paths, timedOut);
            return Current(root) && Current(selectedView) && Foreground() ? snapshot : null;
        }
        finally { Release(windows); }
    }

    private static SelectionSnapshot? ValidateSelection(string[] paths, Func<bool> timedOut)
    {
        // Like GetUIObjectOf, the preview requires a single physical parent.
        // Reuse the locator's checks for devices, duplicate names, offline
        // placeholders and reparse points before opening any Shell session.
        if (paths.Length is < 1 or > MaxItems || !IsLocal(paths[0])) return null;
        if (paths.Length > 1)
        {
            var directory = Path.GetDirectoryName(paths[0]);
            if (directory == null || paths.Any(p => Path.GetDirectoryName(p) != directory)) return null;
        }
        var target = MenuTarget.FromPaths(paths, new Layout(), timedOut);
        if (target == null) return null;
        // Use the locator's existing metadata pass. The menu concerns the
        // selected object, never the editor's extension or background pages.
        if (target.Scenes.Contains(Scene.File)) return new(paths, Scene.File, target.ShellExtension);
        if (target.Scenes.Contains(Scene.Folder)) return new(paths, Scene.Folder, "");
        return target.Scenes is [Scene.Drive or Scene.Multi or Scene.Mixed] ? new(paths, target.Scenes[0], "") : null;
    }
}
