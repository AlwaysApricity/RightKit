using Microsoft.UI.Dispatching;
using System.Runtime.InteropServices;

namespace RightKit;

/// <summary>
/// Owned by the manager on its UI thread. All actions enqueue work on the
/// manager's dispatcher, outside Explorer callbacks and the native menu loop.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint IconId = TrayInput.IconId, Callback = 0x8000 + 0x4B7;
    private const uint Add = 0, Modify = 1, Delete = 2, SetFocus = 3, SetVersion = 4;
    private const uint MessageFlag = 1, IconFlag = 2, TipFlag = 4, ShowTipFlag = 0x80;
    private readonly nint _hwnd;
    private readonly Action _show, _toggle, _exit, _lost, _minimized;
    private readonly uint _taskbarCreated;
    private readonly SubclassProc _procedure;
    private readonly DispatcherQueueTimer _retry;
    private string _tip = "RightKit", _openText = "", _toggleText = "", _exitText = "";
    private nint _icon;
    private int _iconSize, _attempts;
    private readonly TrayInput _input = new(GetDoubleClickTime());
    private bool _registered, _version4, _tracking, _disposed;

    public TrayIcon(nint hwnd, Action show, Action toggle, Action exit, Action lost, Action minimized)
    {
        _hwnd = hwnd;
        _show = show;
        _toggle = toggle;
        _exit = exit;
        _lost = lost;
        _minimized = minimized;
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        _procedure = WindowProc;
        _retry = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _retry.IsRepeating = false;
        _retry.Tick += Retry;
        if (_taskbarCreated == 0 || !SetWindowSubclass(hwnd, _procedure, IconId, 0))
        {
            _retry.Tick -= Retry;
            throw new InvalidOperationException("Cannot attach the RightKit notification icon.");
        }
    }

    public void Update(string tip, string openText, string toggleText, string exitText)
    {
        if (_disposed) return;
        _tip = tip.Length > 127 ? tip[..127] : tip;
        _openText = openText;
        _toggleText = toggleText;
        _exitText = exitText;
        if (_registered && !Ensure()) ScheduleRetry();
    }

    /// <summary>Check the shell still owns the icon before hiding the manager.</summary>
    public bool Ensure()
    {
        if (_disposed) return false;
        // The notification area may have a different DPI than the editor.
        var taskbar = FindWindowW("Shell_TrayWnd", null);
        uint dpi = GetDpiForWindow(taskbar != 0 ? taskbar : _hwnd);
        int size = GetSystemMetricsForDpi(49 /* SM_CXSMICON */, dpi == 0 ? 96u : dpi);
        if (_icon == 0 || _iconSize != size)
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Assets", "RightKit.ico");
            var replacement = LoadImageW(0, file, 1 /* IMAGE_ICON */, size, size, 0x10 /* LR_LOADFROMFILE */);
            if (replacement == 0 && _icon == 0) return false;
            if (replacement != 0)
            {
                if (_icon != 0) DestroyIcon(_icon);
                _icon = replacement;
                _iconSize = size;
            }
        }

        // TaskbarCreated also fires for some DPI changes. A successful
        // modification preserves the existing icon and its overflow position.
        const uint flags = MessageFlag | IconFlag | TipFlag | ShowTipFlag;
        if (!_registered || !Notify(Modify, flags))
        {
            _registered = Notify(Add, flags) || Notify(Modify, flags);
            if (!_registered) return false;
            _version4 = Notify(SetVersion);
        }
        _retry.Stop();
        _attempts = 0;
        return true;
    }

    private bool Notify(uint operation, uint flags = 0)
    {
        var data = new IconData
        {
            Size = (uint)Marshal.SizeOf<IconData>(), Window = _hwnd, Id = IconId,
            Flags = flags, CallbackMessage = Callback, Icon = _icon, Tip = _tip, Version = 4
        };
        return Shell_NotifyIconW(operation, ref data);
    }

    private void ScheduleRetry()
    {
        if (_disposed || _retry.IsRunning) return;
        _retry.Interval = TimeSpan.FromMilliseconds(250 << _attempts);
        _retry.Start();
    }

    private void Retry(DispatcherQueueTimer sender, object args)
    {
        if (_disposed) return;
        try
        {
            sender.Stop();
            if (Ensure()) return;
        }
        catch (Exception e) { App.Log(e); }
        if (++_attempts < 5) { ScheduleRetry(); return; }
        _attempts = 0;
        try { _lost(); }
        catch (Exception e) { App.Log(e); }
    }

    private nint WindowProc(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint data)
    {
        try
        {
            if (msg == 0x82 /* WM_NCDESTROY */) Dispose();
            else if (!_disposed)
            {
                if (msg == 5 /* WM_SIZE */ && w == 1 /* SIZE_MINIMIZED */) _minimized();
                else if (msg == _taskbarCreated && _registered) ScheduleRetry();
                else if (msg == Callback)
                {
                    if (_registered && !_tracking) OnNotification(w, l);
                    return 0;
                }
            }
        }
        catch (Exception e) { App.Log(e); }
        return DefSubclassProc(hwnd, msg, w, l);
    }

    private void OnNotification(nuint w, nint l)
    {
        switch (_input.Read(_version4, w, l, Environment.TickCount64))
        {
            case TrayInput.Command.Open:
                _show();
                break;
            case TrayInput.Command.Menu:
                // Use the icon bounds for keyboard activation on secondary monitors.
                if (TryGetBounds(out var bounds))
                    ShowMenu(bounds.Right, bounds.Top);
                else MenuAtCursor();
                break;
        }
    }

    // An icon can be in overflow. Distinguish an actual Shell registration
    // from the user's preference, without changing taskbar visibility.
    public bool HasShellIcon => _registered && TryGetBounds(out _);

    private bool TryGetBounds(out Rect bounds)
    {
        var icon = new Identifier { Size = (uint)Marshal.SizeOf<Identifier>(), Window = _hwnd, Id = IconId };
        return Shell_NotifyIconGetRect(ref icon, out bounds) >= 0 &&
            bounds.Right > bounds.Left && bounds.Bottom > bounds.Top;
    }

    private void MenuAtCursor()
    {
        if (GetCursorPos(out var cursor)) ShowMenu(cursor.X, cursor.Y);
    }

    private void ShowMenu(int x, int y)
    {
        var menu = CreatePopupMenu();
        if (menu == 0) { _show(); return; }
        uint selected;
        _tracking = true;
        try
        {
            if (!AppendMenuW(menu, 0, 1, _openText) ||
                (_toggleText.Length > 0 && !AppendMenuW(menu, 0, 2, _toggleText)) ||
                !AppendMenuW(menu, 0x800 /* MF_SEPARATOR */, 0, null) || !AppendMenuW(menu, 0, 3, _exitText))
            {
                _show();
                return;
            }
            SetForegroundWindow(_hwnd);
            const uint rightButton = 2, rightAlign = 8, bottomAlign = 0x20, noNotify = 0x80, returnCommand = 0x100;
            selected = TrackPopupMenuEx(menu, rightButton | rightAlign | bottomAlign | noNotify | returnCommand,
                x, y, _hwnd, 0);
        }
        finally
        {
            DestroyMenu(menu);
            _tracking = false;
            if (!_disposed) PostMessageW(_hwnd, 0 /* WM_NULL */, 0, 0);
        }
        if (_disposed) return;
        switch (selected)
        {
            case 1: _show(); break;
            case 2: _toggle(); break;
            case 3: _exit(); break;
            default: Notify(SetFocus); break;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _retry.Stop();
        _retry.Tick -= Retry;
        RemoveWindowSubclass(_hwnd, _procedure, IconId);
        if (_icon != 0)
        {
            Notify(Delete);
            DestroyIcon(_icon);
            _icon = 0;
        }
        _registered = false;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Identifier
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public Guid Guid;
    }

    private delegate nint SubclassProc(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint msg, nuint w, nint l);
    [DllImport("shell32.dll")] private static extern bool Shell_NotifyIconW(uint operation, [In] ref IconData data);
    [DllImport("shell32.dll")] private static extern int Shell_NotifyIconGetRect(ref Identifier id, out Rect bounds);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowW(string className, string? windowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint LoadImageW(nint instance, string name, uint type, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(nint menu, uint flags, nuint command, string? text);
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint options);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint hwnd, uint msg, nuint w, nint l);
}
