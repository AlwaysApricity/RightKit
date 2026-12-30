using System.Text.Json;
using RightKit.Core;

namespace RightKit.Tests;

internal static class ClassicPopupRuleTests
{
    private static readonly MenuEntry Desktop = new()
    {
        Id = Coodesker.EntryId, Name = "酷呆桌面", Kind = EntryKind.External,
        Scene = Scene.Desktop, Surface = Surface.Classic, Caps = Capability.Hide
    };
    private static readonly MenuEntry Zip = new()
    {
        Id = ClassicPopupRule.Zip, Name = "7-Zip", Kind = EntryKind.Handler,
        Clsid = "{23170F69-40C1-278A-1000-000100020000}", Caps = Capability.Block,
        Scene = Scene.Folder, Surface = Surface.Classic
    };

    public static void Run()
    {
        Captions();
        Positions();
        Providers();
        Persistence();
    }

    private static void Captions()
    {
        const string plain = "通过 TRAE 打开";
        Check(ReferenceEquals(ClassicPopupRule.Normalize(plain), plain), "reuse plain captions");
        foreach (var (caption, expected) in new[]
        {
            ("", ""), ("  \tCtrl+A", ""), ("  通过 Code 打开 \tCtrl+C", "通过 Code 打开"),
            ("格式化 (&A)...\tCtrl+F", "格式化..."), ("設定（&1）…", "設定…"),
            (" A && B (&X) ... ", "A & B (X) ..."), (" A && B (&X)... ", "A & B..."),
            (" O&pen && E&dit\tCtrl+O", "Open & Edit"), ("&&&", "&"), ("A\0B", "A&B")
        }) Check(ClassicPopupRule.Normalize(caption) == expected, "caption normalization: " + caption);
    }

    private static void Positions()
    {
        // Empty positions stand for separators or rows without a usable caption.
        // Destination is the final slot after removing the source, not an insert index.
        string[] labels = ["", "A", "", "B", "", "7-Zip", "", "C", "", "D", ""];
        int Move(string anchor, bool after = false) =>
            new ClassicPopupRule(Zip.Id, Anchor: anchor, After: after).Destination(labels, 5);
        Check(Move(ClassicPopupRule.Top) == 1 && Move(ClassicPopupRule.Bottom) == 9, "skip edge separators");
        Check(Move("a") == 1 && Move("A", true) == 3, "before and after an earlier command");
        Check(Move("D") == 7 && Move("d", true) == 9, "before and after a later command");
        Check(Move("B") == 3 && Move("B", true) == 5 && Move("C") == 5 && Move("C", true) == 7,
            "adjacent commands across separators");
        Check(Move("") == 5 && Move("7-Zip") == 5 && Move("missing") == 5, "unchanged placement");
        labels[9] = "a";
        Check(Move("A") == 5 && Move("A", true) == 5, "ambiguous case-insensitive anchor");
        labels[1] = "Open folder";
        Check(Move("Open") == 5 && Move("open folder") == 1, "only complete captions match");
    }

    private static void Providers()
    {
        var desk = new ClassicPopupRule(Desktop.Id, "桌面助手", "工具", ClassicPopupRule.Bottom);
        var archive = new ClassicPopupRule(Zip.Id, "圧縮", Anchor: "打开", After: true);
        var wps = new ClassicPopupRule(ClassicPopupRule.WpsCloud, "雲端");
        Check(wps.Matches(ClassicPopupRule.Normalize(" WPS 云盘(&W)\tCtrl+W")) &&
            !wps.Matches("WPS Office") && ClassicPopupRule.Normalize("&A && B") == "A & B" &&
            ClassicPopupRule.ValidSet([desk, archive, wps]), "shared classic popups and keyboard accelerators");
        Check(ClassicPopupRule.Supports(Desktop) && ClassicPopupRule.Supports(Zip), "supported providers");
        Check(!ClassicPopupRule.Supports(Desktop with { Scene = Scene.Folder }) &&
            !ClassicPopupRule.Supports(Desktop with { Caps = Capability.None }) &&
            !ClassicPopupRule.Supports(Zip with { Clsid = Guid.Empty.ToString("B") }) &&
            !ClassicPopupRule.Supports(Zip with { Surface = Surface.RightKit }) &&
            !ClassicPopupRule.Supports(Zip with { Kind = EntryKind.Static }) &&
            !ClassicPopupRule.Supports(Zip with { Id = "handler:other" }), "a caption cannot impersonate a provider");
        foreach (var query in new[] { "酷呆桌面", "桌面助手", "工具" })
        {
            var hit = MenuSearch.Find([Desktop, Zip], query, displayTitle: e =>
                e.Id == Desktop.Id ? "工具 › 桌面助手" : e.Name).Single();
            Check(ReferenceEquals(hit.Entries.Single(), Desktop), "alias search retains original entry");
        }
        Check(desk.Matches("酷呆桌面") && desk.Matches("酷呆桌面®") && desk.Matches("COODESKER") &&
            !desk.Matches("Coodesker Tools") && !desk.Matches(desk.Name) && archive.Matches("7-zip") &&
            !archive.Matches("7-Zip ZS") && !archive.Matches("酷呆桌面"), "target exact original submenu captions");
        Check(ClassicPopupRule.ValidSet([]) && ClassicPopupRule.ValidSet([desk, archive]) &&
            !ClassicPopupRule.ValidSet([desk, desk with { Name = "重复" }]) &&
            !ClassicPopupRule.ValidSet([new(Zip.Id)]) && !ClassicPopupRule.ValidSet(null) &&
            !ClassicPopupRule.ValidSet([null!]), "store only effective rules, one per provider");
        Check((desk with { Name = new string('字', 64), Anchor = new string('A', 256) }).Valid, "length boundaries");
        foreach (var invalid in new[]
        {
            desk with { Provider = "handler:other" }, desk with { Name = "bad\tcaption" },
            desk with { Group = "a\u202Eb" }, desk with { Group = "末尾 " }, desk with { Name = null! },
            desk with { Name = new string('a', 65) }, desk with { Anchor = new string('b', 257) },
            desk with { Anchor = "\n" }, desk with { After = true }, archive with { Anchor = "" }
        })
        {
            Check(!invalid.Valid, "invalid rule rejected");
            RejectLayout(JsonSerializer.Serialize(new Layout { ClassicPopups = [invalid] }));
        }
        RejectLayout(JsonSerializer.Serialize(new Layout { ClassicPopups = [desk, desk] }));
        RejectLayout("""{"ClassicPopups":null}""");
    }

