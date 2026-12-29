using RightKit.Core;

namespace RightKit.Tests;

internal static class EditorNavigationTests
{
    internal static void Run()
    {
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
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("Editor navigation: " + description);
    }
}
