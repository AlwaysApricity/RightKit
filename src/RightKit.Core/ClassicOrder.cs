using System.Text.Json.Serialization;

namespace RightKit.Core;

// A display-only relationship between two existing Shell commands. The saved
// IDs belong to inventory rows, never to the short-lived Explorer HMENU.
public sealed record ClassicOrder(Scene Scene, string Extension, string SourceId, string Source,
    string AnchorId, string Anchor, bool After)
{
    private static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
    public string OriginalAnchor { get; init; } = "";
    [JsonIgnore] public string Key => $"{Scene}\t{Extension}\t{SourceId}";
    [JsonIgnore] public bool AnchorSubmenu => AnchorId is ClassicPopupRule.Zip or ClassicPopupRule.WpsCloud or "system:openas";

    // Use the leaf's stable original name in saved rules. A live alias or
    // a translated Shell caption may be different each time the menu opens.
    public static string CanonicalTitle(string id, string title) =>
        ClassicLeaf.FromRowId(id) is { } leaf ? ClassicLeaf.Caption(leaf) : title;

    // Only verified Shell verbs can act as read-only placement markers.
    // Accept a menu cascade only for Open with, never as a move source.
    public static string? SystemAnchor(string? verb, bool submenu)
    {
        string? name = verb?.ToLowerInvariant();
        bool allowed = submenu ? name == "openas" :
            name is "open" or "edit" or "pintohomefile" or "pintohome" or "copyaspath" or "previousversions"
                or "cut" or "copy" or "link" or "delete" or "rename" or "properties" or "opennewtab"
                or "opennewwindow" or "format";
        return allowed ? "system:" + name : null;
    }

    private static bool SystemId(string id) => id.StartsWith("system:", StringComparison.Ordinal) &&
        SystemAnchor(id["system:".Length..], id == "system:openas") == id;

    private static bool NativeRow(MenuEntry item) =>
        item is { Kind: EntryKind.Native, Surface: Surface.Classic, Caps: Capability.None,
            Command.Length: 0, ParentId.Length: 0, Branch.Length: 0, Hidden: false, ExternalDisabled: false };

    public static bool Supports(MenuEntry item) =>
        item is { Hidden: false, ExternalDisabled: false, ParentId.Length: 0, Branch.Length: 0 } &&
        (item is { Kind: EntryKind.Static, Surface: Surface.Classic, Command.Length: > 0 } &&
            item.Can(Capability.Hide) && item.Id.StartsWith("classic:", StringComparison.OrdinalIgnoreCase) ||
         item.Kind == EntryKind.Packaged && Guid.TryParse(item.Clsid, out var id) && id != Guid.Empty &&
            Same.Equals(item.Id, "packaged:" + item.Clsid) ||
         NativeRow(item) && ClassicLeaf.FromRowId(item.Id) is { } leaf && ClassicLeaf.Identify(item.Name) == leaf);

    internal bool SupportsAnchor(MenuEntry item) => !item.Hidden &&
        (AnchorId is ClassicPopupRule.Zip or ClassicPopupRule.WpsCloud ? ClassicPopupRule.Supports(item) :
         SystemId(AnchorId) ? NativeRow(item) && item.Name == Anchor : Supports(item));

    private static bool ValidEndpoint(string id, string title, bool anchor)
    {
        if (!ClassicPopupRule.TextAllowed(id, 512) || !ClassicPopupRule.TextAllowed(title, 256) || title.Length == 0)
            return false;
        if (ClassicLeaf.FromRowId(id) is { } leaf) return ClassicLeaf.Caption(leaf) == title;
        if (ClassicLeaf.Identify(title) != null) return false;
        if (anchor && (id is ClassicPopupRule.Zip or ClassicPopupRule.WpsCloud || SystemId(id))) return true;
        return id.StartsWith("classic:", StringComparison.OrdinalIgnoreCase) &&
            id.Contains(@"\shell\", StringComparison.OrdinalIgnoreCase) && !id.EndsWith('\\') ||
            id.StartsWith("packaged:", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(id.AsSpan("packaged:".Length), out var guid) && guid != Guid.Empty;
    }

    [JsonIgnore] public bool Valid =>
        (Scene == Scene.Extension ? !string.IsNullOrEmpty(Extension) && ClassicMenus.FileType(Extension) == Extension :
            Extension == "" && Scene is Scene.File or Scene.Multi or Scene.Mixed or Scene.Drive) &&
        (OriginalAnchor == "" || AnchorId is ClassicPopupRule.Zip or ClassicPopupRule.WpsCloud &&
            ClassicPopupRule.TextAllowed(OriginalAnchor, 256)) &&
        ValidEndpoint(SourceId, Source, false) && ValidEndpoint(AnchorId, Anchor, true) &&
        !Same.Equals(SourceId, AnchorId) && !Same.Equals(Source, Anchor);

    public static bool ValidSet(IReadOnlyList<ClassicOrder>? rules)
    {
        if (rules is not { Count: <= 64 }) return false;
        var keys = new HashSet<string>(Same);
        foreach (var rule in rules)
            if (rule == null || !rule.Valid || !keys.Add(rule.Key)) return false;
        return true;
    }

    public bool InScope(Scene scene, string extension) => Scene == scene && Same.Equals(Extension, extension);

    internal List<ClassicOrder> ReplacePosition(IReadOnlyList<ClassicOrder> previous)
    {
        var result = new List<ClassicOrder>(previous.Count + 1);
        // When A was placed before Code and then B before A, dragging A
        // elsewhere must leave B before Code. Track the gap left by A as
        // later insertions approach it from either side.
        ClassicOrder? gap = null;
        foreach (var prior in previous)
        {
            if (!prior.InScope(Scene, Extension)) { result.Add(prior); continue; }
            if (Same.Equals(prior.SourceId, SourceId)) { gap = prior; continue; }
            if (!Same.Equals(prior.AnchorId, SourceId)) { result.Add(prior); continue; }
            if (Same.Equals(prior.SourceId, AnchorId)) continue; // reverse drag
            if (gap == null) { result.Add(prior); continue; }
            var rebound = prior with { AnchorId = gap.AnchorId, Anchor = gap.Anchor,
                OriginalAnchor = gap.OriginalAnchor, After = gap.After };
            if (!rebound.Valid) { result.Add(prior); continue; }
            result.Add(rebound);
            gap = gap with { AnchorId = prior.SourceId, Anchor = prior.Source,
                OriginalAnchor = "", After = !prior.After };
        }
        result.Add(this);
        return result;
    }

    public ClassicOrder Renamed(string id, string title)
    {
        var updated = Same.Equals(SourceId, id) ? this with { Source = title } :
            Same.Equals(AnchorId, id) ? this with { Anchor = title } : this;
        // An ambiguous caption cannot safely identify either end. Keep the
        // original rule dormant until it is edited or its title returns.
        return updated.Valid ? updated : this;
    }

    // A type-specific order overrides the general file position for that
    // command. Use the same precedence and edit sequence in both renderers.
    public static IEnumerable<ClassicOrder> ForSelection(IReadOnlyList<ClassicOrder> rules,
        Scene scene, string extension)
    {
        if (scene is not (Scene.File or Scene.Extension))
            return rules.Where(r => r.Scene == scene);
        var specific = rules.Where(r => r.InScope(Scene.Extension, extension)).ToArray();
        return rules.Where(r => r.Scene == Scene.File && !specific.Any(s => Same.Equals(s.SourceId, r.SourceId)))
            .Concat(specific);
    }

    // Destination is the final index after removing source. Keep separators
    // in the index space and place the command directly beside the anchor.
    public static int Destination(int source, int anchor, bool after) =>
        anchor + (after ? 1 : 0) - (source < anchor ? 1 : 0);

    public bool Locate(IReadOnlyList<string> labels, out int source, out int destination) =>
        Locate(labels, out source, out _, out destination);

    public bool Locate(IReadOnlyList<string> labels, out int source, out int anchor, out int destination)
    {
        source = anchor = destination = -1;
        for (int i = 0; i < labels.Count; i++)
        {
            if (Same.Equals(labels[i], Source))
            {
                if (source >= 0) return false;
                source = i;
            }
            if (Same.Equals(labels[i], Anchor))
            {
                if (anchor >= 0) return false;
                anchor = i;
            }
        }
        if (source < 0 || anchor < 0 || source == anchor) return false;
        destination = Destination(source, anchor, After);
        return true;
    }
}
