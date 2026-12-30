using RightKit.Core;

namespace RightKit.Tests;

internal static class DriveMenuTests
{
    private static MenuEntry Static(string verb, string name, string root = "Drive") => new()
    {
        Scene = Scene.Drive, Kind = EntryKind.Static, Id = $@"classic:{root}\shell\{verb}", Name = name
    };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Drive preview: " + message);
    }

    public static void Run()
    {
        var pin = Static("pintohome", "Pin");
        var trae = Static("Trae CN", "TRAE") with { Caps = Capability.Hide | Capability.Rename };
        var zip = new MenuEntry { Kind = EntryKind.Handler, Scene = Scene.Drive, Name = "7-Zip",
            Id = ClassicPopupRule.Zip, Clsid = ClassicPopupRule.Zip["handler:".Length..], Caps = Capability.Block };
        const string clsid = "{B67AF733-3D2B-4905-BCCB-159314BE47E3}";
        var wps = new MenuEntry { Kind = EntryKind.Packaged, Scene = Scene.Drive, Name = "WPS",
            Surface = Surface.Modern, Id = "packaged:" + clsid, Clsid = clsid, Caps = Capability.Block };
        var blocked = Static("Hidden", "Hidden") with { Hidden = true, ExternalDisabled = true };
        var hidden = Static("hidden2", "Hidden2") with { Caps = Capability.Hide, Hidden = true };
        var defender = new MenuEntry { Kind = EntryKind.Handler, Scene = Scene.Drive, Name = "EPP", Id = "epp",
            Clsid = "{09A47860-11B0-4DA5-AFA5-26D86198A780}", Icon = "shellext.dll" };
        MenuEntry[] inventory = [pin, Static("pintohome", "Pin", "Folder"), Static("cmd", "Command Prompt"),
            Static("opennewtab", "新标签页", "Folder"), Static("opennewwindow", "新窗口", "Folder"),
            trae, zip, wps, hidden, blocked, defender];
        NativeNode[] shell = [new(1, "打开", "open", Default: true), new(2, "固定到快速访问", "pintohome"),
            new(3, "释放C盘空间", clsid, Icon: "wps"), new(4, "通过 TRAE 打开", "trae cn"),
            new(5, "火绒一", ""), new(6, "火绒二", ""), new(7, "火绒三", ""), new(8, "7-Zip", "SevenZip", true),
            new(9, "", "", Separator: true), new(10, "格式化...", "format"), new(11, "复制", "copy"),
            new(12, "粘贴", "paste", Enabled: false), new(13, "属性", "properties")];
        var sample = SelectionMenu.WithViewCommands(shell, inventory);
        Check(sample[0].Default && sample[1].Name == (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)
            ? "新标签页" : "新窗口"), "view-only localized commands beside Open");
        Check(SelectionMenu.WithViewCommands(sample, inventory).SequenceEqual(sample) &&
            SelectionMenu.WithViewCommands(shell, []).SequenceEqual(shell), "no duplicate or unregistered view verbs");
        var preview = SelectionMenu.Project(new(Scene.Drive, Surface.Classic, ""), sample, inventory, [], [], x => x);
        Check(preview.Rows.Count(e => !e.Hidden) == sample.Count(n => !n.Separator) &&
            preview.Rows.Count(e => e.Name == "固定到快速访问") == 1 &&
            !preview.Rows.Any(e => e.Name == "Command Prompt"), "only visible commands, no duplicate registrations");
        Check(preview.Rows.Contains(trae) && preview.Rows.Contains(zip) && preview.Rows.Contains(wps) &&
            preview.Nodes[wps.Id].Name == "释放C盘空间" && preview.Nodes[wps.Id].Icon == "wps",
            "registry, submenu and verified packaged source retain their own identities");
        Check(new EditorView(preview.Rows, "释放", false, null, null,
            e => preview.Nodes.GetValueOrDefault(e.Id)?.Name ?? e.Name).Visible.Single() == wps, "search displayed title");
        Check(preview.Rows.Where(e => e.Kind == EntryKind.Native).All(e => !e.IsCustom && e.Caps == Capability.None)
            && preview.Rows.Count(e => e.Name.StartsWith("火绒")) == 3, "dynamic commands never become local layout items");
        Check(preview.Rows.Contains(blocked) && preview.Rows.Contains(hidden) &&
            preview.Nodes.Values.Single(n => n.Verb == "paste").Enabled == false, "hidden and disabled are distinct");
        var draft = SelectionMenu.Project(new(Scene.Drive, Surface.Classic, ""), sample, inventory, [], [], e => e == trae ? e with { Name = "Edited" } :
            e == hidden ? e with { Hidden = false } : e == zip ? e with { Hidden = true } : e);
        Check(draft.Nodes[trae.Id].Name == "Edited" && draft.Rows.Single(e => e.Id == zip.Id).Hidden &&
            !draft.Rows.Single(e => e.Id == hidden.Id).Hidden, "apply pending edits, including a reveal with no Shell node");
        Check(SelectionMenu.Project(new(Scene.Drive, Surface.Classic, ""), [shell[3], shell[3] with { Token = 20 }], inventory, [], [], e => e)
            .Rows.All(e => e.Hidden || e.Caps == Capability.None), "repeated verb grants no rights");
        Check(SelectionMenu.Project(new(Scene.Drive, Surface.Classic, ""), [shell[7] with { Verb = "Other" }, shell[3] with { Verb = "" }],
            inventory, [], [], e => e).Rows.All(e => e.Hidden || e.Caps == Capability.None),
            "a similar caption does not establish identity");

        var custom = new MenuEntry { Scene = Scene.Drive, Kind = EntryKind.Custom, Id = "abc", Name = "Demo" };
        var empty = custom with { Kind = EntryKind.Group, Id = "group", Name = "Other" };
        NativeNode[] installed = [shell[0], new(30, "Demo", "RightKit.00000.abc"), new(31, "Other", "", true), shell[^1]];
        var managed = SelectionMenu.Project(new(Scene.Drive, Surface.Classic, ""), installed, [], [empty, custom], [custom with { Name = "Renamed" }], e => e);
        Check(managed.Rows.Count == 4 && managed.Rows[1].Name == "Renamed" && managed.Rows[2].Kind == EntryKind.Native,
            "skip empty groups in generated numbering and preserve unrelated submenus");
        Check(SelectionMenu.Project(new(Scene.Drive, Surface.Classic, ""), installed, [], [empty, custom], [], e => e).Rows.Count == 3, "pending deletion is not resurrected");

        NativeNode[] visible = [shell[0], shell[3], new(26, "使用 Microsoft Defender扫描...", ""), shell[2], shell[7],
            shell[8], shell[9], shell[10], shell[^1]];
        var captured = SelectionMenu.FromExplorer(Scene.Drive, sample, visible.Select(n => n with { Verb = "", Icon = "" }).ToArray())!;
        Check(captured.Select(n => n.Name).SequenceEqual(visible.Select(n => n.Name)) &&
            captured[3].Icon == "wps" && InheritedMenu.Boundaries(captured).Contains((5, 7)), "Explorer order, icons and separators");
        var actual = SelectionMenu.Project(new(Scene.Drive, Surface.Classic, ""), captured, inventory, [], [], e => e);
        Check(actual.Rows[2] is { Caps: Capability.None, Icon: "shellext.dll", Kind: EntryKind.Native } &&
            actual.Rows.Contains(trae) && actual.Rows.Contains(zip), "Explorer-only Defender icon, no write permissions");
        Check(SelectionMenu.FromExplorer(Scene.Drive, sample, [shell[0], shell[10], shell[^1]]) == null &&
            SelectionMenu.FromExplorer(Scene.Drive, sample, [shell[3]]) == null, "reject folders and arbitrary submenu snapshots");
        var same = SelectionMenu.FromExplorer(Scene.Drive, sample, [.. visible, shell[3]])!;
        Check(same.Where(n => n.Name == shell[3].Name).All(n => n.Verb == ""), "duplicate external caption is read-only");
        var changed = visible.Select(n => n == shell[7] ? n with { Name = "Tools" } : n).ToArray();
        Check(SelectionMenu.FromExplorer(Scene.Drive, sample, changed)![4].Verb == "" &&
            SelectionMenu.FromExplorer(Scene.Drive, sample, changed, new ClassicPopupRule(ClassicPopupRule.Zip, Group: "Tools"))![4].Verb == "SevenZip",
            "only a verified active transient group recovers the original provider");
        Check(ClassicPopupRule.Normalize("格式化(&A)...") == "格式化..." &&
            ClassicPopupRule.Normalize("格式化（&A）…") == "格式化…" &&
            ClassicPopupRule.Normalize("A && B") == "A & B", "accelerators before ellipses");
        foreach (var tag in Language.Tags)
        {
            var language = new Language(tag);
            foreach (var key in new[] { "DriveSample", "DriveCaptured", "DriveWaiting", "DriveTimedOut", "DriveUnavailable" })
                Check(string.Format(language.Culture, language.Strings[key], @"E:\").Contains(@"E:\"), key + ": " + tag);
        }
    }
}
