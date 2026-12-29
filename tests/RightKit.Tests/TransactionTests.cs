using RightKit.Core;

namespace RightKit.Tests;

/// <summary>Only the layout and journal use real temporary files. Registry access is in memory.</summary>
public static class TransactionTests
{
    private const string Verb = @"Software\Classes\.rk-test\shell\RightKit.Test";
    private const string Command = Verb + @"\command";
    private const string Blocked = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
    private const string GuidName = "{61BFD324-91C8-4A89-8E5A-B03786F16304}";

    public static void Run()
    {
        Isolated(ApplyUndo);
        Isolated(GuardChanges);
        Isolated(CleanupKeys);
        Isolated(UndoOrder);
        Isolated(RecoverAfterFailure);
        Isolated(RecoverAfterCommit);
        Isolated(RejectBadPlans);
        Isolated(BackupRequired);
        Isolated(FailedEffectiveCheck);
    }

    private static void FailedEffectiveCheck(TransactionStore store, MemoryRegistry registry, string path)
    {
        registry.Write(Verb, "MUIVerb", new("Original"));
        Throws<InvalidOperationException>(() => store.Apply("merged view", "", "{}",
            [new(Verb, "MUIVerb", "Edited")], () => throw new InvalidOperationException("Masked")));
        Equal(new RegistrySnapshot("Original"), registry.Read(Verb, "MUIVerb"));
        Equal("", store.ReadLayout());
        Equal(0, store.History().Count);
    }

    private static void ApplyUndo(TransactionStore store, MemoryRegistry registry, string path)
    {
        var before = new RegistrySnapshot(@"%TEMP%\测试应用.exe", Expand: true);
        registry.Write(Command, "", before);
        registry.Write(Verb, "LegacyDisable", new(""));
        registry.Write(Verb, "CommandFlags", new("16", DWord: true));
        const string layout = """{"Title":"开发工具","Icon":"🗂"}""";
        store.Apply("batch", "", layout, [
            new(Command, "", @"C:\Program Files\new.exe"),
            new(Verb, "LegacyDisable", null),
            new(Verb, "CommandFlags", "64") { DWord = true },
            new(Blocked, GuidName, ""),
            new(Verb, "Icon", "first"),
            new(Verb.ToLowerInvariant(), "ICON", "last")
        ]);
        var restarted = new TransactionStore(path, registry);
        var item = restarted.History().Single();
        Equal("batch", item.Label);
        Equal(6, item.Count);
        Equal(layout, restarted.ReadLayout());
        Equal(new RegistrySnapshot("last"), registry.Read(Verb, "Icon"));
        Equal(new RegistrySnapshot(null), registry.Read(Verb, "LegacyDisable"));
        Equal(new RegistrySnapshot("64", DWord: true), registry.Read(Verb, "CommandFlags"));
        Equal(new RegistrySnapshot(""), registry.Read(Blocked, GuidName));
        restarted.Undo(item.Id);
        restarted.Undo(item.Id);
        Equal(true, restarted.History().Single().Undone);
        Equal("", restarted.ReadLayout());
        Equal(before, registry.Read(Command, ""));
        Equal(new RegistrySnapshot(""), registry.Read(Verb, "LegacyDisable"));
        Equal(new RegistrySnapshot("16", DWord: true), registry.Read(Verb, "CommandFlags"));
        Equal(new RegistrySnapshot(null), registry.Read(Verb, "Icon"));
        Equal(false, registry.KeyExists(Blocked));
    }