    private static void Persistence()
    {
        const string legacy = """{"Version":1,"Style":{"Radius":7},"Items":[],"InheritNative":false}""";
        var temp = Directory.CreateTempSubdirectory("RightKit-popup-rules-");
        try
        {
            File.WriteAllText(Path.Combine(temp.FullName, "layout.json"), legacy);
            var store = new TransactionStore(temp.FullName, new NoRegistry());
            var editor = new Editor(store);
            var desk = new ClassicPopupRule(Desktop.Id, "桌面", "工具", ClassicPopupRule.Bottom);
            var archive = new ClassicPopupRule(Zip.Id, "압축", Anchor: "Open", After: true);
            Check(editor.Applied.ClassicPopups.Count == 0, "old profiles opt in to nothing");
            editor.ArrangePopup(Desktop, new(Desktop.Id));
            Check(!editor.Dirty, "reset of absent rule is a no-op");
            try { editor.ArrangePopup(Zip, desk); throw new Exception("Mismatched provider accepted"); }
            catch (ArgumentException) { }
            Check(!editor.Dirty, "rejected request leaves no draft");
            editor.ArrangePopup(Zip, archive);
            var one = editor.Current;
            editor.ArrangePopup(Zip, archive);
            Check(ReferenceEquals(one, editor.Current), "repeat change is a no-op");
            editor.ArrangePopup(Desktop, desk);
            Check(editor.Current.Writes.Count == 0 && editor.Current.Changes.Count == 0 && editor.CanQuickApply &&
                store.ReadLayout() == legacy, "preview is layout-only");
            editor.Undo();
            Check(ReferenceEquals(one, editor.Current) && editor.CanRedoWithoutMenu, "undo in manager mode");
            editor.Redo();
            Check(editor.Apply() && !editor.Dirty, "apply without the independent menu");
            var loaded = new Editor(store);
            Check(loaded.Applied.ClassicPopups.SequenceEqual([desk, archive]) &&
                loaded.Applied.Style.Radius == 7 && !loaded.Applied.InheritNative &&
                loaded.Applied.Items.Count == 0, "stable order and preserved legacy fields");
            var first = store.History().Single();
            Check(first.Count == 1 && store.Describe(first.Id).Count == 0, "one layout backup, no value writes");
            loaded.ArrangePopup(Zip, archive with { Group = "Archives" });
            Check(loaded.Current.Layout.ClassicPopups.Count == 2 &&
                loaded.Current.Layout.ClassicPopups.Single(r => r.Provider == Zip.Id).Group == "Archives",
                "a second edit replaces the existing rule");
            loaded.Discard();
            loaded.ArrangePopup(Desktop, new(Desktop.Id));
            Check(loaded.Apply() && loaded.Applied.ClassicPopups.SequenceEqual([archive]), "reset only one provider");
            store.Undo(store.History().First().Id);
            loaded.Reload();
            Check(loaded.Applied.ClassicPopups.SequenceEqual([desk, archive]), "undo reset");
            store.Undo(first.Id);
            Check(store.ReadLayout() == legacy, "restore exact pre-upgrade layout");
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void RejectLayout(string json)
    {
        try { Layout.Parse(json); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid classic popup layout accepted.");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new Exception("Classic popup rules: " + label);
    }

    private sealed class NoRegistry : ITransactionRegistry
    {
        public RegistrySnapshot Read(string path, string name) => throw new NotSupportedException();
        public bool KeyExists(string path) => throw new NotSupportedException();
        public void Write(string path, string name, RegistrySnapshot value) => throw new NotSupportedException();
        public void PruneEmptyKey(string path) => throw new NotSupportedException();
    }
}
