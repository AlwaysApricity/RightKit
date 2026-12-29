namespace RightKit.Core;

public enum MenuFilter { All, Visible, Hidden, Editable, ReadOnly }
public sealed record MenuMatch(string Identity, IReadOnlyList<MenuEntry> Entries);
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
            if (scene is not (Scene.New or Scene.OpenWith or Scene.SendTo or Scene.Computer or Scene.RecycleBin))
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

    // Match each occurrence first. A locked entry in a mixed selection must never
    // acquire the capabilities of an editable occurrence in another location.
    public static MenuMatch[] Find(IEnumerable<MenuEntry> entries, string query,
        Surface? surface = null, MenuFilter filter = MenuFilter.All)
    {
        var match = Match(query);
        return entries.Where(e => e.Kind != EntryKind.Separator && (surface == null || e.Surface == surface))
            .Where(e => filter switch
            {
                MenuFilter.Visible => !e.Hidden,
                MenuFilter.Hidden => e.Hidden,
                MenuFilter.Editable => e.IsCustom || e.Caps != Capability.None,
                MenuFilter.ReadOnly => !e.IsCustom && e.Caps == Capability.None,
                _ => true
            })
            .Where(match)
            .GroupBy(Editor.Identity, StringComparer.OrdinalIgnoreCase)
            .Select(group => new MenuMatch(group.Key, group.OrderBy(e => !e.IsCustom && e.Caps == Capability.None).ToArray()))
            .OrderBy(hit => hit.Entries[0].Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(hit => hit.Identity, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
