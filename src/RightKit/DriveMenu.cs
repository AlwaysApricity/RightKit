using RightKit.Core;

namespace RightKit;

// A drive letter is sample data, never a registry scope or a layout key.
// The projection lives in the editor only and owns no callable Shell tokens.
internal sealed class DriveMenu
{
    internal Dictionary<string, NativeNode> Nodes { get; } = [];
    internal List<MenuEntry> Rows { get; } = [];

    // OnlyInBrowserWindow verbs are provided by Explorer's view. Use the
    // installed, localized labels and only fill missing slots beside Open.
    internal static NativeNode[] WithViewCommands(NativeNode[] shell, IReadOnlyList<MenuEntry> registrations)
    {
        int open = Array.FindIndex(shell, n => Equal(n.Verb, "open"));
        if (open < 0) return shell;
        var result = shell.ToList();
        int position = open + 1;
        void Add(string verb, int token)
        {
            int existing = result.FindIndex(n => Equal(n.Verb, verb));
            if (existing >= 0) { position = existing + 1; return; }
            var row = registrations.FirstOrDefault(e => !e.Hidden && e.Kind == EntryKind.Static &&
                Equal(e.Id, @"classic:Folder\shell\" + verb));
            if (row != null && row.Name.Length > 0 && !Equal(row.Name, verb))
                result.Insert(position++, new(token, row.Name, verb));
        }
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)) Add("opennewtab", -1);
        Add("opennewwindow", -2);
        return [.. result];
    }

    private static bool Equal(string a, string b) => StringComparer.OrdinalIgnoreCase.Equals(a, b);

    // Correlate two snapshots of the same root. Never use the index of a
    // visible command as a verb. Unrecognised and ambiguous captions are
    // display-only. Explorer owns the final order, visibility and dividers.
    internal static NativeNode[]? FromExplorer(NativeNode[] shell, NativeNode[] observed, ClassicPopupRule? activeZip = null)
    {
        // Only undo a transient caption that this process actually applied
        // to this popup. The editor will overlay the current draft below.
        if (activeZip is { Provider: ClassicPopupRule.Zip })
        {
            string label = activeZip.Group != "" ? activeZip.Group : activeZip.Name;
            if (label != "" && observed.Count(n => n.Submenu && n.Name == label) == 1)
                observed = observed.Select(n => n.Submenu && n.Name == label ? n with { Name = "7-Zip" } : n).ToArray();
        }
        static (string, bool) Key(NativeNode node) => (node.Name, node.Submenu);
        var source = shell.Where(n => !n.Separator).ToLookup(Key);
        var visible = observed.Where(n => !n.Separator).ToLookup(Key);
        var result = new List<NativeNode>();
        foreach (var item in observed)
        {
            var key = Key(item);
            var match = !item.Separator && visible[key].Count() == 1 && source[key].Count() == 1
                ? source[key].First() : null;
            result.Add(item with { Token = result.Count + 1, Verb = match?.Verb ?? "", Icon = match?.Icon ?? "",
                Default = item.Default || match?.Default == true });
        }
        // Reject background, toolbar and cascading menus even if the drive
        // is still selected behind the popup.
        if (!result.Any(n => Equal(n.Verb, "open")) || !result.Any(n => Equal(n.Verb, "properties")) ||
            (shell.Any(n => Equal(n.Verb, "format")) ? !result.Any(n => Equal(n.Verb, "format"))
                : !result.Any(n => Equal(n.Verb, "link") || Equal(n.Verb, "copy")))) return null;
        return [.. result];
    }

