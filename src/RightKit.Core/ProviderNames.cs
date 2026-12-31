namespace RightKit.Core;

// Display and search hints only. Never infer edit permissions, activation
// paths or visibility identities from a product name.
public static class ProviderNames
{
    private static (string Name, string Terms) Lookup(MenuEntry entry) => entry.Kind switch
    {
        EntryKind.Handler => entry.Clsid switch
        {
            "{0D8B46EA-7D35-4921-B88C-7E2B1E2D80F0}" => ("WPS Office", "WPS Office 桌面"),
            "{AF1D7D2F-6AE8-4BAA-ABFA-738201F4871C}" => ("WPS Office", "WPS Office 批量压缩 批量打印 批量重命名"),
            "{67F4D210-BFC2-4ADD-9A2A-C9B9E1F42C4F}" or "{AA147FFB-0B1F-4BB1-9B1E-8D062B35C146}"
                => ("WPS Cloud", "WPS Cloud WPS 云盘 WPS 雲端硬碟"),
            "{6D85624F-305A-491D-8848-C1927AA0D790}" => ("Baidu Netdisk", "百度网盘 百度網盤 上传到百度网盘 整理网盘快捷入口"),
            "{D7D43EA6-BCE2-489C-9A70-9027A42E1EFD}" => ("Quark Drive", "夸克网盘 夸克網盤"),
            "{CB3D0F55-BC2C-4C1A-85ED-23ED75B5106B}" => ("OneDrive", "Microsoft OneDrive"),
            "{F2E8B4A1-9C7D-4F6E-B3A5-8D2C1F4E9B7A}" => ("NVIDIA App", ""),
            ClassicMenus.NvidiaPanel => ("NVIDIA Control Panel", "NVIDIA 控制面板 NVIDIA 控制台"),
            "{A929C4CE-FD36-4270-B4F5-34ECAC5BD63C}" or "{E97DEC16-A50D-49BB-AE24-CF682282E08D}" => ("NVIDIA", ""),
            "{A2A9545D-A0C2-42B4-9708-A0B2BADD77C9}" => ("StartAllBack", ""),
            "{09A47860-11B0-4DA5-AFA5-26D86198A780}" => ("Microsoft Defender", "Windows Defender"),
            _ => ("", "")
        },
        EntryKind.Packaged => entry.Source switch
        {
            "HRContextMenu_m6ed0pe7fcjg8" => ("Huorong", "火绒安全软件 火絨安全軟體"),
            "QQExtension_fv0hcek9q9tbw" => ("QQ", "腾讯 QQ 騰訊"),
            "LegionZoneExt_81edz0a2fczaj" => ("Lenovo Legion Zone", "联想 拯救者 聯想"),
            VSCodeMenu.Family => ("", "VS Code VSCode Visual Studio Code Code.exe 通过 Code 打开 Open with Code"),
            "Microsoft.WindowsTerminal_8wekyb3d8bbwe" => ("", "Windows Terminal 在终端中打开 在終端機開啟"),
            "OpenAI.Codex_2p2nqsd0c76g0" => ("", "Open project in ChatGPT"),
            _ => ("", "")
        },
        EntryKind.Static when entry.Id.EndsWith(@"\shell\AnyCode", StringComparison.OrdinalIgnoreCase) &&
            entry.Command.Contains("VSLauncher.exe", StringComparison.OrdinalIgnoreCase)
            => ("", "Visual Studio AnyCode 使用 Visual Studio 打开 Open with Visual Studio"),
        _ => ("", "")
    };

    public static IEnumerable<string> IconResources(MenuEntry entry)
    {
        // VS Code's sparse package can point at an iconless command DLL.
        // Prefer the application icon only if the registered install matches.
        if (ApplicationCatalog.CodeIcon(entry) is { } icon) yield return icon;
        if (entry is { Kind: EntryKind.Handler, Clsid: "{A6595CD1-BF77-430A-A452-18696685F7C7}" } &&
            entry.Icon.EndsWith(@"\Acrobat Elements\ContextMenuShim64.dll", StringComparison.OrdinalIgnoreCase) &&
            Path.GetDirectoryName(Path.GetDirectoryName(entry.Icon)) is { } root)
            yield return Path.Combine(root, "Acrobat", "Acrobat.exe");
        // nvshext.dll can be iconless. Keep the registered server in entry.Icon
        // for change verification and only look beside it for display resources.
        if (entry is { Surface: Surface.Classic, Kind: EntryKind.Handler, Clsid: ClassicMenus.NvidiaPanel }
            && ClassicMenus.HandlerLibraryAllowed(entry.Clsid, entry.Icon))
        {
            var directory = Path.GetDirectoryName(entry.Icon)!;
            yield return Path.Combine(directory, "nvui.dll");
            yield return Path.Combine(directory, "nvcpl.dll");
        }
        yield return entry.Icon;
    }

