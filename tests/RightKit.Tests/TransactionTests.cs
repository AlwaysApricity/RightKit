using RightKit.Core;

namespace RightKit.Tests;

/// <summary>Only the layout and journal use real temporary files. Registry access is in memory.</summary>
public static class TransactionTests
{
    private const string Verb = @"Software\Classes\.rk-test\shell\RightKit.Test";
    private const string Command = Verb + @"\command";
    private const string Blocked = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
    private const string GuidName = "{61BFD324-91C8-4A89-8E5A-B03786F16304}";
    private const string Config = @"Software\Coodesker\config";
    private const string MenuEntryName = "menuEntry";
    private static readonly RegistrySnapshot Missing = new(null);
    private static readonly RegistrySnapshot Shown = new("1", DWord: true);
    private static readonly RegistrySnapshot Hidden = new("0", DWord: true);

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
        Isolated(ExternalVisibility);
        Isolated(ExternalConflicts);
        Isolated(ExternalWhiteList);
        Isolated(CodeMenuTitle);
    }

    private static void CodeMenuTitle(TransactionStore store, MemoryRegistry registry, string path)
    {
        const string key = VSCodeMenu.TitlePath;
        var old = new RegistrySnapshot("通过 Code 打开", Expand: true);
        var row = VSCodeMenu.WithTitle(VisualStudioMenuTests.Package(), old);
        var edit = VSCodeMenu.Rename(new(row, row with { Name = "开发工具" }));
        Equal(new RegistryEdit(key, "Title", "开发工具", Expand: true) { Expected = old }, edit);
        registry.Write(key, "Title", old);
        store.Apply("rename", "", "", [edit]);
        Equal(new RegistrySnapshot("开发工具", Expand: true), registry.Read(key, "Title"));
        var restarted = new TransactionStore(path, registry);
        restarted.Undo(restarted.History().Single().Id);
        Equal(old, registry.Read(key, "Title"));
        registry.Write(key, "Title", new("Other manager"));
        Throws<InvalidOperationException>(() => store.Apply("stale", "", "", [edit]));
        Equal(new RegistrySnapshot("Other manager"), registry.Read(key, "Title"));
    }

    private static MenuEntry DesktopEntry(RegistrySnapshot? original)
    {
        List<MenuEntry> rows = [];
        Coodesker.IncludeDesktop(rows, @"C:\Programs\Coodesker\coodesker-x64.exe", true, original);
        return rows.Single();
    }

    private static void ExternalVisibility(TransactionStore store, MemoryRegistry registry, string path)
    {
        registry.Ensure(Config);
        var editor = new Editor(store);
        var item = DesktopEntry(Missing);
        var hidden = item with { Hidden = true };
        editor.Update(item, hidden, "Hide");
        Equal(false, editor.CanQuickApply);
        Equal(hidden, editor.Preview(item));
        Equal(new RegistryEdit(Config, MenuEntryName, "0") { Expected = Missing, DWord = true },
            editor.Current.Writes.Single());
        editor.Undo();
        Equal(0, editor.Current.Writes.Count);
        editor.Redo();
        editor.Update(hidden, item, "Reveal");
        Equal(0, editor.Current.Writes.Count);
        editor.Undo();
        Equal(0, registry.Attempts);
        Equal(true, editor.Apply());
        Equal(Hidden, registry.Read(Config, MenuEntryName));
        Equal("", store.ReadLayout());
        var first = store.History().Single();
        Equal(new HistoryValue(Config, MenuEntryName, Missing, Hidden, Hidden), store.Describe(first.Id).Single());

        item = DesktopEntry(Hidden);
        editor.Update(item, item with { Hidden = false }, "Reveal");
        Equal(Hidden, editor.Current.Writes.Single().Expected);
        Equal(true, editor.Apply());
        Equal(Shown, registry.Read(Config, MenuEntryName));
        var restarted = new TransactionStore(path, registry);
        Throws<InvalidOperationException>(() => restarted.Undo(first.Id));
        restarted.Undo(restarted.History()[0].Id);
        Equal(Hidden, registry.Read(Config, MenuEntryName));
        restarted.Undo(first.Id);
        Equal(Missing, registry.Read(Config, MenuEntryName));
        Equal(true, registry.KeyExists(Config));
        Equal(true, registry.KeyExists(@"Software\Coodesker"));
    }

    private static void ExternalConflicts(TransactionStore store, MemoryRegistry registry, string path)
    {
        var item = DesktopEntry(Missing);
        var editor = new Editor(store);
        editor.Update(item, item with { Hidden = true }, "Hide");
        Throws<InvalidOperationException>(() => editor.Apply()); // No config key.
        Equal(false, registry.KeyExists(Config));
        // Same effective state, different raw value since inventory.
        registry.Write(Config, MenuEntryName, Shown);
        Throws<InvalidOperationException>(() => editor.Apply());
        Equal(Shown, registry.Read(Config, MenuEntryName));
        Equal(0, store.History().Count);
        editor.Discard();
        item = DesktopEntry(Shown);
        editor.Update(item, item with { Hidden = true }, "Hide");
        Equal(true, editor.Apply());
        var id = store.History().Single().Id;
        registry.Write(Config, MenuEntryName, Missing);
        Throws<InvalidOperationException>(() => store.Undo(id));
        Equal(Missing, registry.Read(Config, MenuEntryName));
        registry.Write(Config, MenuEntryName, Hidden);
        store.Undo(id);
        Equal(Shown, registry.Read(Config, MenuEntryName));
        // A failed mixed batch must restore both settings.
        var edit = Coodesker.Plan(item, item with { Hidden = true });
        Throws<InvalidOperationException>(() => store.Apply("mixed", "", "", [new(Verb, "Icon", "x"), edit],
            () => throw new InvalidOperationException("verify")));
        Equal(Shown, registry.Read(Config, MenuEntryName));
        Equal(Missing, registry.Read(Verb, "Icon"));
        Equal(false, File.Exists(Path.Combine(path, "pending.json")));
    }

    private static void ExternalWhiteList(TransactionStore store, MemoryRegistry registry, string path)
    {
        registry.Ensure(Config);
        var editor = new Editor(store);
        var readOnly = DesktopEntry(null);
        Throws<InvalidOperationException>(() => editor.Update(readOnly, readOnly with { Hidden = true }, "Hide"));
        var item = DesktopEntry(Missing);
        Throws<InvalidOperationException>(() => editor.Update(item, item with { Name = "Another" }, "Rename"));
        Throws<ArgumentException>(() => editor.SetVisibility([item], true));
        foreach (var fake in new[]
        {
            item with { Id = "external:other" }, item with { Scene = Scene.File },
            item with { Caps = Capability.Hide | Capability.Icon }, item with { ExternalVisibility = null },
            item with { ExternalVisibility = new("0") }, item with { ExternalVisibility = Hidden }
        })
            Throws<InvalidOperationException>(() => editor.Update(fake, fake with { Hidden = true }, "Hide"));
        Equal(false, editor.Dirty);

        var target = new RegistryEdit(Config, MenuEntryName, "0") { DWord = true, Expected = Missing };
        foreach (var malformed in new RegistrySnapshot[]
        {
            new("0"), new("1", Expand: true), new("0", Expand: true, DWord: true),
            new(null, DWord: true), new(null, Expand: true), new("2", DWord: true),
            new("01", DWord: true), new("-1", DWord: true), new(" 1", DWord: true), new("0\0", DWord: true)
        })
        {
            Throws<ArgumentException>(() => UserMenuRegistry.Validate(Config, MenuEntryName, malformed));
            Throws<ArgumentException>(() => store.Apply("invalid", "", "", [target with { Expected = malformed }]));
        }
        foreach (var edit in new[]
        {
            target with { Path = Config.ToLowerInvariant() }, target with { Path = Config + @"\" },
            target with { Path = Config + @"\nested" }, target with { Path = Config + "\0suffix" },
            target with { Path = @"Software\Coodesker\\config" }, target with { Path = @"HKCU\" + Config },
            target with { Path = @"Software\Coodesker\..\config" }, target with { Path = @"Software/Coodesker/config" },
            target with { Name = "MenuEntry" }, target with { Name = "nativeMenu" }, target with { Name = "" },
            target with { Name = MenuEntryName + "\0" }, target with { Value = null }, target with { Expected = null },
            target with { Value = "2" }, target with { Expand = true }, target with { DWord = false }
        })
            Throws<ArgumentException>(() => store.Apply("invalid", "", "", [new(Verb, "Icon", "x"), edit]));
        Equal(0, registry.Attempts);
        Equal(0, store.History().Count);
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
