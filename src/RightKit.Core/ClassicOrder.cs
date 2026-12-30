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
    [JsonIgnore] public bool AnchorSubmenu => AnchorId is ClassicPopupRule.Zip or ClassicPopupRule.WpsCloud;

    public static bool Supports(MenuEntry item) =>
        item is { Hidden: false, ExternalDisabled: false, ParentId.Length: 0, Branch.Length: 0 } &&
        (item is { Kind: EntryKind.Static, Surface: Surface.Classic, Command.Length: > 0 } &&
            item.Can(Capability.Hide) && item.Id.StartsWith("classic:", StringComparison.OrdinalIgnoreCase) ||
         item.Kind == EntryKind.Packaged && Guid.TryParse(item.Clsid, out var id) && id != Guid.Empty &&
            Same.Equals(item.Id, "packaged:" + item.Clsid));

    private static bool ValidId(string id) => ClassicPopupRule.TextAllowed(id, 512) &&
        (id.StartsWith("classic:", StringComparison.OrdinalIgnoreCase) &&
            id.Contains(@"\shell\", StringComparison.OrdinalIgnoreCase) && !id.EndsWith('\\') ||
        id.StartsWith("packaged:", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(id.AsSpan("packaged:".Length), out var guid) && guid != Guid.Empty);

    [JsonIgnore] public bool Valid =>
        (Scene == Scene.Extension ? !string.IsNullOrEmpty(Extension) && ClassicMenus.FileType(Extension) == Extension :
            Extension == "" && Scene is Scene.File or Scene.Multi or Scene.Mixed or Scene.Drive) &&
        (OriginalAnchor == "" || AnchorSubmenu && ClassicPopupRule.TextAllowed(OriginalAnchor, 256)) &&
        ValidId(SourceId) && (ValidId(AnchorId) || AnchorSubmenu) && !Same.Equals(SourceId, AnchorId) &&
        ClassicPopupRule.TextAllowed(Source, 256) && Source.Length > 0 &&
        ClassicPopupRule.TextAllowed(Anchor, 256) && Anchor.Length > 0 && !Same.Equals(Source, Anchor);

    public static bool ValidSet(IReadOnlyList<ClassicOrder>? rules)
    {
        if (rules is not { Count: <= 64 }) return false;
        var keys = new HashSet<string>(Same);
        foreach (var rule in rules)
            if (rule == null || !rule.Valid || !keys.Add(rule.Key)) return false;
        return true;
    }

    public bool InScope(Scene scene, string extension) => Scene == scene && Same.Equals(Extension, extension);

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
