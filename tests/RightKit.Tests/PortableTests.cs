using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RightKit.Core;

namespace RightKit.Tests;

internal static class PortableTests
{
    public static void Run()
    {
        var group = new MenuEntry
        {
            Id = "group", Name = "开发工具", Kind = EntryKind.Group, Scene = Scene.Extension,
            Extension = ".cs", Surface = Surface.RightKit
        };
        var command = group with
        {
            Id = "tool", ParentId = group.Id, Kind = EntryKind.Custom, Name = "Editor", Hidden = true,
            Program = Environment.ProcessPath!, Arguments = "--cd={path}", Icon = Environment.ProcessPath! + ",0",
            WorkingDirectory = Path.GetDirectoryName(Environment.ProcessPath!)!,
            Source = "source-private", OriginId = "origin-private", Command = "command-private", Caps = Capability.Block
        };
        var divider = group with { Id = "divider", Name = "–", Kind = EntryKind.Separator, ParentId = group.Id };
        var classic = group with { Id = "classic", Name = "classic-private", Surface = Surface.Classic };
        var source = new Layout
        {
            Items = [command, divider, group, classic], Launcher = "launcher-private",
            Style = new(2, 3, 20, 9, 5, MenuLook.LiquidGlass, Width: 520, FontSize: 22, IconSize: 14,
                ShowIcons: false, RowRadius: 20, Padding: 4, Bold: true, ShowDividers: false,
                AccentHex: "00abCd", TintHex: "EADB00", Glass: true, BorderWidth: 0,
                MaxHeight: 1200, RowSpacing: 16)
        };
        var bytes = PortableLayout.Export(source);
        Check(!Encoding.UTF8.GetString(bytes).Contains("-private"));
        var backup = PortableLayout.Parse(bytes);
        Check(backup.Items.Count == 3 && backup.Style == source.Style);
        Check(PortableLayout.Parse("""
            {"format":"RightKit.Menu","version":1,"items":[],"style":{"look":"Windows11",
            "theme":2,"color":3,"radius":20,"gap":9,"transparency":5}}
            """u8).Style == new Appearance(2, 3, 20, 9, 5, MenuLook.Windows11));
        foreach (var preset in Enum.GetValues<MenuLook>())
        {
            var style = source.Style with { Look = preset };
            Check(PortableLayout.Parse(PortableLayout.Export(new() { Style = style })).Style == style);
        }
        var item = backup.Items[0];
        Check(item.Hidden && item.Program == command.Program && item.Arguments == command.Arguments &&
            item.Icon == command.Icon && item.WorkingDirectory == command.WorkingDirectory);
        Check(!item.Can(Capability.Block) && item.Can(Capability.Edit) && item.OriginId == "" && item.Command == "");
        Check(item.ParentId != group.Id && item.ParentId == backup.Items[2].Id &&
            backup.Items[1].ParentId == item.ParentId && backup.Items[2].Name == group.Name);

        Reject(data => data["version"] = 2);
        Reject(data => data["launcher"] = "fake.exe");
        Reject(data => data["style"]!["radius"] = 33);
        Reject(data => data["style"]!["look"] = "1");
        foreach (var (field, low, high) in new[]
        {
            ("width", 240, 520), ("fontSize", 12, 22), ("iconSize", 14, 28), ("rowRadius", -1, 20),
            ("padding", 4, 18), ("borderWidth", 0, 3), ("rowSpacing", 0, 16)
        })
        {
            Reject(data => data["style"]![field] = low - 1);
            Reject(data => data["style"]![field] = high + 1);
        }
        foreach (int value in new[] { -1, 1, 159, 1201 }) Reject(data => data["style"]!["maxHeight"] = value);
        foreach (int value in new[] { 0, 160, 1200 })
        {
            var style = new Appearance(MaxHeight: value, Gap: 1, RowSpacing: 10);
            Check(PortableLayout.Parse(PortableLayout.Export(new() { Style = style })).Style == style);
        }
        foreach (string field in new[] { "showIcons", "bold", "showDividers", "glass" })
            Reject(data => data["style"]![field] = "true");
        foreach (string field in new[] { "accentHex", "tintHex" })
            foreach (string? invalid in new[] { null, "#AABBCC", "AABB", "12345X", "１23456", "12345678" })
                Reject(data => data["style"]![field] = invalid);
        Reject(data => data["items"]![1] = null);
        Reject(data => data["items"]![0]!["source"] = "HKCU");
        Reject(data => data["items"]![0]!["surface"] = "Classic");
        Reject(data => data["items"]![0]!["name"] = "Safe\u202Etxt");
        Reject(data => data["items"]![0]!["kind"] = "Handler");
        Reject(data => data["items"]![0]!["parent"] = 1);
        Reject(data => data["items"]![0]!["parent"] = -1);
        Reject(data => data["items"]![0]!["extension"] = ".txt");
        Reject(data => data["items"]![0]!["arguments"] = "--unsupported={path}");
        Reject(data => data["items"]![0]!["arguments"] = "{invalid}");
        Reject(data => data["items"]![0]!["program"] = @"\\server\share\app.exe");
        Reject(data => data["items"]![0]!["icon"] = @"\\server\share\img.ico");
        Reject(data => data["items"]![1]!["arguments"] = "{paths}");
        Reject(data => data["items"]![2]!["parent"] = 2);
        Reject(data => data["items"]![2]!["program"] = Environment.ProcessPath);
        Reject(data => { foreach (var row in data["items"]!.AsArray()) { row!["scene"] = "Mixed"; row["extension"] = ""; } });
        Invalid(new byte[1_048_577]);
        Invalid(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Insert(1, "\"version\":1,")));
        var mixed = command with { ParentId = "", Scene = Scene.Mixed, Extension = "", Arguments = "{paths}" };
        Check(PortableLayout.Parse(PortableLayout.Export(new() { Items = [mixed] })).Items.Single().Scene == Scene.Mixed);

