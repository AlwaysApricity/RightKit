using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using RightKit.Core;

namespace RightKit;

/// <summary>
/// Read-only hit testing on the caller's background STA. A null result means
/// the caller must leave the native context menu alone. No selection is changed.
/// </summary>
internal sealed partial record ExplorerTarget(Scene Scene, string[] Paths)
{
    private const int MaxItems = MenuTarget.MaxSelection;
    private const uint Selection = 1, AllView = 2, ViewOrder = 0x80000000;
    private const uint FileSystemPath = 0x80058000;
    private static readonly Guid BrowserService = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private readonly record struct Hit(string? Title, bool Selected);
    private readonly record struct Point(int X, int Y);
    private sealed record ViewSource(nint Root, nint View, uint Owner, bool Desktop, bool Selected, Scene Scene, string Path);
    private ViewSource? Source { get; init; }

    public static ExplorerTarget? Resolve(nint rootHwnd, int screenX, int screenY)
    {
        if (rootHwnd == 0 || Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) return null;
        try
        {
            var start = Stopwatch.GetTimestamp();
            var point = new Point(screenX, screenY);
            var rootClass = ClassName(rootHwnd);
            bool desktop = rootClass is "Progman" or "WorkerW";
            if (!desktop && rootClass is not ("CabinetWClass" or "ExploreWClass")) return null;

            var view = ViewAt(rootHwnd, point);
            if (view == 0) return null;
            GetWindowThreadProcessId(view, out var owner);
            if (owner == 0 || owner == Environment.ProcessId) return null;
            GetWindowThreadProcessId(rootHwnd, out var rootOwner);
            if (rootOwner != owner) return null;
            using var process = Process.GetProcessById((int)owner);
            if (!string.Equals(process.MainModule?.FileName,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                StringComparison.OrdinalIgnoreCase)) return null;
            var hit = HitTest(point, owner, view);
            if (!hit.HasValue || Expired(start)) return null;

            // The desktop and Explorer have different folder identities. Never
            // use the old selection or a guessed path for a background click.
            var target = desktop && hit.Value.Title == null
                ? Background(Scene.Desktop, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory,
                    Environment.SpecialFolderOption.DoNotVerify))
                : ReadView(rootHwnd, view, desktop, hit.Value, start);
            if (target == null || Expired(start) || ViewAt(rootHwnd, point) != view) return null;
            return target.Paths.Length != 1 ? target : target with
            {
                Source = new(rootHwnd, view, owner, desktop, hit.Value.Selected, target.Scene, target.Paths[0])
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Explorer may be closing a tab or replacing the view. Never guess.
            return null;
        }
    }

    // Bound our own loops; a stalled out-of-process call still needs the caller's timeout.
    private static bool Expired(long start) => Stopwatch.GetElapsedTime(start).TotalMilliseconds > 500;

    private static string ClassName(nint hwnd)
    {
        var text = new StringBuilder(96);
        return GetClassNameW(hwnd, text, text.Capacity) == 0 ? "" : text.ToString();
    }

    private static nint ViewAt(nint root, Point point)
    {
        var window = WindowFromPhysicalPoint(point);
        if (window == 0 || GetAncestor(window, 2) != root) return 0;
        for (int depth = 0; depth < 12 && window != 0 && window != root; depth++)
        {
            if (ClassName(window) == "SHELLDLL_DefView") return window;
            window = GetAncestor(window, 1);
        }
        return 0;
    }

