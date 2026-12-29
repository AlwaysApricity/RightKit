using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RightKit.Core;

namespace RightKit.Tests;

internal static class NativeLayoutTests
{
    private static readonly Scope Folder = new(Scene.Folder, Surface.RightKit, "");
    private static readonly Scope Pdf = new(Scene.Extension, Surface.RightKit, ".pdf");

    public static void Run()
    {
        InheritedMenuTests.Run();
        var live = NativeLayout.Describe(Folder,
            [("Open", "open", false), ("7-Zip", "", true), (@"Copy D:\Private\file.txt", "copy", false)]);
        Check(live.All(i => i.IsCustom && i.Kind == EntryKind.Native &&
            i.Caps == (Capability.Move | Capability.Hide | Capability.Rename)), "presentation only");
        Check(Layout.Parse("""{"Version":1,"Items":[]}""").InheritNative, "default inheritance");
        Check(live[0].Id == "native:36E4690A9AA97BB6F9C643CF77ECF94927CDF40296D65721FB578301869D1C33",
            "pre-branch root key");
        var fresh = NativeLayout.Describe(Folder,
            [("複製", "COPY", false), ("打开", "Open", false), ("7-Zip", "453", true), ("New app", "new", false)]);
        Check(fresh[0].Id == live[2].Id && fresh[1].Id == live[0].Id && fresh[2].Id == live[1].Id,
            "fresh offsets, ordering and translation");
        var duplicates = NativeLayout.Describe(Folder, [("a", "v", false), ("b", "v", false),
            ("a", "v", true), ("a", "v", false), ("a", "", false), ("a", "0x11", false)]);
        Check(duplicates.DistinctBy(i => i.Id).Count() == duplicates.Length, "duplicate verbs and fallback labels");
        Check(NativeLayout.Describe(Pdf, [("Open", "open", false)])[0].Id != live[0].Id, "scope isolation");
        var temp = Directory.CreateTempSubdirectory("RightKit-native-");
        try
        {
            var store = new TransactionStore(temp.FullName, new NoRegistry());
            var editor = new Editor(store);
            MenuEntry[] Rows() => NativeLayout.Merge(editor.Current.Layout, Folder, live);
            editor.SetNative(Folder, live);
            Check(!editor.Dirty && Rows().SequenceEqual(live), "read is not an edit");
            editor.Remove(live[2]);
            Check(Rows()[2].Hidden && editor.Current.Layout.NativeOrder.Count == 0, "remove only hides");
            editor.Undo();
            Check(!editor.Dirty && !Rows()[2].Hidden, "undo hide");
            editor.Redo();
            editor.Update(live[0], live[0] with { Name = "Launch" }, "Rename");
            var group = new MenuEntry
            {
                Scene = Scene.Folder, Surface = Surface.RightKit, Kind = EntryKind.Group, Name = "Tools", Id = "group"
            };
            editor.Add(group);
            Check(Rows().First().Id == group.Id, "new group is an immediately visible drop target");
            editor.Move(live[1], group.Id);
            editor.Move(group, "", live[0].Id);
            var sorted = Rows();
            Check(sorted.First().Id == group.Id && sorted.Single(i => i.Id == live[1].Id).ParentId == group.Id &&
                MenuTarget.HasCommands(sorted, group), "dynamic submenu in group");
            Check(editor.Current.Writes.Count == 0 && editor.Current.Layout.Items.SequenceEqual([group]),
                "Shell verbs are neither registry changes nor copied commands");
            editor.Apply();
            var legacy = Layout.Parse(store.ReadLayout().Replace("\"Branch\":\"\",", "").Replace(",\"Branch\":\"\"", ""));
            Check(NativeLayout.Merge(legacy, Folder, live).Any(i => i.Name == "Launch") &&
                legacy.NativeOrder.Single().Scope == Folder, "pre-branch scopes deserialize at root");
            Check(!store.ReadLayout().Contains("Private") && !store.History().Single().Label.Contains("Private"),
                "transient labels must not persist");
            var modified = NativeLayout.Merge(editor.Applied, Folder, fresh);
            Check(modified.First().Id == group.Id && modified.Last().Name == "New app" &&
                modified.Single(i => i.Name == "複製").Hidden && modified.Any(i => i.Name == "Launch"),
                "apply live identifiers, keep new commands");
            var absent = NativeLayout.Merge(editor.Applied, Folder, [fresh[1]]);
            Check(absent.Length == 2 && absent[1].Name == "Launch", "missing verbs do not become shortcuts");
            editor.SetNative(Folder, [live[0]]);
            editor.Remove(group);
            Check(Rows().Single(i => i.Id == live[1].Id).ParentId == "", "unavailable child returns to root");
            editor.Undo();
            editor.SetNative(Folder, live);
            editor.SetInheritNative(false);
            Check(Rows().Single().Id == group.Id, "custom-only mode");
            var backup = PortableLayout.Export(editor.Current.Layout);
            var oldBackup = JsonNode.Parse(backup)!;
            foreach (var key in new[] { "items", "nativeRules", "nativeOrder" })
                foreach (var row in oldBackup[key]!.AsArray()) row!.AsObject().Remove("branch");
            Check(PortableLayout.Parse(JsonSerializer.SerializeToUtf8Bytes(oldBackup)).NativeOrder.Single().Scope == Folder,
                "pre-branch portable layout");
            Check(!Encoding.UTF8.GetString(backup).Contains("Private"), "backup contains only overrides");
            editor.Discard();
            editor.ImportPortable(PortableLayout.Parse(backup));
            Check(!editor.Current.Layout.InheritNative && editor.RequiresReview, "portable inheritance");
            editor.SetInheritNative(true);
            Check(Rows().First().Id != group.Id && Rows().Single(i => i.Id == live[1].Id).ParentId == Rows().First().Id,
                "portable IDs remapped");
            var forged = JsonNode.Parse(backup)!;
            forged["nativeRules"]![0]!["id"] = "shell:open";
            try { PortableLayout.Parse(JsonSerializer.SerializeToUtf8Bytes(forged)); throw new Exception("fake ID"); }
            catch (InvalidDataException) { }
            editor.Discard();
            var pdf = NativeLayout.Describe(Pdf, [("Open", "open", false)]);
            editor.SetNative(Pdf, pdf);
            editor.Update(pdf[0], pdf[0] with { Hidden = true }, "Hide");
            Check(NativeLayout.PopupScope(editor.Current.Layout, Scene.File, ["book.PDF"]) == Pdf,
                "specific extension settings");
            Check(NativeLayout.PopupScope(editor.Current.Layout, Scene.File, ["book.txt"]).Scene == Scene.File,
                "unrelated extension");
            Check(editor.CanRestoreNative(Folder), "restore available");
            editor.RestoreNative(Folder);
            Check(!editor.CanRestoreNative(Folder) && editor.CanRestoreNative(Pdf) &&
                Rows().Select(i => i.Id).SequenceEqual(live.Select(i => i.Id).Append(group.Id)),
                "one-step restore in this location only");
            editor.Undo();
            Check(Rows().First().Id == group.Id && editor.CanRestoreNative(Folder), "undo reset");
            editor.Discard();
            store.Undo(store.History().Single().Id);
            editor.Reload();
            Check(store.ReadLayout() == "" && Rows().SequenceEqual(live), "durable history");
            Branches(new TransactionStore(temp.CreateSubdirectory("branches").FullName, new NoRegistry()));
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void Branches(TransactionStore store)
    {
        var editor = new Editor(store);
        var root = NativeLayout.Describe(Folder, [("7-Zip", "", true), ("Send to", "sendto", true)]);
        var zip = Folder with { Branch = root[0].Id };
        var send = Folder with { Branch = root[1].Id };
        static MenuEntry[] Commands(Scope scope) => NativeLayout.Describe(scope,
            [(@"Extract D:\Private\data.zip", "extract", false), ("More", "more", true), ("Open", "open", false)]);
        var live = Commands(zip);
        var nested = zip with { Branch = live[1].Id };
        var sub = Commands(nested);
        Check(new[] { zip, nested, send, Folder }.Select(s => Commands(s)[0].Id).Distinct().Count() == 4,
            "identical verbs isolated by parent and depth");
        var group = new MenuEntry
        {
            Scene = Scene.Folder, Surface = Surface.RightKit, Kind = EntryKind.Group,
            Name = "Archive", Id = "inside", Branch = zip.Branch
        };
        var outside = group with { Id = "outside", Branch = "" };
        editor.Add(outside);
        editor.SetNative(zip, live);
        editor.Add(group);
        MenuEntry[] Rows() => NativeLayout.Merge(editor.Current.Layout, zip, live);
        Check(!MenuTarget.HasCommands(Rows(), group), "hide empty group in popup");
        try { editor.Add(group with { Id = "invalid", Kind = EntryKind.Custom }); throw new Exception("app in branch"); }
        catch (InvalidOperationException) { }
        try { editor.Move(live[0], outside.Id); throw new Exception("escaped branch"); }
        catch (InvalidOperationException) { }
        editor.Move(live[0], group.Id);
        editor.Add(group with { Id = "divider", Name = "–", Kind = EntryKind.Separator, ParentId = group.Id });
        editor.Move(live[2], "", live[1].Id);
        editor.Update(live[2], live[2] with { Name = "Launch" }, "Rename");
        Check(MenuTarget.HasCommands(Rows(), group) && Rows().First().Id == group.Id &&
            Rows()[1].Name == "Launch", "submenu order and alias");
        editor.Remove(Rows().Single(i => i.Id == live[0].Id));
        Check(!MenuTarget.HasCommands(Rows(), group), "all children hidden");
        editor.Undo();
        editor.SetNative(nested, sub);
        editor.Remove(sub[0]);
        editor.Apply();
        Check(!store.ReadLayout().Contains("Private") && !store.History().Single().Label.Contains("Private") &&
            NativeLayout.Merge(editor.Applied, nested, sub)[0].Hidden &&
            !NativeLayout.Merge(editor.Applied, send, Commands(send))[0].Hidden, "isolated durable overlays");
        Check(MenuTarget.PopupItems(editor.Applied, Scene.Folder, []).SequenceEqual(editor.Applied.Entries(Folder)) &&
            !NativeLayout.Merge(editor.Applied, Folder, root).Any(i => i.Branch != ""), "no branch rows at root");

        var bytes = PortableLayout.Export(editor.Applied);
        editor.ImportPortable(PortableLayout.Parse(bytes));
        Check(Rows().First().Id != group.Id && Rows().First().Id == Rows().Single(i => i.Id == live[0].Id).ParentId &&
            PortableLayout.Export(editor.Current.Layout).SequenceEqual(bytes), "branch and group backup round trip");
        void Reject(Action<JsonNode> mutate)
        {
            var data = JsonNode.Parse(bytes)!;
            mutate(data);
            try { PortableLayout.Parse(JsonSerializer.SerializeToUtf8Bytes(data)); throw new Exception("unsafe branch"); }
            catch (InvalidDataException) { }
        }
        Reject(d => d["items"]![1]!["branch"] = "not-a-hash");
        Reject(d => d["items"]![2]!["parent"] = 0);
        Reject(d => d["nativeRules"]!.AsArray().Single(r => r!["parent"] != null)!["branch"] = send.Branch);
        Reject(d => d["nativeOrder"]![0]!["branch"] = send.Branch);
        editor.Discard();
        editor.RestoreNative(zip);
        Check(!editor.CanRestoreNative(zip) && editor.CanRestoreNative(nested) && editor.CanRestoreNative(Folder) &&
            Rows().SequenceEqual(live), "reset one submenu independently");
        editor.Undo();
        editor.RestoreNative(Folder);
        Check(!editor.CanRestoreNative(Folder) && editor.Current.Layout.Items.Single().Id == outside.Id,
            "root reset clears nested groups but preserves ordinary groups");
        editor.Apply();
        store.Undo(store.History().First().Id);
        editor.Reload();
        Check(Rows()[1].Name == "Launch" && editor.CanRestoreNative(nested), "undo root reset from history");

        var archive = Pdf with { Extension = ".tar.gz" };
        var branch = archive with { Branch = Commands(archive)[1].Id };
        editor.Add(group with { Id = "empty", Scene = archive.Scene, Extension = archive.Extension, Branch = branch.Branch });
        Check(editor.CanRestoreNative(archive) && NativeLayout.PopupScope(editor.Current.Layout, Scene.File,
            ["test.TAR.GZ"]) == archive, "branch-only overrides select the root of the right file type");
        editor.SetInheritNative(false);
        Check(NativeLayout.Merge(editor.Current.Layout, branch, []).Length == 0 &&
            MenuTarget.PopupItems(editor.Current.Layout, Scene.File, ["test.tar.gz"]).Length == 0,
            "custom-only mode excludes branch groups");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException($"Native layout: {message}");
    }

    private sealed class NoRegistry : ITransactionRegistry
    {
        public RegistrySnapshot Read(string path, string name) => throw new InvalidOperationException();
        public bool KeyExists(string path) => throw new InvalidOperationException();
        public void Write(string path, string name, RegistrySnapshot value) => throw new InvalidOperationException();
        public void PruneEmptyKey(string path) => throw new InvalidOperationException();
    }
}
