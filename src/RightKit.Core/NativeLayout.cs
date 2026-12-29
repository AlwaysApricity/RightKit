using System.Security.Cryptography;
using System.Text;

namespace RightKit.Core;

// Only the user's overrides survive between sessions. In particular a rule
// never contains a menu handle, command offset, verb, icon or selection.
public sealed record NativeRule(Scope Scope, string Id, string Name, bool Hidden, string ParentId);
public sealed record NativeOrder(Scope Scope, string[] Ids);

public static class NativeLayout
{
    private const string Prefix = "native:";

    internal static bool IsNativeId(string id) =>
        id is { Length: 71 } && id.StartsWith(Prefix, StringComparison.Ordinal) &&
        id.AsSpan(Prefix.Length).IndexOfAnyExcept("0123456789ABCDEF") < 0;

    private static bool Valid(Scope scope) => scope.Surface == Surface.RightKit &&
        (scope.Branch == "" || IsNativeId(scope.Branch)) &&
        Enum.IsDefined(scope.Scene) && scope.Scene is not (Scene.New or Scene.SendTo or Scene.OpenWith) &&
        (scope.Scene == Scene.Extension ? !string.IsNullOrEmpty(scope.Extension) &&
            ClassicMenus.FileType(scope.Extension) == scope.Extension : scope.Extension == "");

    // A branch is an overlay on a live Shell submenu. A local executable
    // or registry command must never be installed as one of its children.
    internal static bool ValidItem(MenuEntry item) => !IsNativeId(item.Id) &&
        (item.Branch == "" || Valid(Scope.Of(item)) &&
            item.Kind is EntryKind.Group or EntryKind.Separator &&
            item.Program == "" && item.Arguments == "" && item.WorkingDirectory == "" &&
            item.Command == "" && item.OriginId == "" && item.Clsid == "");

    private static string Canonical(string verb)
    {
        var value = verb.Trim();
        if (value.Length == 0 || value.All(char.IsDigit) ||
            value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && value.Skip(2).All(char.IsAsciiHexDigit))
            return "";
        return value.ToUpperInvariant();
    }

