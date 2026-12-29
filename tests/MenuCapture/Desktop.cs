using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace MenuCapture;

internal static class Desktop
{
    internal sealed record Plan(nint Foreground, nint Folder, nint Popup, uint ProcessId,
        string Class, uint Dpi, Rectangle Menu, Rectangle Capture);
    private sealed record Window(nint Handle, string Class, uint ProcessId, uint ThreadId, Rectangle Bounds);

    internal static Plan Inspect(int margin)
    {
        if (!AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), -4))
            throw new InvalidOperationException("Run the MenuCapture.exe apphost with PerMonitorV2 DPI awareness.");
        var foreground = GetForegroundWindow();
        var windows = VisibleWindows();
        var folders = windows.Where(w => w.Class is "CabinetWClass" or "ExploreWClass"
            && Title(w.Handle).StartsWith("RightKit-QA", StringComparison.Ordinal)).ToList();
        if (folders.Count != 1) throw new InvalidOperationException("Expected exactly one visible RightKit-QA folder.");
        var folder = folders[0];
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        if (!explorer.Equals(ImagePath(folder.ProcessId), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("QA folder does not belong to Windows Explorer.");

        // Only windows above the QA folder can contribute visible pixels.
        var above = windows.TakeWhile(w => w != folder).ToArray();
        var menus = above.Where(w => w.Class is "#32768" or "Microsoft.UI.Content.PopupWindowSiteBridge" ||
            IsRightKitPopup(w)).ToList();
        // Windows 11 may host the command row and verb list in separate
        // aligned, overlapping XAML popup windows owned by the same view.
        var parts = menus.ToArray();
        if (parts.Length == 2 && parts.All(w => w.Class == "Microsoft.UI.Content.PopupWindowSiteBridge" &&
                w.ThreadId == folder.ThreadId && Allowed(foreground, folder, w)) &&
            Geometry.IsSplitMenu(parts[0].Bounds, parts[1].Bounds))
            menus = [parts[0] with { Bounds = Rectangle.Union(parts[0].Bounds, parts[1].Bounds) }];
        foreach (var w in above.Where(w => w.ProcessId == folder.ProcessId))
            Console.Error.WriteLine($"QA process: {w.Class} {w.Bounds} sameThread={w.ThreadId == folder.ThreadId} rootowner={GetAncestor(w.Handle,3)==folder.Handle} owned={GetAncestor(GetWindow(w.Handle,4),2)==folder.Handle} foreground={foreground == w.Handle} QAforeground={foreground == folder.Handle}");
        if (menus.Count != 1) throw new InvalidOperationException("Expected a single visible menu without submenus.");
        var menu = menus[0];
        if (!Allowed(foreground, folder, menu))
            throw new InvalidOperationException("Foreground window or menu ownership could not be verified.");

        uint dpi = GetDpiForWindow(menu.Handle);
        Point origin = default;
        if (!GetClientRect(folder.Handle, out var client) || !ClientToScreen(folder.Handle, ref origin))
            throw new InvalidOperationException("No QA client rectangle.");
        var bounds = new Rectangle(origin.X, origin.Y, client.Right, client.Bottom);
        var monitor = Screen.FromRectangle(menu.Bounds).Bounds;
        var others = above.Where(w => !parts.Contains(w) && !IsMenuShadow(w, menu, margin)).Select(w => w.Bounds);
        foreach (var w in above.Where(w => !parts.Contains(w) && !IsMenuShadow(w, menu, margin) &&
            Rectangle.Inflate(menu.Bounds, margin, margin).IntersectsWith(w.Bounds)))
            Console.Error.WriteLine($"Overlap {w.Class} {w.Bounds} menu={menu.Bounds} samePid={w.ProcessId == menu.ProcessId} sameThread={w.ThreadId == menu.ThreadId}");
        var area = Geometry.Region(menu.Bounds, dpi, margin, bounds, monitor, others);
        if (foreground != GetForegroundWindow()) throw new InvalidOperationException("Foreground changed.");
        return new(foreground, folder.Handle, menu.Handle, menu.ProcessId, menu.Class, dpi, menu.Bounds, area);
    }

    private static bool Allowed(nint foreground, Window folder, Window menu)
    {
        if (foreground == 0) return false;
        if (IsRightKitPopup(menu))
            return (foreground == menu.Handle || foreground == folder.Handle) && IsLocalRightKit(menu.ProcessId);

        if (menu.Class == "Microsoft.UI.Content.PopupWindowSiteBridge")
            return foreground == folder.Handle && menu.ProcessId == folder.ProcessId &&
                (GetAncestor(menu.Handle, 3 /* GA_ROOTOWNER */) == folder.Handle ||
                 GetAncestor(GetWindow(menu.Handle, 4 /* GW_OWNER */), 2 /* GA_ROOT */) == folder.Handle);

        var info = new GuiThread { Size = (uint)Marshal.SizeOf<GuiThread>() };
        if (menu.Class != "#32768" || !GetGUIThreadInfo(menu.ThreadId, ref info) ||
            (info.Flags & 0x14 /* GUI_INMENUMODE | GUI_POPUPMENUMODE */) == 0 || info.MenuOwner == 0) return false;
        if (menu.ProcessId == folder.ProcessId)
            return foreground == folder.Handle && GetAncestor(info.MenuOwner, 2) == folder.Handle;

        // ClassicShellMenu creates a zero-sized STATIC owner in its disposable RightKit host.
        return (foreground == info.MenuOwner || foreground == folder.Handle) &&
            GetWindowThreadProcessId(info.MenuOwner, out uint pid) == menu.ThreadId && pid == menu.ProcessId &&
            ClassName(info.MenuOwner).Equals("Static", StringComparison.OrdinalIgnoreCase) &&
            GetWindowRect(info.MenuOwner, out var owner) && owner.Right == owner.Left && owner.Top == owner.Bottom &&
            folder.Bounds.Contains(owner.Left, owner.Top) && IsLocalRightKit(pid);
    }

    private static bool IsRightKitPopup(Window w) =>
        w.Class == "WinUIDesktopWin32WindowClass" && Geometry.IsPopupTitle(Title(w.Handle));

    private static bool IsMenuShadow(Window w, Window popup, int margin) =>
        w.Class == "SysShadow" && w.ProcessId == popup.ProcessId && w.ThreadId == popup.ThreadId &&
        Rectangle.Inflate(popup.Bounds, margin, margin).Contains(w.Bounds);

    private static string ImagePath(uint id)
    {
        using var p = Process.GetProcessById(checked((int)id));
        return p.MainModule?.FileName ?? throw new InvalidOperationException("Cannot verify executable.");
    }

    private static bool IsLocalRightKit(uint pid)
    {
        string file = Path.GetFullPath(ImagePath(pid));
        if (!Path.GetFileName(file).Equals("RightKit.exe", StringComparison.OrdinalIgnoreCase) ||
            !file.StartsWith(Program.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return false;
        for (var item = file; item != null && !item.Equals(Program.Root, StringComparison.OrdinalIgnoreCase);
             item = Path.GetDirectoryName(item))
            if (File.GetAttributes(item).HasFlag(FileAttributes.ReparsePoint)) return false;
        return true;
    }

    private static string ClassName(nint hwnd)
    {
        var text = new StringBuilder(256);
        GetClassNameW(hwnd, text, text.Capacity);
        return text.ToString();
    }

    private static string Title(nint hwnd)
    {
        var text = new StringBuilder(256);
        GetWindowTextW(hwnd, text, text.Capacity);
        return text.ToString();
    }

    private static List<Window> VisibleWindows()
    {
        List<Window> windows = [];
        bool Visit(nint hwnd, nint unused)
        {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
            if (DwmGetWindowAttribute(hwnd, 14 /* DWMWA_CLOAKED */, out uint cloaked, 4) == 0 && cloaked != 0) return true;
            if (!GetWindowRect(hwnd, out var r)) return false;
            if (r.Right <= r.Left || r.Bottom <= r.Top) return true;
            uint thread = GetWindowThreadProcessId(hwnd, out uint pid);
            if (thread == 0 || pid == 0) return false;
            // The test cursor overlay is a transparent monitor-sized window.
            // Any visible pointer remains in the sample. Never mask it during comparison.
            string name = ClassName(hwnd);
            if (name == "CodexComputerUseCursorOverlay" && r.Right - r.Left >= 1024 && r.Bottom - r.Top >= 700) return true;
            windows.Add(new(hwnd, name, pid, thread, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)));
            return true;
        }
        if (!EnumWindows(Visit, 0)) throw new InvalidOperationException("Could not check window visibility.");
        return windows;
    }

    // One bounded read of the composited screen. No input, focus, cursor, window or system changes.
    internal static Bitmap Sample(Rectangle area)
    {
        var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            var source = GetDC(0);
            if (source == 0) throw new InvalidOperationException("Cannot read the visible desktop.");
            try
            {
                var target = graphics.GetHdc();
                try
                {
                    if (!BitBlt(target, 0, 0, area.Width, area.Height, source, area.X, area.Y, 0x40CC0020))
                        throw new InvalidOperationException("Menu capture failed.");
                }
                finally { graphics.ReleaseHdc(target); }
            }
            finally { ReleaseDC(0, source); }
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct GuiThread
    {
        public uint Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect CaretRect;
    }

    private delegate bool Visitor(nint hwnd, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visitor visitor, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flag);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThread info);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd, ref Point origin);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] private static extern bool AreDpiAwarenessContextsEqual(nint a, nint b);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint hwnd, StringBuilder title, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd, StringBuilder name, int length);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, uint attr, out uint value, uint size);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sx, int sy, uint flags);
}
