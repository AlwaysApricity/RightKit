using System.Runtime.InteropServices;
using Windows.Graphics;

namespace RightKit;

/// <summary>Menu alignment is a Windows preference independent of text direction.</summary>
internal readonly record struct PopupPlacement(uint Dpi, bool AlignRight)
{
    internal static PopupPlacement ForWindow(nint hwnd)
    {
        const int menuDropAlignment = 40; // SM_MENUDROPALIGNMENT
        uint dpi = Math.Max(96u, GetDpiForWindow(hwnd));
        return new(dpi, GetSystemMetricsForDpi(menuDropAlignment, dpi) != 0);
    }

    internal double Scale => Math.Max(1, Dpi / 96d);
    internal uint TrackAlignment => AlignRight ? 0x8u : 0u; // TPM_RIGHTALIGN / TPM_LEFTALIGN

    internal const double ScrollBarWidth = 16;
    internal const double ScrollBarOverhang = 3;

    // The native scrollbar borrows part of the frame inset. Let any spare
    // width at the skin's minimum absorb the rest before growing the popup.
    internal double MenuWidth(double naturalWidth, double heightDip, int workHeight, double minWidth, double maxWidth)
    {
        if (heightDip * Scale > workHeight) naturalWidth += ScrollBarWidth - ScrollBarOverhang;
        return Math.Clamp(naturalWidth, minWidth, maxWidth);
    }

    // Round the complete measured extent once. The work area and pointer
    // already use signed physical pixels, including on secondary monitors.
    internal int Extent(double dips, int available) =>
        (int)Math.Clamp(Math.Ceiling(dips * Scale), 1, available);

    internal RectInt32 Fit(PointInt32 anchor, RectInt32 work, double widthDip, double heightDip, double radiusDip)
    {
        int width = Extent(widthDip, work.Width);
        int height = Extent(heightDip, work.Height);
        // Keep the pointer on the frame and clear of the rounded cutout.
        // Otherwise the file underneath can display a delayed tooltip.
        int insetX = (int)Math.Ceiling((radiusDip + 2) * Scale);
        int insetY = (int)Math.Ceiling(4 * Scale);
        return new RectInt32(
            Position(anchor.X, work.X, work.Width, width, insetX, AlignRight),
            Position(anchor.Y, work.Y, work.Height, height, insetY, false),
            width, height);
    }

    private static int Position(int anchor, int origin, int span, int length, int inset, bool reverse)
    {
        inset = Math.Min(inset, length / 2);
        int start = anchor - inset;
        int end = anchor - length + inset;
        int last = origin + span - length;
        if (reverse) (start, end) = (end, start);
        // Flip only when necessary. When neither side fits, use the
        // placement that moves the frame least from the pointer.
        int preferred = Math.Clamp(start, origin, last);
        int alternate = Math.Clamp(end, origin, last);
        return Math.Abs(preferred - start) <= Math.Abs(alternate - end) ? preferred : alternate;
    }

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
}