    private static Hit? HitTest(Point point, uint owner, nint view)
    {
        const int processId = 30002, type = 30003, name = 30005, hwnd = 30020, selected = 30079;
        const int listItem = 50007, list = 50008, grid = 50028, dataItem = 50029;
        var ui = (IUIAutomation)new AutomationClient();
        IAutomationTreeWalker? walker = null;
        IAutomationElement? element = null;
        try
        {
            element = ui.ElementFromPoint(point);
            if (element?.Property(processId, 1) is not int pid || pid != owner) return null;
            Hit? item = null;
            for (int depth = 0; depth < 9 && element != null; depth++)
            {
                if (element.Property(type, 1) is not int kind) return null;
                if (kind is list or grid)
                {
                    if (element.Property(hwnd, 1) is int handle && handle != 0
                        && handle != view && !IsChild(view, handle)) return null;
                    // Only the list itself is a background hit. A child such as
                    // a column header or group label must retain its own menu.
                    return depth == 0 ? new Hit(null, false) : item;
                }
                if (kind is listItem or dataItem)
                {
                    if (item != null || element.Property(name, 1) is not string title ||
                        string.IsNullOrWhiteSpace(title) || element.Property(selected, 1) is not bool isSelected)
                        return null;
                    item = new Hit(title, isSelected);
                }
                // Name columns can be exposed as edit controls. Only count
                // them if the parent chain actually contains a file item.
                else if (kind is not (50004 or 50006 or 50020 or 50025 or 50026 or 50033)) return null;
                walker ??= ui.ControlViewWalker();
                var previous = element;
                element = walker.Parent(previous);
                Release(previous);
            }
            return null;
        }
        finally
        {
            Release(element);
            Release(walker);
            Release(ui);
        }
    }

