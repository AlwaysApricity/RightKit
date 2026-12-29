using System.Runtime.InteropServices;
using RightKit.Core;

namespace RightKit;

internal sealed partial record ExplorerTarget
{
    internal bool HasTabStrip => Source is { Desktop: false, Scene: Scene.Folder } source &&
        FindWindowExW(source.Root, 0, "ShellTabWindowClass", null) != 0;

    // ShellExecute("opennewtab") can open a separate window outside Explorer.
    // Invoke the source window's tab strip, then navigate only its new tab.
    private static bool OpenTab(ViewSource source, nint pidl, Func<bool> stillCurrent)
    {
        if (source.Desktop) return false;
        HashSet<nint> Tabs()
        {
            HashSet<nint> result = [];
            nint tab = 0;
            while ((tab = FindWindowExW(source.Root, tab, "ShellTabWindowClass", null)) != 0)
            {
                GetWindowThreadProcessId(tab, out var owner);
                if (owner != source.Owner || !result.Add(tab) || result.Count > 256) return [];
            }
            return result;
        }

        var before = Tabs();
        if (!before.Any(tab => IsChild(tab, source.View)) ||
            !InvokeAddTab(source, () => stillCurrent() && before.SetEquals(Tabs()))) return false;

        var windows = (IShellWindows)new ShellWindows();
        try
        {
            long until = Environment.TickCount64 + 2500;
            while (Environment.TickCount64 < until)
            {
                var tabs = Tabs();
                if (!tabs.IsSupersetOf(before) || tabs.Count > before.Count + 1) return false;
                if (tabs.Count > before.Count)
                {
                    var added = tabs.Single(t => !before.Contains(t));
                    if (IsWindowVisible(added))
                    {
                        var visible = NewBrowser(windows, source.Root, added);
                        if (visible != null)
                        {
                            try
                            {
                                return Environment.TickCount64 < until && tabs.SetEquals(Tabs()) &&
                                    IsWindowVisible(added) && visible.BrowseObject(pidl, 1 /* SBSP_SAMEBROWSER */) == 0;
                            }
                            finally { Release(visible); }
                        }
                    }
                }
                Thread.Sleep(40);
            }
            return false;
        }
        finally { Release(windows); }
    }

    private static IShellBrowser? NewBrowser(IShellWindows windows, nint root, nint added)
    {
        int count = windows.Count();
        for (int i = count - 1; i >= 0; i--)
        {
            object? dispatch = null;
            IShellBrowser? browser = null;
            IShellView? view = null;
            try
            {
                dispatch = windows.Item(i);
                if (dispatch is not IWebBrowserApp app || app.Hwnd != root.ToInt64() ||
                    dispatch is not IServiceProvider provider) continue;
                browser = provider.QueryService(BrowserService, typeof(IShellBrowser).GUID);
                view = browser.ActiveView();
                if (view == null || !IsChild(added, view.GetWindow())) continue;
                var result = browser;
                browser = null;
                return result;
            }
            catch (COMException) { /* The new view may still be loading. */ }
            finally { Release(view); Release(browser); Release(dispatch); }
        }
        return null;
    }

    private static bool InvokeAddTab(ViewSource source, Func<bool> stillCurrent)
    {
        var ui = (IUIAutomation)new AutomationClient();
        IAutomationElement? root = null, button = null;
        IAutomationCondition? condition = null;
        IAutomationInvoke? invoke = null;
        try
        {
            root = ui.ElementFromHandle(source.Root);
            condition = ui.CreatePropertyCondition(30011 /* AutomationId */, "AddButton");
            button = root?.FindFirst(4 /* Descendants */, condition);
            if (button == null || button.Property(30002, 1) is not int pid || pid != source.Owner ||
                button.Property(30003, 1) is not 50000 || button.Property(30010, 1) is not true ||
                button.Property(30022, 1) is true) return false;
            invoke = button.GetCurrentPatternAs(10000, typeof(IAutomationInvoke).GUID);
            if (invoke == null || !stillCurrent()) return false;
            invoke.Invoke();
            return true;
        }
        finally { Release(invoke); Release(button); Release(condition); Release(root); Release(ui); }
    }
}
