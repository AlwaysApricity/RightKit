using System.Text.Json.Serialization;

namespace RightKit.Core;

// Each ID denotes one visible command, never the COM registration shared
// by several commands. These preferences only change a live classic popup.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ClassicLeaf(string Id, string Name = "", bool Hidden = false)
{
    private sealed record Handler(string Clsid, string Name, params string[] Libraries);
    private sealed record Command(string Simplified, string Traditional, Handler Owner);
    private static readonly Handler Baidu = new("{6D85624F-305A-491D-8848-C1927AA0D790}", "YunShellExt",
        "YunShellExt.dll", "YunShellExt64.dll", "YunShellExtV1.dll", "YunShellExtV164.dll");
    private static readonly Handler Scan = new("{18A3E590-F219-4105-9079-93DAFA51B9D6}", "HRShell", "HRShell.dll");
    private static readonly Handler Shred = new("{9F012318-CAA5-402C-9BF6-28EB36F61496}", "HRShredShell", "HRShredShell.dll");
    private static readonly Dictionary<string, Command> Commands = new(StringComparer.Ordinal)
    {
        ["baidu.upload"] = new("上传到百度网盘", "上傳到百度網盤", Baidu),
        ["baidu.organize"] = new("整理网盘快捷入口", "整理網盤快捷入口", Baidu),
        ["huorong.scan"] = new("使用火绒安全进行杀毒", "使用火絨安全進行殺毒", Scan),
        ["huorong.unlock"] = new("使用火绒安全解锁占用", "使用火絨安全解鎖佔用", Shred),
        ["huorong.shred"] = new("使用火绒安全粉碎文件", "使用火絨安全粉碎文件", Shred)
    };

    public static string[] Ids => [.. Commands.Keys];
    public static string Caption(string id) => Commands.TryGetValue(id, out var row) ? row.Simplified : "";
    public static string RowId(string id) => Commands.ContainsKey(id)
        ? "leaf:" + id : throw new ArgumentException(nameof(id));

    public static string? FromRowId(string? rowId)
    {
        const string prefix = "leaf:";
        if (rowId == null || !rowId.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string id = rowId[prefix.Length..];
        return Commands.ContainsKey(id) ? id : null;
    }

    public static string? Identify(string caption)
    {
        if (string.IsNullOrEmpty(caption)) return null;
        string text = ClassicPopupRule.Normalize(caption);
        foreach (var (id, command) in Commands)
            if (text == command.Simplified || text == command.Traditional) return id;
        return null;
    }

    public static bool Available(string id, IEnumerable<MenuEntry> registrations)
    {
        if (!Commands.TryGetValue(id, out var command)) return false;
        var handler = command.Owner;
        var same = StringComparer.OrdinalIgnoreCase;
        return registrations.Any(row =>
            row is { Kind: EntryKind.Handler, Surface: Surface.Classic, Hidden: false, ExternalDisabled: false } &&
            same.Equals(row.Clsid, handler.Clsid) && same.Equals(row.Id, "handler:" + handler.Clsid) &&
            (same.Equals(row.Name, handler.Name) || handler.Libraries.Contains(Path.GetFileName(row.Icon), same)));
    }

    // Resolve installed providers once per configuration, never in the
    // popup callback. Do not instantiate the DLLs or change shared blocks.
    public static ClassicLeaf[] Active(IReadOnlyList<ClassicLeaf> rules)
    {
        if (rules.Count == 0 || !ValidSet(rules)) return [];
        var active = ActiveIds(rules.Select(r => r.Id));
        return rules.Where(r => active.Contains(r.Id)).ToArray();
    }

    // A command can be ordered without a visibility or rename preference.
    // Verify shared providers just once for all requested command IDs.
    public static HashSet<string> ActiveIds(IEnumerable<string> ids)
    {
        var requested = ids.Where(id => id != null && Commands.ContainsKey(id)).ToHashSet(StringComparer.Ordinal);
        if (requested.Count == 0) return requested;
        var owners = requested.Select(id => Commands[id].Owner).Distinct().ToArray();
        var blocked = ModernMenus.ReadBlocks(owners.Select(o => o.Clsid));
        bool Registered(Handler owner)
        {
            if (blocked[owner.Clsid].Hidden) return false;
            try
            {
                using var server = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(
                    $@"CLSID\{owner.Clsid}\InprocServer32");
                if (server?.GetValue("") is not string library ||
                    !owner.Libraries.Contains(Path.GetFileName(library.Trim('"')), StringComparer.OrdinalIgnoreCase)) return false;
                foreach (var root in new[] { "*", "AllFilesystemObjects", "Directory", "Drive" })
                {
                    using var key = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(
                        $@"{root}\shellex\ContextMenuHandlers\{owner.Name}");
                    if (string.Equals(key?.GetValue("") as string, owner.Clsid, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            return false;
        }
        var active = owners.Where(Registered).ToHashSet();
        requested.RemoveWhere(id => !active.Contains(Commands[id].Owner));
        return requested;
    }

    // A custom label must never obscure the irreversible file shred action.
    public string Display(string original) => Name == "" ? original :
        Id == "huorong.shred" ? $"{original} · {Name}" : Name;

    [JsonIgnore] public bool Original => Name == "" && !Hidden;
    [JsonIgnore] public bool Valid => Id != null && Commands.ContainsKey(Id) &&
        ClassicPopupRule.TextAllowed(Name, 60) &&
        (Name == "" || ClassicPopupRule.Normalize(Name).Length > 0 && Identify(Name) == null);

    public static bool ValidSet(IReadOnlyList<ClassicLeaf>? rules)
    {
        if (rules == null || rules.Count > Commands.Count) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            if (rule == null || !rule.Valid || rule.Original || !ids.Add(rule.Id)) return false;
            if (rule.Name == "") continue;
            if (!names.Add(ClassicPopupRule.Normalize(rule.Name))) return false;
            if (rule.Id == "huorong.shred")
            {
                var row = Commands[rule.Id];
                if (!names.Add(ClassicPopupRule.Normalize(rule.Display(row.Simplified))) ||
                    !names.Add(ClassicPopupRule.Normalize(rule.Display(row.Traditional)))) return false;
            }
        }
        return true;
    }
}
