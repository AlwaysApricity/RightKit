namespace RightKit.Core;

public enum Scene { Desktop, Background, Folder, File, Extension, Drive, Computer, RecycleBin, Multi, Mixed, New, SendTo, OpenWith }
public enum Surface { Modern, Classic, RightKit }
public enum EntryKind { Static, Handler, Packaged, New, SendTo, OpenWith, Custom, Group, Separator, Native, External }
[Flags]
public enum Capability { None = 0, Hide = 1, Rename = 2, Icon = 4, Block = 8, Move = 16, Edit = 32 }

public sealed record MenuEntry
{
    public required string Id { get; init; }
    // The source verb is only a deduplication key. Never use it as a registry write target.
    public string OriginId { get; init; } = "";
    public required string Name { get; init; }
    public Scene Scene { get; init; }
    public Surface Surface { get; init; } = Surface.Classic;
    public EntryKind Kind { get; init; }
    public Capability Caps { get; init; }
    public string Source { get; init; } = "";
    public string Command { get; init; } = "";
    // A supported classic state provider, never an arbitrary COM registration.
    public string CommandStateHandler { get; init; } = "";
    public string Icon { get; init; } = "";
    public string Clsid { get; init; } = "";
    public bool Hidden { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ExternalDisabled { get; init; }
    public string ParentId { get; init; } = "";
    public string[] Locations { get; init; } = [];
    public string Extension { get; init; } = "";
    // Stable ID of the Shell parent. ParentId instead refers to a local group
    // inside this menu. Neither field contains a live Shell command token.
    public string Branch { get; init; } = "";
    public string Program { get; init; } = "";
    public string Arguments { get; init; } = "";
    public string WorkingDirectory { get; init; } = "";
    // Inventory evidence only. A null reference is not the same as a
    // supported configuration whose value was absent when it was read.
    internal string ShellCaption { get; init; } = "";
    internal RegistrySnapshot? CodeTitle { get; init; }
    internal RegistrySnapshot? ExternalVisibility { get; init; }
    internal string? NewTemplateSignature { get; init; }
    internal string[] HandlerRegistrations { get; init; } = [];
    public bool IsCustom => Kind is EntryKind.Custom or EntryKind.Group or EntryKind.Separator ||
        Kind == EntryKind.Native && Surface == Surface.RightKit;
    public bool Can(Capability flag) => Caps.HasFlag(flag);
}

// Relative to HKEY_CURRENT_USER. Null removes a value, never a subtree.
public sealed partial record RegistryEdit(string Path, string Name, string? Value, bool Expand = false);
public sealed record DetectedTool(string Name, string Version);
