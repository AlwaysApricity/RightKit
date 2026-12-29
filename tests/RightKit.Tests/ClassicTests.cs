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
        ExternallyDisabledHandlers();
        DriverHandlers();
        CheckLiveHandlers();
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

    private static void ExternallyDisabledHandlers()
    {
        const string key = "Adobe.Acrobat.ContextMenu";
        const string marker = "{A6595CD1-BF77-430A-A452-18696685F7C7-}";
        const string server = @"C:\Apps\Acrobat DC\Acrobat Elements\ContextMenuShim64.dll";
        const string source = @"HKLM\Software\Classes\*\shellex\ContextMenuHandlers\" + key;
        Check(ClassicMenus.TryDisabledHandler(key.ToLowerInvariant(), marker.ToLowerInvariant(), out var id),
            "exact external marker is case insensitive");
        Check(ClassicMenus.TryDisabledHandler("AccExt", "{2A118EB5-5797-4F5E-8B3D-F4ECBA3C98E4-}", out var sync) &&
            ClassicMenus.DescribeDisabledHandler(sync,
                @"C:\Apps\Adobe\CoreSyncExtension\CoreSync_x64.dll", source.Replace(key, "AccExt"), Scene.File, "", []) is
                { ExternalDisabled: true, Hidden: true, Caps: Capability.None }, "CoreSync registration");
        Check(ClassicMenus.DescribeDisabledHandler(sync, @"C:\Apps\Adobe\CoreSyncExtension\CoreSync_x64.dll",
            source, Scene.File, "", []) == null, "conflicting source ignored");
        foreach (var bad in new[] { id.ToString("B"), marker + " ", " " + marker, marker[..^1],
            marker.Replace("-}", "--}"), marker.Replace("-", ""), "{00000000-0000-0000-0000-000000000000-}",
            "{E2BF9676-5F8F-435C-97EB-11607A5BEDF7-}", "{23170F69-40C1-278A-1000-000100020000-}" })
            Check(!ClassicMenus.TryDisabledHandler(key, bad, out _), "unknown or malformed marker rejected");
        Check(!ClassicMenus.TryDisabledHandler("AccExt", marker, out _) &&
            !ClassicMenus.TryDisabledHandler("Unknown", marker, out _), "conflicting provider ignored");
        foreach (var bad in new[] { "", @"\\server\Acrobat Elements\ContextMenuShim64.dll",
            @"C:\Apps\..\Acrobat Elements\ContextMenuShim64.dll", @"C:\Other\ContextMenuShim64.dll",
            server + ".bak", @"C:\Apps\Adobe\CoreSyncExtension\CoreSync_x64.dll" })
            Check(ClassicMenus.DescribeDisabledHandler(id, bad, source, Scene.File, "", []) == null,
                "unconfirmed provider ignored");
        var row = ClassicMenus.DescribeDisabledHandler(id, server, source, Scene.File, "", [nameof(Scene.File)])!;
        Check(row is { ExternalDisabled: true, Hidden: true, Caps: Capability.None, Clsid: "", Name: "Adobe Acrobat" }
            && row.Source == source && row.Kind == EntryKind.Handler, "read-only hidden provider");
        Check(Editor.VisibilityKey(row) == row.Id && !ClassicPopupRule.Supports(row) &&
            !Editor.CanBatchVisibility(row) && !ClassicMenus.TryCopyCommand(row, out _), "no shared visibility or commands");
        Check(MenuSearch.Find([row], "Adobe", filter: MenuFilter.Hidden).Length == 1 &&
            MenuSearch.Find([row], "Adobe", filter: MenuFilter.Editable).Length == 0, "discoverable only as locked");
        Invalid(() => ModernMenus.PlanBlock(row, false));
        Invalid(() => ClassicMenus.Plan(row, row with { Hidden = false }));
        OtherDisabledHandlers();
    }

    private static void OtherDisabledHandlers()
    {
        const string zip = "{23170F69-40C1-278A-1000-000100020000-}";
        const string sharing = "{E2BF9676-5F8F-435C-97EB-11607A5BEDF7-}";
        const string portable = "{D6791A63-E7E2-4FEE-BF52-5DED8E86E9B8-}";
        const string example = "{F76C83CF-8759-4F89-B163-4100E389C598-}";
        foreach (var (root, key, value, library, scene) in new[]
        {
            ("*", "7-Zip", zip, @"C:\Apps\7-Zip\7-zip.dll", Scene.File),
            ("AllFilesystemObjects", "modernsharing", sharing, Path.Combine(Environment.SystemDirectory, "ntshrui.dll"), Scene.File),
            ("Drive", portable, "", Path.Combine(Environment.SystemDirectory, "wpdshext.dll"), Scene.Drive),
            ("Directory", "Sample extension", example, @"C:\Tools\Sample.dll", Scene.Folder)
        })
        {
            Check(ClassicMenus.TryDisabledHandler(key, value, out var id), "named or GUID key marker");
            var source = $@"HKLM\Software\Classes\{root}\shellex\ContextMenuHandlers\{key}";
            var row = ClassicMenus.DescribeDisabledHandler(id, library, source, scene, "", [scene.ToString()]);
            Check(row is { Hidden: true, ExternalDisabled: true, Caps: Capability.None, Clsid: "", Icon: "", Command: "" }
                && row.Id.StartsWith("external-disabled:") && !ClassicPopupRule.Supports(row), "display only");
            Invalid(() => ModernMenus.PlanBlock(row!, false));
        }
        Check(!ClassicMenus.TryDisabledHandler("7-Zip", example, out _) &&
            !ClassicMenus.TryDisabledHandler("Other", zip, out _) &&
            !ClassicMenus.TryDisabledHandler(portable, example, out _) &&
            !ClassicMenus.TryDisabledHandler("Other", example + " ", out _) &&
            !ClassicMenus.TryDisabledHandler("Other", example.Replace("-}", "--}"), out _), "no ambiguous marker");
        Check(ClassicMenus.DescribeDisabledHandler(new Guid(sharing.Replace("-}", "}")), @"C:\Apps\ntshrui.dll",
            @"HKLM\Software\Classes\AllFilesystemObjects\shellex\ContextMenuHandlers\modernsharing",
            Scene.File, "", []) == null, "system provider requires system server");

        List<(string Root, string Name)> active = [("Directory", "7-Zip")];
        List<(string Root, string Name)> disabled = [("*", "7-Zip")];
        Check(ClassicMenus.MatchHandler(Scene.File, ["*"], active) == null &&
            ClassicMenus.MatchHandler(Scene.File, ["*"], disabled) != null &&
            ClassicMenus.MatchHandler(Scene.Folder, ["Directory", "Folder"], active) != null,
            "active elsewhere does not mask a disabled file registration");
        Check(ClassicMenus.MatchHandler(Scene.Mixed, ["AllFilesystemObjects"], active) == null &&
            ClassicMenus.MatchHandler(Scene.Mixed, ["AllFilesystemObjects"], disabled) == null &&
            ClassicMenus.MatchHandler(Scene.Mixed, ["AllFilesystemObjects"], [.. active, .. disabled]) != null,
            "mixed selection requires both roots within the same state");
    }

    private static void CheckLiveHandlers()
    {
        foreach (var entry in ClassicMenus.Scan(Scene.File, "").Concat(ClassicMenus.Scan(Scene.Folder, ""))
            .Where(r => r.Kind == EntryKind.Handler && r.Can(Capability.Block)))
        {
            var change = new EditPair(entry, entry with { Hidden = !entry.Hidden });
            ClassicMenus.Verify(change, false);
            Invalid(() => ClassicMenus.Verify(change, true));
            foreach (var stale in new[] { entry with { HandlerRegistrations = [] },
                entry with { HandlerRegistrations = [.. entry.HandlerRegistrations, @"*\shellex\ContextMenuHandlers\Missing.RightKit.Test"] },
                entry with { Icon = entry.Icon + ".old" }, entry with { Source = "different" } })
                Invalid(() => ClassicMenus.Verify(new(stale, stale with { Hidden = !stale.Hidden }), false));
        }
    }

    private static void DriverHandlers()
    {
        const string panel = "{3D1975AF-48C6-4F8E-A182-BE0E08FA86A9}";
        const string app = "{A929C4CE-FD36-4270-B4F5-34ECAC5BD63C}";
        const string gl = "{E97DEC16-A50D-49BB-AE24-CF682282E08D}";
        var package = Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository\nvlti.inf_amd64_0123456789abcdef");
        var shell = Path.Combine(package, "nvshext.dll");
        var graphics = Path.Combine(package, "nv3dappshext.dll");
        Check(ClassicMenus.HandlerLibraryAllowed(panel, shell) &&
            ClassicMenus.HandlerLibraryAllowed(app, graphics) &&
            ClassicMenus.HandlerLibraryAllowed(gl, graphics.ToUpperInvariant()), "NVIDIA driver bindings");
        Check(!ClassicMenus.HandlerLibraryAllowed(panel, graphics) && !ClassicMenus.HandlerLibraryAllowed(gl, shell) &&
            !ClassicMenus.HandlerLibraryAllowed(Guid.NewGuid().ToString("B"), graphics), "no interchangeable driver IDs");
        foreach (var bad in new[] { @"C:\Apps\nvshext.dll", shell + ".bak", shell.Replace("nvlti", "other"),
            shell.Replace("amd64", "x86"), shell.Replace("01234567", "XYZ"), shell.Replace("nvlti", @"..\nvlti"),
            shell.Replace("nvshext", @"Extra\nvshext"), shell.Replace("FileRepository", "FileRepository2") })
            Check(!ClassicMenus.HandlerLibraryAllowed(panel, bad), "invalid driver binding");
        foreach (var id in new[] { "{FFE2A43C-56B9-4BF5-9A79-CC6D4285608A}", "{2206CDB2-19C1-11D1-89E0-00C04FD7A829}" })
        {
            Check(!ClassicMenus.HandlerLibraryAllowed(id, @"C:\Apps\menu.dll"), "protected class outside Windows");
            Invalid(() => ModernMenus.PlanBlock(new MenuEntry
            {
                Id = "handler:" + id, Name = "System", Kind = EntryKind.Handler, Caps = Capability.Block,
                Clsid = id.ToLowerInvariant(), Icon = @"C:\Apps\menu.dll"
            }, true));
        }
        var fake = new MenuEntry
        {
            Id = "handler:" + panel, Clsid = panel, Name = "NVIDIA", Icon = shell,
            Kind = EntryKind.Handler, Caps = Capability.Block, Scene = Scene.Desktop,
            Source = @"HKCU\Software\Classes\Directory\Background\shellex\ContextMenuHandlers\NvCplDesktopContext"
        };
        Check(ProviderNames.IconResources(fake).SequenceEqual([
            Path.Combine(package, "nvui.dll"), Path.Combine(package, "nvcpl.dll"), shell
        ]) && fake.Icon == shell, "panel display resources preserve the registered handler");
        foreach (var other in new[] { fake with { Clsid = app }, fake with { Kind = EntryKind.Static },
            fake with { Surface = Surface.RightKit }, fake with { Icon = @"C:\Apps\nvshext.dll" },
            fake with { Icon = graphics } })
            Check(ProviderNames.IconResources(other).Single() == other.Icon, "no unrelated driver icon lookup");
        Invalid(() => ModernMenus.PlanBlock(fake, true));
        Invalid(() => ClassicMenus.Verify(new(fake, fake with { Hidden = true }), false));
        Invalid(() => ClassicMenus.Verify(new(fake, fake with { Hidden = true }), true));

        // Also check real registrations when installed. Plan in memory only.
        foreach (var row in ClassicMenus.Scan(Scene.Desktop, "").Concat(ClassicMenus.Scan(Scene.Extension, ".exe"))
                     .Where(r => r.Clsid is panel or app or gl && r.Can(Capability.Block)))
        {
            var edit = ModernMenus.PlanBlock(row, !row.Hidden).Single();
            Check(edit.Path == UserMenuRegistry.Blocked && edit.Name == row.Clsid &&
                edit.Value == (row.Hidden ? null : ""), "single current-user block edit");
            Invalid(() => ModernMenus.PlanBlock(row with { Icon = @"C:\Apps\nvshext.dll" }, !row.Hidden));
        }
    }
}
