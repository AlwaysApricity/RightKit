using RightKit.Core;

namespace RightKit.Tests;

internal static class MenuSearchTests
{
    public static void Run()
    {
        var scopes = MenuSearch.Scopes(" Tar.GZ ").ToArray();
        Check(scopes.Distinct().Count() == 21 && scopes.Count(s => s.Surface == Surface.Classic) == 13, "scopes");
        Check(scopes.Where(s => s.Extension.Length != 0).SequenceEqual([
            new(Scene.Extension, Surface.Classic, ".tar.gz"), new(Scene.Extension, Surface.Modern, ".tar.gz"),
            new(Scene.OpenWith, Surface.Classic, ".tar.gz")]), "typed views");
        Check(ClassicMenus.FileType("..") == "" && ClassicMenus.FileType(@"..\exe") == "", "reject invalid file types");

        var first = new MenuEntry
        {
            Id = "classic:sourceA", Name = "用 Code 打开", Scene = Scene.Folder, Kind = EntryKind.Static,
            Source = @"HKCU\Software\Classes\Directory", Command = @"""D:\My Tools\Code.exe"" ""%1""", Caps = Capability.Hide
        };
        var other = first with { Id = "classic:sourceB", Name = first.Name, Command = "Other.exe", Hidden = true };
        var mixed = first with { Scene = Scene.Mixed, Caps = Capability.None };
        var shortcut = first with
        {
            Id = "independent", Name = "捷徑", Surface = Surface.RightKit, Kind = EntryKind.Custom,
            Source = "", Command = "", Program = @"D:\Local\App.exe", Arguments = "--profile 開發", ParentId = "tools"
        };
        var block = first with
        {
            Id = "handler:abc", Clsid = "{C24A06B2-FF83-47AA-BE90-0DD371828242}", Kind = EntryKind.Handler,
            Caps = Capability.Block, Name = "App", Command = "", Source = "hkcu", Hidden = true
        };
        var packaged = block with { Id = "packaged:abc", Surface = Surface.Modern, Name = "Package", Kind = EntryKind.Packaged };
        MenuEntry[] data = [mixed, first, other, shortcut, block, packaged,
            shortcut with { Kind = EntryKind.Separator, Id = "separator" }];
        var found = MenuSearch.Find(data, "");
        Check(found.Length == 4 && found.Sum(m => m.Entries.Count) == 6, "identity, not caption");
        var code = MenuSearch.Find(data, "  打开   DIRECTORY  Code.EXE ").Single();
        Check(code.Entries.SequenceEqual([first, mixed]), "group and prefer editable occurrence");
        Check(MenuSearch.Find(data, "code", filter: MenuFilter.ReadOnly).Single().Entries.Single() == mixed, "read-only");
        Check(MenuSearch.Find(data, "捷徑 profile app.exe").Single().Entries.Single().ParentId == "tools", "jump to parent");
        Check(MenuSearch.Find(data, "Code", filter: MenuFilter.Hidden).Single().Entries.Single() == other, "hidden");
        Check(MenuSearch.Find(data, "c24a06b2").Single().Entries.Count == 2, "one CLSID switch");
        Check(MenuSearch.Find(data, "App package").Length == 0, "no cross-occurrence matches");
        Check(MenuSearch.Find(data, "", Surface.Modern).Single().Entries.Single() == packaged, "surface");
        Check(MenuSearch.Find(data, "", filter: MenuFilter.Visible).Sum(m => m.Entries.Count) == 3, "visible");
        Check(MenuSearch.Find(data, "", filter: MenuFilter.Editable).Sum(m => m.Entries.Count) == 5, "editable");

        var inventory = new MenuInventory(scope => scope.Scene == Scene.New ? throw new UnauthorizedAccessException()
            : [first with { Scene = scope.Scene, Surface = scope.Surface }], () => 0, () => { });
        var snapshot = MenuSearch.ReadAsync(inventory, ".md", default).GetAwaiter().GetResult();
        Check(snapshot.Entries.Count == 20 && snapshot.Unavailable.Single().Scene == Scene.New, "partial result");
        try { MenuSearch.ReadAsync(inventory, ".md", new(true)).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { return; }
        throw new Exception("A cancelled search must not render stale results.");
    }

    private static void Check(bool value, string context)
    {
        if (!value) throw new Exception("MenuSearch test: " + context);
    }
}
