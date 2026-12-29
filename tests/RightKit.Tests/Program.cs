using RightKit.Core;
using System.Diagnostics;

namespace RightKit.Tests;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0 && args is not ["--scan"] and not ["--live-test"])
        {
            Console.Error.WriteLine("Usage: RightKit.Tests [--scan | --live-test]");
            return 2;
        }
        try
        {
            if (args is ["--live-test"])
            {
                Run(nameof(LiveTests), LiveTests.Run);
                return 0;
            }
            Run(nameof(TransactionTests), TransactionTests.Run);
            Run(nameof(SendToTests), SendToTests.Run);
            Run(nameof(ModernTests), ModernTests.Run);
            Run(nameof(ClassicTests), ClassicTests.Run);
            Run(nameof(EditorTests), EditorTests.Run);
            Run(nameof(OrderingTests), OrderingTests.Run);
            Run(nameof(LoginTests), LoginTests.Run);
            Run(nameof(PopupPlacementTests), PopupPlacementTests.Run);
            Run(nameof(NativeMenuTests), NativeMenuTests.Run);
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
        Console.WriteLine("Scene        Classic  Modern  Editable");
        foreach (var scene in Enum.GetValues<Scene>())
        {
            var classic = ClassicMenus.Scan(scene, ".md");
            var modern = ModernMenus.Scan(scene, ".md");
            int editable = classic.Concat(modern).Count(e => e.Caps != Capability.None);
            Console.WriteLine($"{scene,-12} {classic.Count,7} {modern.Count,7} {editable,9}");
        }
    }
}
