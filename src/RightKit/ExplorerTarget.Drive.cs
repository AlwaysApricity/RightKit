using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RightKit;

internal sealed partial record ExplorerTarget
{
    private static int checkingDrive;

    // Only for an explicitly requested menu snapshot. Never block the popup
    // event or accumulate workers if Explorer stops responding to COM calls.
    internal static async Task<bool> IsDriveSelectedAsync(nint explorerRoot, uint pid, string drive, CancellationToken cancel)
    {
        if (explorerRoot == 0 || pid == 0 || pid == Environment.ProcessId || cancel.IsCancellationRequested ||
            drive is not { Length: 3 } || !char.IsAsciiLetter(drive[0]) || drive[1] != ':' || drive[2] != '\\' ||
            Interlocked.CompareExchange(ref checkingDrive, 1, 0) != 0) return false;

        var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        long start = Stopwatch.GetTimestamp();
        try
        {
            var worker = new Thread(() =>
            {
                bool matches = false;
                try { matches = CheckDriveSelection(explorerRoot, pid, drive, start, cancel); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { /* The tab may have closed. */ }
                finally
                {
                    Volatile.Write(ref checkingDrive, 0);
                    result.TrySetResult(matches && !cancel.IsCancellationRequested && !Expired(start));
                }
            }) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Volatile.Write(ref checkingDrive, 0);
            return false;
        }
        try { return await result.Task.WaitAsync(TimeSpan.FromMilliseconds(500), cancel).ConfigureAwait(false); }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException) { return false; }
    }

    private static bool CheckDriveSelection(nint root, uint pid, string drive, long start, CancellationToken cancel)
    {
        bool Current(nint hwnd) => !cancel.IsCancellationRequested && !Expired(start) &&
            GetWindowThreadProcessId(hwnd, out var owner) != 0 && owner == pid &&
            GetAncestor(hwnd, 2) == root && IsWindowVisible(hwnd);

        if (!Current(root) || ClassName(root) is not ("CabinetWClass" or "ExploreWClass")) return false;
        var windows = (IShellWindows)new ShellWindows();
        try
        {
            int count = windows.Count();
            for (int i = 0; i < count && Current(root); i++)
            {
                object? dispatch = null;
                IShellBrowser? browser = null;
                IShellView? view = null;
                IShellItemArray? items = null;
                IShellItem? item = null;
                try
                {
                    dispatch = windows.Item(i);
                    if (dispatch is not IWebBrowserApp app || app.Hwnd != root.ToInt64() ||
                        dispatch is not IServiceProvider provider) continue;
                    browser = provider.QueryService(BrowserService, typeof(IShellBrowser).GUID);
                    view = browser.ActiveView();
                    // Background tabs share the same top-level Explorer HWND.
                    nint hwnd = view.GetWindow();
                    if (!Current(hwnd) || view is not IFolderView folder) continue;
                    if (folder.ItemCount(Selection) != 1) return false;
                    items = folder.Items(Selection | ViewOrder, typeof(IShellItemArray).GUID);
                    if (items.GetCount() != 1) return false;
                    item = items.ItemAt(0);
                    return drive.Equals(item.GetDisplayName(FileSystemPath), StringComparison.OrdinalIgnoreCase) &&
                        folder.ItemCount(Selection) == 1 && view.GetWindow() == hwnd && Current(hwnd) && Current(root);
                }
                catch (COMException) { /* Skip a view that disappeared during enumeration. */ }
                finally { Release(item); Release(items); Release(view); Release(browser); Release(dispatch); }
            }
            return false;
        }
        finally { Release(windows); }
    }
}
