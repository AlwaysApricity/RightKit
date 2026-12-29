using System.Text.Json;
using RightKit.Core;

namespace RightKit.Tests;

/// <summary>Drag, group and bulk import with a private layout and an in-memory registry.</summary>
public static class OrderingTests
{
    public static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("RightKit-order-");
        try
        {
            var registry = new FixtureRegistry();
            var store = new TransactionStore(directory.FullName, registry);
            CopyArguments(directory.FullName);
            ApplicationShortcuts(directory.FullName);
            MultipleSelectionShortcuts(directory.FullName);
            BatchVisibility(store);
            ClassicBatch(store, registry);
            DestinationChecks(store);
            StatefulClassic(store, registry);
            Independent(store, registry);
        }
        finally { directory.Delete(recursive: true); }
    }

    private static void ApplicationShortcuts(string directory)
    {
        string code = Path.Combine(directory, "Code.exe");
        File.WriteAllBytes(code, []);
        var folder = ApplicationCatalog.Shortcut("Code.exe", $"\"{code}\" \"%1\"", Scene.Folder, ".md", Surface.Classic);
        Check(folder is { Kind: EntryKind.Custom, Name: "Visual Studio Code", Arguments: "{path}", Extension: "" }
            && folder.Program == code && folder.Icon == code && folder.Can(Capability.Move | Capability.Edit),
            "directory program draft");
        Check(ClassicMenus.PlanCustom(Scene.Folder, "", [], [folder!]).Any(e => e.Value == $"\"{code}\" \"%1\""),
            "single quoted application argument");
        var fake = Verb("Visual Studio Code") with
        {
            Kind = EntryKind.Packaged, Surface = Surface.Modern, Source = "Fake.VisualStudioCode",
            Caps = Capability.Block
        };
        Check(ApplicationCatalog.ForPackage(fake, Surface.Classic) == null, "a display name is not a verified package");

        string typora = Path.Combine(directory, "Typora.exe");
        File.WriteAllBytes(typora, []);
        MenuEntry? Markdown(Scene scene, string ext) =>
            ApplicationCatalog.Shortcut("Typora.exe", $"{typora} %L", scene, ext, Surface.RightKit);
        Check(Markdown(Scene.Extension, "MD") is { Extension: ".md", Surface: Surface.RightKit }
            && Markdown(Scene.Folder, "") == null && Markdown(Scene.Extension, ".exe") == null
            && Markdown(Scene.Extension, @"..\bad") == null, "file associations limited by app and scene");
        foreach (var raw in new[]
        {
            $"\"{code}\" --exec \"%1\"", $"\"{code}\" %*", $"\"{code}\"", $"\"{typora}\" %1",
            @"\\server\Code.exe %1", @"C:\Windows\System32\cmd.exe /c %1"
        }) Check(ApplicationCatalog.Shortcut("Code.exe", raw, Scene.Folder, "", Surface.Classic) == null
            && ApplicationCatalog.Shortcut("Code.exe", raw, Scene.Multi, "", Surface.RightKit) == null
            && ApplicationCatalog.Shortcut("Code.exe", raw, Scene.Mixed, "", Surface.RightKit) == null,
            "unsupported or indirect open command");
        foreach (var name in new[] { "cmd.exe", "pwsh.exe", "uninstall.exe", "OpenWith.exe" })
        {
            string path = Path.Combine(directory, name);
            File.WriteAllBytes(path, []);
            Check(ApplicationCatalog.Shortcut(name, $"\"{path}\" %1", Scene.File, "", Surface.RightKit) == null,
                "no shell, uninstaller or unknown application");
        }
        Check(ApplicationCatalog.Shortcut("Code.exe", $"{code} %1", Scene.Folder, "", Surface.Modern) == null,
            "cannot write package registrations");
    }

    private static void MultipleSelectionShortcuts(string directory)
    {
        // The fixture executables are empty. Prepare inspects the argument
        // list without opening a file, a directory or a registered verb.
        foreach (var exe in new[] { "Code.exe", "Code - Insiders.exe", "VSCodium.exe", "sublime_text.exe", "notepad++.exe" })
        {
            var program = Path.Combine(directory, exe);
            File.WriteAllBytes(program, []);
            MenuEntry? For(Scene scene, Surface surface = Surface.RightKit) =>
                ApplicationCatalog.Shortcut(exe, $"\"{program}\" \"%L\"", scene, ".md", surface);
            Check(For(Scene.File) is { Arguments: "{path}" }, "single-file argument retained for " + exe);
            if (exe == "notepad++.exe") Check(For(Scene.Folder) == null, "Notepad++ remains file-only");
            foreach (var scene in new[] { Scene.Multi, Scene.Mixed })
            {
                Check(For(scene, Surface.Classic) == null && For(scene, Surface.Modern) == null,
                    "multi-path suggestions are independent only");
                var draft = For(scene);
                if (exe == "notepad++.exe" && scene == Scene.Mixed)
                {
                    Check(draft == null, "file-only editor excludes mixed selections");
                    continue;
                }
                Check(draft is { Surface: Surface.RightKit, Kind: EntryKind.Custom, Arguments: "{paths}", Extension: "" }
                    && draft.Scene == scene && draft.Locations.SequenceEqual([scene.ToString()]), "multi-path draft " + exe);
                string[] paths = [@"C:\A & B\文件 一.md", scene == Scene.Mixed ? @"D:\Folder Two" : @"D:\二 notes.txt"];
                var prepared = Launcher.Prepare(draft!, paths);
                Check(prepared.FileName == program && prepared.ArgumentList.SequenceEqual(paths), "two distinct paths " + exe);
            }
        }
        foreach (var exe in new[] { "Typora.exe", "idea64.exe", "unknown.exe" })
        {
            var program = Path.Combine(directory, exe);
            File.WriteAllBytes(program, []);
            foreach (var scene in new[] { Scene.Multi, Scene.Mixed })
                Check(ApplicationCatalog.Shortcut(exe, $"\"{program}\" %1", scene, "", Surface.RightKit) == null,
                    "single-object registration does not imply multi-path support for " + exe);
        }
    }

    private static void BatchVisibility(TransactionStore store)
    {
        var editor = new Editor(store);
        var folder = Verb("Edit project");
        var renamed = folder with { Name = "Edited", Icon = Environment.ProcessPath! };
        var shared = Verb("Edited", @"Directory\Background", Scene.Background);
        var desktop = shared with { Scene = Scene.Desktop };
        editor.Update(folder, renamed, "Rename");
        var before = editor.Current;
        editor.SetVisibility([folder, shared, desktop], true);
        Check(editor.RequiresReview && editor.Current.Steps.Count == 2 &&
              editor.Current.Writes.Count(w => w.Name == "LegacyDisable") == 2, "stage once per shared command");
        Check(editor.Current.Steps.Last().Name == "Edited × 2", "distinguish repeated captions from shared commands");
        Check(editor.Preview(folder) == renamed with { Hidden = true } && editor.Preview(desktop).Hidden,
            "retain pending edits across locations");
        editor.Undo();
        Check(ReferenceEquals(editor.Current, before) && !editor.RequiresReview, "batch undo");
        editor.Redo();
        Check(editor.RequiresReview, "redo still requires preview");
        editor.SetVisibility([editor.Preview(folder), editor.Preview(desktop)], false);
        Check(editor.Current.Writes.All(w => w.Name != "LegacyDisable") && editor.Preview(folder) == renamed,
            "restore visibility only");
        var stable = editor.Current;
        foreach (var bad in new[] { shared with { Caps = Capability.None }, shared with { Kind = EntryKind.OpenWith },
                     shared with { Kind = EntryKind.Packaged }, shared with { Kind = EntryKind.Handler },
                     shared with { Id = "classic:Invalid" }, shared with { Clsid = Guid.NewGuid().ToString() } })
        {
            try { editor.SetVisibility([folder, bad], true); throw new Exception("Unsafe bulk operation"); }
            catch (ArgumentException) { }
            Check(ReferenceEquals(editor.Current, stable), "reject entire invalid batch");
        }
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("Ordering: " + label);
    }

    private static MenuEntry Verb(string name, string root = "Directory", Scene scene = Scene.Folder)
    {
        string path = $@"{root}\shell\Fixture{Guid.NewGuid():N}";
        return new()
        {
            Id = "classic:" + path, Name = name, Kind = EntryKind.Static,
            Source = @"HKLM\Software\Classes\" + path, Scene = scene,
            Command = $"\"{Environment.ProcessPath}\" \"%1\"",
            Caps = Capability.Hide | Capability.Rename | Capability.Icon,
            Locations = root == @"Directory\Background" ? ["Background", "Desktop"] : [scene.ToString()]
        };
    }

    private static MenuEntry Managed(string name, EntryKind kind = EntryKind.Custom) => new()
    {
        Id = Guid.NewGuid().ToString("N"), Name = name, Kind = kind, Scene = Scene.Folder,
        Program = Environment.ProcessPath!, Arguments = "{path}"
    };

    private static void CopyArguments(string directory)
    {
        var source = Verb("Git", @"Directory\Background", Scene.Desktop);
        // Empty files model local executable names. No application is started.
        foreach (var (name, original, converted) in new[]
        {
            ("git-bash.exe", "\"--cd=%v.\"", "--cd={path}"),
            ("git-gui.exe", "\"--working-dir\" \"%v.\"", "\"--working-dir\" \"{path}\""),
            ("Editor App.exe", "\"%V\\.\"", "\"{path}\""),
            ("Code.exe", "--reuse-window \"%L\"", "--reuse-window \"{path}\"")
        })
        {
            string app = Path.Combine(directory, name);
            File.WriteAllBytes(app, []);
            Check(ClassicMenus.TryCopyCommand(source with { Command = $"\"{app}\" {original}" }, out var copy)
                && copy.Program == app && copy.Arguments == converted && copy.OriginId == source.Id, "copy " + name);
            var writes = ClassicMenus.PlanCustom(Scene.Desktop, "", [], [copy]);
            Check(writes.Single(e => e.Path.EndsWith(@"\command")).Value!.Contains("\"%V\\.\""), "background quoting");
            Check(Launcher.Prepare(copy, [@"C:\A & B"]).ArgumentList.Last().EndsWith(@"C:\A & B"),
                "one undivided path");
        }
        foreach (var argument in new[] { "%*", "%1 %L", "%2", "%V.Suffix", "prefix%1", "%1 /other:%TEMP%" })
            Check(!ClassicMenus.TryCopyCommand(source with { Command = $"\"{Environment.ProcessPath}\" {argument}" }, out _),
                "unsafe placeholder");
    }

    private static void ClassicBatch(TransactionStore store, FixtureRegistry registry)
    {
        var editor = new Editor(store);
        var existing = Managed("Pinned");
        var group = Managed("开发工具", EntryKind.Group);
        var a = Verb("A");
        var b = Verb("B");
        editor.Add(existing);
        editor.Add(group);
        editor.Update(a, a with { Name = "Renamed" }, "Edit");
        var before = editor.Current;
        var imported = editor.ImportCommands([b, a, b], Surface.Classic, true);
        var batch = editor.Current;
        Check(imported.Count == 2 && batch.Layout.Items.SequenceEqual([existing, group, .. imported])
            && imported.Select(i => i.OriginId).SequenceEqual([b.Id, a.Id]), "append in requested order");
        Check(imported.All(i => i.Can(Capability.Edit | Capability.Hide | Capability.Move | Capability.Rename))
            && imported.Last().Name == "Renamed" && batch.Changes[a.Id].Before == a, "preserve pending edit");
        Check(editor.Preview(a).Hidden && editor.Preview(b).Hidden && batch.Steps.Count == before.Steps.Count + 1
            && batch.Writes.Count(i => i.Name == "LegacyDisable") == 2, "atomic replacement");
        Check(!editor.CanImport(a, Surface.Classic, true) && editor.CanImport(a, Surface.RightKit, false)
            && editor.ImportCommands([a], Surface.Classic, true).Count == 0 && editor.Current == batch, "deduplicate");
        editor.Undo();
        Check(editor.Current == before && !editor.Preview(a).Hidden && editor.Preview(a).Name == "Renamed", "one undo");
        editor.Redo();
        Check(editor.Current == batch, "one redo");
        editor.Move(imported[1], "", imported[0].Id);
        var rows = editor.Current.Writes.Where(w => w.Name == "MUIVerb" && w.Path.Contains(@"\RightKit."));
        Check(rows.OrderBy(w => w.Path).Select(w => w.Value).SequenceEqual(["Pinned", "Renamed", "B"]),
            "sibling order encoded in generated keys");
        editor.Move(imported[0], group.Id);
        var child = editor.Imported(b, Surface.Classic)!;
        editor.Update(child, child with { Name = "編輯器" }, "Edit");
        Check(editor.Imported(b, Surface.Classic) is { Name: "編輯器" } renamed && renamed.ParentId == group.Id
            && editor.Current.Writes.Any(w => w.Path.Contains(group.Id) && w.Path.Contains(child.Id)), "group and rename");
        editor.Remove(child);
        Check(editor.Imported(b, Surface.Classic) == null, "remove managed copy");
        editor.Undo();

        // Use the in-memory registry for the generated edits, bypassing the live HKCR
        // verifier (our random fixture verbs deliberately do not exist in Explorer).
        var draft = editor.Current;
        store.Apply("mirror", "", JsonSerializer.Serialize(draft.Layout), draft.Writes);
        var restored = new Editor(store);
        Check(restored.Imported(b, Surface.Classic)?.ParentId == group.Id && registry.Values.Count > 0,
            "persistent source identity");
        store.Undo(store.History().Single().Id);
        Check(registry.Values.Count == 0 && store.ReadLayout().Length == 0, "restore both overlays and copies");
    }

    private static void DestinationChecks(TransactionStore store)
    {
        var editor = new Editor(store);
        var first = Verb("First");
        var group = Managed("Group", EntryKind.Group);
        editor.Add(group);
        var b = editor.ImportCommands([Verb("B")], Surface.Classic, true, group.Id).Single();
        var a = editor.ImportCommands([Verb("A")], Surface.Classic, true, group.Id, b.Id).Single();
        var c = editor.ImportCommands([Verb("C")], Surface.Classic, false, group.Id, b.Id, true).Single();
        Check(editor.Current.Layout.Items.SequenceEqual([group, a, b, c]) && editor.Current.Changes.Count == 2,
            "before, after and copy-only");
        void Reject(Func<IReadOnlyList<MenuEntry>> import)
        {
            var before = editor.Current;
            try { import(); }
            catch (InvalidOperationException)
            {
                Check(editor.Current == before && !editor.Preview(first).Hidden, "rejected batch leaves no partial state");
                return;
            }
            throw new Exception("Unexpectedly accepted an unsafe import.");
        }

        Reject(() => editor.ImportCommands([first], Surface.Classic, true, "missing"));
        Reject(() => editor.ImportCommands([first], Surface.Classic, true, "", b.Id));
        Reject(() => editor.ImportCommands([first], Surface.RightKit, true));
        Reject(() => editor.ImportCommands([first], Surface.Modern, false));
        foreach (var bad in new[]
        {
            Verb("Wrong scope", "Drive", Scene.Drive),
            Verb("COM") with { Kind = EntryKind.Handler },
            Verb("Disabled") with { Hidden = true },
            Verb("Dynamic") with { Clsid = Guid.NewGuid().ToString("B") },
            Verb("Multiple") with { Locations = ["Folder", "Drive"] },
            Verb("Protected") with { Caps = Capability.None }
        }) Reject(() => editor.ImportCommands([first, bad], Surface.Classic, true));

        var shared = Verb("Shared", @"Directory\Background", Scene.Desktop);
        Reject(() => editor.ImportCommands([shared], Surface.Classic, true));
        Reject(() => editor.ImportCommands([shared with { Locations = ["Desktop"] }], Surface.Classic, true));
        Reject(() => editor.ImportCommands([Verb("Wildcard", "*", Scene.File)], Surface.Classic, true));
        Check(editor.CanImport(shared, Surface.Classic, false) && !editor.CanImport(shared, Surface.Classic, true),
            "shared verbs can only be copied");
    }

    private static void StatefulClassic(TransactionStore store, FixtureRegistry registry)
    {
        const string handler = "{87D83265-289B-446D-A5F9-E4B9DA83A875}";
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Oink");
        string icon = $"\"{directory}\\OinkPasteMenu.dll\",-101";
        MenuEntry Source(Scene scene, string root, string token)
        {
            var relative = $@"{root}\shell\OinkPasteAsFile";
            return new()
            {
                Id = "classic:" + relative, Name = "粘贴为文件", Scene = scene, Kind = EntryKind.Static,
                Source = @"HKCU\Software\Classes\" + relative, CommandStateHandler = handler, Icon = icon,
                Command = $"\"{directory}\\oink.exe\" --paste-as-file \"{token}\"",
                Caps = Capability.Hide | Capability.Rename,
                Locations = scene == Scene.Folder ? ["Folder"] : ["Desktop", "Background"]
            };
        }
        void Invalid(Action attempt)
        {
            try { attempt(); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or InvalidDataException) { return; }
            throw new Exception("Unexpectedly accepted a modified command state binding.");
        }
        var editor = new Editor(store);
        foreach (var source in new[]
        {
            Source(Scene.Desktop, @"Directory\Background", @"%V\."),
            Source(Scene.Background, @"Directory\Background", @"%V\."),
            Source(Scene.File, "*", "%1")
        })
        {
            Check(!editor.CanImport(source, Surface.Classic, true) &&
                !editor.CanImport(source, Surface.RightKit, false), "shared and independent restrictions");
            var clone = editor.ImportCommands([source], Surface.Classic, false).Single();
            var writes = editor.Current.Writes;
            Check(writes.Single(w => w.Name == "CommandStateHandler").Value == handler &&
                writes.Single(w => w.Path.EndsWith(@"\command")).Value == source.Command &&
                writes.Single(w => w.Name == "Icon").Value == icon &&
                writes.Any(w => w.Name == "MultiSelectModel") == (source.Scene == Scene.File) &&
                !writes.Any(w => w.Name == "LegacyDisable"), "copy with original availability and command");
            Invalid(() => editor.Update(clone, clone with { Arguments = "{path}" }, "Edit"));
            Invalid(() => editor.Update(clone, clone with { CommandStateHandler = "" }, "Edit"));
            Invalid(() => editor.Add(clone with { Surface = Surface.RightKit }));
            editor.Discard();
        }
        var original = Source(Scene.Folder, "Directory", @"%1\.");
        var renamed = original with { Name = "Paste & save" };
        Check(ClassicMenus.Plan(original, renamed).Single() is { Name: "MUIVerb", Value: "Paste && save" },
            "renaming the source never rewrites the handler");
        foreach (var bad in new[]
        {
            original with { CommandStateHandler = "" }, original with { CommandStateHandler = Guid.NewGuid().ToString("B") },
            original with { Command = original.Command + " --other" }, original with { Icon = "" }
        })
        {
            Check(!ClassicMenus.TryCopyCommand(bad, out _), "reject stripped or altered state");
            Invalid(() => ClassicMenus.VerifyEffective(new(original, renamed), false, bad));
        }
        var group = Managed("Tools", EntryKind.Group);
        var other = Managed("Editor") with { ParentId = group.Id };
        editor.Add(group);
        editor.Add(other);
        var item = editor.ImportCommands([original], Surface.Classic, true).Single();
        editor.Move(item, group.Id, other.Id);
        var moved = editor.Imported(original, Surface.Classic)!;
        editor.Update(moved, moved with { Name = "Paste" }, "Rename");
        var draft = editor.Current;
        var key = draft.Writes.Single(w => w.Name == "CommandStateHandler").Path;
        Check(key.Contains(group.Id + @"\shell\RightKit.00000.") && key.EndsWith(item.Id) &&
            draft.Writes.Single(w => w.Name == "LegacyDisable").Path.EndsWith(@"\shell\OinkPasteAsFile") &&
            draft.Writes.Single(w => w.Path == key && w.Name == "MUIVerb").Value == "Paste",
            "ordered child retains handler, only verified single-location source is hidden");
        Invalid(() => ClassicMenus.PlanCustom(Scene.Folder, "", [], [item with { CommandStateHandler = "" }]));
        Invalid(() => ClassicMenus.PlanCustom(Scene.Folder, "", [], [item with { CommandStateHandler = Guid.NewGuid().ToString("B") }]));
        Invalid(() => Layout.Parse(JsonSerializer.Serialize(new Layout { Items = [item with { Program = "other.exe" }] })));
        store.Apply("fixture", "", JsonSerializer.Serialize(draft.Layout), draft.Writes);
        var restored = new Editor(store);
        var child = restored.Imported(original, Surface.Classic)!;
        Check(child.CommandStateHandler == handler && child.Name == "Paste" && child.ParentId == group.Id,
            "persistent state binding after reload");
        restored.Update(child, child with { Hidden = true }, "Hide");
        Check(restored.Current.Writes.Any(w => w.Path == key && w.Name == "CommandStateHandler" &&
            w.Value == null && w.Expected?.Value == handler), "remove only our state handler when hiding");
        restored.Undo();
        Check(!restored.Dirty, "undo staged hide");
        store.Undo(store.History().First().Id);
        Check(registry.Values.Count == 0 && store.ReadLayout().Length == 0, "undo stateful copy and source overlay");
    }

    private static void Independent(TransactionStore store, FixtureRegistry registry)
    {
        var editor = new Editor(store);
        var a = Verb("A", @"Directory\Background", Scene.Desktop);
        var b = Verb("B", @"Directory\Background", Scene.Desktop);
        var copies = editor.ImportCommands([a, b], Surface.RightKit, false);
        Check(copies.Count == 2 && copies.All(i => i.Surface == Surface.RightKit)
            && !editor.Preview(a).Hidden && editor.Current.Writes.Count == 0 && editor.Current.Changes.Count == 0,
            "private layout only");
        editor.Apply();
        editor = new Editor(store);
        Check(!editor.CanImport(b, Surface.RightKit, false) && editor.CanImport(b, Surface.Classic, false)
            && editor.CanImport(b with { Scene = Scene.Background }, Surface.RightKit, false), "deduplicate per scope");
        Check(registry.Values.Count == 0 && store.History().First().Count == 1, "one layout backup only");
        store.Undo(store.History().First().Id);
        Check(store.ReadLayout().Length == 0, "restore independent layout");
    }

    private sealed class FixtureRegistry : ITransactionRegistry
    {
        public readonly Dictionary<(string Path, string Name), RegistrySnapshot> Values = [];
        public RegistrySnapshot Read(string path, string name) => Values.GetValueOrDefault((path, name), new(null));
        public bool KeyExists(string path) => Values.Keys.Any(k => k.Path == path);
        public void PruneEmptyKey(string path) { }
        public void Write(string path, string name, RegistrySnapshot value)
        {
            if (value.Value == null) Values.Remove((path, name));
            else Values[(path, name)] = value;
        }
    }
}
