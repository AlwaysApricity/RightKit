namespace RightKit.Core;

public enum MenuFilter { All, Visible, Hidden, Editable, ReadOnly }
public sealed record MenuMatch(string Identity, IReadOnlyList<MenuEntry> Entries)
{
    // All known occurrences of the same switch, for impact display only.
    // Only Entries may supply commands and permissions for a search result.
    public IReadOnlyList<MenuEntry> AffectedEntries { get; init; } = Entries;

    public string DescribeLocations(Language language)
    {
        var lines = AffectedEntries.GroupBy(e => e.Surface).Select(group =>
        {
            // Some providers declare a generic Extension location on every
            // row, while the inventory also contains the actual .ext view.
            // Prefer the broad label for wildcard registrations and keep a
            // specific extension when this is a type-specific command.
            bool wildcard = group.Any(e => e.Scene != Scene.Extension &&
                e.Locations.Contains(nameof(Scene.Extension)));
            IEnumerable<string> Places(MenuEntry entry)
            {
                var scene = entry.Scene.ToString();
                foreach (var key in entry.Locations)
                    if (key != scene) yield return language[key];
                yield return entry.Scene switch
                {
                    Scene.Extension when !wildcard && entry.Extension.Length > 0 => entry.Extension,
                    Scene.OpenWith when entry.Extension.Length > 0 => $"{language[scene]} {entry.Extension}",
                    _ => language[scene]
                };
            }
            var places = group.SelectMany(Places).Distinct(StringComparer.OrdinalIgnoreCase);
            return language[group.Key.ToString()] + "  /  " + language.JoinList(places);
        });
        return string.Join("\n", lines);
    }
}
public sealed record MenuSnapshot(IReadOnlyList<MenuEntry> Entries, IReadOnlyList<Scope> Unavailable);

/// <summary>Find registrations across editor views without invoking a command or creating a Shell object.</summary>
public static class MenuSearch
{
    public static IEnumerable<Scope> Scopes(string extension)
    {
        string ext = ClassicMenus.FileType(extension);
        if (ext.Length == 0) throw new ArgumentException(nameof(extension));
        foreach (var scene in Enum.GetValues<Scene>())
        {
            var type = scene is Scene.OpenWith or Scene.Extension ? ext : "";
            yield return new(scene, Surface.Classic, type);
            if (ModernMenus.Supports(scene))
                yield return new(scene, Surface.Modern, type);
        }
    }

    public static async Task<MenuSnapshot> ReadAsync(MenuInventory inventory, string extension, CancellationToken token)
    {
        async Task<(Scope Scope, IReadOnlyList<MenuEntry>? Rows)> Read(Scope scope)
        {
            try { return (scope, await inventory.ReadAsync(scope, token).ConfigureAwait(false)); }
            catch (Exception ex) when (Compatibility.ReadFailed(ex) ||
                ex is System.Runtime.InteropServices.COMException or NotSupportedException) { return (scope, null); }
        }
        var scans = await Task.WhenAll(Scopes(extension).Select(Read)).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new(scans.SelectMany(s => s.Rows ?? []).ToArray(),
            scans.Where(s => s.Rows == null).Select(s => s.Scope).ToArray());
    }

    public static Func<MenuEntry, bool> Match(string query)
    {
        string[] words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return _ => true;
        return entry =>
        {
            foreach (var word in words)
            {
                const StringComparison compare = StringComparison.OrdinalIgnoreCase;
                if (!entry.Name.Contains(word, compare) && !entry.Source.Contains(word, compare)
                    && !entry.Command.Contains(word, compare) && !entry.Program.Contains(word, compare)
                    && !entry.Arguments.Contains(word, compare) && !entry.Clsid.Contains(word, compare)
                    && !entry.Extension.Contains(word, compare) && !entry.Icon.Contains(word, compare)
                    && !entry.WorkingDirectory.Contains(word, compare)) return false;
            }
            return true;
        };
    }

    public static HashSet<string> HiddenGroups(IEnumerable<MenuEntry> entries) =>
        entries.Where(e => e.Kind == EntryKind.Group && e.Hidden)
            .Select(e => e.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static MenuMatch[] Find(IEnumerable<MenuEntry> entries, string query,
        Surface? surface = null, MenuFilter filter = MenuFilter.All)
    {
        var match = Match(query);
        HashSet<string>? hiddenGroups = null;
        if (filter is MenuFilter.Visible or MenuFilter.Hidden)
        {
            // The parent can follow its children or be excluded by the query.
            if (entries is not IReadOnlyList<MenuEntry>) entries = entries.ToArray();
            hiddenGroups = HiddenGroups(entries);
        }
        bool IsHidden(MenuEntry e) => e.Hidden || (e.ParentId.Length > 0 && hiddenGroups?.Contains(e.ParentId) == true);
        bool MatchesFilter(MenuEntry e) => filter switch
        {
            MenuFilter.Visible => !IsHidden(e),
            MenuFilter.Hidden => IsHidden(e),
            MenuFilter.Editable => e.IsCustom || e.Caps != Capability.None,
            MenuFilter.ReadOnly => !e.IsCustom && e.Caps == Capability.None,
            _ => true
        };

        var affected = new Dictionary<string, List<MenuEntry>>(StringComparer.OrdinalIgnoreCase);
        var matches = new Dictionary<string, (List<MenuEntry> Hits, List<MenuEntry> Affected)>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (entry.Kind == EntryKind.Separator) continue;
            var key = Editor.VisibilityKey(entry);
            if (!affected.TryGetValue(key, out var all)) affected[key] = all = [];
            all.Add(entry);

            // Filter each occurrence independently so a locked item cannot borrow
            // an editable occurrence's permissions from another location.
            if ((surface != null && entry.Surface != surface) || !MatchesFilter(entry) || !match(entry)) continue;
            var id = Editor.Identity(entry);
            if (!matches.TryGetValue(id, out var group)) matches[id] = group = ([], all);
            group.Hits.Add(entry);
        }
        return matches
            .Select(group => new MenuMatch(group.Key, group.Value.Hits.OrderBy(e => !e.IsCustom && e.Caps == Capability.None).ToArray())
            {
                AffectedEntries = group.Value.Affected
            })
            .OrderBy(hit => hit.Entries[0].Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(hit => hit.Identity, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
