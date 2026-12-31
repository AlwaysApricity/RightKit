using RightKit.Core;
using System.Diagnostics;

namespace RightKit.Tests;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0 && args is not ["--scan"] and not ["--live-test"] and not ["--menu-perf"])
        {
            Console.Error.WriteLine("Usage: RightKit.Tests [--scan | --live-test | --menu-perf]");
            return 2;
        }
        try
        {
            if (args is ["--menu-perf"])
            {
                NativePopupEditorTests.MeasureOrderCost();
                return 0;
            }
            if (args is ["--live-test"])
            {
                Run(nameof(LiveTests), LiveTests.Run);
                return 0;
            }
            Run(nameof(TransactionTests), TransactionTests.Run);
            Run(nameof(SendToTests), SendToTests.Run);
            Run(nameof(ModernTests), ModernTests.Run);
            Run(nameof(VisualStudioMenuTests), VisualStudioMenuTests.Run);
            Run(nameof(InventoryTests), InventoryTests.Run);
            Run(nameof(MenuSearchTests), MenuSearchTests.Run);
            Run(nameof(MenuTargetTests), MenuTargetTests.Run);
            Run(nameof(PortableTests), PortableTests.Run);
            Run(nameof(ClassicTests), ClassicTests.Run);
            Run(nameof(ClassicNewTests), ClassicNewTests.Run);
            Run(nameof(EditorTests), EditorTests.Run);
            Run(nameof(EditorNavigationTests), EditorNavigationTests.Run);
            Run(nameof(OrderingTests), OrderingTests.Run);
            Run(nameof(LoginTests), LoginTests.Run);
            Run(nameof(PopupPlacementTests), PopupPlacementTests.Run);
            Run(nameof(NativeMenuTests), NativeMenuTests.Run);
            Run(nameof(DriveMenuTests), DriveMenuTests.Run);
            Run(nameof(FileMenuTests), FileMenuTests.Run);
            Run(nameof(FolderPreviewTests), FolderPreviewTests.Run);
            Run(nameof(NativePopupEditorTests), NativePopupEditorTests.Run);
            Run(nameof(ClassicPopupRuleTests), ClassicPopupRuleTests.Run);
            Run(nameof(ClassicOrderTests), ClassicOrderTests.Run);
            Run(nameof(ClassicLeafTests), ClassicLeafTests.Run);
            Run(nameof(NativeLayoutTests), NativeLayoutTests.Run);
            if (args.Length != 0)
            {
                try { Scan(); }
                catch (Exception error)
                {
                    Console.Error.WriteLine($"Inventory failed ({error.GetType().Name}).");
                    return 1;
                }
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void Run(string name, Action run)
    {
        var timer = Stopwatch.StartNew();
        run();
        Console.WriteLine($"PASS {name} ({timer.ElapsedMilliseconds} ms)");
    }

    private static void Scan()
    {
        // Only aggregate counts. Do not print executable paths, commands, names or selection details.
        var tools = Compatibility.Detect();
        Console.WriteLine($"Detected shell tools: {tools.Count}, StartAllBack present: {tools.Any(t => t.Name == "StartAllBack")}");
        Console.WriteLine("Read-only inventory (.md for file type queries). Counts are registrations, not visible rows.");
        var inventory = new MenuInventory();
        var timer = Stopwatch.StartNew();
        var first = MenuSearch.ReadAsync(inventory, ".md", default).GetAwaiter().GetResult();
        double initial = timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        var second = MenuSearch.ReadAsync(inventory, ".md", default).GetAwaiter().GetResult();
        double repeat = timer.Elapsed.TotalMilliseconds;
        if (first.Unavailable.Count != 0 || second.Unavailable.Count != 0)
            throw new InvalidOperationException("Incomplete inventory");
        timer.Restart();
        var groups = MenuSearch.Find(second.Entries, "");
        double grouping = timer.Elapsed.TotalMilliseconds;
        Console.WriteLine($"Search: {second.Entries.Count} entries, {groups.Length} groups; initial {initial:F2} ms, " +
            $"repeat {repeat:F2} ms, grouping {grouping:F2} ms.");
        Console.WriteLine("Scene        Classic  Modern  Editable");
        foreach (var scene in Enum.GetValues<Scene>())
        {
            var rows = second.Entries.Where(e => e.Scene == scene).ToArray();
            var classic = rows.Count(e => e.Surface == Surface.Classic);
            int editable = rows.Count(e => e.Caps != Capability.None);
            Console.WriteLine($"{scene,-12} {classic,7} {rows.Length - classic,7} {editable,9}");
        }
    }
}
