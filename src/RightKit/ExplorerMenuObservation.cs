using System.Drawing;
using System.Runtime.InteropServices;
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
    private const string Classic = "#32768";
    private const string Bridge = "Microsoft.UI.Content.PopupWindowSiteBridge";
    private const string Xaml = "Xaml_WindowedPopupClass";
    private static readonly string[] PopupClasses = [Classic, Bridge, Xaml];

    internal bool MatchesClassic(nint root, nint view, uint pid, long now) =>
        Kind == ExplorerMenuKind.Classic && pid != 0 && root == Root && view == View &&
        pid == ProcessId && now - At is >= 0 and < 60000;

    // A classic popup can be tracked by another UI thread in the same
    // Explorer process. A WinUI bridge must belong to this specific view.
    internal static bool CandidateThread(string name, uint rootThread, uint thread) =>
        rootThread != 0 && thread != 0 &&
        (name == Classic || name is Bridge or Xaml && thread == rootThread);

    internal static ExplorerMenuKind Classify(string className, bool sameProcess, bool sameOwner,
        bool menuMode, bool nearClick)
    {
        if (!sameProcess || !sameOwner || !nearClick) return ExplorerMenuKind.Unknown;
        return className switch
        {
            Classic when menuMode => ExplorerMenuKind.Classic,
            Bridge or Xaml => ExplorerMenuKind.Modern,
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
        // Filter by class in User32 instead of calling managed code and
        // querying the owner of every top-level window on each sample.
        // Track a modal HMENU first, even on a separate Explorer UI thread
        // or while a WinUI bridge is fading after "Show more options".
        foreach (var name in PopupClasses)
        {
            nint after = 0;
            // The Z order can change during the scan. Bound each sample and
            // leave the menu alone if the window list cannot be trusted.
            for (int count = 0; ; count++)
            {
                nint window = FindWindowExW(0, after, name, null);
                if (window == 0) break;
                if (window == after || count >= 512) return default;
                after = window;
                uint thread = GetWindowThreadProcessId(window, out uint owner);
                if (owner != pid || !CandidateThread(name, rootThread, thread) ||
                    !IsWindowVisible(window) || !GetWindowRect(window, out var r) ||
                    r.Right <= r.Left || r.Bottom <= r.Top ||
                    anchor.X < r.Left - dpi / 2 || anchor.X > r.Right + dpi / 2 ||
                    anchor.Y < r.Top - dpi || anchor.Y > r.Bottom + dpi) continue;
                var info = new GuiThread { Size = (uint)Marshal.SizeOf<GuiThread>() };
                bool menuMode = name == Classic && GetGUIThreadInfo(thread, ref info) &&
                    (info.Flags & 0x14) != 0 && info.MenuOwner != 0;
                bool sameOwner = menuMode ? GetAncestor(info.MenuOwner, 2) == root :
                    GetAncestor(window, 3) == root || GetAncestor(GetWindow(window, 4), 2) == root;
                var kind = Classify(name, owner == pid, sameOwner, menuMode, true);
                if (kind == ExplorerMenuKind.Unknown ||
                    DwmGetWindowAttribute(window, 14, out uint cloaked, 4) == 0 && cloaked != 0) continue;
                var candidate = new Popup(kind, window, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom),
                    GetDpiForWindow(window));
                if (kind == ExplorerMenuKind.Classic) return candidate;
                // Classic candidates have already been checked. A third
                // visible bridge makes the command pane ambiguous.
                if (++modernParts > 2) return default;
                result = modernParts == 1 ? candidate : result.Combine(candidate);
            }
        }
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

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, uint attr, out uint value, uint size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowExW(nint parent, nint after, string className, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThread info);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flag);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
}
