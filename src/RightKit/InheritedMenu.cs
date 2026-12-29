using RightKit.Core;

namespace RightKit;

// Nodes exist only for this Shell snapshot. Layout references are stable
// identities, never numeric verb offsets from another application or file.
internal sealed record InheritedMenu(MenuEntry[] Rows, Dictionary<string, NativeNode> Nodes, Scope Scope)
{
    // These two commands belong to Explorer's view, not its folder handler.
    // Shell tokens are strictly positive. Never pass a view action to COM as
    // a menu offset, or infer an action from a translated display name.
    public const int ViewToken = -1;

    public static NativeNode[] WithViewCommands(Scene scene, NativeNode[] snapshot, Language language)
    {
        bool refresh = scene is Scene.Desktop or Scene.Background;
        if (!refresh && scene is not (Scene.File or Scene.Extension or Scene.Folder)) return snapshot;
        string verb = refresh ? "refresh" : "rename";
        if (snapshot.Any(n => n.Verb.Equals(verb, StringComparison.OrdinalIgnoreCase))) return snapshot;
        var action = new NativeNode(ViewToken, language[refresh ? "ViewRefresh" : "Rename"], verb);
        var rows = snapshot.ToList();
        if (refresh)
        {
            rows.Insert(0, new(-2, "", "", Enabled: false, Separator: true));
            rows.Insert(0, action);
        }
        else
        {
            int afterDelete = rows.FindIndex(n => n.Verb.Equals("delete", StringComparison.OrdinalIgnoreCase));
            rows.Insert(afterDelete < 0 ? rows.Count : afterDelete + 1, action);
        }
        return rows.ToArray();
    }

    internal static MenuEntry[] Describe(Scope scope, NativeNode[] snapshot, out Dictionary<string, NativeNode> nodes)
    {
        var commands = snapshot.Where(n => !n.Separator).ToArray();
        var rows = NativeLayout.Describe(scope, commands.Select(n => (n.Name, n.Verb, n.Submenu)));
        nodes = new(StringComparer.Ordinal);
        for (int i = 0; i < rows.Length; i++) nodes.Add(rows[i].Id, commands[i]);
        return rows;
    }

    // Keep a separator when its original neighbours are still adjacent.
    // Otherwise a moved item could leave an orphaned line in a different group.
    internal static HashSet<(int, int)> Boundaries(NativeNode[] snapshot)
    {
        var result = new HashSet<(int, int)>();
        int? previous = null;
        bool line = false;
        foreach (var n in snapshot)
        {
            if (n.Separator) { line = true; continue; }
            if (line && previous.HasValue) result.Add((previous.Value, n.Token));
            previous = n.Token;
            line = false;
        }
        return result;
    }

    public static InheritedMenu Compose(Layout layout, Scene scene, string[] paths, NativeNode[] native)
    {
        var scope = NativeLayout.PopupScope(layout, scene, paths);
        var commands = Describe(scope, native, out var nodes);
        var lines = Boundaries(native);
        var rows = new List<MenuEntry>();
        var hidden = MenuSearch.HiddenGroups(layout.Items);
        var extras = MenuTarget.PopupItems(layout, scene, paths)
            .Where(e => Scope.Of(e) != scope && !hidden.Contains(e.ParentId)).ToArray();
        if (scope.Scene == Scene.File) rows.AddRange(extras);
        NativeNode? previous = null;
        foreach (var entry in NativeLayout.Merge(layout, scope, commands))
        {
            if (entry.Hidden || hidden.Contains(entry.ParentId)) continue;
            if (entry.ParentId.Length == 0)
            {
                nodes.TryGetValue(entry.Id, out var current);
                if (previous != null && current != null && lines.Contains((previous.Token, current.Token)))
                    rows.Add(new MenuEntry { Id = "sep:" + entry.Id, Name = "", Kind = EntryKind.Separator,
                        Scene = scope.Scene, Surface = Surface.RightKit, Extension = scope.Extension });
                previous = current;
            }
            rows.Add(entry);
        }
        if (scope.Scene != Scene.File) rows.AddRange(extras);
        return new(rows.ToArray(), nodes, scope);
    }
}