    private static void GuardChanges(TransactionStore store, MemoryRegistry registry, string path)
    {
        var proposed = TransactionStore.Capture(new(Verb, "Icon", "new"), registry);
        registry.Write(Verb, "Icon", new("outside"));
        Throws<InvalidOperationException>(() => store.Apply("stale", "", "{}", [new(Verb, "MUIVerb", "name"), proposed]));
        Equal(new RegistrySnapshot(null), registry.Read(Verb, "MUIVerb"));
        Equal(0, store.History().Count);

        Equal(false, store.Apply("same", "", "", [new(Verb, "Icon", "outside")]));
        Equal(0, store.History().Count);
        Equal(true, store.Apply("two", "", "{}", [new(Verb, "MUIVerb", "name"), new(Verb, "Icon", "new")]));
        registry.Write(Verb, "Icon", new("new", Expand: true));
        Throws<InvalidOperationException>(() => store.Undo(store.History().Single().Id));
        Equal("{}", store.ReadLayout());
        Equal(new RegistrySnapshot("name"), registry.Read(Verb, "MUIVerb"));
        Equal(new RegistrySnapshot("new", Expand: true), registry.Read(Verb, "Icon"));
        Equal(false, store.History().Single().Undone);
        Throws<InvalidOperationException>(() => store.Apply("stale layout", "", "{}", []));
    }

    private static void CleanupKeys(TransactionStore store, MemoryRegistry registry, string path)
    {
        const string parent = @"Software\Classes\.rk-test\shell";
        registry.Ensure(parent);
        store.Apply("create", "", "", [new(Verb, "MUIVerb", "x"), new(Command, "", "command")]);
        store.Apply("remove", "", "", [new(Command, "", null), new(Verb, "MUIVerb", null)]);
        Equal(false, registry.KeyExists(Command));
        Equal(false, registry.KeyExists(Verb));
        Equal(true, registry.KeyExists(parent));
        store.Undo(store.History()[0].Id);
        Equal(new RegistrySnapshot("command"), registry.Read(Command, ""));
        registry.Write(Verb, "ThirdParty", new("keep"));
        store.Undo(store.History()[1].Id);
        Equal(false, registry.KeyExists(Command));
        Equal(new RegistrySnapshot("keep"), registry.Read(Verb, "ThirdParty"));
        Equal(true, registry.KeyExists(parent));
    }

    private static void UndoOrder(TransactionStore store, MemoryRegistry registry, string path)
    {
        store.Apply("first", "", "", [new(Verb, "Icon", "one")]);
        store.Apply("second", "", "", [new(Verb, "Icon", "two")]);
        store.Apply("independent", "", "{}", [new(Blocked, GuidName, "")]);
        var items = store.History();
        Equal("independent", items[0].Label);
        Throws<InvalidOperationException>(() => store.Undo(items[2].Id));
        store.Undo(items[1].Id);
        store.Undo(items[2].Id);
        Equal("{}", store.ReadLayout());
        Equal(new RegistrySnapshot(""), registry.Read(Blocked, GuidName));
        store.Apply("newer", "{}", """{"version":2}""", []);
        Throws<InvalidOperationException>(() => store.Undo(items[0].Id));
        foreach (var item in store.History().Where(i => !i.Undone)) store.Undo(item.Id);
        Equal("", store.ReadLayout());
        Equal(false, registry.KeyExists(Verb));
    }

    private static void RecoverAfterFailure(TransactionStore store, MemoryRegistry registry, string path)
    {
        RegistryEdit[] batch = [new(Verb, "Icon", "first"), new(Command, "", "second")];
        registry.BeforeWrite = n => { if (n == 2) throw new IOException("Write failed"); };
        Throws<IOException>(() => store.Apply("rollback", "", "{}", batch));
        Equal(false, registry.KeyExists(Verb));
        Equal(0, store.History().Count);

        registry.Attempts = 0;
        registry.BeforeWrite = n => { if (n >= 2) throw new IOException("Drive unavailable during rollback"); };
        Throws<InvalidOperationException>(() => store.Apply("crash", "", "{}", batch));
        Equal(true, File.Exists(Path.Combine(path, "pending.json")));
        Equal(new RegistrySnapshot("first"), registry.Read(Verb, "Icon"));
        registry.BeforeWrite = null;
        var reopened = new TransactionStore(path, registry);
        // An intervening change must not be overwritten even during crash recovery.
        registry.Write(Verb, "Icon", new("foreign"));
        Throws<InvalidOperationException>(reopened.Recover);
        Equal(new RegistrySnapshot("foreign"), registry.Read(Verb, "Icon"));
        registry.Write(Verb, "Icon", new("first"));
        reopened.Recover();
        reopened.Recover();
        Equal(false, registry.KeyExists(Verb));
        Equal(false, File.Exists(Path.Combine(path, "pending.json")));
        Equal(0, reopened.History().Count);
        Equal("", reopened.ReadLayout());
    }

