using System.Runtime.InteropServices;
using Windows.Graphics;

namespace RightKit.Tests;

internal static class PopupPlacementTests
{
    internal static void Run()
    {
        var left = new PopupPlacement(96, false);
        var right = new PopupPlacement(96, true);
        if (left.TrackAlignment != 0 || right.TrackAlignment != 8)
            throw new Exception("Classic menu alignment flags must preserve text direction.");

        var work = new RectInt32(0, 40, 1920, 1000);
        Check(left.Fit(new(800, 500), work, 300, 240, 8), new(790, 496, 300, 240), "left edge");
        Check(right.Fit(new(800, 500), work, 300, 240, 8), new(510, 496, 300, 240), "right edge");
        Check(left.Fit(new(1900, 1000), work, 300, 240, 8), new(1610, 764, 300, 240), "flip both");
        Check(right.Fit(new(40, 40), work, 300, 240, 8), new(30, 40, 300, 240), "flip and respect taskbar");
        Check(left.Fit(new(1630, 804), work, 300, 240, 8), new(1620, 800, 300, 240), "exact edge");

        var secondary = new RectInt32(-1920, -1080, 1920, 1040);
        var scaled = new PopupPlacement(120, true);
        if (scaled.MenuWidth(300, 832, secondary.Height, 260, 448) != 300 ||
            scaled.MenuWidth(300, 832.1, secondary.Height, 260, 448) != 313 ||
            scaled.MenuWidth(220, 900, secondary.Height, 260, 448) != 260 ||
            scaled.MenuWidth(440, 900, secondary.Height, 260, 448) != 448)
            throw new Exception("Only overflowing menus should reserve scrollbar space within the skin width limits.");

        Check(scaled.Fit(new(-900, -760), secondary, 259.5, 121, 8),
            new(-1212, -765, 325, 152), "125% DPI and negative origin");
        Check(new PopupPlacement(144, false).Fit(new(-80, -60), secondary, 201, 141, 5),
            new(-371, -266, 302, 212), "150% DPI and flipped insets");
        Check(scaled.Fit(new(-1000, -560), secondary, 2048, 1400, 8), secondary, "oversize scrollable menu");
        Check(new PopupPlacement(0, false).Fit(new(200, 350), work, 300, 800, 0),
            new(198, 240, 300, 800), "missing DPI and closest fitting edge");

        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2 })
        foreach (int width in new[] { 240, 241 })
        foreach (int height in new[] { 170, 171 })
        for (int dip = 0; dip <= 32; dip++)
            CheckRegion(width == 240 ? 0 : 7, height == 170 ? 0 : 9, width, height, dip * scale);
        CheckRegion(-4, 7, 19, 12, 64);
        CheckRegion(5, -3, 13, 23, 64);
        CheckRegion(5, 0, 16, 13, 64);
        CheckRegion(2, 1, 3, 3, .25);
        CheckRegion(0, 0, 1, 1, 32);
    }

    private static void CheckRegion(int left, int top, int width, int height, double radius)
    {
        nint region = PopupRegion.Create(left, top, width, height, radius);
        if (region == 0) throw new Exception("Cannot create popup region.");
        try
        {
            int right = left + width, bottom = top + height;
            if (GetRgnBox(region, out var bounds) == 0 || bounds.Left != left || bounds.Top != top ||
                bounds.Right != right || bounds.Bottom != bottom)
                throw new Exception($"Wrong client bounds at {left},{top} {width}×{height}, radius {radius}.");
            int midX = left + width / 2, midY = top + height / 2;
            if (!PtInRegion(region, midX, midY) || !PtInRegion(region, midX, top) ||
                !PtInRegion(region, midX, bottom - 1) || !PtInRegion(region, left, midY) ||
                !PtInRegion(region, right - 1, midY))
                throw new Exception("Popup region has a gap at the center or edge.");

            // Check each physical pixel against its distance from the arc,
            // including one pixel outside each edge and the straight sections.
            double r = Math.Min(radius, Math.Min(width, height) / 2d);
            int span = (int)Math.Ceiling(r);
            for (int y = -1; y <= Math.Min(span, (height - 1) / 2); y++)
            for (int x = -1; x <= Math.Min(span, (width - 1) / 2); x++)
            {
                double dx = Math.Max(0, r - x - .5), dy = Math.Max(0, r - y - .5);
                bool inside = x >= 0 && y >= 0 && dx * dx + dy * dy <= r * r;
                if (PtInRegion(region, left + x, top + y) != inside ||
                    PtInRegion(region, right - 1 - x, top + y) != inside ||
                    PtInRegion(region, left + x, bottom - 1 - y) != inside ||
                    PtInRegion(region, right - 1 - x, bottom - 1 - y) != inside)
                    throw new Exception($"Wrong corner pixel {x},{y} at {width}×{height}, radius {radius}.");
            }
        }
        finally
        {
            if (!DeleteObject(region)) throw new Exception("Cannot delete popup region.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }

    [DllImport("gdi32.dll")] private static extern int GetRgnBox(nint region, out Bounds bounds);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(nint region, int x, int y);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);

    private static void Check(RectInt32 actual, RectInt32 expected, string scenario)
    {
        if (actual.X != expected.X || actual.Y != expected.Y ||
            actual.Width != expected.Width || actual.Height != expected.Height)
            throw new Exception($"Popup placement failed for {scenario} at {actual.X}, {actual.Y}, {actual.Width}×{actual.Height}.");
    }
}
