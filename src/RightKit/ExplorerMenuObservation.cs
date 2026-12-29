using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Graphics;

namespace RightKit;

internal enum ExplorerMenuKind { Unknown, Classic, Modern }

/// <summary>
/// A short-lived observation of one unmodified Explorer gesture. An installed
/// theme manager, a registry key or a Shift menu is not evidence of what an
/// ordinary right click actually opened. Never store captions or paths.
/// </summary>
internal sealed record ExplorerMenuObservation(nint Root, nint View, uint ProcessId,
    ExplorerMenuKind Kind, long At)
{
    internal bool MatchesClassic(nint root, nint view, uint pid, long now) =>
        Kind == ExplorerMenuKind.Classic && pid != 0 && root == Root && view == View &&
        pid == ProcessId && now - At is >= 0 and < 60000;

    internal static ExplorerMenuKind Classify(string className, bool sameProcess, bool sameOwner,
        bool menuMode, bool nearClick)
    {
        if (!sameProcess || !sameOwner || !nearClick) return ExplorerMenuKind.Unknown;
        return className switch
        {
            "#32768" when menuMode => ExplorerMenuKind.Classic,
            "Microsoft.UI.Content.PopupWindowSiteBridge" or "Xaml_WindowedPopupClass" => ExplorerMenuKind.Modern,
            _ => ExplorerMenuKind.Unknown
        };
    }

    internal sealed record Measurement(ExplorerMenuKind Kind, int Width, int Height, uint Dpi);
    internal readonly record struct Popup(ExplorerMenuKind Kind, nint Window, Rectangle Bounds, uint Dpi)
    {
        internal Measurement? Measure() => Kind != ExplorerMenuKind.Unknown && Dpi > 0
            ? new(Kind, Bounds.Width, Bounds.Height, Dpi) : null;

        // WinUI can put the command strip above OR below the list. Count
        // their shared edge once. Never treat a cascading submenu as a strip.
        internal Popup Combine(Popup other)
        {
            var a = Bounds;
            var b = other.Bounds;
            if (Kind != ExplorerMenuKind.Modern || other.Kind != Kind || Dpi != other.Dpi ||
                Window == other.Window || a.Left != b.Left || a.Width != b.Width || !a.IntersectsWith(b) ||
                !(a.Top < b.Top && a.Bottom < b.Bottom || b.Top < a.Top && b.Bottom < a.Bottom) ||
                Math.Min(a.Height, b.Height) * 2 > Math.Max(a.Height, b.Height)) return default;
            var list = a.Height > b.Height ? this : other;
            return list with { Bounds = Rectangle.Union(a, b) };
        }
    }

    internal static bool IsExpandCommand(uint pid, object? owner, object? type, object? automationId,
        object? enabled, object? offscreen) =>
        pid > 0 && owner is int process && process == pid && type is 50011 /* MenuItem */ &&
        automationId is "expandtoclassic" && enabled is true && offscreen is false;

    internal static Popup Inspect(nint root, uint pid, PointInt32 anchor)
    {
        uint rootThread = GetWindowThreadProcessId(root, out uint current);
        if (pid == 0 || rootThread == 0 || current != pid) return default;
        Popup result = default;
        int modernParts = 0;
        int dpi = (int)Math.Clamp(GetDpiForWindow(root), 96u, 480u);
        // A popup must be local to this click. Examine window identity only,
        // off the low-level callback. Do not read UI names or load handlers.
        bool Visit(nint window, nint unused)
        {
            uint thread = GetWindowThreadProcessId(window, out uint owner);
            if (owner != pid || thread == 0 || !IsWindowVisible(window) || !GetWindowRect(window, out var r) ||
                r.Right <= r.Left || r.Bottom <= r.Top ||
                anchor.X < r.Left - dpi / 2 || anchor.X > r.Right + dpi / 2 ||
                anchor.Y < r.Top - dpi || anchor.Y > r.Bottom + dpi) return true;
            var text = new StringBuilder(96);
            if (GetClassNameW(window, text, text.Capacity) == 0) return true;
            string name = text.ToString();
            if (name is not ("#32768" or "Microsoft.UI.Content.PopupWindowSiteBridge" or "Xaml_WindowedPopupClass"))
                return true;
            var info = new GuiThread { Size = (uint)Marshal.SizeOf<GuiThread>() };
            bool menuMode = name == "#32768" && GetGUIThreadInfo(thread, ref info) &&
                (info.Flags & 0x14) != 0 && info.MenuOwner != 0;
            bool sameOwner = menuMode ? GetAncestor(info.MenuOwner, 2) == root :
                GetAncestor(window, 3) == root || GetAncestor(GetWindow(window, 4), 2) == root;
            if (DwmGetWindowAttribute(window, 14, out uint cloaked, 4) == 0 && cloaked != 0) return true;
            var kind = Classify(name, owner == pid, sameOwner, menuMode, true);
            // The toolbar can be a separate, shorter bridge. Only query the
            // command pane in this Explorer UI thread. A tracked HMENU wins
            // while XAML is fading away after "Show more options".
            var candidate = new Popup(kind, window, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom),
                GetDpiForWindow(window));
            if (kind == ExplorerMenuKind.Classic)
            {
                result = candidate;
                return false;
            }
            if (kind == ExplorerMenuKind.Modern && thread == rootThread)
            {
                result = ++modernParts switch
                {
                    1 => candidate,
                    2 => result.Combine(candidate),
                    _ => default
                };
            }
            return true;
        }
        EnumWindows(Visit, 0);
        return result;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThread
    {
        public uint Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect CaretRect;
    }

    private delegate bool Visitor(nint window, nint unused);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, uint attr, out uint value, uint size);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visitor visitor, nint value);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThread info);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flag);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint window, StringBuilder name, int capacity);
}
