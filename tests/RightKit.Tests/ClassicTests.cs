using RightKit.Core;

namespace RightKit.Tests;

/// <summary>Static verb, grouping and special menu plans. Never writes to Windows.</summary>
public static class ClassicTests
{
    public static void Run()
    {
        ExistingCommand();
        MergedRegistration();
        CustomTree();
        Placement();
        InputValidation();
        CopyCommand();
        SpecialMenus();
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("Classic menus: " + label);
    }

    private static void Invalid(Action fn)
    {
        try { fn(); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return; }
        throw new Exception("Unsafe classic menu plan accepted");
    }

    private static MenuEntry Existing() => new()
    {
        Name = "Sample command", Id = @"classic:Directory\shell\Sample",
        Source = @"HKLM\Software\Classes\Directory\shell\Sample",
        Kind = EntryKind.Static, Scene = Scene.Folder,
        Caps = Capability.Hide | Capability.Rename | Capability.Icon
    };

    private static MenuEntry Item(string label, string parent = "", EntryKind kind = EntryKind.Custom) => new()
    {
        Id = Guid.NewGuid().ToString("N"), Scene = Scene.Folder, Kind = kind, Name = label, ParentId = parent,
        Program = @"C:\示例工具\Two Words.exe", Arguments = "--open {path}"
    };

    private static void ExistingCommand()
    {
        var source = Existing();
        var hidden = source with { Hidden = true };
        var edits = ClassicMenus.Plan(source, hidden);
        Check(edits.Single() == new RegistryEdit(@"Software\Classes\Directory\shell\Sample", "LegacyDisable", ""),
            "per-user overlay for a machine verb");
        Check(ClassicMenus.Plan(hidden, source).Single().Value == null, "restore existing verb");
        var rename = ClassicMenus.Plan(source, source with { Name = "A & B", Icon = @"C:\Apps\test.ico" });
        Check(rename.Count == 2 && rename[0].Name == "MUIVerb" && rename[0].Value == "A && B"
            && rename[1].Name == "Icon", "labels and icons");
        Invalid(() => ClassicMenus.Plan(source, source with { Command = "tampered" }));
        Invalid(() => ClassicMenus.Plan(source with { Caps = 0 }, hidden));
        Invalid(() => ClassicMenus.Plan(source with { Id = @"classic:CLSID\bad\shell\Sample" }, hidden));
    }

    private static void MergedRegistration()
    {
        var original = Existing() with { Command = "\"C:\\Apps\\Sample.exe\" \"%1\"", Icon = @"C:\Apps\A.ico" };
        var updated = original with { Name = "A & B", Hidden = true, Icon = @"C:\Apps\B.ico" };
        var change = new EditPair(original, updated);
        ClassicMenus.VerifyEffective(change, false, original);
        ClassicMenus.VerifyEffective(change, true, updated);
        Invalid(() => ClassicMenus.VerifyEffective(change, false, null));
        Invalid(() => ClassicMenus.VerifyEffective(change, true, original));
        Invalid(() => ClassicMenus.VerifyEffective(change, false, original with { Command = "new command" }));
        Invalid(() => ClassicMenus.VerifyEffective(change, true, updated with { Command = "" }));
        Invalid(() => ClassicMenus.VerifyEffective(change, true, updated with { Name = original.Name }));
        Invalid(() => ClassicMenus.VerifyEffective(change, true, updated with { Icon = original.Icon }));
        Invalid(() => ClassicMenus.VerifyEffective(change, true, updated with { Hidden = false }));
        Invalid(() => ClassicMenus.VerifyEffective(change, true, updated with { Caps = Capability.None }));
        Invalid(() => ClassicMenus.VerifyEffective(change, true, updated with { Source = "HKCU" }));
        var reset = new EditPair(original, updated with { Icon = "" });
        ClassicMenus.VerifyEffective(reset, true, updated with { Icon = original.Icon }, original.Icon);
        Invalid(() => ClassicMenus.VerifyEffective(reset, true, updated, original.Icon));
        ClassicMenus.Verify(new(original with { Kind = EntryKind.New }, updated), false);
    }

