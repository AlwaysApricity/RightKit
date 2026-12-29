namespace RightKit;

// Keep the preferred width separate from what fits in the current window.
// Zero means follow the window size, never a position reached while dragging.
internal sealed class InspectorSizing(bool narrow, bool twoMenus)
{
    private int? start;

    internal int Fit(int requested, int room)
    {
        int standard = narrow ? 300 : 350;
        if (room <= 0) return standard;
        int minimum = Math.Min(Preferences.InspectorMin, room / 2);
        int maximum = Math.Max(minimum, Math.Min(Preferences.InspectorMax,
            Math.Min(room * 3 / 5, room - (twoMenus ? 460 : 300))));
        return Math.Clamp(requested == 0 ? standard : requested, minimum, maximum);
    }

    internal void Begin(int width) => start ??= width;
    internal void Cancel() => start = null;

    internal int? Drag(double distance)
    {
        if (start is not int original) return null;
        int delta = (int)Math.Round(distance);
        return Math.Max(1, original + (Math.Abs(delta) < 2 ? 0 : delta));
    }

    internal int? Finish(int width, bool reset = false)
    {
        var original = start;
        start = null;
        // DoubleTapped may arrive before the last PointerReleased. Consume
        // that gesture so releasing never pins the responsive default.
        if (reset) return 0;
        return original.HasValue && original != width && width >= Preferences.InspectorMin ? width : null;
    }
}
