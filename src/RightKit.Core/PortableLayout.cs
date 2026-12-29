using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RightKit.Core;

/// <summary>
/// Interchange format for the independent menu only. No registry identity, origin,
/// launcher, capability, or transaction field is accepted from a backup.
/// </summary>
public sealed class PortableLayout
{
    private const int MaxBytes = 1_048_576, MaxItems = 256;
    private const string Format = "RightKit.Menu";
    private sealed record Document(string Format, int Version, Skin Style, Row[] Items, bool InheritNative = true,
        Rule[]? NativeRules = null, Order[]? NativeOrder = null);
    // Stable hashes refer to existing Shell commands only. Local groups and
    // commands use row indexes because their IDs are regenerated on import.
    private sealed record Rule(string Scene, string Extension, string Id, string Name, bool Hidden, int? Parent,
        string Branch = "");
    private sealed record Order(string Scene, string Extension, string[] Ids, string Branch = "");
    private sealed record Skin(string Look, int Theme, int Color, int Radius, int Gap, int Transparency,
        int Width = 342, int FontSize = 15, int IconSize = 18, bool ShowIcons = true,
        int RowRadius = -1, int Padding = 7, bool Bold = false, bool ShowDividers = true,
        string AccentHex = "", string TintHex = "", bool Glass = false, int BorderWidth = 1,
        int MaxHeight = 0, int RowSpacing = 0);
    // Parent is a zero-based row index. Group children need not be contiguous.
    private sealed record Row(string Scene, string Extension, string Kind, int? Parent, string Name,
        bool Hidden, string Icon, string Program, string Arguments, string WorkingDirectory, string Branch = "");

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 5,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true
    };

    public Appearance Style { get; }
    public IReadOnlyList<MenuEntry> Items { get; }
    public bool InheritNative { get; }
    public IReadOnlyList<NativeRule> NativeRules { get; }
    public IReadOnlyList<NativeOrder> NativeOrder { get; }

    private PortableLayout(Document data)
    {
        var s = data.Style;
        if (data.Format != Format || data.Version != 1 || data.Items.Length > MaxItems)
            throw new InvalidDataException();
        Style = new(s.Theme, s.Color, s.Radius, s.Gap, s.Transparency, Named<MenuLook>(s.Look),
            s.Width, s.FontSize, s.IconSize, s.ShowIcons, s.RowRadius, s.Padding, s.Bold, s.ShowDividers,
            s.AccentHex, s.TintHex, s.Glass, s.BorderWidth, s.MaxHeight, s.RowSpacing);
        if (Style != Style.Sanitized()) throw new InvalidDataException("Appearance");

        var ids = data.Items.Select(_ => Guid.NewGuid().ToString("N")).ToArray();
        var entries = new List<MenuEntry>(ids.Length);
        foreach (var row in data.Items)
        {
            if (row is null) throw new InvalidDataException();
            var scene = Named<Scene>(row.Scene);
            var kind = Named<EntryKind>(row.Kind);
            if (scene is Scene.New or Scene.SendTo or Scene.OpenWith ||
                (scene == Scene.Extension ? row.Extension.Length == 0 ||
                    ClassicMenus.FileType(row.Extension) != row.Extension : row.Extension.Length != 0) ||
                kind is not (EntryKind.Custom or EntryKind.Group or EntryKind.Separator) ||
                row.Branch != "" && (kind == EntryKind.Custom || !NativeLayout.IsNativeId(row.Branch)))
                throw new InvalidDataException();

            string parent = "";
            if (row.Parent is int index)
            {
                if (kind == EntryKind.Group || (uint)index >= ids.Length ||
                    data.Items[index] is not { Kind: nameof(EntryKind.Group) } group ||
                    group.Scene != row.Scene || group.Extension != row.Extension || group.Branch != row.Branch)
                    throw new InvalidDataException();
                parent = ids[index];
            }

            CheckText(row.Name, 256);
            if (string.IsNullOrWhiteSpace(row.Name)) throw new InvalidDataException();
            if (row.Icon.Length != 0) CheckIcon(row.Icon);
            var item = new MenuEntry
            {
                Id = ids[entries.Count], ParentId = parent, Name = row.Name, Hidden = row.Hidden,
                Surface = Surface.RightKit, Scene = scene, Extension = row.Extension, Branch = row.Branch, Kind = kind,
                Locations = [row.Scene], Icon = row.Icon, Program = row.Program, Arguments = row.Arguments,
                WorkingDirectory = row.WorkingDirectory,
                Caps = Capability.Move | Capability.Hide | (kind == EntryKind.Separator ? Capability.None :
                    Capability.Edit | Capability.Icon | Capability.Rename)
            };
            if (kind == EntryKind.Custom) CheckCommand(item);
            else if (row.Program.Length + row.Arguments.Length + row.WorkingDirectory.Length != 0 ||
                kind == EntryKind.Separator && row.Icon.Length != 0)
                throw new InvalidDataException();
            entries.Add(item);
        }
        Items = entries.AsReadOnly();
        InheritNative = data.InheritNative;
        var rules = new List<NativeRule>();
        foreach (var rule in data.NativeRules ?? [])
        {
            if (rule == null || rule.Parent is int index && (uint)index >= ids.Length)
                throw new InvalidDataException();
            CheckText(rule.Name, 256);
            var scope = new Scope(Named<Scene>(rule.Scene), Surface.RightKit, rule.Extension, rule.Branch);
            rules.Add(new(scope, rule.Id, rule.Name, rule.Hidden, rule.Parent is int p ? ids[p] : ""));
        }
        var orders = new List<NativeOrder>();
        foreach (var order in data.NativeOrder ?? [])
        {
            if (order == null || order.Ids.Length == 0) throw new InvalidDataException();
            var scope = new Scope(Named<Scene>(order.Scene), Surface.RightKit, order.Extension, order.Branch);
            orders.Add(new(scope, order.Ids.Select(ResolveId).ToArray()));
        }
        NativeLayout.Validate(new() { Items = entries, NativeRules = rules, NativeOrder = orders });
        NativeRules = rules.AsReadOnly();
        NativeOrder = orders.AsReadOnly();

        string ResolveId(string id)
        {
            if (NativeLayout.IsNativeId(id)) return id;
            if (id != null && id.StartsWith('@') &&
                int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int index) &&
                (uint)index < ids.Length) return ids[index];
            throw new InvalidDataException();
        }
    }

    public static byte[] Export(Layout layout)
    {
        var items = layout.Items.Where(x => x.Surface == Surface.RightKit).ToArray();
        if (items.Length > MaxItems) throw new InvalidDataException();
        var ids = items.Select((item, index) => (item.Id, index)).ToDictionary(x => x.Id, x => x.index);
        var rows = items.Select(x => new Row(x.Scene.ToString(), x.Extension, x.Kind.ToString(),
            x.ParentId.Length == 0 ? null : ids.GetValueOrDefault(x.ParentId, -1),
            x.Name, x.Hidden, x.Icon, x.Program, x.Arguments, x.WorkingDirectory, x.Branch)).ToArray();
        var s = layout.Style;
        var rules = layout.NativeRules.Select(r => new Rule(r.Scope.Scene.ToString(), r.Scope.Extension,
            r.Id, r.Name, r.Hidden, r.ParentId == "" ? null : ids.GetValueOrDefault(r.ParentId, -1), r.Scope.Branch)).ToArray();
        var order = layout.NativeOrder.Select(o => new Order(o.Scope.Scene.ToString(), o.Scope.Extension,
            o.Ids.Select(id => NativeLayout.IsNativeId(id) ? id :
                "@" + ids.GetValueOrDefault(id, -1).ToString(CultureInfo.InvariantCulture)).ToArray(),
            o.Scope.Branch)).ToArray();
        var data = new Document(Format, 1,
            new(s.Look.ToString(), s.Theme, s.Color, s.Radius, s.Gap, s.Transparency,
                s.Width, s.FontSize, s.IconSize, s.ShowIcons, s.RowRadius, s.Padding, s.Bold, s.ShowDividers,
                s.AccentHex, s.TintHex, s.Glass, s.BorderWidth, s.MaxHeight, s.RowSpacing), rows,
            layout.InheritNative, rules, order);
        _ = new PortableLayout(data);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data, Options);
        if (bytes.Length > MaxBytes) throw new InvalidDataException();
        return bytes;
    }

    public static PortableLayout Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes) throw new InvalidDataException();
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return Parse(bytes);
    }

    public static PortableLayout Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException();
        if (bytes.StartsWith("\uFEFF"u8)) bytes = bytes[3..];
        try { return new(JsonSerializer.Deserialize<Document>(bytes, Options) ?? throw new InvalidDataException()); }
        catch (JsonException ex) { throw new InvalidDataException("JSON", ex); }
    }

    internal Layout Merge(Layout current) => current with
    {
        Style = Style,
        InheritNative = InheritNative, NativeRules = [.. NativeRules], NativeOrder = [.. NativeOrder],
        Items = [.. current.Items.Where(x => x.Surface != Surface.RightKit), .. Items]
    };

    private static T Named<T>(string name) where T : struct, Enum =>
        Enum.TryParse<T>(name, out var value) && Enum.GetName(value) == name ? value : throw new InvalidDataException();

    private static void CheckText(string text, int limit)
    {
        if (text.Length > limit || text.Any(c => char.IsControl(c) ||
            char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            throw new InvalidDataException();
    }

    private static void CheckPath(string path, bool? directory = null)
    {
        CheckText(path, 1024);
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
            path.AsSpan(2).ContainsAny(":*?\"<>|/%".AsSpan()) || Path.GetFullPath(path) != path)
            throw new InvalidDataException();
        // Avoid following mapped drives or junctions while checking an untrusted program.
        // Missing icons are safe: ShellIcon performs its own local-only checks when drawn.
        if (!directory.HasValue) return;
        try
        {
            var current = path[..3];
            if (new DriveInfo(current).DriveType != DriveType.Fixed) throw new InvalidDataException();
            var attributes = FileAttributes.Directory;
            foreach (string part in path[3..].TrimEnd('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                attributes = File.GetAttributes(current);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    throw new InvalidDataException();
            }
            if (attributes.HasFlag(FileAttributes.Directory) != directory.Value) throw new InvalidDataException();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException(nameof(path), ex);
        }
    }

    private static void CheckIcon(string icon)
    {
        CheckText(icon, 1050);
        int comma = icon.LastIndexOf(',');
        if (comma > 0 && int.TryParse(icon.AsSpan(comma + 1), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out _)) icon = icon[..comma];
        var path = icon.Trim().Trim('"');
        CheckPath(path);
        if (Path.GetExtension(path).ToLowerInvariant() is not (".exe" or ".dll" or ".ico" or ".png" or ".cpl"))
            throw new InvalidDataException();
    }

    private static void CheckCommand(MenuEntry item)
    {
        if (!item.Program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
        CheckPath(item.Program, directory: false);
        if (item.WorkingDirectory.Length > 0) CheckPath(item.WorkingDirectory, directory: true);
        CheckText(item.Arguments, 4096);
        if (item.Arguments.Replace("{path}", "").Replace("{paths}", "").IndexOfAny(['{', '}']) >= 0)
            throw new InvalidDataException();
        // Use the same tokenizer and selection rules as the editor. Prepare never starts a process.
        try
        {
            Launcher.Prepare(item with { Hidden = false }, item.Scene is Scene.Multi or Scene.Mixed
                ? [@"C:\a", @"C:\b"] : [@"C:\a"]);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            throw new InvalidDataException(nameof(item.Program), ex);
        }
    }
}
