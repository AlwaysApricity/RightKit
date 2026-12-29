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
    }

    private static void Check(RectInt32 actual, RectInt32 expected, string scenario)
    {
        if (actual.X != expected.X || actual.Y != expected.Y ||
            actual.Width != expected.Width || actual.Height != expected.Height)
            throw new Exception($"Popup placement failed for {scenario} at {actual.X}, {actual.Y}, {actual.Width}×{actual.Height}.");
    }
}
