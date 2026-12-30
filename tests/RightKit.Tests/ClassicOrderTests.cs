using System.Text.Json;
using RightKit.Core;

namespace RightKit.Tests;

internal static class ClassicOrderTests
{
    private static readonly MenuEntry Trae = new()
    {
        Id = @"classic:*\shell\Trae CN", Kind = EntryKind.Static, Scene = Scene.File,
        Name = "通过 TRAE 打开", Command = "\"Trae.exe\" \"%1\"",
        Caps = Capability.Hide | Capability.Rename | Capability.Icon
    };
    private static readonly MenuEntry Code = new()
    {
        Id = "packaged:{1C6DF0C0-192A-4451-BE36-6A59A86A692E}", Clsid = "{1C6DF0C0-192A-4451-BE36-6A59A86A692E}",
        Kind = EntryKind.Packaged, Source = "Microsoft.VisualStudioCode_8wekyb3d8bbwe",
        Scene = Scene.File, Name = "通过 Code 打开", Caps = Capability.Block | Capability.Rename
    };
    private static readonly ClassicOrder Before = new(Scene.File, "", Trae.Id, Trae.Name, Code.Id, Code.Name, false);

    public static void Run()
    {
        Positions();
        Selections();
        Validation();
        NativeLeaves();
        SystemAnchors();
        SubmenuAnchors();
        Persistence();
    }

    private static void Positions()
    {
        Check(VSCodeMenu.IsCommand(Code) && ClassicOrder.Supports(Code) && ClassicOrder.Supports(Trae),
            "both packaged Code and static TRAE are available");
        Check(Before.Renamed(Code.Id.ToLowerInvariant(), "VS Code").Anchor == "VS Code" &&
            Before.Renamed(Trae.Id, "TRAE").Source == "TRAE" && Before.Renamed(Code.Id, Trae.Name) == Before,
            "preserve verified relationships after a rename without matching duplicate captions");
        Check((Before with { AnchorId = ClassicPopupRule.Zip, Anchor = "7-Zip" }) is { Valid: true, AnchorSubmenu: true },
            "recognized submenus can anchor a leaf");
        foreach (var item in new[]
        {
            Trae with { Hidden = true }, Trae with { Command = "" }, Trae with { Caps = Capability.None },
            Trae with { Surface = Surface.Modern }, Trae with { Kind = EntryKind.Native },
            Code with { Branch = "openas" }, Code with { ParentId = "group" }, Code with { ExternalDisabled = true },
            Code with { Id = "packaged:" + Guid.Empty }, Code with { Clsid = "" }
        }) Check(!ClassicOrder.Supports(item), "reject unsupported commands");

        // The insertion index is relative to the menu after removing the source.
        // Include empty rows so separators contribute to both offsets.
        string[] rows = ["打开", Code.Name.ToUpperInvariant(), "", "其他", "", Trae.Name, "属性"];
        var reverse = new ClassicOrder(Scene.File, "", Code.Id, Code.Name, Trae.Id, Trae.Name, false);
        void Move(ClassicOrder rule, int from, int to) =>
            Check(rule.Locate(rows, out var source, out var destination) && source == from && destination == to,
                $"move {from} to {to}");
        Move(Before, 5, 1);
        Move(Before with { After = true }, 5, 2);
        Move(reverse, 1, 4);
        Move(reverse with { After = true }, 1, 5);
        Check(Before.Locate([Trae.Name, Code.Name], out var start, out var end) && start == end, "already adjacent");
        foreach (var invalid in new string[][]
        {
            [], [Code.Name], [Trae.Name], [Trae.Name + " CN", Code.Name], [Trae.Name, Code.Name + " Insiders"],
            [.. rows, Code.Name], [.. rows, Trae.Name.ToLowerInvariant()]
        }) Check(!Before.Locate(invalid, out _, out _), "both full titles must occur exactly once");
    }

