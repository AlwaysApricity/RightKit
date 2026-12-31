using RightKit.Core;

namespace RightKit.Tests;

internal static class FolderPreviewTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Folder preview: " + message);
    }

    public static void Run()
    {
        NativeNode open = new(1, "打开", "open", Default: true, MenuText: "打开(&O)");
        NativeNode copy = new(2, "复制", "copy");
        NativeNode cut = new(3, "剪切", "cut");
        NativeNode properties = new(4, "属性", "properties");
        NativeNode create = new(5, "新建", "New", Submenu: true);
        NativeNode settings = new(6, "显示设置", "Display");
        NativeNode view = new(7, "查看", "", Submenu: true, MenuText: "查看(&V)");
        NativeNode divider = new(8, "", "", Separator: true);
        NativeNode disabled = new(9, "粘贴", "", Enabled: false);
        NativeNode undo = new(10, "撤销 移动", "", MenuText: "撤销 移动(&U)\tCtrl+Z");
        NativeNode[] shell = [open, copy, cut, properties, create, settings];
        NativeNode[] Observed(params NativeNode[] items) =>
            items.Select(n => n with { Verb = "", Token = 0 }).ToArray();

        var folder = SelectionMenu.FromExplorer(Scene.Folder, shell, Observed(open, cut, copy, properties));
        Check(folder is { Length: 4 } && folder[0].Default && folder[1].Verb == "cut", "Explorer order");
        var icons = SelectionMenu.FromExplorer(Scene.Folder,
            [open with { Icon = "sample" }, copy, cut, properties, new(5, "使用火绒安全进行杀毒", "", Icon: "scan")],
            Observed(open with { IconVisible = false, Default = false }, cut, copy, properties,
                new(6, "火绒安全软件", "", Submenu: true, IconVisible: true)))!;
        Check(icons[0].Icon == "" && !icons[0].Default && icons[4].Icon == "scan" && icons[4].Verb == "",
            "use actual icon and default flags without granting permissions from a caption");
        var pdf = new NativeNode(11, "转换为 Adobe PDF", "first", Icon: "packaged", IconVisible: true);
        var alt = pdf with { Token = 12, Verb = "second", Checked = true, Icon = "checkmark" };
        var duplicate = SelectionMenu.FromExplorer(Scene.File, [.. shell, pdf, alt],
            Observed(open, alt, pdf, cut, copy, properties))!;
        Check(duplicate[1] is { Icon: "checkmark", Verb: "", Checked: true } &&
            duplicate[2] is { Icon: "packaged", Verb: "", Checked: false }, "state can distinguish images but not verbs");
        var ambiguousIcons = SelectionMenu.FromExplorer(Scene.File, [.. shell, pdf, alt with { Checked = false }],
            Observed(open, pdf, cut, copy, properties))!;
        Check(ambiguousIcons[1] is { Verb: "", Icon: "" }, "ambiguous bitmaps do not use the first match");
        Check(SelectionMenu.FromExplorer(Scene.Folder, shell, Observed(view, create, properties)) == null &&
            SelectionMenu.FromExplorer(Scene.Background, shell, Observed(open, copy, cut, properties)) == null &&
            SelectionMenu.FromExplorer(Scene.Desktop, shell, Observed(view, create, properties)) == null &&
            SelectionMenu.FromExplorer(Scene.Background, shell, Observed(view, create)) == null,
            "reject wrong locations and cascades");
        var background = SelectionMenu.FromExplorer(Scene.Background, shell,
            Observed(view, divider, disabled, undo, create, properties))!;
        var example = SelectionMenu.Project(new(Scene.Background, Surface.Classic, ""), background, [], [], [], x => x);
        Check(example.Rows.Count == 5 && example.HasDivider(1, 3) && !background[2].Enabled &&
            background[0].Submenu && example.Rows.All(e => e.Caps == Capability.None), "view-only commands and separators");
        Check(background[3].DisplayText(undo.Name) == ("撤销 移动(U)", "Ctrl+Z") &&
            background[3].DisplayText("新名称") == ("新名称", "") &&
            (view with { MenuText = "Rock && Roll" }).DisplayText("Rock & Roll") == ("Rock & Roll", ""),
            "access keys and shortcuts stay separate from identity");

        var provider = new MenuEntry { Id = Coodesker.EntryId, Name = "酷呆桌面", Scene = Scene.Desktop,
            Surface = Surface.Classic, Kind = EntryKind.External, Caps = Capability.Hide };
        NativeNode[] desktop = [view, create, settings];
        var sample = SelectionMenu.WithDesktopProvider(desktop, [provider], false);
        Check(sample.Length == desktop.Length + 2 && sample[0].Submenu && sample[1].Separator &&
            SelectionMenu.WithDesktopProvider(sample, [provider], false) == sample &&
            SelectionMenu.WithDesktopProvider(desktop, [provider with { Hidden = true }], false) == desktop &&
            SelectionMenu.WithDesktopProvider(desktop, [provider], true) == desktop,
            "do not resurrect missing or hidden desktop providers");
        var observed = SelectionMenu.FromExplorer(Scene.Desktop, desktop, Observed(view, sample[0], create, settings))!;
        var scope = new Scope(Scene.Desktop, Surface.Classic, "");
        var menu = SelectionMenu.Project(scope, observed, [provider], [], [], x => x);
        Check(menu.Rows[1] == provider && menu.Nodes[provider.Id].Submenu, "bind verified desktop cascade in place");
        var ambiguous = SelectionMenu.Project(scope, [.. observed, sample[0]], [provider], [], [], x => x);
        Check(ambiguous.Rows.All(e => e.Kind == EntryKind.Native), "ambiguous titles cannot authorize edits");

        var package = Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository\nvlti.inf_amd64_0123456789abcdef");
        var panel = new MenuEntry { Id = "handler:" + ClassicMenus.NvidiaPanel, Name = "NvCplDesktopContext",
            Scene = Scene.Desktop, Surface = Surface.Classic, Kind = EntryKind.Handler, Caps = Capability.Block,
            Clsid = ClassicMenus.NvidiaPanel, Icon = Path.Combine(package, "nvshext.dll") };
        var nvidia = new NativeNode(10, "NVIDIA 控制面板", "", IconVisible: true);
        var live = SelectionMenu.Project(scope, [nvidia], [panel], [], [], e => e).Rows.Single();
        Check(live.Icon == Path.Combine(package, "nvui.dll") && live.Kind == EntryKind.Native &&
            live.Caps == Capability.None && live.Clsid == "", "driver icon for Explorer-only control panel");
        Check(SelectionMenu.Project(scope, [nvidia with { IconVisible = false }], [panel], [], [], e => e)
            .Rows.Single().Icon == "" && ProviderNames.PreviewIcon(Scene.Desktop, nvidia.Name,
                [panel with { Icon = @"C:\Other\nvshext.dll" }]) == "", "do not synthesize an absent or unverified icon");
    }
}
