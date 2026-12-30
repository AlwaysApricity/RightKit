using RightKit.Core;
using Microsoft.UI.Dispatching;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Text;

namespace RightKit;

// Installed for applied classic-popup rules or an explicit, bounded selection
// sample. Explorer owns input, drawing, dispatch and submenu population.
// WinEvent delivery is asynchronous and out of process, on our message loop.
internal sealed class ClassicPopupSession : IDisposable
{
    private nint listener;
    private readonly string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    private readonly EventCallback callback;
    private readonly StringBuilder buffer = new(512);
    private readonly Dictionary<string, bool> matched = [];
    private ClassicPopupRule[] rules = [];
    private ClassicOrder[] orders = [];
    private CancellationTokenSource? ordering;
    private nint orderingWindow;
    private nint active;
    private readonly List<ClassicPopupRule> activeRules = [];
    private readonly List<IDisposable> changes = [];
    private readonly DispatcherQueueTimer settle;
    private nint pending;
    private uint pendingThread, pendingTime;
    private bool updating;
    private Action<nint, nint, uint, nint>? sample;
    private nint sampledWindow;
    private CancellationTokenSource? capture;

    // A dedicated, time-limited observer, separate from the optional live
    // rules. It never edits a popup, installs an input hook or opens a menu.
    internal async Task<(string[] Paths, NativeNode[] Shell, NativeNode[] Observed)?> CaptureSelectionAsync(
        Scope scope, string[] expected, NativeNode[]? baseline, CancellationToken cancel)
    {
        if (capture != null || cancel.IsCancellationRequested || scope.Surface != Surface.Classic ||
            scope.Scene is not (Scene.File or Scene.Extension or Scene.Drive or Scene.Multi or Scene.Mixed) ||
            expected.Length > MenuTarget.MaxSelection) return null;
        var selected = expected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (selected.Count != expected.Length) return null;
        int maxItems = selected.Count > 0 ? selected.Count :
            scope.Scene is Scene.Multi or Scene.Mixed ? MenuTarget.MaxSelection : 1;
        using var session = new ClassicPopupSession();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(45));
        var result = new TaskCompletionSource<(string[], NativeNode[], NativeNode[])>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var token = limit.Token;
        bool reading = false;
        session.sample = async (window, root, pid, menu) =>
        {
            if (reading || result.Task.IsCompleted || token.IsCancellationRequested) return;
            reading = true;
            session.sampledWindow = window;
            try
            {
                var paths = await ExplorerTarget.SelectedPathsAsync(root, pid, maxItems, token);
                if (paths == null || token.IsCancellationRequested || session.listener == 0 || session.sampledWindow != window ||
                    selected.Count > 0 && (paths.Length != selected.Count || !selected.SetEquals(paths)) ||
                    !IsWindowVisible(window) || GetWindowThreadProcessId(window, out var current) == 0 ||
                    current != pid || Menu(window) != menu) return;

                // Snapshot both the popup and our temporary edits before a
                // slow Shell provider can outlive the user's open menu.
                var observed = ReadPopup(window, menu);
                if (observed == null) return;
                ClassicPopupRule[] applied = active == window ? [.. activeRules] : [];
                var target = await Task.Run(() => MenuTarget.FromPaths(paths, new Layout()), token);
                if (token.IsCancellationRequested || target == null || !target.Scenes.Contains(scope.Scene) ||
                    scope.Scene == Scene.Extension && !string.Equals(scope.Extension, target.ShellExtension,
                        StringComparison.OrdinalIgnoreCase)) return;

                var shell = selected.Count > 0 ? baseline : null;
                shell ??= await NativeSession.PreviewAsync(scope, paths, true, token);
                if (token.IsCancellationRequested || shell == null) return;
                // Explorer can finish loading packaged verbs after the popup opens.
                // Check this same popup once more, without delaying the popup or
                // adding Shell commands the user never actually saw.
                if (scope.Scene != Scene.Drive && session.sampledWindow == window)
                {
                    if (baseline != null) await Task.Delay(180, token);
                    if (session.sampledWindow == window && IsWindowVisible(window) &&
                        GetWindowThreadProcessId(window, out var owner) != 0 && owner == pid &&
                        Menu(window) == menu && ReadPopup(window, menu) is { } settled)
                    {
                        observed = settled;
                        applied = active == window ? [.. activeRules] : [];
                    }
                }
                if (SelectionMenu.FromExplorer(scope.Scene, shell, observed, applied) is { } captured)
                    result.TrySetResult((paths, shell, captured));
            }
            catch (Exception) { /* The selection or popup can disappear while Explorer is responding. */ }
            finally { session.sampledWindow = 0; reading = false; }
        };
        session.listener = SetWinEventHook(6, 7, 0, session.callback, 0, 0, 2);
        if (session.listener == 0) return null;
        capture = limit;
        try { return await result.Task.WaitAsync(token); }
        catch (OperationCanceledException) { return null; }
        finally { capture = null; }
    }

    private static NativeNode[]? ReadPopup(nint window, nint menu)
    {
        int count = GetMenuItemCount(menu);
        if (count is < 2 or > 128) return null;
        var nodes = new List<NativeNode>(count);
        var text = new StringBuilder(1024);
        for (int i = 0; i < count; i++)
        {
            uint state = GetMenuState(menu, i, 0x400);
            if (state == uint.MaxValue) return null;
            // GetMenuState encodes a popup's child count in the high
            // byte, which can otherwise look like MFT_SEPARATOR.
            bool submenu = GetSubMenu(menu, i) != 0;
            if (!submenu && (state & 0x800) != 0)
            {
                nodes.Add(new(i + 1, "", "", Separator: true));
                continue;
            }
            text.Clear();
            int length = GetMenuStringW(menu, i, text, text.Capacity, 0x400);
            if (length <= 0 || length >= text.Capacity - 1) continue;
            nodes.Add(new(i + 1, ClassicPopupRule.Normalize(text.ToString()), "", submenu,
                (state & 3) == 0, Checked: (state & 8) != 0, Default: !submenu && (state & 0x1000) != 0));
        }
        return IsWindowVisible(window) && Menu(window) == menu && GetMenuItemCount(menu) == count ? [.. nodes] : null;
    }

    internal ClassicPopupSession()
    {
        callback = Observe;
        settle = DispatcherQueue.GetForCurrentThread().CreateTimer();
        settle.Interval = TimeSpan.FromMilliseconds(40);
        settle.IsRepeating = false;
        settle.Tick += (_, _) => Arrange();
    }

    internal string Status(string provider) => listener == 0 ? "LiveError" :
        matched.TryGetValue(provider, out var ok) ? ok ? "LiveMatched" : "LiveSkipped" : "LiveCheck";

    internal bool Configure(Layout layout, bool refresh = false)
    {
        if (!refresh && rules.SequenceEqual(layout.ClassicPopups) &&
            orders.SequenceEqual(layout.ClassicOrders) && listener != 0) return true;
        Dispose();
        if (layout.ClassicPopups.Count == 0 && layout.ClassicOrders.Count == 0) return true;
        if (!ClassicPopupRule.ValidSet(layout.ClassicPopups) || !ClassicOrder.ValidSet(layout.ClassicOrders)) return false;
        // Explorer can start a new process for each folder window. Verify its
        // image from a limited query handle before reading any menu captions.
        listener = SetWinEventHook(6, 7, 0, callback, 0, 0, 2 /* WINEVENT_SKIPOWNPROCESS */);
        rules = [.. layout.ClassicPopups];
        orders = [.. layout.ClassicOrders];
        settle.Interval = TimeSpan.FromMilliseconds(rules.Length == 0 && orders.Length > 0 ? 12 : 40);
        if (listener != 0 && orders.Length > 0) ExplorerTarget.PrepareOrderReader();
        return listener != 0;
    }

    private string Class(nint window)
    {
        buffer.Clear();
        return GetClassNameW(window, buffer, buffer.Capacity) > 0 ? buffer.ToString() : "";
    }

    private static nint Menu(nint window)
    {
        var bar = new MenuBar { Size = Marshal.SizeOf<MenuBar>() };
        return GetMenuBarInfo(window, -4 /* OBJID_CLIENT */, 0, ref bar) ? bar.Menu : 0;
    }

    private void Observe(nint hook, uint kind, nint window, int obj, int child, uint thread, uint time)
    {
        if (updating || window == 0 || hook != listener) return;
        updating = true;
        try
        {
            if (kind == 7)
            {
                if (window == orderingWindow) ordering?.Cancel();
                if (window == sampledWindow) sampledWindow = 0;
                if (window == pending) { pending = 0; settle.Stop(); }
                if (window == active) ReleaseMenu();
                return;
            }
            if (kind != 6 || GetWindowThreadProcessId(window, out _) != thread ||
                Class(window) != "#32768") return;
            if (active != 0 && !IsWindowVisible(active)) ReleaseMenu();
            if (active != 0 || pending != 0 || ordering is { IsCancellationRequested: false }) return;
            // Explorer may still be removing placeholder rows. Coalesce once
            // off the event callback, never wait on Explorer or poll a menu.
            pending = window;
            pendingThread = thread;
            pendingTime = time;
            settle.Start();
        }
        catch (Exception) { pending = 0; }
        finally { updating = false; }
    }

    private void Arrange()
    {
        var window = pending;
        pending = 0;
        var thread = pendingThread;
        if (updating || window == 0 || listener == 0 || unchecked(GetTickCount() - pendingTime) > 200) return;
        updating = true;
        try
        {
            if (!IsWindowVisible(window) || GetWindowThreadProcessId(window, out var pid) != thread ||
                Class(window) != "#32768") return;
            var gui = new GuiThread { Size = Marshal.SizeOf<GuiThread>() };
            if (!GetGUIThreadInfo(thread, ref gui) || gui.MenuOwner == 0 || (gui.Flags & 0x14) == 0) return;
            var root = GetAncestor(gui.MenuOwner, 2);
            if (GetWindowThreadProcessId(root, out var owner) == 0 || owner != pid) return;
            var ownerClass = Class(root);
            if (ownerClass is not ("Progman" or "WorkerW" or "CabinetWClass" or "ExploreWClass")) return;
            if (sample == null && orders.Length == 0 && ownerClass is ("CabinetWClass" or "ExploreWClass") &&
                rules.All(r => r.Provider == Coodesker.EntryId)) return;
            using var process = OpenProcess(0x1000, false, pid);
            int size = buffer.Capacity;
            buffer.Clear();
            if (process.IsInvalid || !QueryFullProcessImageNameW(process, 0, buffer, ref size) ||
                !explorer.Equals(buffer.ToString(), StringComparison.OrdinalIgnoreCase)) return;
            var menu = Menu(window);
            if (menu == 0 || GetMenuItemCount(menu) is < 2 or > 128) return;
            if (sample != null) { sample(window, root, pid, menu); return; }
            foreach (var rule in rules)
            {
                if (rule.Provider == Coodesker.EntryId && ownerClass is not ("Progman" or "WorkerW")) continue;
                TryArrange(window, menu, rule);
            }
            if (changes.Count > 0 && Menu(window) == menu) InvalidateRect(window, 0, false);
            if (orders.Length > 0) OrderCommands(window, root, pid, menu, pendingTime);
        }
        catch (Exception) { /* The user may have dismissed the popup. */ }
        finally { updating = false; }
    }

    // Only an already visible classic popup with both captions warrants an
    // async selection check. Never launch a preview host or load a provider
    // on this path. A late answer must not change a newly opened menu.
    private async void OrderCommands(nint window, nint root, uint pid, nint menu, uint opened)
    {
        using var pendingOrder = new CancellationTokenSource();
        try
        {
            string Caption(int index)
            {
                buffer.Clear();
                int length = GetMenuStringW(menu, index, buffer, buffer.Capacity, 0x400);
                return length > 0 && length < buffer.Capacity - 1 ? buffer.ToString() : "";
            }
            int count = GetMenuItemCount(menu);
            if (count is < 2 or > 128) return;
            var labels = new string[count];
            for (int i = 0; i < count; i++) labels[i] = ClassicPopupRule.Normalize(Caption(i));
            if (!orders.Any(o => o.Locate(labels, out _, out _))) return;
            orderingWindow = window;
            ordering = pendingOrder;
            var selected = await ExplorerTarget.SelectedScopeAsync(root, pid, pendingOrder.Token);
            if (selected is not { } scope || pendingOrder.IsCancellationRequested ||
                ordering != pendingOrder || listener == 0 || unchecked(GetTickCount() - opened) > 200 ||
                !IsWindowVisible(window) || Menu(window) != menu ||
                GetWindowThreadProcessId(window, out var current) == 0 || current != pid) return;

            bool changed = false;
            NativeNode[]? rows = null;
            foreach (var rule in ClassicOrder.ForSelection(orders, scope.Scene, scope.Extension))
            {
                // Cross-process selection reads can outlive a menu update.
                // Recheck the actual menu and refresh after each move only
                // if another rule needs to run.
                if (unchecked(GetTickCount() - opened) > 200 || Menu(window) != menu) break;
                if (rows == null)
                {
                    rows = ReadPopup(window, menu);
                    if (rows == null || rows.Length != GetMenuItemCount(menu)) break;
                    labels = rows.Select(n => n.Name).ToArray();
                }
                if (!rule.Locate(labels, out int from, out int anchor, out int to)) continue;
                matched[rule.Key] = false;
                if (rows[from].Submenu || !rows[from].Enabled ||
                    rows[anchor].Submenu != rule.AnchorSubmenu || !rows[anchor].Enabled) continue;
                if (from == to) { matched[rule.Key] = true; continue; }
                string caption = Caption(from), target = Caption(anchor);
                if (ClassicPopupRule.Normalize(caption) != labels[from] ||
                    ClassicPopupRule.Normalize(target) != labels[anchor]) break;
                var edit = NativePopupEditor.MoveCommand(menu, from, anchor, caption, target, rule.After, rule.AnchorSubmenu);
                if (edit == null) continue;
                changes.Add(edit);
                active = window;
                matched[rule.Key] = true;
                changed = true;
                rows = null;
            }
            if (changed && Menu(window) == menu) InvalidateRect(window, 0, false);
        }
        catch (Exception) { /* Explorer closed the menu or changed its selection. */ }
        finally
        {
            if (ordering == pendingOrder) { ordering = null; orderingWindow = 0; }
        }
    }

    private void TryArrange(nint window, nint menu, ClassicPopupRule rule)
    {
        int count = GetMenuItemCount(menu);
        if (count is < 2 or > 128) return;
        var captions = new string[count];
        var labels = new string[count];
        for (int i = 0; i < count; i++)
        {
            // Never move a command under an already selected row.
            if ((GetMenuState(menu, i, 0x400) & 0x80) != 0) return;
            buffer.Clear();
            var n = GetMenuStringW(menu, i, buffer, buffer.Capacity, 0x400);
            captions[i] = n > 0 && n < buffer.Capacity - 1 ? buffer.ToString() : "";
            labels[i] = ClassicPopupRule.Normalize(captions[i]);
        }
        int source = Array.FindIndex(labels, rule.Matches);
        if (source < 0) return;
        var submenu = GetSubMenu(menu, source);
        matched[rule.Provider] = false;
        if (submenu == 0 || Array.FindIndex(labels, source + 1, rule.Matches) >= 0 ||
            !IsWindowVisible(window) || menu != Menu(window) || GetMenuItemCount(menu) != count) return;
        int target = rule.Destination(labels, source);
        if (target == source && rule.Anchor is not ("" or ClassicPopupRule.Top or ClassicPopupRule.Bottom) &&
            (labels[source].Equals(rule.Anchor, StringComparison.OrdinalIgnoreCase) ||
            labels.Count(s => s.Equals(rule.Anchor, StringComparison.OrdinalIgnoreCase)) != 1)) return;
        var change = NativePopupEditor.Apply(menu, source, target, rule.Name, rule.Group, captions[source], submenu, transient: true);
        if (change == null) return;
        if (Menu(window) != menu || !GetMenuItemRect(0, menu, target, out var rect) ||
            rect.Bottom <= rect.Top || rect.Right <= rect.Left)
        {
            change.Dispose();
            return;
        }
        changes.Add(change);
        active = window;
        activeRules.Add(rule);
        matched[rule.Provider] = true;
    }

    private void ReleaseMenu()
    {
        active = 0;
        activeRules.Clear();
        for (int i = changes.Count - 1; i >= 0; --i) changes[i].Dispose();
        changes.Clear();
    }

    public void Dispose()
    {
        capture?.Cancel();
        ordering?.Cancel();
        pending = 0;
        settle.Stop();
        if (listener != 0) UnhookWinEvent(listener);
        listener = 0;
        ReleaseMenu();
        rules = [];
        orders = [];
        matched.Clear();
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MenuBar
    {
        public int Size;
        public Rect Bounds;
        public nint Menu, Window;
        public int Flags;
    }
    [StructLayout(LayoutKind.Sequential)] private struct GuiThread
    {
        public int Size;
        public uint Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect Bounds;
    }

    private delegate void EventCallback(nint hook, uint kind, nint window, int obj, int child, uint thread, uint time);
    [DllImport("kernel32.dll")] private static extern uint GetTickCount();
    [DllImport("kernel32.dll")] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, int flags, StringBuilder name, ref int count);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module,
        EventCallback callback, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] private static extern bool GetMenuBarInfo(nint window, int obj, int index, ref MenuBar info);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThread info);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll")] private static extern uint GetMenuState(nint menu, int index, int flags);
    [DllImport("user32.dll")] private static extern bool GetMenuItemRect(nint window, nint menu, int index, out Rect rect);
    [DllImport("user32.dll")] private static extern nint GetSubMenu(nint menu, int index);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool InvalidateRect(nint window, nint rect, bool erase);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetMenuStringW(nint menu, int index, StringBuilder text, int max, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint window, StringBuilder buffer, int capacity);
}