    private static void Selections()
    {
        var other = Before with { SourceId = @"classic:*\shell\Other", Source = "Other" };
        var md = Before with { Scene = Scene.Extension, Extension = ".md", SourceId = Trae.Id.ToLowerInvariant(), After = true };
        var txt = md with { Extension = ".txt" };
        var drive = Before with { Scene = Scene.Drive };
        var multi = Before with { Scene = Scene.Multi };
        var mixed = Before with { Scene = Scene.Mixed };
        ClassicOrder[] rules = [md, Before, drive, multi, mixed, txt, other];
        Check(ClassicOrder.ValidSet(rules), "one source may have independent rules in different scopes");
        void Expect(Scene scene, string ext, params ClassicOrder[] expected) =>
            Check(ClassicOrder.ForSelection(rules, scene, ext).SequenceEqual(expected), scene + ext);
        Expect(Scene.File, "", Before, other);
        Expect(Scene.File, ".MD", other, md);
        Expect(Scene.Extension, ".md", other, md);
        Expect(Scene.Extension, ".txt", other, txt);
        Expect(Scene.Extension, ".png", Before, other);
        Expect(Scene.Drive, "", drive);
        Expect(Scene.Multi, ".md", multi);
        Expect(Scene.Mixed, ".md", mixed);
        Expect(Scene.Folder, "");
    }