    private static void CustomTree()
    {
        var group = Item("开发工具", kind: EntryKind.Group);
        var a = Item("A", group.Id);
        var b = Item("B", group.Id);
        var separator = Item("-", group.Id, EntryKind.Separator);
        MenuEntry[] before = [group, a, separator, b];
        var add = ClassicMenus.PlanCustom(Scene.Folder, "", [], before);
        Check(add.All(x => x.Path.StartsWith(@"Software\Classes\Directory\shell\RightKit.") &&
            x.Expected == new RegistrySnapshot(null)), "scope and absence preconditions");
        var groupKey = add.Single(x => x.Name == "SubCommands").Path;
        var commands = add.Where(x => x.Path.EndsWith(@"\command")).ToArray();
        Check(commands.Length == 2 && commands[0].Path.StartsWith(groupKey + @"\shell\RightKit.00000.")
            && commands[1].Path.StartsWith(groupKey + @"\shell\RightKit.00001."), "submenu order");
        Check(commands[0].Value == "\"C:\\示例工具\\Two Words.exe\" --open \"%1\"", "command quoting");
        Check(add.Single(x => x.DWord) is { Name: "CommandFlags", Value: "64" }, "separator after first child");
        var moved = ClassicMenus.PlanCustom(Scene.Folder, "", before, [group, b, a]);
        Check(moved.Any(x => x.Value == null && x.Path.Contains(a.Id)) &&
            moved.Any(x => x.Path.EndsWith("00001." + a.Id) && x.Value == "A"), "reorder");
        var hide = ClassicMenus.PlanCustom(Scene.Folder, "", before, [group with { Hidden = true }, a, separator, b]);
        Check(hide.Count == add.Count && hide.All(x => x.Value == null && x.Expected?.Value != null),
            "hiding a group removes owned values, retaining prior expectations");
        Check(ClassicMenus.PlanCustom(Scene.Folder, "", [], [group]).Count == 0, "empty group");
        var only = ClassicMenus.PlanCustom(Scene.Folder, "", [], [group, separator, a, b with { Hidden = true }]);
        Check(only.Count(e => e.Name == "MultiSelectModel") == 1 && !only.Any(e => e.DWord),
            "hidden children and leading separators");
        var changed = ClassicMenus.PlanCustom(Scene.Folder, "", before, [group, a with { Name = "X" }, separator, b]);
        Check(changed.Single() is { Value: "X", Name: "MUIVerb", Expected.Value: "A" }, "rename preserves siblings");
    }

    private static void Placement()
    {
        var scopes = new Dictionary<Scene, string>
        {
            [Scene.Desktop] = "DesktopBackground", [Scene.Background] = @"Directory\Background",
            [Scene.Folder] = "Directory", [Scene.File] = "*", [Scene.Drive] = "Drive",
            [Scene.Extension] = @"SystemFileAssociations\.md"
        };
        foreach (var scene in Enum.GetValues<Scene>())
        {
            Check(ClassicMenus.SupportsCustom(scene) == scopes.ContainsKey(scene), "custom scene availability");
            if (!scopes.TryGetValue(scene, out var path)) continue;
            var cmd = Item("Editor") with { Scene = scene, Extension = scene == Scene.Extension ? ".md" : "" };
            var changes = ClassicMenus.PlanCustom(scene, "MD", [], [cmd]);
            Check(changes.All(e => e.Path.StartsWith($@"Software\Classes\{path}\shell\")), "placement");
            var args = changes.Single(x => x.Name == "").Value!;
            Check(args.Contains(scene is Scene.Background or Scene.Desktop ? "%V" : "%1"), "selection placeholder");
            if (scene is Scene.Background or Scene.Desktop)
                Check(args.EndsWith("\"%V\\.\""), "background paths with trailing separators");
        }
    }

    private static void InputValidation()
    {
        var item = Item("x");
        foreach (var invalid in new[] { item with { Id = @"..\bad" }, item with { ParentId = item.Id },
            item with { Program = @"\\server\app.exe" }, item with { Program = "run.cmd" },
            item with { Arguments = "\"text {path}\"" }, item with { Arguments = "%1" },
            item with { Arguments = "{paths}" }, item with { Name = "" }, item with { Name = "ok\0bad" } })
            Invalid(() => ClassicMenus.PlanCustom(Scene.Folder, "", [], [invalid]));
        Invalid(() => ClassicMenus.PlanCustom(Scene.Folder, "", [], [item, item]));
        Invalid(() => ClassicMenus.PlanCustom(Scene.Extension, @".txt\shell", [], [item with { Scene = Scene.Extension }]));
        Invalid(() => ClassicMenus.PlanCustom(Scene.Mixed, "", [], [item with { Scene = Scene.Mixed }]));
    }

    private static void CopyCommand()
    {
        string executable = Environment.ProcessPath!;
        // No launch occurs. Use a file known to exist instead of requiring any particular editor.
        var entry = Existing() with { Command = $"\"{executable}\" --open \"%1\"" };
        Check(ClassicMenus.TryCopyCommand(entry, out var copy) && copy.Program == executable &&
            copy.Arguments == "--open \"{path}\"" && copy.Kind == EntryKind.Custom && copy.Id != entry.Id,
            "copy simple local command");
        Check(!ClassicMenus.TryCopyCommand(entry with { Clsid = Guid.NewGuid().ToString("B") }, out _),
            "no dynamic copy");
        Check(!ClassicMenus.TryCopyCommand(entry with { Command = $"\"{executable}\" %*" }, out _),
            "no partial multi-select copy");
    }

    private static void SpecialMenus()
    {
        var app = new MenuEntry
        {
            Id = "openwith:example.exe", Name = "Example", Kind = EntryKind.OpenWith, Scene = Scene.OpenWith,
            Source = @"HKCU\Software\Classes\Applications\example.exe", Caps = Capability.Hide
        };
        var change = ClassicMenus.Plan(app, app with { Hidden = true }).Single();
        Check(change == new RegistryEdit(@"Software\Classes\Applications\example.exe", "NoOpenWith", ""),
            "OpenWith never changes the UserChoice association");
        Check(ClassicMenus.Scan(Scene.OpenWith, @".txt\bad").Count == 0, "invalid extension");
    }
}