        var temp = Directory.CreateTempSubdirectory("RightKit-portable-");
        try
        {
            var initial = new Layout { Launcher = "keep", Items = [classic, group] };
            var json = JsonSerializer.Serialize(initial);
            File.WriteAllText(Path.Combine(temp.FullName, "layout.json"), json);
            var path = Path.Combine(temp.FullName, "backup.json");
            File.WriteAllBytes(path, bytes);
            var store = new TransactionStore(temp.FullName, new NoRegistry());
            var editor = new Editor(store);
            editor.ImportPortable(PortableLayout.Read(path));
            Check(editor.RequiresReview && !editor.CanQuickApply && editor.Current.Writes.Count == 0 && store.ReadLayout() == json);
            Check(editor.Current.Layout.Launcher == "keep" && editor.Current.Layout.Items[0].Id == classic.Id);
            Check(PortableLayout.Export(editor.Current.Layout).SequenceEqual(bytes));
            editor.Undo();
            Check(!editor.RequiresReview && !editor.Dirty);
            editor.Redo();
            editor.SetStyle(new());
            Check(editor.RequiresReview);
            editor.Undo();
            editor.Apply();
            Check(!editor.RequiresReview && editor.Applied.Items.Count == 4);
            store.Undo(store.History().Single().Id);
            Check(store.ReadLayout() == json);
            editor.Reload();
            editor.ImportPortable(PortableLayout.Parse(PortableLayout.Export(new())));
            Check(editor.Current.Layout.Items.Single().Id == classic.Id);
        }
        finally { temp.Delete(true); }

        void Reject(Action<JsonNode> mutate)
        {
            var data = JsonNode.Parse(bytes)!;
            mutate(data);
            Invalid(JsonSerializer.SerializeToUtf8Bytes(data));
        }
    }

    private static void Invalid(byte[] bytes)
    {
        try { PortableLayout.Parse(bytes); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid portable layout accepted");
    }

    private static void Check(bool valid)
    {
        if (!valid) throw new InvalidOperationException("Portable menu invariant failed");
    }

    private sealed class NoRegistry : ITransactionRegistry
    {
        public RegistrySnapshot Read(string path, string name) => throw new InvalidOperationException();
        public bool KeyExists(string path) => throw new InvalidOperationException();
        public void Write(string path, string name, RegistrySnapshot value) => throw new InvalidOperationException();
        public void PruneEmptyKey(string path) => throw new InvalidOperationException();
    }
}
