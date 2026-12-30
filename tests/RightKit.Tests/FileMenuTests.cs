using RightKit.Core;

namespace RightKit.Tests;

internal static class FileMenuTests
{
    private static readonly Scope Files = new(Scene.File, Surface.Classic, "");
    private static readonly MenuEntry Code = Package("通过 Code 打开", "{1C6DF0C0-192A-4451-BE36-6A59A86A692E}") with
    {
        Source = "Microsoft.VisualStudioCode_8wekyb3d8bbwe", Caps = Capability.Rename | Capability.Block
    };
    private static readonly MenuEntry Plus = Package("Notepad++", "{E6950302-61F0-4FEB-97DB-855E30D4A991}");
    private static readonly MenuEntry Notepad = Package("Windows 记事本", "{CA6CC9F1-867A-481E-951E-A28C5E4F01EA}");
    private static readonly MenuEntry OneDrive = Package("OneDrive · Command0", "{1FA0E654-C9F2-4A1F-9800-B9A75D744B00}");
    private static MenuEntry Package(string name, string id) => new()
    {
        Id = "packaged:" + id, Name = name, Clsid = id, Scene = Scene.File,
        Surface = Surface.Modern, Kind = EntryKind.Packaged, Caps = Capability.Block
    };

    private static MenuEntry Handler(string id, string name, string icon) => new()
    {
        Id = id, Name = name, Clsid = id["handler:".Length..], Icon = icon,
        Scene = Scene.File, Kind = EntryKind.Handler, Caps = Capability.Block
    };

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("File preview: " + message);
    }

    public static void Run()
    {
        Classic();
        ClassicLeaves();
        Selections();
        Modern();
        Translations();
    }

    private static void Classic()
    {
        var code = Code with { Surface = Surface.Classic };
        var zip = Handler(ClassicPopupRule.Zip, "7-Zip", "zip.dll");
        var cloud = Handler(ClassicPopupRule.WpsCloud, "QingNseContextMenu", "wps.dll");
        var baidu = Handler("handler:{6D85624F-305A-491D-8848-C1927AA0D790}", "YunShellExt", "yun.dll");
        var defender = Handler("handler:{09A47860-11B0-4DA5-AFA5-26D86198A780}", "EPP", "shellext.dll")
            with { Caps = Capability.None };
        var legacy = new MenuEntry { Id = @"classic:*\shell\ANotepad++64", Name = "Notepad++ Context menu",
            Kind = EntryKind.Static, Scene = Scene.File, Hidden = true, ExternalDisabled = true };
        MenuEntry[] registrations = [Code, Plus, Notepad, OneDrive, code, zip, cloud, baidu, defender, legacy];
        NativeNode[] shell = [new(1, "打开", "open", Default: true), new(2, "以 Notepad++ 编辑", Plus.Clsid, Icon: "plus"),
            new(3, "在记事本中编辑", Notepad.Clsid), new(4, code.Name, code.Clsid), new(5, "7-Zip", "SevenZip", true),
            new(6, "使用火绒安全进行杀毒", ""), new(7, "使用火绒安全解锁占用", ""), new(8, "使用火绒安全粉碎文件", ""),
            new(9, "打开方式", "openas", true), new(10, "", "", Separator: true), new(11, "WPS 云盘", "", true),
            new(12, "", "", Separator: true), new(13, "上传到百度网盘", ""), new(14, "整理网盘快捷入口", ""),
            new(15, "还原以前的版本", "PreviousVersions"), new(16, "剪切", "cut"), new(17, "复制", "copy"),
            new(18, "重命名", "rename"), new(19, "属性", "properties")];
        // Explorer adds a scanner and omits a registration. No verb, offset
        // or extension-owned image can be trusted from another popup.
        NativeNode[] observed = [.. shell[..5], new(20, "使用 Microsoft Defender扫描...", ""), .. shell[5..14], .. shell[15..]];
        observed = observed.Select(n => n with { Verb = "", Icon = "", Default = false }).ToArray();
        var captured = SelectionMenu.FromExplorer(Scene.File, shell, observed)!;
        var view = SelectionMenu.Project(Files, captured, registrations, [], [], e => e);
        var grouped = SelectionMenu.Project(Files, shell, registrations, [], [], e => e);
        MenuEntry ByToken(int token) => grouped.Rows.Single(r => grouped.Nodes.GetValueOrDefault(r.Id)?.Token == token);
        Check(grouped.HasDivider(11, 13) && !grouped.HasDivider(13, 14), "original Baidu section");
        grouped.JoinSection(ByToken(13), ByToken(4));
        Check(!grouped.HasDivider(4, 13) && grouped.HasDivider(11, 14), "move one leaf across sections");
        grouped.JoinSection(ByToken(14), ByToken(13));
        Check(!grouped.HasDivider(13, 14) && grouped.HasDivider(11, 15), "follow a moved anchor, preserve neighbours");
        var visible = view.Rows.Where(e => !e.Hidden).ToArray();
        Check(visible.Select(e => view.Nodes[e.Id].Name).SequenceEqual(observed.Where(n => !n.Separator).Select(n => n.Name)),
            "Explorer order and visibility take precedence over the inventory");
        Check(captured[0].Default && view.Nodes[Plus.Id].Icon == "plus" &&
            InheritedMenu.Boundaries(captured).SetEquals([(10, 12), (12, 14)]), "default item, extension icon and dividers");
        Check(visible.Contains(Plus) && visible.Contains(Notepad) && visible.Contains(zip) &&
            view.Rows.Single(e => e.Id == code.Id) == code && VSCodeMenu.IsCommand(code), "resolve one shared Code command and both editors");
        Check(view.Rows.Contains(legacy) && !view.Rows.Contains(OneDrive), "keep hidden registrations without injecting unrelated ones");
        Check(visible.Single(e => e.Name.Contains("Defender")) is { Icon: "shellext.dll", Caps: Capability.None } &&
            visible.Count(e => e.Name.Contains("火绒") && e.Caps == Capability.None) == 3, "scanners remain read-only");
        Check(visible.Count(e => e.Icon == "yun.dll" && e.Kind == EntryKind.Native && e.Caps == Capability.None) == 2,
            "two Baidu commands can share an icon without sharing write permissions");
        var wps = visible.Single(e => e.Id == cloud.Id);
        Check(ClassicPopupRule.Supports(wps) && wps.Caps == Capability.None, "WPS allows a transient rule only");
        var ambiguous = SelectionMenu.Project(Files, [shell[10], shell[10] with { Token = 30 }], [cloud], [], [], e => e);
        Check(!ambiguous.Rows.Any(ClassicPopupRule.Supports), "ambiguous WPS submenus cannot be rearranged");
        var draft = SelectionMenu.Project(Files, captured, registrations, [], [], e =>
            e.Id == code.Id ? e with { Name = "Editor" } : e.Id == Plus.Id ? e with { Hidden = true } : e);
        Check(draft.Nodes[code.Id].Name == "Editor" && draft.Rows.Single(e => e.Id == Plus.Id).Hidden,
            "preview preserves pending rename and hide edits");
    }

    private static void ClassicLeaves()
    {
        var baidu = Handler("handler:{6D85624F-305A-491D-8848-C1927AA0D790}", "YunShellExt", "yun.dll");
        var upload = new NativeNode(1, "上传到百度网盘", "");
        var organize = new NativeNode(2, "整理网盘快捷入口", "");
        var hide = new ClassicLeaf("baidu.upload", Hidden: true);
        var rename = new ClassicLeaf("baidu.organize", "Manage");
        const string uploadKey = "leaf:baidu.upload", organizeKey = "leaf:baidu.organize";

        SelectionMenu Preview(NativeNode[] nodes, ClassicLeaf[] draft, ClassicLeaf[]? saved = null,
            NativeNode[]? baseline = null, MenuEntry? handler = null, Scope? scope = null)
        {
            var context = scope ?? Files;
            MenuEntry[] registrations = [handler ?? baidu];
            var view = SelectionMenu.Project(context, nodes, registrations, [], [], e => e);
            view.ApplyLeaves(context, registrations, draft, saved ?? [], baseline);
            return view;
        }

        var draft = Preview([upload, organize], [hide, rename]);
        Check(draft.LeafIds[uploadKey] == hide.Id && draft.LeafIds[organizeKey] == rename.Id &&
            draft.Rows.Single(e => e.Id == uploadKey).Hidden && !draft.Rows.Single(e => e.Id == organizeKey).Hidden &&
            draft.Nodes[uploadKey].Name == upload.Name && draft.Nodes[organizeKey].Name == rename.Name,
            "independent hide and alias for two commands from the same handler");
        Check(draft.Rows.All(e => e is { Kind: EntryKind.Native, Caps: Capability.None, Clsid: "", Command: "" }) &&
            baidu.Can(Capability.Block), "leaf display rules never inherit shared registration permissions");

        NativeNode[] shell = [upload, organize, new(3, "剪切", "cut"), new(4, "复制", "copy"),
            new(5, "属性", "properties")];
        // Explorer omits the hidden command. The observer has correlated
        // the other caption to the exact leaf that it changed in this popup.
        NativeNode[] observed = [organize with { PopupCaption = rename.Name }, .. shell[2..]];
        var captured = SelectionMenu.FromExplorer(Scene.File, shell, observed)!;
        var synced = Preview(captured, [hide, rename], [hide, rename], shell);
        Check(synced.Rows.Single(e => e.Id == uploadKey) is { Hidden: true, Caps: Capability.None } &&
            synced.Nodes[organizeKey].Name == rename.Name, "hidden entry stays reachable after sync");
        var revealed = Preview(captured, [rename with { Name = "More" }], [hide, rename], shell);
        Check(!revealed.Rows.Single(e => e.Id == uploadKey).Hidden && revealed.Nodes[uploadKey].Name == upload.Name &&
            revealed.Nodes[organizeKey].Name == "More", "pending reveal and rename override the captured snapshot");
        Check(Preview(captured, [hide], [hide], shell[1..]).Rows.All(e => e.Id != uploadKey) &&
            Preview(captured, [hide], [hide], [.. shell, upload with { Token = 6 }]).Rows.All(e => e.Id != uploadKey),
            "missing or ambiguous baseline cannot synthesize a hidden command");
        var skipped = Preview([upload, organize], [hide, rename], [hide, rename], shell);
        Check(!skipped.Rows.Single(e => e.Id == uploadKey).Hidden && skipped.Nodes[organizeKey].Name == organize.Name,
            "sync reports what Explorer displayed if an applied change was skipped");

        foreach (var node in new[] { upload with { Enabled = false }, upload with { Checked = true },
            upload with { Default = true }, upload with { Verb = "unrelated" }, upload with { Submenu = true } })
            Check(Preview([node], [hide]).LeafIds.Count == 0, "only eligible enabled leaf commands");
        var duplicates = Preview([upload, upload with { Token = 3, Name = "上傳到百度網盤" }, organize], [hide, rename]);
        Check(duplicates.LeafIds.Count == 1 && duplicates.LeafIds.ContainsKey(organizeKey) &&
            duplicates.Rows.All(e => !e.Hidden), "ambiguous caption locks only that leaf");
        Check(Preview([upload], [hide], handler: baidu with { ExternalDisabled = true }).LeafIds.Count == 0 &&
            Preview([upload], [hide], handler: baidu with { Hidden = true }).LeafIds.Count == 0,
            "ignore a disabled shared handler");
        var modern = Preview([upload, organize], [hide, rename], scope: Files with { Surface = Surface.Modern });
        Check(modern.LeafIds.Count == 0 && modern.Rows.All(e => !e.Hidden) &&
            modern.Nodes.Values.SequenceEqual([upload, organize]), "classic leaves never change Win11 commands");
    }

    private static void Selections()
    {
        var edit = new MenuEntry { Scene = Scene.Extension, Extension = ".txt", Id = @"classic:txtfile\shell\edit",
            Kind = EntryKind.Static, Name = "编辑", Caps = Capability.Rename };
        NativeNode[] txt = [new(1, "打开", "open"), new(2, "编辑", "edit")];
        var text = SelectionMenu.Project(new(Scene.Extension, Surface.Classic, ".txt"), txt, [edit], [], [], e => e);
        var markdown = SelectionMenu.Project(new(Scene.Extension, Surface.Classic, ".md"), txt, [edit], [], [], e => e);
        Check(text.Rows.Contains(edit) && markdown.Rows.All(e => e.Extension == ".md" && e.Caps == Capability.None),
            "a shared verb cannot import .txt permissions into .md");
        foreach (var scene in new[] { Scene.Multi, Scene.Mixed })
        {
            NativeNode[] nodes = [new(1, "以 Notepad++ 编辑", Plus.Clsid), new(2, "剪切", "cut"),
                new(3, "复制", "copy"), new(4, "属性", "properties")];
            var menu = SelectionMenu.FromExplorer(scene, nodes, nodes.Select(n => n with { Verb = "" }).ToArray())!;
            var preview = SelectionMenu.Project(new(scene, Surface.Classic, ""), menu, [Plus], [], [], e => e);
            Check(preview.Rows.Count == 4 && preview.Rows.All(e => e.Scene == scene && e.Caps == Capability.None),
                "selections without Open cannot inherit single-file write targets");
            Check(SelectionMenu.FromExplorer(scene, nodes, nodes[2..]) == null &&
                SelectionMenu.FromExplorer(scene, nodes, nodes[..3]) == null, "reject unrelated popups");
        }
    }

    private static void Modern()
    {
        Scope scope = new(Scene.File, Surface.Modern, "");
        MenuEntry[] registrations = [Code with { Surface = Surface.Classic }, Code, Notepad, OneDrive, Plus];
        NativeNode[] available = [new(1, "以 Notepad++ 编辑", Plus.Clsid), new(2, Code.Name, Code.Clsid)];
        var view = SelectionMenu.Project(scope, available, registrations, [], [], e => e);
        Check(view.Rows.SequenceEqual([Plus, Code]) && view.Nodes[Plus.Id].Name == available[0].Name,
            "only applicable Win11 commands, using their selection-specific labels");
        Check(SelectionMenu.Project(scope, [], registrations, [], [], e => e).Rows.Count == 0,
            "an empty modern response must not become a list of registrations");
    }

    private static void Translations()
    {
        foreach (var tag in Language.Tags)
        {
            var language = new Language(tag);
            string Format(string key) => string.Format(language.Culture, language.Strings[key], "Sample.md", 123);
            Check(Format("FileMore").Contains("Sample.md") && Format("FileMore").Contains("123"), tag + " selection count");
            foreach (var key in new[] { "FileExample", "FileSelection", "FileWaitingExact", "FileModernStatus" })
                Check(Format(key).Contains("Sample.md"), tag + " " + key);
            foreach (var key in new[] { "FilePreview", "FileScopeHint", "FileWaiting", "FileTimedOut", "FileUnavailable",
                "FileChoose", "FileModernHint", "FileModernEmpty", "TargetHint" })
                Check(!string.IsNullOrWhiteSpace(language.Strings[key]), tag + " " + key);
        }
    }
}
