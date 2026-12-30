using RightKit.Core;

namespace RightKit.Tests;

internal static class VisualStudioMenuTests
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    internal static MenuEntry Package() => new()
    {
        Name = "Visual Studio Code", Source = VSCodeMenu.Family, Clsid = VSCodeMenu.Clsid,
        Id = "packaged:" + VSCodeMenu.Clsid, Kind = EntryKind.Packaged, Surface = Surface.Modern,
        Caps = Capability.Block, Scene = Scene.Desktop, Locations = ["Desktop", "Background", "Folder"]
    };

    public static void Run()
    {
        var root = @"Directory\Background";
        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86);
        var folder = Path.Combine(common, @"Microsoft Shared\MSEnv");
        var launcher = $"\"{folder}\\VSLauncher.exe\" \"%V\" source:ExplorerBackground";
        var resource = $@"@{folder}\2052\VSLauncherUI.dll,-1002";
        Check(ClassicMenus.IsVisualStudioVerb(root, "AnyCode", launcher, resource), "VS desktop registration");
        Check(ClassicMenus.IsVisualStudioVerb("Directory", "AnyCode",
            $"\"{folder}\\VSLauncher.exe\" \"%1\" source:Explorer", resource), "VS folder registration");
        Check(!ClassicMenus.IsVisualStudioVerb(root, "AnyCode", launcher + " /custom", resource) &&
            !ClassicMenus.IsVisualStudioVerb(root, "Other", launcher, resource) &&
            !ClassicMenus.IsVisualStudioVerb(root, "AnyCode", launcher, resource.Replace("2052", @"..\2052")) &&
            !ClassicMenus.IsVisualStudioVerb(root, "AnyCode", launcher, resource.Replace("1002", "1010")) &&
            ClassicMenus.Resolve(resource, "fallback") == "fallback", "no general third-party MUI loading");
        Check(ClassicMenus.VerbCaption(root, "AnyCode", launcher, resource, "My && tools") == ("My & tools", ""),
            "keep user label");
        var vs = new MenuEntry
        {
            Id = @"classic:Directory\Background\shell\AnyCode", Scene = Scene.Desktop,
            Name = "使用 Visual Studio 打开", ShellCaption = "使用 Visual Studio 打开(V)", Command = launcher
        };
        Check(ProviderNames.Title(vs, new Language("en")) == vs.ShellCaption &&
            MenuSearch.Match("使用 Visual Studio 打开（V）")(vs) && MenuSearch.Match("AnyCode")(vs),
            "native caption, accelerator and registry alias");

        var app = Package();
        var title = new RegistrySnapshot("通过 Code 打开", Expand: true);
        var code = VSCodeMenu.WithTitle(app, title);
        var rows = new List<MenuEntry> { vs };
        VSCodeMenu.Include(rows, code);
        VSCodeMenu.Include(rows, code);
        Check(rows.SequenceEqual([code with { Surface = Surface.Classic }, vs]) &&
            code.Name == title.Value && code.Can(Capability.Rename | Capability.Block), "one classic command");
        foreach (var term in new[] { "VSCode", "VS Code", "通过 Code 打开", "Visual Studio Code" })
        {
            var match = MenuSearch.Find([rows[0], code], term).Single();
            Check(match.Entries.Count == 2 && match.AffectedEntries.Count == 2, "shared switch " + term);
        }
        foreach (var bad in new[] { app with { Source = "Other" }, app with { Clsid = "" },
            app with { Id = "classic:other" }, app with { Kind = EntryKind.Handler } })
            Check(VSCodeMenu.WithTitle(bad, title) == bad, "ignore lookalikes");
        Check(VSCodeMenu.WithTitle(app, null) == app &&
            VSCodeMenu.WithTitle(app, new("%TEMP%", Expand: true)) == app &&
            VSCodeMenu.WithTitle(app, new("1", DWord: true)) == app, "skip unsupported title registrations");
        var disabled = app with { Caps = Capability.None, Hidden = true, ExternalDisabled = true };
        Check(VSCodeMenu.WithTitle(disabled, title) is { Caps: Capability.None, Hidden: true, ExternalDisabled: true },
            "other managers retain ownership");
        foreach (var tag in Language.Tags)
            Check(new Language(tag).Strings["VSCodeShared"].Contains("VS Code"), "shared note " + tag);

        // Exercise real registrations when available. Only stage a draft.
        var desktop = ClassicMenus.Scan(Scene.Desktop, "");
        foreach (var item in desktop.Where(e => e.ShellCaption.Length > 0 && e.Can(Capability.Rename)))
            ClassicMenus.Verify(new(item, item with { Name = "Test" }), false);
        if (desktop.FirstOrDefault(e => VSCodeMenu.IsCommand(e) && e.Can(Capability.Rename)) is not { } classic) return;
        var modern = ModernMenus.Scan(Scene.Desktop, "").Single(VSCodeMenu.IsCommand);
        Check(classic == (modern with { Surface = Surface.Classic, Locations = classic.Locations }),
            "both surfaces have the same live registration");
        var editor = new Editor(new TransactionStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
        var renamed = classic.Name + " QA";
        if (renamed.Length > 256) return;
        editor.Update(classic, classic with { Name = renamed }, "Edit");
        var preview = editor.Preview(modern);
        Check(preview.Name == renamed && editor.Current.Writes.Count == 1, "cross-surface rename");
        editor.Update(preview, preview with { Hidden = !preview.Hidden }, "Block");
        Check(editor.Preview(classic).Hidden != classic.Hidden && editor.Preview(classic).Name == renamed &&
            editor.Current.Writes.Count == 2, "merge shared title and visibility changes");
        ClassicMenus.Verify(editor.Current.Changes.Values.Single(), false);
        editor.Undo();
        editor.Undo();
        Check(!editor.Dirty && editor.Preview(modern) == modern, "undo both previews");
    }
}