    private static ExplorerTarget? ReadView(nint root, nint target, bool desktop, Hit hit, long start,
        ExplorerTarget? command = null, int token = 0)
    {
        var windows = (IShellWindows)new ShellWindows();
        try
        {
            int count = desktop ? 1 : windows.Count();
            for (int i = 0; i < count && !Expired(start); i++)
            {
                object? dispatch = null;
                IShellBrowser? browser = null;
                IShellView? view = null;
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
                        // Only inspect the handle to find the requested Explorer
                        // window. Never read another window's document or URL.
                        if (dispatch is not IWebBrowserApp app || app.Hwnd != root.ToInt64()) continue;
                    }
                    if (dispatch is not IServiceProvider provider) continue;
                    browser = provider.QueryService(BrowserService, typeof(IShellBrowser).GUID);
                    view = browser.ActiveView();
                    // Every tab may share the same root handle. Require the exact
                    // SHELLDLL_DefView under the physical point before reading data.
                    if (view.GetWindow() != target || view is not IFolderView folder) continue;
                    if (command?.Source is { } source)
                        return RunViewCommand(source, view, folder, start, token, provider) ? command : null;
                    if (hit.Title == null) return ReadFolder(folder);
                    return ReadItems(folder, hit, start);
                }
                catch (COMException) when (command == null) { /* The shell view may have been closed. */ }
                finally
                {
                    Release(view);
                    Release(browser);
                    Release(dispatch);
                }
            }
            return null;
        }
        finally { Release(windows); }
    }

    // Only a physical hit can authorize an Explorer action. Reacquire COM
    // interfaces on a fresh STA; neither UI nor the mouse hook waits on RPC.
    internal Task<bool> RunViewCommandAsync(int token)
    {
        if (token != InheritedMenu.ViewToken && (Scene != Scene.Folder ||
            token is not (InheritedMenu.TabToken or InheritedMenu.WindowToken))) return Task.FromResult(false);
        if (Source is not { } source || Paths.Length != 1 || Paths[0] != source.Path || Scene != source.Scene ||
            Scene is not (Scene.Desktop or Scene.Background or Scene.File or Scene.Folder))
            return Task.FromResult(false);
        var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = Stopwatch.GetTimestamp();
        var thread = new Thread(() =>
        {
            try
            {
                result.TrySetResult(ReadView(source.Root, source.View, source.Desktop, default, start, this, token) != null);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { result.TrySetResult(false); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    private static bool RunViewCommand(ViewSource source, IShellView view, IFolderView folder, long start,
        int token, IServiceProvider provider)
    {
        bool StillCurrent()
        {
            GetWindowThreadProcessId(source.Root, out var rootOwner);
            GetWindowThreadProcessId(source.View, out var owner);
            return owner == source.Owner && rootOwner == owner && GetAncestor(source.View, 2) == source.Root &&
                IsWindowVisible(source.View) && view.GetWindow() == source.View && !Expired(start);
        }

        if (!StillCurrent()) return false;
        var directory = source.Desktop ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            : ReadFolder(folder)?.Paths[0];
        if (source.Scene is Scene.Desktop or Scene.Background)
            return directory == source.Path && StillCurrent() && view.Refresh() == 0;

        if (!source.Desktop && directory != Path.GetDirectoryName(source.Path)) return false;
        if (Classify(new[] { source.Path })?.Scene != source.Scene) return false;
        uint scope = source.Selected ? Selection : AllView;
        int count = folder.ItemCount(scope);
        if (count is < 1 or > MaxItems || (source.Selected && count != 1)) return false;
        var items = folder.Items(scope | ViewOrder, typeof(IShellItemArray).GUID);
        try
        {
            if (items.GetCount() != count) return false;
            for (int i = 0; i < count && !Expired(start); i++)
            {
                var item = items.ItemAt(i);
                nint pidl = 0;
                try
                {
                    // Skip virtual desktop objects without a filesystem path.
                    if (SHGetIDListFromObject(item, out pidl) != 0 || pidl == 0 ||
                        SHGetNameFromIDList(pidl, FileSystemPath, out var path) != 0 || path != source.Path) continue;
                    if (token == InheritedMenu.TabToken)
                        return StillCurrent() && OpenTab(source, pidl, StillCurrent);
                    if (token == InheritedMenu.WindowToken)
                        return StillCurrent() && OpenWindow(source, provider);
                    nint child = ILFindLastID(pidl);
                    // EDIT | DESELECTOTHERS | ENSUREVISIBLE | FOCUSED. Explorer
                    // owns the edit box; only the user can commit a new name.
                    return child != 0 && StillCurrent() && view.SelectItem(child, 0x1F) == 0;
                }
                finally { Marshal.FreeCoTaskMem(pidl); Release(item); }
            }
            return false;
        }
        finally { Release(items); }
    }

    private static ExplorerTarget? ReadFolder(IFolderView view)
    {
        var folder = view.GetFolder(typeof(IPersistFolder2).GUID);
        nint pidl = 0;
        try
        {
            pidl = folder.GetCurFolder();
            if (pidl == 0 || SHGetNameFromIDList(pidl, FileSystemPath, out var path) != 0) return null;
            return Background(Scene.Background, path);
        }
        finally
        {
            Marshal.FreeCoTaskMem(pidl);
            Release(folder);
        }
    }

    private static ExplorerTarget? Background(Scene scene, string path) =>
        IsLocal(path) && Directory.Exists(path) ? new(scene, [path]) : null;

    private static ExplorerTarget? ReadItems(IFolderView view, Hit hit, long start)
    {
        uint source = hit.Selected ? Selection : AllView;
        int count = view.ItemCount(source);
        if (count is < 1 or > MaxItems || Expired(start)) return null;
        var items = view.Items(source | ViewOrder, typeof(IShellItemArray).GUID);
        try
        {
            if (items.GetCount() != count) return null;
            var paths = new List<string>();
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                if (Expired(start)) return null;
                var item = items.ItemAt(i);
                try
                {
                    // SIGDN_NORMALDISPLAY respects Explorer's displayed names,
                    // including localized folder labels and hidden extensions.
                    bool match = item.GetDisplayName(0) == hit.Title;
                    if (!hit.Selected && !match) continue;
                    if (match && found && !hit.Selected) return null;
                    found |= match;
                    paths.Add(item.GetDisplayName(FileSystemPath));
                }
                finally { Release(item); }
            }
            if (!found || view.ItemCount(source) != count) return null;
            return Classify(paths);
        }
        finally { Release(items); }
    }

    internal static ExplorerTarget? Classify(IReadOnlyList<string> paths)
    {
        if (paths.Count is < 1 or > MaxItems) return null;
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int directories = 0;
        foreach (var path in paths)
        {
            if (!IsLocal(path) || !unique.Add(path)) return null;
            if (Path.GetPathRoot(path) == path)
                return paths.Count == 1 && Directory.Exists(path) ? new(Scene.Drive, [path]) : null;
            if (Directory.Exists(path)) directories++;
            else if (!File.Exists(path)) return null;
        }
        if (paths.Count == 1) return new(directories == 1 ? Scene.Folder : Scene.File, [paths[0]]);
        if (directories == paths.Count) return null; // No distinct multi-folder rules yet.
        return new(directories == 0 ? Scene.Multi : Scene.Mixed, [.. paths]);
    }

    private static bool IsLocal(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\' &&
        !path.AsSpan(3).Contains(':') && new DriveInfo(path[..3]).DriveType is DriveType.Fixed or DriveType.Removable;

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
