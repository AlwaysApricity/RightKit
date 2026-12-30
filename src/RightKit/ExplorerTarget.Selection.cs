using System.Diagnostics;
using System.Runtime.InteropServices;
using RightKit.Core;

namespace RightKit;

internal sealed partial record ExplorerTarget
{
    private static int readingSelection;

    // Only for an explicitly requested menu snapshot. Never block the popup
    // event or accumulate workers if Explorer stops responding to COM calls.
    internal static async Task<string[]?> SelectedPathsAsync(nint explorerRoot, uint pid, int maxItems, CancellationToken cancel)
    {
        if (explorerRoot == 0 || pid == 0 || pid == Environment.ProcessId || cancel.IsCancellationRequested ||
            maxItems is < 1 or > MaxItems || Interlocked.CompareExchange(ref readingSelection, 1, 0) != 0) return null;

        var result = new TaskCompletionSource<string[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        long start = Stopwatch.GetTimestamp();
        try
        {
            var worker = new Thread(() =>
            {
                string[]? paths = null;
                try { paths = ReadSelection(explorerRoot, pid, maxItems, start, cancel); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { /* The tab may have closed. */ }
                finally
                {
                    Volatile.Write(ref readingSelection, 0);
                    result.TrySetResult(cancel.IsCancellationRequested || Expired(start) ? null : paths);
                }
            }) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Volatile.Write(ref readingSelection, 0);
            return null;
        }
        try { return await result.Task.WaitAsync(TimeSpan.FromMilliseconds(500), cancel).ConfigureAwait(false); }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException) { return null; }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();

    private static string[]? ReadSelection(nint root, uint pid, int maxItems, long start, CancellationToken cancel)
    {
        var rootClass = ClassName(root);
        bool desktop = rootClass is "Progman" or "WorkerW";
        if (!desktop && rootClass is not ("CabinetWClass" or "ExploreWClass")) return null;

        bool Current(nint hwnd)
        {
            if (cancel.IsCancellationRequested || Expired(start) || !IsWindowVisible(hwnd) ||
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
                    if (length < 1 || length > maxItems) return null;
                    items = folder.Items(Selection | ViewOrder, typeof(IShellItemArray).GUID);
                    if (items.GetCount() != length) return null;
                    paths = new string[length];
                    for (int j = 0; j < length; j++)
                    {
                        if (cancel.IsCancellationRequested || Expired(start)) return null;
                        var item = items.ItemAt(j);
                        try { paths[j] = item.GetDisplayName(FileSystemPath); }
                        finally { Release(item); }
                    }
                    if (folder.ItemCount(Selection) != length || view.GetWindow() != hwnd || !Current(hwnd)) return null;
                }
                catch (COMException) when (selectedView == 0) { /* A different tab may have closed. */ }
                finally { Release(items); Release(view); Release(browser); Release(dispatch); }
            }
            if (paths == null || !Current(selectedView) || !ValidSelection(paths)) return null;
            return Current(root) && Current(selectedView) && Foreground() ? paths : null;
        }
        finally { Release(windows); }
    }

    private static bool ValidSelection(string[] paths)
    {
        // Like GetUIObjectOf, the preview requires a single physical parent.
        // Reuse the locator's checks for devices, duplicate names, offline
        // placeholders and reparse points before opening any Shell session.
        if (paths.Length is < 1 or > MaxItems || !IsLocal(paths[0])) return false;
        if (paths.Length > 1)
        {
            var directory = Path.GetDirectoryName(paths[0]);
            if (directory == null || paths.Any(p => Path.GetDirectoryName(p) != directory)) return false;
        }
        return MenuTarget.FromPaths(paths, new Layout()) != null;
    }
}
