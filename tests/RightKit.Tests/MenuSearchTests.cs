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
        var packaged = block with
        {
            Id = "packaged:abc", Surface = Surface.Modern, Name = "Package", Kind = EntryKind.Packaged,
            Scene = Scene.Extension, Extension = ".psd"
        };
        MenuEntry[] data = [mixed, first, other, shortcut, block, packaged,
            shortcut with { Kind = EntryKind.Separator, Id = "separator" }];
        var found = MenuSearch.Find(data, "");
        Check(found.Length == 4 && found.Sum(m => m.Entries.Count) == 6, "identity, not caption");
        var code = MenuSearch.Find(data, "  打开   DIRECTORY  Code.EXE ").Single();
        Check(code.Entries.SequenceEqual([first, mixed]), "group and prefer editable occurrence");
        var locked = MenuSearch.Find(data, "code", filter: MenuFilter.ReadOnly).Single();
        Check(locked.Entries.Single() == mixed && locked.AffectedEntries.SequenceEqual([mixed, first]),
            "read-only results retain impact without borrowing permissions or including same-name commands");
        Check(MenuSearch.Find(data, "捷徑 profile app.exe").Single().Entries.Single().ParentId == "tools", "jump to parent");
        Check(MenuSearch.Find(data, "Code", filter: MenuFilter.Hidden).Single().Entries.Single() == other, "hidden");
        Check(MenuSearch.Find(data, "c24a06b2").Single().Entries.Count == 2, "one CLSID switch");
        Check(MenuSearch.Find(data, "App package").Length == 0, "no cross-occurrence matches");
        var package = MenuSearch.Find(data, "Package").Single();
        Check(package.Entries.Single() == packaged && package.AffectedEntries.SequenceEqual([block, packaged]),
            "package search also reports the shared classic folder switch");
        var language = new Language("en");
        Check(package.DescribeLocations(language).Contains(".psd") &&
            package.DescribeLocations(language).Contains(language["Folder"]), "show both type-specific and folder impact");
        var allFiles = first with { Scene = Scene.File, Locations = ["File", "Extension", "Multi"] };
        var byType = allFiles with { Scene = Scene.Extension, Extension = ".md" };
        var wildcard = MenuSearch.Find([allFiles, byType], ".md").Single().DescribeLocations(language);
        Check(!wildcard.Contains(".md") && wildcard.Split(language["Extension"]).Length == 2,
            "wildcard and typed occurrences show one broad extension location");
        int visits = 0;
        var modern = MenuSearch.Find(data.Select(entry => { visits++; return entry; }), "", Surface.Modern).Single();
        Check(visits == data.Length, "scan inventory once");
        Check(modern.Entries.Single() == packaged && modern.AffectedEntries.SequenceEqual([block, packaged]),
            "surface filters matches but not shared switch impact");
        var classic = MenuSearch.Find(data, "c24a06b2", Surface.Classic).Single();
        Check(classic.Entries.Single() == block && classic.AffectedEntries.SequenceEqual([block, packaged]),
            "classic search reports later occurrences in the modern .psd menu");
        Check(MenuSearch.Find(data, "", filter: MenuFilter.Visible).Sum(m => m.Entries.Count) == 3, "visible");
        Check(MenuSearch.Find(data, "", filter: MenuFilter.Editable).Sum(m => m.Entries.Count) == 5, "editable");

        var readOnlyPackage = packaged with { Caps = Capability.None, Clsid = Guid.Parse(block.Clsid).ToString("D") };
        var staticVerb = first with { Clsid = block.Clsid };
        MenuEntry[] shared = [block, readOnlyPackage, staticVerb];
        var mixedAccess = MenuSearch.Find(shared, "");
        Check(mixedAccess.Length == 3 && mixedAccess.All(hit => hit.Entries.Count == 1),
            "shared CLSID impact never merges distinct editor identities");
        var editableHandler = MenuSearch.Find(shared, "App", filter: MenuFilter.Editable).Single();
        Check(editableHandler.Entries.Single() == block && editableHandler.AffectedEntries.SequenceEqual([block, readOnlyPackage]),
            "blocking a handler affects the read-only packaged command with the same normalized CLSID");
        var lockedPackage = MenuSearch.Find(shared, "", filter: MenuFilter.ReadOnly).Single();
        Check(lockedPackage.Identity == readOnlyPackage.Id && lockedPackage.Entries.Single() == readOnlyPackage &&
            lockedPackage.AffectedEntries.SequenceEqual([block, readOnlyPackage]), "shared package retains read-only identity");
        Check(mixedAccess.Single(hit => hit.Identity == staticVerb.Id).AffectedEntries.Single() == staticVerb,
            "static ExplorerCommandHandler is independent of the extension switch");
        foreach (var invalid in new[] { "", "not-a-guid", Guid.Empty.ToString("B") })
        {
            var invalidHandler = block with { Caps = Capability.None, Clsid = invalid };
            var invalidPackage = readOnlyPackage with { Clsid = invalid };
            var separate = MenuSearch.Find([invalidHandler, invalidPackage], "");
            Check(separate.Length == 2 && separate.All(hit => hit.AffectedEntries.Single() == hit.Entries.Single()),
                "invalid CLSIDs must not imply a shared switch");
        }

        var tools = shortcut with { Id = "tools", Name = "Tools", ParentId = "", Kind = EntryKind.Group, Hidden = true };
        var disabled = shortcut with { Id = "disabled", Name = "Disabled", Hidden = true };
        MenuEntry[] grouped = [shortcut, disabled, tools];
        Check(MenuSearch.HiddenGroups(grouped).SetEquals(["tools"]), "only hidden groups supply inherited visibility");
        Check(MenuSearch.Find(grouped, "捷徑", filter: MenuFilter.Visible).Length == 0, "hidden parent after child");
        var child = MenuSearch.Find(grouped, "捷徑", filter: MenuFilter.Hidden).Single().Entries.Single();
        Check(child == shortcut && !child.Hidden, "inherited visibility leaves the child and permissions unchanged");
        Check(MenuSearch.Find(grouped, "捷徑", filter: MenuFilter.Editable).Single().Entries.Single() == shortcut,
            "child remains editable in a hidden group");
        grouped[2] = tools with { Hidden = false };
        Check(MenuSearch.Find(grouped, "", filter: MenuFilter.Hidden).Single().Entries.Single() == disabled,
            "restoring a group preserves individually hidden children");
        Check(MenuSearch.Find(grouped, "捷徑", filter: MenuFilter.Visible).Single().Entries.Single() == shortcut,
            "restoring a group reveals its other children");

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
