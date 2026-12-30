using System.Text.RegularExpressions;

namespace RightKit.Core;

public enum MenuFilter { All, Visible, Hidden, Editable, ReadOnly, ExternalDisabled }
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
    // Filter before resolving hidden parents, shared switches and batch
    // actions. A disabled surface must not affect the "all menus" results.
    public static IEnumerable<MenuEntry> LayoutEntries(Layout layout, bool includeIndependent) =>
        layout.Items.Where(item => item.Branch == "" && (includeIndependent || item.Surface != Surface.RightKit));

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

    private enum Rank { None, Field, SomeTitleWords, AllTitleWords, Contains, Prefix, Exact }
    private static readonly Regex Terms = new("""["“](?<term>[^"”]+)["”]|(?<term>\S+)""");
    private static readonly Regex TitleSeparators = new(@"[\s\p{Pd}]+");

    public static Func<MenuEntry, bool> Match(string query, Language? language = null)
    {
        var rank = Ranker(query, language);
        return entry => rank(entry) != Rank.None;
    }

    private static Func<MenuEntry, Rank> Ranker(string query, Language? language)
    {
        if (string.IsNullOrWhiteSpace(query)) return _ => Rank.Field;
        const StringComparison compare = StringComparison.OrdinalIgnoreCase;
        // Keep a quoted path as a single term. Only titles and translated
        // labels tolerate missing spaces or dashes, never paths or arguments.
        var words = Terms.Matches(query).Select(m => m.Groups["term"].Value)
            .Select(text => (Text: text, Key: TitleSeparators.Replace(text, ""),
                Clsid: Guid.TryParse(text, out var id) ? id : (Guid?)null)).ToArray();
        var phrase = string.Concat(words.Select(w => w.Key));
        var scenes = Labels<Scene>();
        var surfaces = Labels<Surface>();
        Dictionary<T, string>? Labels<T>() where T : struct, Enum => language == null ? null :
            Enum.GetValues<T>().ToDictionary(key => key, key => TitleSeparators.Replace(language[key.ToString()], ""));

        return entry =>
        {
            var title = TitleSeparators.Replace(entry.Name, "");
            var caption = TitleSeparators.Replace(entry.ShellCaption, "");
            var alias = Coodesker.Alias(entry);
            var products = ProviderNames.Aliases(entry);
            int titleHits = 0;
            foreach (var (word, key, clsid) in words)
            {
                if (entry.Name.Contains(word, compare) || key.Length > 0 &&
                    (title.Contains(key, compare) || alias.Contains(key, compare) ||
                     caption.Length != 0 && caption.Contains(key.Replace('（', '(').Replace('）', ')'), compare)))
                {
                    titleHits++;
                    continue;
                }
                if (products.Contains(word, compare) ||
                    (word.StartsWith('.') && entry.Kind == EntryKind.Packaged &&
                        entry.Locations.Contains(word, StringComparer.OrdinalIgnoreCase)) ||
                    entry.Source.Contains(word, compare) || entry.Command.Contains(word, compare)
                    || entry.Program.Contains(word, compare) || entry.Arguments.Contains(word, compare)
                    || entry.Clsid.Contains(word, compare) || entry.Extension.Contains(word, compare)
                    || entry.Icon.Contains(word, compare) || entry.WorkingDirectory.Contains(word, compare)) continue;
                if (clsid.HasValue && Guid.TryParse(entry.Clsid, out var actual) && actual == clsid.Value) continue;
                // Locations describes the shared switch, not this occurrence.
                if (key.Length > 0 && (scenes?.GetValueOrDefault(entry.Scene)?.Contains(key, compare) == true ||
                    surfaces?.GetValueOrDefault(entry.Surface)?.Contains(key, compare) == true)) continue;
                return Rank.None;
            }
            if (titleHits == 0) return Rank.Field;
            if (titleHits < words.Length) return Rank.SomeTitleWords;
            if (phrase.Length == 0) return Rank.AllTitleWords;
            if (title.Equals(phrase, compare) || alias.Equals(phrase, compare)) return Rank.Exact;
            if (title.StartsWith(phrase, compare) || alias.StartsWith(phrase, compare)) return Rank.Prefix;
            return title.Contains(phrase, compare) || alias.Contains(phrase, compare) ? Rank.Contains : Rank.AllTitleWords;
        };
    }

    public static HashSet<string> HiddenGroups(IEnumerable<MenuEntry> entries) =>
        entries.Where(e => e.Kind == EntryKind.Group && e.Hidden)
            .Select(e => e.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static MenuMatch[] Find(IEnumerable<MenuEntry> entries, string query,
        Surface? surface = null, MenuFilter filter = MenuFilter.All, Language? language = null,
        Func<MenuEntry, string>? displayTitle = null)
    {
        var rank = Ranker(query, language);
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
            MenuFilter.Visible => !IsHidden(e) && !(e.Kind == EntryKind.External && e.Caps == Capability.None),
            MenuFilter.Hidden => IsHidden(e),
            MenuFilter.Editable => e.IsCustom || e.Caps != Capability.None,
            MenuFilter.ReadOnly => !e.IsCustom && e.Caps == Capability.None,
            MenuFilter.ExternalDisabled => e.ExternalDisabled,
            _ => true
        };

        var affected = new Dictionary<string, List<MenuEntry>>(StringComparer.OrdinalIgnoreCase);
        var matches = new Dictionary<string, (List<(MenuEntry Entry, Rank Rank)> Hits, List<MenuEntry> Affected)>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (entry.Kind == EntryKind.Separator) continue;
            var key = Editor.VisibilityKey(entry);
            if (!affected.TryGetValue(key, out var all)) affected[key] = all = [];
            all.Add(entry);

            // Filter each occurrence independently so a locked item cannot borrow
            // an editable occurrence's permissions from another location.
            if ((surface != null && entry.Surface != surface) || !MatchesFilter(entry)) continue;
            var relevance = rank(entry);
            // Keep the original entry for permissions, identity and apply.
            if (displayTitle != null && ClassicPopupRule.Supports(entry) && displayTitle(entry) is { } title && title != entry.Name)
                relevance = (Rank)Math.Max((int)relevance, (int)rank(entry with { Name = title }));
            if (relevance == Rank.None) continue;
            var id = Editor.Identity(entry);
            if (!matches.TryGetValue(id, out var group)) matches[id] = group = ([], all);
            group.Hits.Add((entry, relevance));
        }
        return matches
            .Select(group =>
            {
                var sorted = group.Value.Hits.OrderBy(h => !h.Entry.IsCustom && h.Entry.Caps == Capability.None)
                    .ThenByDescending(h => h.Rank).Select(h => h.Entry).ToArray();
                var match = new MenuMatch(group.Key, sorted) { AffectedEntries = group.Value.Affected };
                return (Match: match, Best: group.Value.Hits.Max(h => h.Rank));
            })
            .OrderByDescending(hit => hit.Best)
            .ThenBy(hit => hit.Match.Entries[0].Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(hit => hit.Match.Identity, StringComparer.OrdinalIgnoreCase)
            .Select(hit => hit.Match)
            .ToArray();
    }
}