    private static void RecoverAfterCommit(TransactionStore store, MemoryRegistry registry, string path)
    {
        string pending = Path.Combine(path, "pending.json");
        byte[] journal = [];
        registry.BeforeWrite = _ => journal = File.ReadAllBytes(pending);
        store.Apply("created", "", "{}", [new(Verb, "Icon", "one")]);
        File.WriteAllBytes(pending, journal);
        store.Recover();
        Equal(new RegistrySnapshot("one"), registry.Read(Verb, "Icon"));
        store.Undo(store.History().Single().Id);
        File.WriteAllBytes(pending, journal);
        store.Recover();
        Equal(false, registry.KeyExists(Verb));
        Equal("", store.ReadLayout());
    }

    private static void RejectBadPlans(TransactionStore store, MemoryRegistry registry, string path)
    {
        foreach (var entry in new RegistryEdit[]
        {
            new(@"Software\Classes", "", "x"),
            new(@"Software\ClassesOther\shell", "", "x"),
            new(@"Software\Classes\..\Else", "", "x"),
            new(@"Software\Classes\test\\invalid", "", "x"),
            new(@"HKLM\Software\Classes\test", "", "x"),
            new(Blocked, "invalid", ""),
            new(Blocked + @"\test", GuidName, ""),
            new(Verb, "Icon", "nul\0suffix"),
            new(Verb, "Icon", "32") { DWord = true },
            new(Verb, "CommandFlags", "text") { DWord = true }
        })
            Throws<ArgumentException>(() => store.Apply("invalid", "", "", [new(Verb, "Icon", "first"), entry]));
        Equal(0, registry.Attempts);
    }

    private static void BackupRequired(TransactionStore store, MemoryRegistry registry, string path)
    {
        Directory.CreateDirectory(Path.Combine(path, "pending.json.tmp"));
        Throws<UnauthorizedAccessException>(() => store.Apply("denied", "", "{}", [new(Verb, "Icon", "x")]));
        Equal(0, registry.Attempts);
        Equal(0, store.History().Count);
        Equal("", store.ReadLayout());
    }

    private static void Isolated(Action<TransactionStore, MemoryRegistry, string> test)
    {
        var location = Directory.CreateTempSubdirectory("RightKit-transactions-");
        try
        {
            var fake = new MemoryRegistry();
            test(new TransactionStore(location.FullName, fake), fake, location.FullName);
        }
        finally { location.Delete(recursive: true); }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Transaction check: expected '{expected}', got '{actual}'.");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }

    private sealed class MemoryRegistry : ITransactionRegistry
    {
        private readonly Dictionary<string, Dictionary<string, RegistrySnapshot>> _tree = new(StringComparer.OrdinalIgnoreCase);
        public int Attempts;
        public Action<int>? BeforeWrite;
        public RegistrySnapshot Read(string path, string name) =>
            _tree.TryGetValue(path, out var key) && key.TryGetValue(name, out var result) ? result : new(null);
        public bool KeyExists(string path) => _tree.ContainsKey(path);
        public void Ensure(string path)
        {
            int i = path.LastIndexOf('\\');
            if (i > 0) Ensure(path[..i]);
            _tree.TryAdd(path, new(StringComparer.OrdinalIgnoreCase));
        }
        public void Write(string path, string name, RegistrySnapshot value)
        {
            Attempts++;
            BeforeWrite?.Invoke(Attempts);
            if (value.Value is not null)
            {
                Ensure(path);
                _tree[path][name] = value;
            }
            else if (_tree.TryGetValue(path, out var values)) values.Remove(name);
        }
        public void PruneEmptyKey(string path)
        {
            if (_tree.TryGetValue(path, out var key) && key.Count == 0 &&
                !_tree.Keys.Any(p => p.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase)))
                _tree.Remove(path);
        }
    }
}