    private static void Validation()
    {
        Check(Layout.Parse("").ClassicOrders.Count == 0 && Layout.Parse("""{"ClassicOrders":[]}""").ClassicOrders.Count == 0,
            "empty profile and empty rule list");
        foreach (var json in new[] { "{", "null", """{"ClassicOrders":null}""", """{"ClassicOrders":{}}""",
            """{"ClassicOrders":[null]}""", """{"ClassicOrders":[{}]}""" }) Reject(json);
        foreach (var invalid in new[]
        {
            Before with { Scene = Scene.Desktop }, Before with { Extension = ".md" },
            Before with { Scene = Scene.Extension }, Before with { Scene = Scene.Extension, Extension = "../md" },
            Before with { Source = null! }, Before with { Source = "" }, Before with { Anchor = "a\tb" },
            Before with { Anchor = new string('X', 257) }, Before with { Anchor = Trae.Name.ToLowerInvariant() },
            Before with { SourceId = @"classic:*\shell\" }, Before with { SourceId = "handler:unknown" },
            Before with { AnchorId = "packaged:" + Guid.Empty }, Before with { AnchorId = Trae.Id.ToLowerInvariant() }
        }) Reject(JsonSerializer.Serialize(new Layout { ClassicOrders = [invalid] }));
        Reject(JsonSerializer.Serialize(new Layout { ClassicOrders = [Before, Before with { SourceId = Trae.Id.ToUpperInvariant() }] }));
        var many = Enumerable.Range(0, 65).Select(i => Before with { SourceId = Trae.Id + i }).ToArray();
        Check(ClassicOrder.ValidSet(many[..64]) && !ClassicOrder.ValidSet(many), "bounded rule count");
    }

    private static void Reject(string json)
    {
        try { Layout.Parse(json); }
        catch (Exception error) when (error is InvalidDataException or JsonException) { return; }
        throw new Exception("Invalid classic order layout accepted.");
    }

    private static MenuEntry Leaf(string id) => new()
    {
        Id = ClassicLeaf.RowId(id), Name = ClassicLeaf.Caption(id), Scene = Scene.File, Kind = EntryKind.Native
    };

    private static void NativeLeaves()
    {
        var upload = Leaf("baidu.upload");
        var unlock = Leaf("huorong.unlock");
        var original = Before with { SourceId = upload.Id, Source = upload.Name };
        foreach (var id in ClassicLeaf.Ids)
        {
            var leaf = Leaf(id);
            Check(ClassicOrder.Supports(leaf) && (Before with { SourceId = leaf.Id, Source = leaf.Name }).Valid &&
                (Before with { AnchorId = leaf.Id, Anchor = leaf.Name }).Valid, "each verified leaf can move or anchor");
        }
        foreach (var row in new[]
        {
            upload with { Name = unlock.Name }, upload with { Name = "Upload" },
            upload with { Id = "leaf:unknown" }, upload with { Surface = Surface.RightKit },
            upload with { Surface = Surface.Modern }, upload with { Hidden = true }, upload with { Branch = "nested" },
            upload with { Caps = Capability.Hide }, upload with { ExternalDisabled = true }, upload with { Command = "app" }
        }) Check(!ClassicOrder.Supports(row), "only a visible, verified native row can move");
        foreach (var invalid in new[]
        {
            original with { Source = unlock.Name }, original with { Source = "Upload" },
            original with { Source = "上傳到百度網盤" }, original with { SourceId = "leaf:BAIDU.UPLOAD" },
            original with { SourceId = "leaf:baidu.other" }, original with { AnchorId = unlock.Id },
            Before with { Source = upload.Name }, Before with { Anchor = "上傳到百度網盤(&B)" },
            Before with { AnchorId = ClassicPopupRule.Zip, Anchor = unlock.Name }
        }) Reject(JsonSerializer.Serialize(new Layout { ClassicOrders = [invalid] }));

        var temp = Directory.CreateTempSubdirectory("RightKit-order-leaves-");
        try
        {
            var editor = new Editor(new TransactionStore(temp.FullName, new NoRegistry()));
            var traditional = upload with { Name = "上傳到百度網盤" };
            editor.SetClassicLeaf(new("baidu.upload", "Upload"));
            editor.SetClassicLeaf(new("huorong.unlock", "Unlock"));
            editor.OrderClassic(traditional, "Upload", Code, Code.Name, false);
            editor.OrderClassic(Trae, Trae.Name, traditional, "Upload", true);
            editor.OrderClassic(unlock, "Unlock", traditional, "Upload", false);
            ClassicOrder[] expected = [original, Before with { AnchorId = upload.Id, Anchor = upload.Name, After = true },
                new(Scene.File, "", unlock.Id, unlock.Name, upload.Id, upload.Name, false)];
            Check(editor.Current.Layout.ClassicOrders.SequenceEqual(expected) && editor.Current.Writes.Count == 0 &&
                editor.CanQuickApply, "static, packaged and native commands use the stable names without writes");
            editor.SetClassicLeaf(new("baidu.upload", "Cloud", true));
            Check(editor.Apply(), "save a hidden anchor");
            editor.Reload();
            Check(editor.Applied.ClassicOrders.SequenceEqual(expected), "hiding or renaming a leaf retains its order");
            editor.SetClassicLeaf(new("baidu.upload"));
            var properties = new MenuEntry { Id = "system:properties", Kind = EntryKind.Native,
                Scene = Scene.File, Name = "属性" };
            editor.OrderClassic(upload, upload.Name, properties, properties.Name, true);
            var repositioned = editor.Current.Layout.ClassicOrders;
            Check(repositioned.Count == 3 && repositioned[0] == Before &&
                repositioned[1] == (expected[2] with { AnchorId = Trae.Id, Anchor = Trae.Name }) &&
                repositioned[2].AnchorId == properties.Id && repositioned[2].After,
                "dragging a command again leaves both neighbours in the previous section");
            editor.Undo();
            editor.OrderClassic(upload, upload.Name, unlock, "Unlock", true);
            Check(editor.Current.Layout.ClassicOrders.Count == 2 &&
                editor.Current.Layout.ClassicOrders.Last().Anchor == unlock.Name, "reverse drag replaces both old ends");
            editor.Undo();
            Check(editor.Current.Layout.ClassicOrders.SequenceEqual(expected), "undo latest drag");
            editor.ResetClassicOrder(original);
            Check(editor.Current.Layout.ClassicOrders.SequenceEqual(expected[1..]) &&
                editor.Current.Layout.ClassicLeaves.Single().Name == "Unlock", "reset one order without changing aliases");
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void SystemAnchors()
    {
        Check(ClassicOrder.SystemAnchor("CopyAsPath", false) == "system:copyaspath" &&
            ClassicOrder.SystemAnchor("openas", true) == "system:openas" &&
            ClassicOrder.SystemAnchor("openas", false) == null && ClassicOrder.SystemAnchor("open", true) == null &&
            ClassicOrder.SystemAnchor("custom", false) == null && ClassicOrder.SystemAnchor(null, false) == null,
            "only known verbs with the matching menu shape can anchor commands");
        var open = Before with { AnchorId = "system:open", Anchor = "打开" };
        var openAs = Before with { AnchorId = "system:openas", Anchor = "打开方式" };
        Check(open is { Valid: true, AnchorSubmenu: false } && openAs is { Valid: true, AnchorSubmenu: true },
            "accept a regular command or Open with");
        foreach (var invalid in new[]
        {
            open with { AnchorId = "system:Open" }, open with { AnchorId = "system:unknown" },
            open with { SourceId = "system:copy" }, openAs with { OriginalAnchor = "Open with" }
        }) Reject(JsonSerializer.Serialize(new Layout { ClassicOrders = [invalid] }));
        var temp = Directory.CreateTempSubdirectory("RightKit-order-system-");
        try
        {
            var editor = new Editor(new TransactionStore(temp.FullName, new NoRegistry()));
            var anchor = new MenuEntry { Id = openAs.AnchorId, Name = openAs.Anchor, Kind = EntryKind.Native, Scene = Scene.File };
            Check(!ClassicOrder.Supports(anchor), "system rows are not draggable");
            foreach (var row in new[] { anchor with { Hidden = true }, anchor with { Name = "Other" },
                anchor with { Scene = Scene.Multi }, anchor with { Surface = Surface.Modern },
                anchor with { Kind = EntryKind.Custom }, anchor with { ExternalDisabled = true } })
            {
                try { editor.OrderClassic(Trae, Trae.Name, row, anchor.Name, false); }
                catch (ArgumentException) { continue; }
                throw new Exception("Unauthorised system anchor accepted.");
            }
            editor.OrderClassic(Trae, Trae.Name, anchor, anchor.Name, false);
            Check(editor.Current.Layout.ClassicOrders.Single() == openAs && editor.Current.Writes.Count == 0,
                "system anchor remains a read-only reference");
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void SubmenuAnchors()
    {
        var temp = Directory.CreateTempSubdirectory("RightKit-order-anchor-");
        try
        {
            var editor = new Editor(new TransactionStore(temp.FullName, new NoRegistry()));
            static MenuEntry Handler(string id, string name) => new()
            {
                Id = id, Clsid = id["handler:".Length..], Kind = EntryKind.Handler,
                Surface = Surface.Classic, Name = name, Scene = Scene.File
            };
            var zip = Handler(ClassicPopupRule.Zip, "7-Zip");
            var cloud = Handler(ClassicPopupRule.WpsCloud, "QingNseContextMenu");
            editor.OrderClassic(Trae, Trae.Name, zip, "7-Zip", false);
            editor.OrderClassic(Code, Code.Name, cloud, "WPS 雲盤", true);
            void Expect(string archive, string wps) =>
                Check(editor.Current.Layout.ClassicOrders.Select(o => o.Anchor).SequenceEqual([archive, wps]),
                    "anchor titles follow the visible submenu or its group");
            editor.ArrangePopup(zip, new(zip.Id, "Archive"));
            Expect("Archive", "WPS 雲盤");
            editor.ArrangePopup(cloud, new(cloud.Id, "Cloud", "Storage"));
            Expect("Archive", "Storage");
            editor.Undo();
            Expect("Archive", "WPS 雲盤");
            editor.Redo();
            Check(editor.Apply(), "save submenu anchor changes");
            editor.Reload();
            editor.ArrangePopup(cloud, new(cloud.Id, "Cloud"));
            Expect("Archive", "Cloud");
            editor.ArrangePopup(cloud, new(cloud.Id));
            editor.ArrangePopup(zip, new(zip.Id, Anchor: ClassicPopupRule.Top));
            Expect("7-Zip", "WPS 雲盤");
            Check(editor.Current.Layout.ClassicOrders.All(o => o.OriginalAnchor == ""), "reset clears temporary aliases");
            editor.ArrangePopup(cloud, new(cloud.Id, Group: "Storage"));
            editor.OrderClassic(Code, Code.Name, cloud with { Name = "WPS云盘" }, "Storage", false);
            editor.ArrangePopup(cloud, new(cloud.Id));
            Expect("7-Zip", "WPS云盘");
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void Persistence()
    {
        const string legacy = """{"Version":1,"Style":{"Radius":7},"InheritNative":false,"ClassicPopups":[{"Provider":"handler:{23170F69-40C1-278A-1000-000100020000}","Name":"压缩工具"}]}""";
        var temp = Directory.CreateTempSubdirectory("RightKit-classic-order-");
        try
        {
            File.WriteAllText(Path.Combine(temp.FullName, "layout.json"), legacy);
            var store = new TransactionStore(temp.FullName, new NoRegistry());
            var editor = new Editor(store);
            Check(editor.Applied.ClassicOrders.Count == 0, "old layouts keep the original order");
            void Order(MenuEntry item, MenuEntry anchor, bool after = false) =>
                editor.OrderClassic(item, item.Name, anchor, anchor.Name, after);
            editor.ResetClassicOrder(Before);
            foreach (var invalid in new[] { Trae, Code with { Hidden = true }, Code with { Name = Trae.Name },
                Code with { Scene = Scene.Drive }, Code with { Scene = Scene.Extension, Extension = ".md" } })
            {
                try { Order(Trae, invalid); throw new Exception("Invalid move accepted."); }
                catch (ArgumentException) { }
            }
            Check(!editor.Dirty, "missing reset or invalid move makes no draft");
            Order(Trae, Code);
            var first = editor.Current;
            Order(Trae, Code);
            Check(ReferenceEquals(first, editor.Current) && first.Layout.ClassicOrders.SequenceEqual([Before]),
                "repeat move is a no-op");
            var md = Before with { Scene = Scene.Extension, Extension = ".md", After = true };
            Order(Trae with { Scene = Scene.Extension, Extension = ".md" },
                Code with { Scene = Scene.Extension, Extension = ".md" }, true);
            Order(Code, Trae);
            var reversed = new ClassicOrder(Scene.File, "", Code.Id, Code.Name, Trae.Id, Trae.Name, false);
            Check(editor.Current.Layout.ClassicOrders.SequenceEqual([md, reversed]), "reverse drag replaces only that pair");
            editor.Undo();
            Check(editor.Current.Layout.ClassicOrders.SequenceEqual([Before, md]) && editor.CanRedoWithoutMenu, "undo move");
            editor.Redo();
            Check(editor.CanQuickApply && editor.Current.Writes.Count == 0 && editor.Current.Changes.Count == 0 &&
                store.ReadLayout() == legacy, "preview requires no system edits");
            Check(editor.Apply() && !editor.Dirty, "confirm application");
            editor.Reload();
            var saved = editor.Applied;
            Check(saved.ClassicOrders.SequenceEqual([md, reversed]) && saved.Style.Radius == 7 && !saved.InheritNative &&
                saved.ClassicPopups.Single() == new ClassicPopupRule(ClassicPopupRule.Zip, "压缩工具") &&
                saved.Items.Count == 0, "reload preserves existing settings and submenu rules without copying commands");
            var backup = store.History().Single();
            Check(backup.Count == 1 && store.Describe(backup.Id).Count == 0, "only the layout is backed up");
            editor.ResetClassicOrder(reversed);
            Check(editor.Apply() && editor.Applied.ClassicOrders.SequenceEqual([md]), "reset only the selected rule");
            store.Undo(store.History().First().Id);
            editor.Reload();
            Check(editor.Applied.ClassicOrders.SequenceEqual([md, reversed]), "undo reset");
            store.Undo(backup.Id);
            Check(store.ReadLayout() == legacy, "undo upgrade restores the exact original profile");
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Classic order: " + message);
    }

    private sealed class NoRegistry : ITransactionRegistry
    {
        public RegistrySnapshot Read(string path, string name) => throw new NotSupportedException();
        public bool KeyExists(string path) => throw new NotSupportedException();
        public void Write(string path, string name, RegistrySnapshot value) => throw new NotSupportedException();
        public void PruneEmptyKey(string path) => throw new NotSupportedException();
    }
}
