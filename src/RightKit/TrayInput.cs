namespace RightKit;

/// <summary>Normalize Windows notification-area events without sending input
/// or requiring a taskbar in the test process.</summary>
internal sealed class TrayInput
{
    internal const uint IconId = 0x524B;
    internal enum Command { Ignore, Open, Menu }
    private long? _lastOpen;

    internal Command Read(bool version4, nuint w, nint l, long now)
    {
        // Version 4 packs the ID in HIWORD(lParam). Legacy notifications put
        // it in wParam and report right-button release instead of a menu event.
        uint message = (uint)l & 0xffff;
        if (!version4)
        {
            if (w != IconId) return Command.Ignore;
            return message switch { 0x202 => Command.Open, 0x205 => Command.Menu, _ => Command.Ignore };
        }
        if (((uint)l >> 16) != IconId) return Command.Ignore;
        if (message == 0x7b /* WM_CONTEXTMENU */) return Command.Menu;
        if (message is not (0x202 or 0x400 or 0x401)) return Command.Ignore;
        // A single click can generate both WM_LBUTTONUP and NIN_SELECT.
        if (_lastOpen is { } last && now - last < 100) return Command.Ignore;
        _lastOpen = now;
        return Command.Open;
    }
}
