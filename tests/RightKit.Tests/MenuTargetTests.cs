using RightKit.Core;

namespace RightKit.Tests;

internal static class MenuTargetTests
{
    public static void Run()
    {
        static MenuEntry Command(string id, string extension = "") => new()
        {
            Id = id, Name = "Same label", Surface = Surface.RightKit, Kind = EntryKind.Custom,
            Scene = extension.Length == 0 ? Scene.File : Scene.Extension, Extension = extension
        };
        var layout = new Layout
        {
            Items = [
                Command("file"), Command("gz1", ".gz"), Command("ARCHIVE"),
                Command("archive", ".tar.gz"), Command("gz2", ".gz"), Command("second", ".TAR.GZ"),
                Command("disabled", ".tar.gz") with { Hidden = true },
                Command("classic", ".db.tar.gz") with { Surface = Surface.Classic },
                Command("static", ".db.tar.gz") with { Kind = EntryKind.Static },
                Command("folder") with { Scene = Scene.Folder },
                Command("multi") with { Scene = Scene.Multi }
            ]
        };
        const string archive = @"C:\not on disk\sample.db.Tar.GZ";
        Check(MenuTarget.PreferredExtension(layout, archive) == ".tar.gz", "longest matching independent rule");
        Check(MenuTarget.PreferredExtension(new(), archive) == ".gz", "fall back to the last extension");
        Check(MenuTarget.PreferredExtension(layout, @"C:\test.tar.gz\README") == "", "ignore dots in folder names");
        Check(MenuTarget.PreferredExtension(layout, "test.not valid") == "", "invalid suffix");
        Check(MenuTarget.PreferredExtension(new() { Items = [Command("hidden", ".tar.gz") with { Hidden = true }] },
            archive) == ".tar.gz", "find hidden rules for recovery");
        var ids = MenuTarget.PopupItems(layout, Scene.File, [archive]).Select(i => i.Id);
        Check(ids.SequenceEqual(["archive", "second", "gz1", "gz2", "file"]),
            "compound suffix before simple suffix before generic, stable and deduplicated by ID");
        Check(MenuTarget.PopupItems(layout, Scene.File, ["nottar.gz"]).Select(i => i.Id)
            .SequenceEqual(["gz1", "gz2", "file", "ARCHIVE"]), "match only whole suffix components");
        Check(MenuTarget.PopupItems(layout, Scene.Folder, [archive]).Single().Id == "folder", "folder ending in .tar.gz");
        Check(MenuTarget.PopupItems(layout, Scene.Multi, [archive, archive]).Single().Id == "multi", "multi selection");
        Check(MenuTarget.PopupItems(layout, Scene.Mixed, [archive, archive]).Length == 0, "mixed selection");
        var emptyGroup = Command("empty", ".tar.gz") with { Kind = EntryKind.Group };
        MenuEntry[] visible = [emptyGroup, Command("basic", ".gz"), Command("all")];
        Check(MenuTarget.PopupExtension(visible) == ".gz", "skip empty groups when editing from a popup");
        Check(MenuTarget.PopupExtension([.. visible, Command("child", ".tar.gz") with { ParentId = emptyGroup.Id }])
            == ".tar.gz", "edit the group that was visible");
        Check(MenuTarget.PopupExtension([emptyGroup, Command("all")]) == "", "no visible type-specific commands");

        foreach (var input in new[] { "  PDF  ", ".Pdf", "Tar.GZ" })
            Expect(MenuTarget.Resolve(input, layout), ClassicMenus.FileType(input), Scene.Extension, Scene.OpenWith, Scene.File);
        foreach (var input in new[] { "", "   ", "..", "a..b", "*.exe", "C:", @"C:relative.md", @"..\file.txt",
            @"\\host\share\x.txt", @"//host/share/x.txt", @"\\?\C:\file", @"\\.\NUL", "NUL", "CON.txt", "Lpt1",
            "COM².prn", @"C:\aux.txt", @"C:\a.txt:stream", @"C:\x|calc", "x\0txt", "\"unterminated" })
            Check(MenuTarget.Resolve(input, layout) == null, "reject invalid, device, relative or network input");
        Check(MenuTarget.FromPaths([], layout) == null, "empty selection");

        var temp = Directory.CreateTempSubdirectory("RightKit-target-");
        try
        {
            var folder = temp.CreateSubdirectory("有 空格.tar.gz").FullName;
            var file = Path.Combine(folder, "备份.TAR.gz");
            var plain = Path.Combine(folder, "README");
            File.WriteAllText(file, "");
            File.WriteAllText(plain, "");
            Expect(MenuTarget.Resolve($"  \"{file}\"  ", layout), ".tar.gz", Scene.Extension, Scene.OpenWith, Scene.File);
            var target = MenuTarget.FromPaths([file], layout)!;
            Check(target.ShellExtension == ".gz" && MenuTarget.Resolve("tar.gz", layout)?.ShellExtension == ".tar.gz",
                "keep shell associations separate from a compound RightKit suffix");
            var nav = new EditorNavigation();
            nav.SetType(target.Extension, target.ShellExtension);
            nav.Open(Scene.Extension, Surface.RightKit);
            Check(nav.Extension == ".tar.gz" && nav.TypeFor(Scene.OpenWith, target) == ".gz", "preview each scope");
            nav.Open(Scene.OpenWith);
            Check(nav.Extension == ".gz", "Open with uses shell extension");
            nav.Open(Scene.Extension, Surface.Classic);
            Check(nav.Extension == ".gz", "classic uses shell extension");
            nav.Open(Scene.Extension, Surface.RightKit);
            Check(nav.Extension == ".tar.gz", "restore layout suffix");
            Expect(MenuTarget.Resolve(plain, layout), "", Scene.File);
            Expect(MenuTarget.Resolve($"\"{folder}\\\"", layout), "", Scene.Folder, Scene.Background);
            Expect(MenuTarget.Resolve(temp.Root.FullName, layout), "", Scene.Drive);
            Expect(MenuTarget.FromPaths([file, plain], layout), "", Scene.Multi);
            int checks = 0;
            Check(MenuTarget.FromPaths([file, plain], layout, () => ++checks >= 2) == null && checks == 2,
                "stop metadata lookups when the popup closes");
            Check(MenuTarget.FromPaths([folder, temp.FullName], layout) == null, "no multi-folder menu");
            Check(MenuTarget.FromPaths([temp.Root.FullName, file], layout) == null, "no drive and file menu");
            Check(MenuTarget.FromPaths([file, file], layout) == null, "duplicate selection");
            Check(MenuTarget.FromPaths(new string[MenuTarget.MaxSelection + 1], layout) == null, "Explorer selection cap");
            Expect(MenuTarget.FromPaths([file, folder], layout), "", Scene.Mixed);
            Check(MenuTarget.Resolve(file + "\\", layout) == null, "file with trailing separator");
            Check(MenuTarget.FromPaths([file, plain + ".missing"], layout) == null, "reject incomplete selection");
            Check(MenuTarget.Resolve($"\"{file}\" --open", layout) == null, "never parse a command line");
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void Expect(MenuTarget? result, string extension, params Scene[] scenes) =>
        Check(result != null && result.Extension == extension && result.Scenes.SequenceEqual(scenes), "unexpected destination");

    private static void Check(bool value, string context)
    {
        if (!value) throw new Exception("Menu target: " + context);
    }
}