    // A Shell verb is normally independent of the label and UI language.
    // Some third-party handlers supply none, or reuse one for several rows.
    // Disambiguate these by label, then by occurrence for identical siblings.
    public static MenuEntry[] Describe(Scope scope, IEnumerable<(string Name, string Verb, bool Submenu)> items)
    {
        if (!Valid(scope)) throw new ArgumentException(nameof(scope));
        var source = items.Select(item => (item.Name, Verb: Canonical(item.Verb), item.Submenu)).ToArray();
        var totals = source.CountBy(x => (x.Verb, x.Submenu)).ToDictionary();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new MenuEntry[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            var (name, verb, submenu) = source[i];
            var fallback = verb.Length == 0 || totals[(verb, submenu)] > 1
                ? name.Trim().ToUpperInvariant() : "";
            var key = $"{scope.Scene}\0{scope.Extension}\0{submenu}\0{verb}\0{fallback}";
            // Root keys predate nested menus. Each child hashes its parent,
            // so identical commands at two different depths remain distinct.
            if (scope.Branch != "") key = scope.Branch + "\0" + key;
            int occurrence = seen[key] = seen.GetValueOrDefault(key) + 1;
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key + "\0" + occurrence.ToString(
                System.Globalization.CultureInfo.InvariantCulture)));
            result[i] = new()
            {
                Id = Prefix + Convert.ToHexString(hash), Name = name, Kind = EntryKind.Native,
                Scene = scope.Scene, Surface = scope.Surface, Extension = scope.Extension, Branch = scope.Branch,
                Locations = [scope.Scene.ToString()], Caps = Capability.Move | Capability.Hide | Capability.Rename
            };
        }
        return result;
    }

    internal static void CheckSnapshot(Scope scope, IReadOnlyList<MenuEntry> native)
    {
        if (native.Count == 0) return;
        if (!Valid(scope) || native.Any(i => i.Kind != EntryKind.Native || Scope.Of(i) != scope ||
            !IsNativeId(i.Id) || i.ParentId != "" || i.Hidden) || native.DistinctBy(i => i.Id).Count() != native.Count)
            throw new ArgumentException(nameof(native));
    }

    internal static void Validate(Layout layout)
    {
        foreach (var item in layout.Items)
        {
            if (!ValidItem(item) || item.ParentId != "" &&
                (item.Kind == EntryKind.Group || !layout.Entries(Scope.Of(item))
                    .Any(g => g.Kind == EntryKind.Group && g.Id == item.ParentId)))
                throw new InvalidDataException("Native branch");
        }
        if (layout.NativeRules.Count == 0 && layout.NativeOrder.Count == 0) return;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in layout.NativeRules)
        {
            if (rule == null || !Valid(rule.Scope) || !IsNativeId(rule.Id) || !ids.Add(rule.Id) ||
                rule.Name == null || rule.ParentId == null || rule.ParentId != "" &&
                !layout.Entries(rule.Scope).Any(g => g.Kind == EntryKind.Group && g.Id == rule.ParentId))
                throw new InvalidDataException("Native rule");
        }
        var scopes = new HashSet<Scope>();
        foreach (var order in layout.NativeOrder)
        {
            if (order == null || !Valid(order.Scope) || !scopes.Add(order.Scope) || order.Ids == null)
                throw new InvalidDataException("Native order");
            var custom = layout.Entries(order.Scope).Select(i => i.Id).ToHashSet();
            ids.Clear();
            foreach (var id in order.Ids)
                if (id == null || !ids.Add(id) || !IsNativeId(id) && !custom.Contains(id))
                    throw new InvalidDataException("Native order");
        }
    }

    public static bool HasChanges(Layout layout, Scope scope) =>
        layout.NativeRules.Any(r => scope.Includes(r.Scope)) || layout.NativeOrder.Any(o => scope.Includes(o.Scope)) ||
        layout.Items.Any(i => i.Branch != "" && scope.Includes(Scope.Of(i)));

    internal static IEnumerable<Scope> Scopes(Layout layout) =>
        layout.NativeOrder.Select(o => o.Scope).Concat(layout.NativeRules.Select(r => r.Scope))
            .Concat(layout.Items.Where(i => i.Branch != "").Select(Scope.Of))
            .Select(scope => scope with { Branch = "" }).Distinct();

    // Select the most specific edited suffix. Ordinary custom app shortcuts
    // still use MenuTarget.PopupItems and do not mask all-file overrides.
    public static Scope PopupScope(Layout layout, Scene scene, string[] paths)
    {
        if (layout.InheritNative && scene == Scene.File && paths.Length == 1)
        {
            var name = Path.GetFileName(paths[0]);
            foreach (var scope in Scopes(layout).Where(s => s.Scene == Scene.Extension)
                .OrderByDescending(s => s.Extension.Length))
                if (name.EndsWith(scope.Extension, StringComparison.OrdinalIgnoreCase)) return scope;
        }
        return new(scene, Surface.RightKit, "");
    }

    public static MenuEntry[] Merge(Layout layout, Scope scope, IReadOnlyList<MenuEntry> native)
    {
        if (!layout.InheritNative && scope.Branch != "") return [];
        var custom = layout.Entries(scope).Where(i => i.Kind != EntryKind.Native);
        if (!layout.InheritNative || native.Count == 0) return custom.ToArray();
        CheckSnapshot(scope, native);
        var edits = layout.NativeRules.Where(r => r.Scope == scope).ToDictionary(r => r.Id);
        var list = new List<MenuEntry>(native.Count);
        foreach (var item in native)
        {
            list.Add(!edits.TryGetValue(item.Id, out var edit) ? item : item with
            {
                Name = edit.Name == "" ? item.Name : edit.Name, Hidden = edit.Hidden, ParentId = edit.ParentId
            });
        }
        list.AddRange(custom);
        var order = layout.NativeOrder.FirstOrDefault(o => o.Scope == scope);
        if (order == null) return list.ToArray();
        var positions = order.Ids.Select((id, i) => (id, i)).ToDictionary(pair => pair.id, pair => pair.i);
        // The sort is stable, so new commands automatically appear in Shell
        // order, and missing ones are never synthesized from stale rules.
        return list.OrderBy(i => positions.GetValueOrDefault(i.Id, int.MaxValue)).ToArray();
    }

    internal static Layout StoreEdits(Layout layout, Scope scope, MenuEntry[] snapshot, List<MenuEntry> items,
        bool moved)
    {
        var live = snapshot.ToDictionary(i => i.Id);
        var custom = items.Where(i => i.Kind != EntryKind.Native).ToDictionary(i => i.Id);
        var rules = new List<NativeRule>();
        foreach (var rule in layout.NativeRules)
        {
            if (rule.Scope != scope) { rules.Add(rule); continue; }
            if (live.ContainsKey(rule.Id)) continue;
            // Even an unavailable command may belong to a deleted group.
            var kept = rule.ParentId != "" && !custom.ContainsKey(rule.ParentId)
                ? rule with { ParentId = "" } : rule;
            if (kept.Name != "" || kept.Hidden || kept.ParentId != "") rules.Add(kept);
        }
        foreach (var item in items.Where(i => i.Kind == EntryKind.Native))
        {
            if (!live.TryGetValue(item.Id, out var raw)) throw new InvalidOperationException("Missing native item");
            var alias = item.Name == raw.Name ? "" : item.Name;
            if (alias != "" || item.Hidden || item.ParentId != "")
                rules.Add(new(scope, item.Id, alias, item.Hidden, item.ParentId));
        }

        var order = layout.NativeOrder.Where(o => o.Scope != scope).ToList();
        var previous = layout.NativeOrder.FirstOrDefault(o => o.Scope == scope)?.Ids ?? [];
        if (moved && (live.Count > 0 || previous.Length > 0))
        {
            // Retain absent verbs in their slots while rearranging the rows
            // currently available to the editor. Never persist a display name.
            var pending = new Queue<string>(items.Select(i => i.Id));
            var ids = new List<string>();
            foreach (var id in previous)
            {
                if (IsNativeId(id) && !live.ContainsKey(id)) ids.Add(id);
                else if (pending.TryDequeue(out var next)) ids.Add(next);
            }
            ids.AddRange(pending);
            if (!ids.SequenceEqual(snapshot.Select(i => i.Id).Concat(custom.Keys)))
                order.Add(new(scope, ids.ToArray()));
        }
        else if (previous.Length > 0)
        {
            var kept = previous.Where(id => IsNativeId(id) || custom.ContainsKey(id)).ToArray();
            if (kept.Length > 0 && (kept.Length == previous.Length ||
                !kept.SequenceEqual(snapshot.Select(i => i.Id).Concat(custom.Keys))))
                order.Add(new(scope, kept));
        }
        return layout with { NativeRules = rules, NativeOrder = order };
    }
}