    internal static DriveMenu Project(NativeNode[] menu, IReadOnlyList<MenuEntry> registrations,
        IEnumerable<MenuEntry> applied, IEnumerable<MenuEntry> draft, Func<MenuEntry, MenuEntry> preview)
    {
        var result = new DriveMenu();
        var sources = registrations.Where(e => e.Scene == Scene.Drive && e.ParentId == "" && !e.IsCustom).ToArray();
        var byVerb = sources.Where(e => e.Surface == Surface.Classic && e.Kind == EntryKind.Static &&
            e.Id.StartsWith("classic:", StringComparison.OrdinalIgnoreCase))
            .ToLookup(e => e.Id[(e.Id.LastIndexOf('\\') + 1)..], StringComparer.OrdinalIgnoreCase);
        var counts = menu.Where(n => !n.Separator && n.Verb != "")
            .CountBy(n => n.Verb, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        MenuEntry? Resolve(NativeNode node)
        {
            if (node.Verb == "" || counts[node.Verb] != 1) return null;
            var verbs = byVerb[node.Verb];
            if (verbs.Any()) return !node.Submenu && verbs.Count() == 1 ? verbs.First() : null;
            if (node.Submenu && Equal(node.Verb, "SevenZip") && Equal(node.Name, "7-Zip"))
                return sources.FirstOrDefault(e => e.Id == ClassicPopupRule.Zip && ClassicPopupRule.Supports(e));
            if (!Guid.TryParse(node.Verb, out var id) || id == Guid.Empty) return null;
            var packages = sources.Where(e => e.Kind == EntryKind.Packaged && e.Surface == Surface.Modern &&
                Guid.TryParse(e.Clsid, out var clsid) && id == clsid).ToArray();
            return packages.Length == 1 ? packages[0] : null;
        }

        // Replace the *applied* RightKit block with the draft once. A deleted
        // command must not reappear as a read-only Shell row after editing.
        var children = applied.Where(e => !e.Hidden).ToLookup(e => e.ParentId);
        var own = children[""].Where(e => e.Kind == EntryKind.Custom ||
            e.Kind == EntryKind.Group && children[e.Id].Any(child => child.Kind == EntryKind.Custom)).ToArray();
        var ownVerbs = own.Select((e, i) => $"RightKit.{i:D5}.{e.Id}").ToHashSet(StringComparer.OrdinalIgnoreCase);
        int insertion = -1;
        foreach (var node in menu)
        {
            if (node.Separator) continue;
            if (ownVerbs.Contains(node.Verb) || node.Verb == "" && node.Submenu &&
                own.Any(e => e.Kind == EntryKind.Group && e.Name == node.Name) &&
                menu.Count(n => n.Submenu && n.Name == node.Name) == 1)
            {
                if (insertion < 0) insertion = result.Rows.Count;
                continue;
            }

            var original = Resolve(node);
            MenuEntry row;
            var display = node;
            if (original != null && !original.Hidden && !original.ExternalDisabled && used.Add(original.Id))
            {
                row = preview(original);
                if (row.Name != original.Name) display = display with { Name = row.Name };
                if (row.Icon != original.Icon) display = display with { Icon = "" };
            }
            else
            {
                // The Defender bitmap belongs to Explorer and may be absent
                // from an isolated host. Reuse only the installed icon resource.
                // A product caption never grants edit rights or invocation.
                var shield = node.Name.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase)
                    ? sources.FirstOrDefault(e => e.Kind == EntryKind.Handler && !e.Hidden &&
                        e.Clsid == "{09A47860-11B0-4DA5-AFA5-26D86198A780}")?.Icon : null;
                row = new MenuEntry { Id = $"drive-preview:{node.Token}:{node.Name}", Name = node.Name, Icon = shield ?? "",
                    Kind = EntryKind.Native, Scene = Scene.Drive, Surface = Surface.Classic };
            }
            result.Nodes.Add(row.Id, display);
            result.Rows.Add(row);
        }
        result.Rows.InsertRange(Math.Max(0, insertion), draft);
        // Hidden registrations and pending reveals may have no visible verb.
        // Keep them reachable without bringing back unrelated conditional rows.
        foreach (var source in sources)
        {
            if (used.Contains(source.Id)) continue;
            var row = preview(source);
            if (source.Hidden || row.Hidden || row.Name != source.Name || row.Icon != source.Icon)
                result.Rows.Add(row);
        }
        return result;
    }
}
