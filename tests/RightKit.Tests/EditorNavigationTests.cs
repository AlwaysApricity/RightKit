using RightKit.Core;

namespace RightKit.Tests;

internal static class EditorNavigationTests
{
    internal static void Run()
    {
        InspectorGestures();
        var independent = new EditorNavigation();
        independent.Open(Scene.Folder, Surface.RightKit);
        independent.Open(Scene.SendTo);
        independent.LeaveIndependentMenu();
        independent.Open(Scene.Folder);
        Check(independent.Source == Surface.Classic, "closing the independent menu clears a masked preference");
        independent.Open(Scene.File, Surface.Modern);
        independent.LeaveIndependentMenu();
        Check(independent.Source == Surface.Modern, "keep the native surface the user chose");
        var nav = new EditorNavigation();
        Check(!nav.SelectSidebar(Scene.Folder) && nav.Source == Surface.Classic, "repeat current folder");
        foreach (var scene in new[] { Scene.File, Scene.Extension, Scene.Multi, Scene.Mixed })
        {
            nav.Open(scene, Surface.Modern);
            Check(nav.FileScene && nav.SidebarScene == Scene.File, $"Files highlight for {scene}");
            // Tool pages leave the editor scope intact. Returning to it is not a scene change.
            Check(!nav.SelectSidebar(Scene.File) && nav.Current == scene, $"reselect {scene}");
            Check(nav.SelectSidebar(Scene.Drive) && nav.SelectSidebar(Scene.File) &&
                nav.Current == scene && nav.Source == Surface.Modern, $"restore {scene}");
        }

        nav.Open(Scene.File, Surface.RightKit);
        Check(nav.Current == Scene.File && nav.Source == Surface.RightKit, "explicit jump from mixed to all files");
        foreach (var source in new[] { Surface.Modern, Surface.RightKit })
        {
            nav.Open(Scene.Extension, source);
            foreach (var submenu in new[] { Scene.New, Scene.SendTo, Scene.OpenWith })
            {
                Check(nav.SelectSidebar(submenu) && nav.Submenu && nav.Source == Surface.Classic,
                    $"{submenu} temporarily uses Classic");
                nav.Open(submenu, Surface.Classic);
                Check(nav.SelectSidebar(Scene.File) && nav.Current == Scene.Extension && nav.Source == source,
                    $"restore {source} after {submenu} search result");
            }
            foreach (var scene in new[] { Scene.Computer, Scene.RecycleBin })
            {
                var expected = source == Surface.Modern ? Surface.Classic : source;
                Check(nav.SelectSidebar(scene) && !nav.Submenu && nav.Source == expected, $"{source} on {scene}");
                Check(nav.SelectSidebar(Scene.Folder) && nav.Source == source, $"restore {source} after {scene}");
            }
        }

        var md = new Scope(Scene.OpenWith, Surface.Classic, ".md");
        var txt = md with { Extension = ".txt" };
        var typed = md with { Scene = Scene.Extension };
        nav.RememberOffset(md, 72.5);
        nav.RememberOffset(typed, 120);
        Check(nav.Offset(md with { Extension = ".MD" }) == 72.5 && nav.Offset(txt) == 0, "Open with file type");
        Check(nav.Offset(typed with { Surface = Surface.Modern }) == 0, "independent surfaces");
        nav.RememberOffset(txt, 36);
        Check(nav.Offset(md) == 0 && nav.Offset(txt) == 36 && nav.Offset(typed) == 120,
            "only the last file type per scene and surface retains its position");

        MenuEntry group = new() { Id = "dev", Name = "Development", Kind = EntryKind.Group };
        MenuEntry gui = new() { Id = "gui", Name = "Git GUI", ParentId = group.Id, Kind = EntryKind.Custom };
        MenuEntry bash = new() { Id = "bash", Name = "Git Bash" };
        MenuEntry[] rows = [group, gui, bash];
        var local = new EditorView([bash with { Surface = Surface.Modern },
            gui with { Surface = Surface.Modern, Name = "WinRAR", ParentId = "" }], "Win", false, bash.Id, null);
        Check(local.Visible.Single().Name == "WinRAR" && local.Selection == null,
            "a local query must not match the shared Win 11 surface label");
        var view = new EditorView(rows, "Bash", false, gui.Id, group.Id);
        Check(view.Visible.SequenceEqual([bash]) && view.Selection == null && view.Group == null,
            "filtering out a selected command clears both the inspector and the add destination");
        view = new(rows, "Git", false, gui.Id, group.Id);
        Check(view.Selection == gui && view.Group == null, "search shows a matching child in the flat list");
        view = new(rows, "", false, gui.Id, null);
        Check(view.Selection == gui && view.Group == group, "clear filter returns to the matching child");
        view = new(rows, "", false, group.Id, group.Id);
        Check(view.Selection == group && view.Group == group, "an explicitly opened group stays open");
        view = new([group, gui with { ParentId = "" }], "", false, gui.Id, group.Id);
        Check(view.Selection?.Id == gui.Id && view.Group == null, "undo a move back to the top level");
        rows[0] = group with { Hidden = true };
        view = new(rows, "GUI", false, gui.Id, group.Id);
        Check(view.HiddenMatches == 1 && view.Visible.Count == 0 && view.Selection == null, "hidden parent");
        view = new(rows, "GUI", true, null, null);
        Check(view.HiddenMatches == 0 && view.Visible.Single() == gui && !gui.Hidden, "show hidden keeps the child flag");
        view = new(rows, "missing", false, null, null);
        Check(view.Visible.Count == 0 && view.HiddenMatches == 0, "no match differs from a hidden match");
        view = new([bash with { Hidden = true }], "", false, bash.Id, null);
        Check(view.Selection == null && view.HiddenMatches == 1, "hiding a command dismisses its inspector");
    }

    private static void InspectorGestures()
    {
        var size = new InspectorSizing(narrow: false, twoMenus: false);
        var small = new InspectorSizing(narrow: true, twoMenus: false);
        var group = new InspectorSizing(narrow: false, twoMenus: true);
        Check(size.Fit(0, 960) == 350 && small.Fit(0, 720) == 300, "responsive width");
        Check(small.Fit(442, 480) == 240 && size.Fit(442, 960) == 442, "small windows only limit the displayed width");
        Check(group.Fit(640, 880) == 420 && size.Fit(900, 1300) == 640, "keep parent and child visible");
        size.Begin(350);
        Check(size.Drag(1) == 350 && size.Drag(92.2) == 442 && size.Finish(442) == 442, "drag and release");
        size.Begin(442);
        Check(size.Fit(size.Drag(-442)!.Value, 960) == 260, "overshooting never resets the width");
        size.Cancel();
        Check(size.Finish(260) == null, "cancel does not persist");
        size.Begin(442);
        Check(size.Finish(442, reset: true) == 0 && size.Drag(0) == null && size.Finish(350) == null,
            "release after a double click cannot overwrite automatic sizing");
        size.Begin(350);
        size.Begin(354);
        Check(size.Finish(350) == null, "repeated key presses with no net change keep the default");
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("Editor navigation: " + description);
    }
}
