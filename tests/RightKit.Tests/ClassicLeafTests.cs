using System.Text.Json;
using RightKit.Core;

namespace RightKit.Tests;

internal static class ClassicLeafTests
{
    private const string Upload = "baidu.upload", Organize = "baidu.organize", Shred = "huorong.shred";

    internal static void Run()
    {
        foreach (string id in ClassicLeaf.Ids)
            Check(ClassicLeaf.Identify(ClassicLeaf.Caption(id)) == id &&
                ClassicLeaf.FromRowId(ClassicLeaf.RowId(id)) == id, "exact command identity");
        foreach (var id in new[] { null, "", Upload, "leaf:", "leaf:baidu", "leaf:baidu.upload.extra",
            "Leaf:baidu.upload", "leaf:BAIDU.UPLOAD", "leaf:huorong.unlock ", "preview:baidu.upload" })
            Check(ClassicLeaf.FromRowId(id) == null, "only known command row IDs");
        Check(ClassicLeaf.ActiveIds(["unknown", "leaf:baidu.upload"]).Count == 0,
            "unknown command IDs do not query or activate a provider");
        Check(ClassicLeaf.Identify(" 上傳到百度網盤(&B)\tCtrl+B") == Upload &&
            ClassicLeaf.Identify("整理網盤快捷入口") == Organize &&
            ClassicLeaf.Identify("上传到百度网盘…") == null &&
            ClassicLeaf.Identify("立即上传到百度网盘") == null, "traditional, accelerators, no partial match");
        var alias = new ClassicLeaf(Upload, "Upload");
        Check(alias.Display("上传到百度网盘") == "Upload" &&
            new ClassicLeaf(Shred, "Erase").Display("使用火绒安全粉碎文件") == "使用火绒安全粉碎文件 · Erase",
            "preserve destructive warning");
        Check(!ClassicLeaf.ValidSet([alias, alias]) &&
            !ClassicLeaf.ValidSet([alias, new(Organize, "UPLOAD")]) &&
            !ClassicLeaf.ValidSet([alias, new(Organize, "Upload(&A)")]) &&
            !new ClassicLeaf(Upload, "整理网盘快捷入口").Valid &&
            !new ClassicLeaf(Upload, "使用火絨安全粉碎文件").Valid &&
            !new ClassicLeaf(Upload, new string('x', 61)).Valid &&
            !new ClassicLeaf(Upload, "Line\nbreak").Valid, "reject reserved, ambiguous and malformed aliases");
        Check(Layout.Parse("{}").ClassicLeaves.Count == 0, "old layout");
        foreach (var payload in new[] { "null", "[null]", "[{}]", """[{"Id":"baidu.upload"}]""",
            """[{"Id":"baidu.upload","Name":null}]""", """[{"Id":"bogus","Hidden":true}]""",
            """[{"Id":"baidu.upload","Hidden":true,"Command":"test"}]""" })
        {
            try { Layout.Parse("{\"ClassicLeaves\":" + payload + "}"); }
            catch (Exception e) when (e is InvalidDataException or JsonException) { continue; }
            throw new Exception("Invalid leaf accepted: " + payload);
        }
        Providers();
        Persistence();
    }

    private static void Providers()
    {
        static MenuEntry Handler(string clsid, string title) => new()
        {
            Id = "handler:" + clsid, Clsid = clsid, Name = title, Kind = EntryKind.Handler, Scene = Scene.File
        };
        var baidu = Handler("{6D85624F-305A-491D-8848-C1927AA0D790}", "YunShellExt");
        var scan = Handler("{18A3E590-F219-4105-9079-93DAFA51B9D6}", "HRShell");
        var shred = Handler("{9F012318-CAA5-402C-9BF6-28EB36F61496}", "HRShredShell");
        Check(ClassicLeaf.Available(Upload, [baidu]) && ClassicLeaf.Available(Organize, [baidu]) &&
            ClassicLeaf.Available(Upload, [baidu with { Name = "Local", Icon = @"C:\App\YunShellExtV164.dll" }]) &&
            ClassicLeaf.Available("huorong.scan", [scan]) && !ClassicLeaf.Available(Shred, [scan]) &&
            ClassicLeaf.Available("huorong.unlock", [shred]) && ClassicLeaf.Available(Shred, [shred]),
            "identify active handlers without enabling shared blocking");
        foreach (var row in new[] { baidu with { Hidden = true }, baidu with { ExternalDisabled = true },
            baidu with { Kind = EntryKind.Packaged }, baidu with { Surface = Surface.Modern },
            baidu with { Id = scan.Id }, baidu with { Clsid = scan.Clsid },
            baidu with { Name = "Unknown", Icon = "FakeYunShellExt.dll" } })
            Check(!ClassicLeaf.Available(Upload, [row]), "ignore inactive or untrusted provider");
    }

    private static void Persistence()
    {
        var temp = Directory.CreateTempSubdirectory("RightKit-leaves-");
        try
        {
            var store = new TransactionStore(temp.FullName, new NoRegistry());
            var editor = new Editor(store);
            var hide = new ClassicLeaf(Upload, Hidden: true);
            var rename = new ClassicLeaf(Organize, "Manage");
            editor.SetClassicLeaf(new(Upload));
            Check(!editor.Dirty, "reset absent rule");
            editor.SetClassicLeaf(hide);
            editor.SetClassicLeaf(hide);
            Check(editor.Current.Steps.Single().Action == "LeafEdit" && editor.CanQuickApply &&
                editor.Current.Writes.Count == 0 && editor.Current.Changes.Count == 0, "layout-only preview");
            editor.Undo();
            Check(!editor.Dirty && editor.CanRedoWithoutMenu, "undo");
            editor.Redo();
            editor.SetClassicLeaf(rename);
            try { editor.SetClassicLeaf(new(Upload, "Manage")); throw new Exception("Duplicate alias accepted"); }
            catch (ArgumentException) { }
            Check(editor.Apply(), "apply rules");
            editor.Reload();
            Check(editor.Applied.ClassicLeaves.SequenceEqual([rename, hide]) &&
                store.Describe(store.History().Single().Id).Count == 0, "independent commands with no registry writes");
            editor.SetClassicLeaf(new(Upload));
            Check(editor.Current.Steps.Single().Action == "LeafReset" && editor.Apply() &&
                editor.Applied.ClassicLeaves.SequenceEqual([rename]), "reset only the upload row");
            store.Undo(store.History().First().Id);
            editor.Reload();
            Check(editor.Applied.ClassicLeaves.SequenceEqual([rename, hide]), "history restores only the layout");
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Classic leaf: " + message);
    }

    private sealed class NoRegistry : ITransactionRegistry
    {
        public RegistrySnapshot Read(string path, string name) => throw new NotSupportedException();
        public bool KeyExists(string path) => throw new NotSupportedException();
        public void Write(string path, string name, RegistrySnapshot value) => throw new NotSupportedException();
        public void PruneEmptyKey(string path) => throw new NotSupportedException();
    }
}