    // Some commands only supply a bitmap in Explorer. A visual match
    // must never transfer a handler ID, activation path or permissions.
    public static string PreviewIcon(Scene scene, string caption, IEnumerable<MenuEntry> sources)
    {
        string id = caption switch
        {
            "NVIDIA 控制面板" or "NVIDIA 控制台" or "NVIDIA Control Panel" or "NVIDIA コントロール パネル"
                or "NVIDIA 제어판" or "Bảng điều khiển NVIDIA" when scene is Scene.Desktop or Scene.Background
                => ClassicMenus.NvidiaPanel,
            "上传到百度网盘" or "整理网盘快捷入口" or "上傳到百度網盤" or "整理網盤快捷入口"
                => "{6D85624F-305A-491D-8848-C1927AA0D790}",
            _ when caption.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase)
                => "{09A47860-11B0-4DA5-AFA5-26D86198A780}",
            _ when caption.Contains("Acrobat", StringComparison.OrdinalIgnoreCase)
                => "{A6595CD1-BF77-430A-A452-18696685F7C7}",
            _ => ""
        };
        if (id == "") return "";
        var hint = sources.FirstOrDefault(e => e.Scene == scene && e.Kind == EntryKind.Handler &&
            !e.Hidden && !e.ExternalDisabled && e.Clsid == id);
        if (hint == null || id == ClassicMenus.NvidiaPanel && !ClassicMenus.HandlerLibraryAllowed(id, hint.Icon))
            return "";
        return IconResources(hint).First();
    }

    public static string Title(MenuEntry entry, Language language)
    {
        if (entry.ShellCaption.Length > 0) return entry.ShellCaption;
        var (name, _) = Lookup(entry);
        if (name.Length == 0) return entry.Name;
        if (language.Code is "zh-Hans" or "zh-Hant")
        {
            bool simplified = language.Code == "zh-Hans";
            name = name switch
            {
                "WPS Cloud" => simplified ? "WPS 云盘" : "WPS 雲端硬碟",
                "Baidu Netdisk" => simplified ? "百度网盘" : "百度網盤",
                "Quark Drive" => simplified ? "夸克网盘" : "夸克網盤",
                "NVIDIA Control Panel" => simplified ? "NVIDIA 控制面板" : "NVIDIA 控制台",
                "Huorong" => simplified ? "火绒安全软件" : "火絨安全軟體",
                _ => name
            };
        }
        return name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase) ? entry.Name : $"{name} · {entry.Name}";
    }

    // One product can expose unrelated packaged, static and classic entries.
    // Search them together without treating them as a single switch.
    public static string RelatedQuery(MenuEntry entry) => entry.Kind switch
    {
        EntryKind.Packaged when VSCodeMenu.IsCommand(entry) => "VSCode",
        EntryKind.Handler when Lookup(entry).Name.StartsWith("WPS ", StringComparison.Ordinal) => "WPS",
        EntryKind.Handler when Lookup(entry).Name.StartsWith("NVIDIA", StringComparison.Ordinal) => "NVIDIA",
        EntryKind.Handler when Lookup(entry).Name == "Baidu Netdisk" => "Baidu",
        EntryKind.Handler when Lookup(entry).Name == "OneDrive" => "OneDrive",
        EntryKind.Static when entry.Id.EndsWith(@"\shell\YunShellExplorerCommand", StringComparison.OrdinalIgnoreCase) => "Baidu",
        EntryKind.Static when entry.Id.EndsWith(@"\shell\ANotepad++64", StringComparison.OrdinalIgnoreCase) => "Notepad++",
        EntryKind.Packaged when entry.Source.StartsWith("wpsappext", StringComparison.OrdinalIgnoreCase) => "WPS",
        EntryKind.Packaged when entry.Source.StartsWith("BaiduNetdisk.", StringComparison.OrdinalIgnoreCase) => "Baidu",
        EntryKind.Packaged when entry.Source.StartsWith("Microsoft.OneDrive", StringComparison.OrdinalIgnoreCase) => "OneDrive",
        EntryKind.Packaged when entry.Source.StartsWith("NotepadPlusPlus_", StringComparison.OrdinalIgnoreCase) => "Notepad++",
        _ => ""
    };

    internal static string Aliases(MenuEntry entry)
    {
        var (name, terms) = Lookup(entry);
        return name.Length == 0 ? terms : name + " " + terms;
    }
}
