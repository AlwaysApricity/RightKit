using RightKit.Core;

namespace RightKit.Tests;

// Exercise the same composition code used by a live popup, without opening a
// window, invoking a Shell verb, or requiring particular extensions to be installed.
internal static class InheritedMenuTests
{
    public static void Run()
    {
        foreach (var tag in Language.Tags)
        {
            var language = new Language(tag);
            NativeNode[] verbs = [new(1, "Open", "open"), new(2, "New window", "OpenNewWindow")];
            var folder = InheritedMenu.WithViewCommands(Scene.Folder, verbs, language);
            Check(folder.Count(n => n.Verb.Equals("opennewwindow", StringComparison.OrdinalIgnoreCase)) == 1 &&
                folder.Contains(verbs[1]), "keep a handler's own new-window command");
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
                Check(folder[1].Token == InheritedMenu.TabToken && folder[1].Name == language["OpenFolderTab"],
                    "localized tab action follows open");
            Check(InheritedMenu.WithViewCommands(Scene.Folder, verbs, language, false)
                .All(n => n.Token != InheritedMenu.TabToken), "no synthetic tab command on the desktop");
            Check(InheritedMenu.WithViewCommands(Scene.Folder, folder, language).SequenceEqual(folder),
                "no duplicate view commands after recomposition");
            var fileActions = InheritedMenu.WithViewCommands(Scene.File, [verbs[0]], language);
            Check(fileActions.Length == 2 && fileActions[1].Verb == "rename", "folder actions excluded from files");
        }

        var pdf = new Scope(Scene.Extension, Surface.RightKit, ".pdf");
        string[] paths = [@"D:\Documents\Test.PDF"];
        NativeNode[] root =
        [
            new(1, "Open", "open"), new(2, "", "", Separator: true),
            new(3, "Send to", "sendto", Submenu: true), new(4, "Tools", "tools", Submenu: true)
        ];
        var plain = InheritedMenu.Compose(new(), Scene.File, paths, root);
        Check(plain.Rows.Select(i => i.Kind).SequenceEqual(
            [EntryKind.Native, EntryKind.Separator, EntryKind.Native, EntryKind.Native]),
            "unmodified neighbours retain their separator");

        var top = InheritedMenu.Describe(pdf, root, out _);
        var branch = pdf with { Branch = top[1].Id };
        var sibling = pdf with { Branch = top[2].Id };
        NativeNode[] children =
        [
            new(5, "Desktop", "desktop"), new(6, "Archive", "zip"),
            new(7, "More", "more", Submenu: true)
        ];
        var inner = InheritedMenu.Describe(branch, children, out _);
        var group = new MenuEntry
        {
            Id = "group", Name = "Favorites", Kind = EntryKind.Group, Surface = Surface.RightKit,
            Scene = pdf.Scene, Extension = pdf.Extension, Branch = branch.Branch
        };
        MenuEntry App(string id, string extension) => group with
        {
            Id = id, Name = id, Kind = EntryKind.Custom, Branch = "",
            Scene = extension == "" ? Scene.File : Scene.Extension, Extension = extension
        };
        var layout = new Layout
        {
            Items = [group, App("PDF app", ".pdf"), App("Text app", ".txt"), App("All files", "")],
            NativeRules =
            [
                new(pdf, top[0].Id, "", true, ""),
                new(pdf, top[1].Id, "Destinations", false, ""),
                new(branch, inner[0].Id, "", true, ""),
                new(branch, inner[1].Id, "Compress", false, group.Id),
                new(branch, inner[2].Id, "Advanced", false, "")
            ],
            NativeOrder = [new(branch, [inner[2].Id, group.Id, inner[0].Id, inner[1].Id])]
        };
        var file = InheritedMenu.Compose(layout, Scene.File, paths, root);
        Check(file.Scope == pdf && file.Rows.Select(i => i.Name)
            .SequenceEqual(["Destinations", "Tools", "PDF app", "All files"]),
            "hide, alias, remove orphan separator and merge matching file shortcuts");
        Check(file.Nodes[file.Rows[0].Id] == root[2], "renamed submenu retains the Shell binding");
        var text = InheritedMenu.Compose(layout, Scene.File, ["other.txt"], root);
        Check(text.Scope.Scene == Scene.File && text.Rows.Any(i => i.Name == "Open") &&
            text.Rows.Where(i => i.Kind == EntryKind.Custom).Select(i => i.Name).SequenceEqual(["Text app", "All files"]),
            "no PDF aliases, hidden items, shortcuts or submenu groups in TXT");

        // The next expansion can return different command offsets and order.
        NativeNode[] fresh =
        [
            children[1] with { Token = 81, Name = "圧縮" },
            children[0] with { Token = 82 }, children[2] with { Token = 83 }
        ];
        var menu = InheritedMenu.ComposeBranch(layout, branch, fresh, paths);
        Check(menu.Rows.Select(i => i.Name).SequenceEqual(["Advanced", "Favorites", "Compress"]) &&
            menu.Rows.All(i => Scope.Of(i) == branch) && MenuTarget.HasCommands(menu.Rows, group),
            "branch order, hidden children, group and alias");
        Check(menu.Rows[2].ParentId == group.Id && menu.Nodes[menu.Rows[2].Id].Token == 81 &&
            menu.Nodes[menu.Rows[0].Id] == fresh[2], "grouped commands use fresh offsets");
        var other = InheritedMenu.ComposeBranch(layout, sibling, fresh, paths);
        Check(other.Rows.Select(i => i.Name).SequenceEqual(fresh.Select(n => n.Name)),
            "sibling submenu with identical verbs is unaffected");
        var hideGroup = layout with { Items = [group with { Hidden = true }] };
        var filtered = InheritedMenu.ComposeBranch(hideGroup, branch, fresh, paths);
        Check(filtered.Rows.Single().Name == "Advanced", "hidden branch group hides its entire contents");
        var allHidden = hideGroup with
        {
            NativeRules = [.. layout.NativeRules.Select(rule => rule with { Hidden = true })]
        };
        var empty = InheritedMenu.ComposeBranch(allHidden, branch, fresh, paths);
        Check(empty.Rows.Length == 0 && empty.Nodes.Count == fresh.Length,
            "all hidden, retain bindings for the edit and restore path");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException($"Popup composition: {message}");
    }
}
