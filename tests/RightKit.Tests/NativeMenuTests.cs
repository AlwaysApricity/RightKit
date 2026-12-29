using Popup = RightKit.ExplorerMenuObservation.Popup;

namespace RightKit.Tests;

internal static class NativeMenuTests
{
    internal static void Run()
    {
        var candidate = ExplorerMenuObservation.CandidateThread;
        Check(candidate("#32768", 40, 41) && !candidate("#32768", 40, 0),
            "classic menus may use another valid Explorer UI thread");
        foreach (var bridge in new[] { "Microsoft.UI.Content.PopupWindowSiteBridge", "Xaml_WindowedPopupClass" })
            Check(candidate(bridge, 40, 40) && !candidate(bridge, 40, 41) && !candidate(bridge, 0, 0),
                "ignore WinUI surfaces from other Explorer views");
        Check(!candidate("OtherPopup", 40, 40), "ignore non-menu windows");

        // Split XAML menu, measured in physical pixels at 150% scaling.
        var list = new Popup(ExplorerMenuKind.Modern, 10, new(-890, 345, 527, 741), 144);
        var bar = new Popup(ExplorerMenuKind.Modern, 20, new(-890, 254, 527, 122), 144);
        var both = list.Combine(bar);
        Check(both.Window == list.Window && both == bar.Combine(list) &&
            both.Measure() is { Width: 527, Height: 832, Dpi: 144 }, "count overlap once");
        Check(list.Combine(bar with { Bounds = new(-890, 1055, 527, 122) }).Measure() == both.Measure(),
            "toolbar below list");
        Check(list.Combine(bar with { Dpi = 120 }) == default &&
            list.Combine(bar with { Bounds = new(-363, 345, 527, 122) }) == default &&
            list.Combine(list) == default && default(Popup).Measure() == null, "ignore unrelated windows");

        var gesture = new NativeMenuTransition(true, 100);
        var sizing = new NativeMenuTransition(false, 0);
        var early = new Popup(ExplorerMenuKind.Modern, 14, new(3358, 367, 369, 1014), 120);
        var loading = early with { Bounds = new(3358, 367, 421, 1014) };
        var final = early with { Bounds = new(3358, 367, 440, 732) };
        Check(!sizing.IsStable(early, 32) && !sizing.IsStable(early, 200) &&
            !sizing.IsStable(loading, 245) && !sizing.IsStable(loading, 560) &&
            !sizing.IsStable(final, 580) && !sizing.IsStable(final, 805) && sizing.IsStable(final, 820),
            "defer intermediate sizes while Explorer loads extension commands");
        var classic = new Popup(ExplorerMenuKind.Classic, 15, new(3371, 370, 342, 993), 120);
        Check(!sizing.IsStable(classic, 830) && sizing.IsStable(classic, 894) &&
            !sizing.IsStable(default, 900) && !sizing.IsStable(default, 1200), "track fresh classic bounds");
        int calls = 0;
        Check(gesture.CanProbe(132) && gesture.CanProbe(164), "wait for command after toolbar");
        try { gesture.TryInvoke(200, () => { calls++; throw new InvalidOperationException(); }); }
        catch (InvalidOperationException) { }
        Check(gesture.Invoked && !gesture.TryInvoke(210, () => calls++) && calls == 1, "ambiguous COM result");
        gesture = new(true, 100);
        Parallel.For(0, 20, _ => gesture.TryInvoke(102, () => Interlocked.Increment(ref calls)));
        Check(calls == 2, "one invocation per gesture");
        gesture = new(true, 100);
        Check(gesture.CanProbe(749) && !gesture.CanProbe(750) && !gesture.CanProbe(99), "discovery deadline");
        gesture.Cancel();
        Check(!gesture.TryInvoke(150, () => calls++) &&
            !new NativeMenuTransition(false, 100).TryInvoke(130, () => calls++) && calls == 2,
            "cancellation and unmodified Explorer mode");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Native menu: " + message);
    }
}
