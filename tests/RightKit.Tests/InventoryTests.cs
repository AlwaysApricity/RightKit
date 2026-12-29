using RightKit.Core;

namespace RightKit.Tests;

public static class InventoryTests
{
    private static readonly Scope Folder = new(Scene.Folder, Surface.Classic, "");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public static void Run()
    {
        var row = new MenuEntry { Id = "item", Name = "Menu", Locations = ["Folder"], HandlerRegistrations = ["a"] };
        Check(MenuInventory.SameEntries([row], [row with { Locations = ["Folder"], HandlerRegistrations = ["a"] }]));
        Check(!MenuInventory.SameEntries([row], [row with { HandlerRegistrations = ["b"] }]));
        Check(!MenuInventory.SameEntries([row], [row with { ExternalDisabled = true }]));
        Check(!MenuInventory.SameEntries([row], [row with { Hidden = true }]));
        Check(!MenuInventory.SameEntries([row], []));
        Snapshots().WaitAsync(Timeout).GetAwaiter().GetResult();
        RefreshDuringScan().WaitAsync(Timeout).GetAwaiter().GetResult();
        ConcurrentSearch().WaitAsync(Timeout).GetAwaiter().GetResult();
    }

    private static IReadOnlyList<MenuEntry> Rows(string name) => [new() { Id = name, Name = name }];

    private static async Task Snapshots()
    {
        long now = 0;
        int scans = 0, resets = 0;
        var inventory = new MenuInventory(scope =>
        {
            scans++;
            if (scope.Scene == Scene.Drive && scans == 8) throw new IOException();
            return Rows($"{scope.Surface}/{scope.Scene}/{scope.Extension}");
        }, () => now, () => resets++);

        var pdf = new Scope(Scene.OpenWith, Surface.Classic, " PDF ");
        Check((await inventory.ReadAsync(pdf)).Single().Name == "Classic/OpenWith/.pdf");
        for (int i = 0; i < 100; i++) await inventory.ReadAsync(pdf with { Extension = ".pdf" });
        Check(scans == 1);
        await inventory.ReadAsync(pdf with { Extension = ".docx" });
        await inventory.ReadAsync(pdf with { Scene = Scene.Extension });
        await inventory.ReadAsync(pdf with { Scene = Scene.Extension, Surface = Surface.Modern });
        await inventory.ReadAsync(Folder);
        await inventory.ReadAsync(Folder with { Extension = ".txt" });
        Check((await inventory.ReadAsync(Folder with { Surface = Surface.RightKit })).Count == 0);
        Check(scans == 5);
        now += MenuInventory.LifetimeMs;
        await inventory.ReadAsync(Folder);
        Check(scans == 6);
        inventory.Invalidate();
        await inventory.ReadAsync(Folder);
        Check(scans == 7 && resets == 1);

        var drive = Folder with { Scene = Scene.Drive };
        await Expect<IOException>(inventory.ReadAsync(drive));
        await inventory.ReadAsync(Folder);
        await inventory.ReadAsync(drive);
        Check(scans == 9);

        for (int i = 0; i < MenuInventory.Capacity; i++)
        {
            now++;
            await inventory.ReadAsync(pdf with { Extension = $".test{i}" });
        }
        int before = scans;
        await inventory.ReadAsync(Folder);
        Check(scans == before + 1);
    }

    private static async Task RefreshDuringScan()
    {
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var inventory = new MenuInventory(_ =>
        {
            if (Interlocked.Increment(ref calls) != 1) return Rows("new");
            started.SetResult();
            Check(release.Wait(Timeout));
            return Rows("old");
        }, () => 0, () => { });

        var pending = inventory.ReadAsync(Folder);
        try
        {
            await started.Task;
            inventory.Invalidate();
            Check((await inventory.ReadAsync(Folder)).Single().Name == "new");
        }
        finally { release.Set(); }
        Check((await pending).Single().Name == "new");
        Check((await inventory.ReadAsync(Folder)).Single().Name == "new" && calls == 2);
    }

    private static async Task ConcurrentSearch()
    {
        using var release = new ManualResetEventSlim();
        using var cancel = new CancellationTokenSource();
        var full = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int active = 0, scans = 0;
        var inventory = new MenuInventory(scope =>
        {
            int count = Interlocked.Increment(ref active);
            Check(count <= MenuInventory.Parallelism);
            if (Interlocked.Increment(ref scans) == MenuInventory.Parallelism) full.SetResult();
            Check(release.Wait(Timeout));
            Interlocked.Decrement(ref active);
            return Rows(scope.Extension);
        }, () => 0, () => { });

        var keys = Enumerable.Range(0, 20).Select(i => new Scope(Scene.Extension, Surface.Classic, $".e{i}")).ToArray();
        var readers = keys.Take(MenuInventory.Parallelism).Select(x => inventory.ReadAsync(x)).ToList();
        try
        {
            await full.Task;
            var same = inventory.ReadAsync(keys[0], cancel.Token);
            var queued = inventory.ReadAsync(Folder, cancel.Token);
            readers.AddRange(Enumerable.Range(0, 100).Select(i => inventory.ReadAsync(keys[i % keys.Length])));
            cancel.Cancel();
            await Expect<OperationCanceledException>(same);
            await Expect<OperationCanceledException>(queued);
            await Expect<OperationCanceledException>(inventory.ReadAsync(Folder, cancel.Token));
        }
        finally { release.Set(); }
        var results = await Task.WhenAll(readers);
        Check(scans == keys.Length && results.All(r => r.Count == 1));
        Console.WriteLine($"Inventory: {readers.Count} reads, {scans} scans, at most {MenuInventory.Parallelism} concurrent.");
        Check((await inventory.ReadAsync(Folder)).Count == 1 && scans == keys.Length + 1);
    }

    private static async Task Expect<T>(Task read) where T : Exception
    {
        try { await read; }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }

    private static void Check(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new Exception($"Inventory test failed at line {line}.");
    }
}
