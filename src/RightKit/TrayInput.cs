namespace RightKit;

/// <summary>Normalize Windows notification-area events without sending input
/// or requiring a taskbar in the test process.</summary>
internal sealed class TrayInput(uint doubleClickTime)
{
    internal const uint IconId = 0x524B;
    internal enum Command { Ignore, Open, Menu }
    private long? _lastMouseOpen;

    internal Command Read(bool version4, nuint w, nint l, long now)
    {
        // Version 4 packs the ID in HIWORD(lParam). Legacy notifications put
        // it in wParam and report right-button release instead of a menu event.
        uint message = (uint)l & 0xffff;
        if (version4 ? ((uint)l >> 16) != IconId : w != IconId) return Command.Ignore;
        if (message == (version4 ? 0x7b /* WM_CONTEXTMENU */ : 0x205 /* WM_RBUTTONUP */))
        {
            _lastMouseOpen = null;
            return Command.Menu;
        }
        if (version4 && message == 0x401 /* NIN_KEYSELECT */) return Command.Open;
        if (message != 0x202 /* WM_LBUTTONUP */ && !(version4 && message == 0x400 /* NIN_SELECT */))
            return Command.Ignore;
        // Act on the first release immediately. A double-click can generate
        // two releases plus NIN_SELECT, in either order, for the same action.
        if (_lastMouseOpen is { } last && now - last <= doubleClickTime) return Command.Ignore;
        _lastMouseOpen = now;
        return Command.Open;
    }
}
