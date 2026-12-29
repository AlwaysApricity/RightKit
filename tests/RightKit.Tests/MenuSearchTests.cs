using RightKit.Core;

namespace RightKit.Tests;

internal static class MenuSearchTests
{
    public static void Run()
    {
        ExternalDesktop();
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
        var external = other with { Id = "inactive", ExternalDisabled = true, Caps = Capability.None };
        Check(MenuSearch.Find([first, other, external], "", filter: MenuFilter.ExternalDisabled)
            .Single().Entries.Single() == external, "external filter excludes local edits and hidden items");
        Check(!Editor.CanBatchVisibility(external), "externally disabled entries are never part of a batch");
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
        SearchTerms(first, block, packaged);
        Relevance(first);
        var package = MenuSearch.Find(data, "Package").Single();
        Check(package.Entries.Single() == packaged && package.AffectedEntries.SequenceEqual([block, packaged]),
            "package search also reports the shared classic folder switch");
        var language = new Language("en");
        var baidu = block with { Name = "YunShellExt", Kind = EntryKind.Handler,
            Clsid = "{6D85624F-305A-491D-8848-C1927AA0D790}" };
        Check(MenuSearch.Find([baidu], "百度网盘").Single().Entries.Single() == baidu &&
            ProviderNames.Title(baidu, language).Contains("Baidu Netdisk") &&
            ProviderNames.Title(baidu, new("zh-Hans")).Contains("百度网盘"), "local provider names");
        Check(MenuSearch.Match(".pdf")(packaged with { Kind = EntryKind.Packaged, Locations = [".pdf"] }),
            "match declared file extensions");
        var drive = packaged with { Name = "百度网盘", Source = "BaiduNetdisk.DesktopSyncClient_r5kxaep58dem0",
            Clsid = Guid.NewGuid().ToString("B"), Kind = EntryKind.Packaged };
        Check(MenuSearch.Find([baidu, drive], ProviderNames.RelatedQuery(baidu)).Length == 2,
            "find related classic and packaged switches independently");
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
        var classicCopy = shortcut with { Id = "copy", Surface = Surface.Classic, Name = "Managed", ParentId = "" };
        var branch = shortcut with { Id = "child", Branch = "dynamic" };
        var layout = new Layout { Items = [classicCopy, tools, shortcut, branch] };
        var nativeOnly = MenuSearch.LayoutEntries(layout, includeIndependent: false).ToArray();
        Check(nativeOnly.SequenceEqual([classicCopy]) && MenuSearch.HiddenGroups(nativeOnly).Count == 0,
            "classic managed entries remain searchable without independent menus or their hidden groups");
        Check(MenuSearch.Find([.. nativeOnly, block, packaged], "捷徑").Length == 0 &&
            MenuSearch.Find([.. nativeOnly, block, packaged], "Package").Single().AffectedEntries.SequenceEqual([block, packaged]),
            "native-only search hides independent entries and preserves shared switch impact");
        Check(MenuSearch.LayoutEntries(layout, includeIndependent: true).SequenceEqual([classicCopy, tools, shortcut]) &&
            layout.Items.Count == 4, "re-enabling restores the saved menu without exposing nested dynamic commands");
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

    private static void ExternalDesktop()
    {
        const string image = @"C:\Games\Steam Apps\Coodesker\coodesker-x64.exe";
        var wps = new MenuEntry
        {
            Id = @"classic:DesktopBackground\shell\WPS", Name = "WPS", Scene = Scene.Desktop,
            Kind = EntryKind.Static, Command = "\"C:\\WPS\\wps.exe\" \"" + image + "\"", Caps = Capability.Hide
        };
        List<MenuEntry> rows = [wps];
        Coodesker.IncludeDesktop(rows, @"C:\WPS\wps.exe", false);
        Check(rows.SequenceEqual([wps]) && !Coodesker.IsEntry(wps), "WPS does not identify a desktop provider");
        Check(Coodesker.IsInstallation("Coodesker", "Coodesker") &&
            Coodesker.IsInstallation("酷呆桌面", "www.coodesker.com") &&
            !Coodesker.IsInstallation("Coodesker Helper", "Coodesker") &&
            !Coodesker.IsInstallation("Coodesker", "WPS"), "only known product and publisher pairs");
        const string build = "2.2.2.7";
        static bool Supported(string product, string publisher, string original, string fileVersion, string productVersion)
            => Coodesker.SupportedBuild(product, publisher, original, fileVersion, productVersion);
        Check(Supported("Coodesker", "www.coodesker.com", "coodesker.exe", build, build) &&
            !Supported("WPS", "www.coodesker.com", "coodesker.exe", build, build) &&
            !Supported("Coodesker", "WPS", "coodesker.exe", build, build) &&
            !Supported("Coodesker", "www.coodesker.com", "wps.exe", build, build) &&
            !Supported("Coodesker", "www.coodesker.com", "coodesker.exe", "2.2.2.8", build) &&
            !Supported("Coodesker", "www.coodesker.com", "coodesker.exe", build, "2.2.2.6"),
            "only the verified Coodesker binary metadata enables editing");
        Coodesker.IncludeDesktop(rows, image, true);
        Coodesker.IncludeDesktop(rows, null, true);
        var entry = rows[0];
        Check(rows.Count == 2 && ReferenceEquals(rows[1], wps) && entry.Icon == image &&
            entry.Id == Coodesker.EntryId && Coodesker.IsEntry(entry) &&
            entry is { Caps: Capability.None, Command: "", Program: "", Clsid: "", IsCustom: false } &&
            !Editor.CanBatchVisibility(entry) && !ClassicMenus.TryCopyCommand(entry, out _),
            "one read-only provider at the top, no executable verb and no changes to other entries");
        foreach (var tag in Language.Tags)
        {
            var language = new Language(tag);
            var localized = Coodesker.Localize(entry, language);
            Check(localized.Name == (tag.StartsWith("zh-") ? "酷呆桌面" : "Coodesker") &&
                ReferenceEquals(Coodesker.Localize(wps, language), wps), "localize only external provider " + tag);
            foreach (var query in new[] { "酷呆桌面", "COOdeskER" })
            {
                var hits = MenuSearch.Find([localized], query, Surface.Classic, MenuFilter.ReadOnly, language);
                Check(hits.Single().Entries.Single() == localized &&
                    MenuSearch.Match(query)(localized) &&
                    MenuSearch.Find([localized], query, Surface.Modern).Length == 0 &&
                    MenuSearch.Find([localized], query, filter: MenuFilter.Visible).Length == 0 &&
                    MenuSearch.Find([localized], query, filter: MenuFilter.Hidden).Length == 0 &&
                    MenuSearch.Find([localized], query, filter: MenuFilter.Editable).Length == 0,
                    "same external entry in editor and global search " + tag + " " + query);
            }
        }
        rows = [];
        Coodesker.IncludeDesktop(rows, null, true, new("0", DWord: true));
        Check(Coodesker.IsEntry(rows.Single()) && rows[0] is { Icon: "", Caps: Capability.None },
            "installed but not running");
        foreach (var unknown in new RegistrySnapshot?[] { null, new("0"), new("2", DWord: true), new(null, DWord: true) })
        {
            rows = [];
            Coodesker.IncludeDesktop(rows, image, true, unknown);
            Check(rows.Single() is { Caps: Capability.None, ExternalVisibility: null },
                "missing config and unknown types or values never enable writing");
        }
        foreach (var snapshot in new RegistrySnapshot[] { new(null), new("1", DWord: true), new("0", DWord: true) })
        {
            rows = [];
            Coodesker.IncludeDesktop(rows, image, true, snapshot);
            var editable = rows.Single();
            Check(Coodesker.IsEntry(editable) && editable.Caps == Capability.Hide &&
                editable.Hidden == (snapshot.Value == "0") && !Editor.CanBatchVisibility(editable) &&
                !ClassicMenus.TryCopyCommand(editable, out _), "external setting offers visibility only");
            foreach (var tag in Language.Tags)
            {
                var item = Coodesker.Localize(editable, new Language(tag));
                var filter = item.Hidden ? MenuFilter.Hidden : MenuFilter.Visible;
                Check(MenuSearch.Find([item], "Coodesker", filter: filter).Single().Entries.Single() == item &&
                    MenuSearch.Find([item], "酷呆桌面", filter: MenuFilter.Editable).Length == 1,
                    "external switch is discoverable after hiding and changing language " + tag);
            }
        }
        var verb = wps with { Id = "classic:desktop", Name = "Coodesker", Command = "\"" + image + "\" --settings" };
        rows = [verb, wps];
        Coodesker.IncludeDesktop(rows, image, false);
        Check(rows.SequenceEqual([verb, wps]) && !Coodesker.IsEntry(verb), "never replace or duplicate a genuine verb");
        var json = System.Text.Json.JsonSerializer.Serialize(new Layout { Items = [entry] });
        try { Layout.Parse(json); }
        catch (InvalidDataException) { return; }
        throw new Exception("A detected desktop provider must not persist as a layout item.");
    }

    private static void SearchTerms(MenuEntry first, MenuEntry block, MenuEntry packaged)
    {
        var id = Guid.Parse(block.Clsid);
        foreach (var format in new[] { "B", "D", "N", "P", "X" })
        {
            var match = MenuSearch.Match(id.ToString(format));
            Check(match(block) && match(packaged with { Clsid = id.ToString("N") }),
                "match a full CLSID regardless of formatting " + format);
            Check(!match(first), "a missing CLSID is not a GUID match");
        }
        var path = MenuSearch.Match(@"""D:\My Tools\Code.exe""");
        var program = first with { Command = "", Program = @"D:\My Tools\Code.exe" };
        Check(path(first) && path(program), "quoted Explorer path in a command or a program field");
        Check(!path(program with { Program = @"D:\My", Arguments = @"Tools\Code.exe" }),
            "a quoted path cannot be assembled from separate fields");
        Check(MenuSearch.Match(@"“D:\My Tools\Code.exe” 打开")(program), "quoted path plus title");
        Check(!MenuSearch.Match(@"D:\MyTools\Code.exe")(program), "significant path whitespace");
        Check(MenuSearch.Match("7zip")(first with { Name = "7-Zip" }) &&
            MenuSearch.Match("7-Zip")(first with { Name = "7 Zip" }) &&
            MenuSearch.Match("7zip")(first with { Name = "7‑Zip" }), "title variants");
        Check(!MenuSearch.Match("-")(first), "separator-only queries cannot become a match-all");

        var desktop = first with { Name = "Git", Scene = Scene.Desktop, Locations = ["Desktop", "Background"] };
        var background = desktop with { Scene = Scene.Background, Caps = Capability.None };
        foreach (var tag in Language.Tags)
        {
            var language = new Language(tag);
            var query = $"Git {language["Desktop"]} {language["Classic"]}";
            var hit = MenuSearch.Find([desktop, background], query, language: language).Single();
            Check(hit.Entries.Single() == desktop && hit.AffectedEntries.Count == 2,
                "localized scene matches only that occurrence " + tag);
            Check(MenuSearch.Match(language["Modern"], language)(packaged) &&
                !MenuSearch.Match(language["Modern"], language)(block), "localized surface " + tag);
        }
        Check(MenuSearch.Match("Win11", new Language("en"))(packaged), "compact surface label");
    }

    private static void Relevance(MenuEntry first)
    {
        var field = first with { Id = "field", Name = "AAA", Command = @"D:\Git\git.exe" };
        var contains = first with { Id = "contains", Name = "Edit with Git" };
        var prefix = first with { Id = "prefix", Name = "Git Bash" };
        var exact = first with { Id = "exact", Name = "Git" };
        MenuEntry[] rows = [field, contains, prefix, exact];
        Check(MenuSearch.Find(rows, "git").Select(hit => hit.Identity)
            .SequenceEqual(["exact", "prefix", "contains", "field"]), "title relevance before metadata");
        Check(rows.Where(MenuSearch.Match("git")).SequenceEqual(rows), "editor keeps original order");
        Check(MenuSearch.Find(rows, "  ").Select(hit => hit.Identity)
            .SequenceEqual(["field", "contains", "exact", "prefix"]), "blank search stays alphabetical");
        var locked = exact with { Id = first.Id, Scene = Scene.Mixed, Caps = Capability.None };
        var matches = MenuSearch.Find([locked, field with { Id = first.Id }, prefix with { Id = first.Id }], "git").Single();
        Check(matches.Entries.Select(e => e.Name).SequenceEqual(["Git Bash", "AAA", "Git"]),
            "within one identity prefer editability, then relevance");
    }

    private static void Check(bool value, string context)
    {
        if (!value) throw new Exception("MenuSearch test: " + context);
    }
}
