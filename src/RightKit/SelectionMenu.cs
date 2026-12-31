using RightKit.Core;

namespace RightKit;

// A selected path is sample data, never a registry scope or a layout key.
// The projection lives in the editor only and owns no callable Shell tokens.
internal sealed class SelectionMenu
{
    internal Dictionary<string, NativeNode> Nodes { get; } = [];
    internal List<MenuEntry> Rows { get; } = [];
    internal Dictionary<string, string> LeafIds { get; } = [];
    private readonly Dictionary<int, int> sections = [];

    // The shell leaves dividers in place when a command moves. Give the
    // moved row its target's section so a new neighbour still draws the line.
    internal void JoinSection(MenuEntry item, MenuEntry anchor)
    {
        if (Nodes.TryGetValue(item.Id, out var source) && Nodes.TryGetValue(anchor.Id, out var target) &&
            sections.TryGetValue(target.Token, out int section)) sections[source.Token] = section;
    }

    internal bool HasDivider(int left, int right) => sections.TryGetValue(left, out int first) &&
        sections.TryGetValue(right, out int second) && first != second;

    // The preview row remains a non-callable native command with no registry
    // capabilities. The stable ID only identifies a display preference.
    internal void ApplyLeaves(Scope scope, IReadOnlyList<MenuEntry> registrations,
        IReadOnlyList<ClassicLeaf> draft, IReadOnlyList<ClassicLeaf> applied, NativeNode[]? capturedBaseline)
    {
        if (scope.Surface != Surface.Classic) return;
        var counts = Nodes.Values.Select(n => ClassicLeaf.Identify(n.Name)).OfType<string>()
            .CountBy(id => id).ToDictionary();
        bool Eligible(NativeNode node) => node is { Verb: "", Enabled: true, Separator: false,
            Submenu: false, Checked: false, Default: false };
        // Sync omits hidden commands. Keep them reachable under Show hidden
        // only if the same selection actually offers them in the Shell.
        if (capturedBaseline != null)
        {
            foreach (var rule in applied.Where(r => r.Hidden && !counts.ContainsKey(r.Id)))
            {
                var originals = capturedBaseline.Where(n => ClassicLeaf.Identify(n.Name) == rule.Id).ToArray();
                if (originals.Length != 1 || !Eligible(originals[0]) || !ClassicLeaf.Available(rule.Id, registrations)) continue;
                var key = ClassicLeaf.RowId(rule.Id);
                var original = originals[0] with { Token = int.MinValue + Rows.Count };
                Rows.Add(new MenuEntry { Id = key, Name = original.Name, Kind = EntryKind.Native,
                    Scene = scope.Scene, Extension = scope.Extension, Hidden = true });
                Nodes.Add(key, original);
                counts.Add(rule.Id, 1);
            }
        }
        for (int i = 0; i < Rows.Count; ++i)
        {
            var row = Rows[i];
            if (row.Kind != EntryKind.Native || !Nodes.TryGetValue(row.Id, out var node) || !Eligible(node) ||
                ClassicLeaf.Identify(node.Name) is not { } id || counts[id] != 1 ||
                !ClassicLeaf.Available(id, registrations)) continue;
            string key = ClassicLeaf.RowId(id);
            var rule = draft.FirstOrDefault(r => r.Id == id);
            bool observed = capturedBaseline != null && rule == applied.FirstOrDefault(r => r.Id == id);
            var title = observed ? node.PopupCaption.Length > 0 ? node.PopupCaption : node.Name :
                rule?.Display(node.Name) ?? node.Name;
            Rows[i] = row with { Id = key, Hidden = observed ? row.Hidden : rule?.Hidden == true };
            Nodes.Remove(row.Id);
            Nodes.Add(key, node with { Name = title });
            LeafIds.Add(key, id);
        }
    }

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

    // Coodesker contributes its desktop cascade after QueryContextMenu.
    // The captured popup is authoritative, including an absent entry.
    internal static NativeNode[] WithDesktopProvider(NativeNode[] menu, IReadOnlyList<MenuEntry> registrations, bool captured)
    {
        if (captured || registrations.FirstOrDefault(Coodesker.IsEntry) is not
            { Hidden: false, ExternalDisabled: false, Caps: Capability.Hide } provider) return menu;
        var match = new ClassicPopupRule(Coodesker.EntryId);
        if (menu.Any(n => match.Matches(n.Name))) return menu;
        return [new(-20, provider.Name, "", Submenu: true), new(-21, "", "", Separator: true), .. menu];
    }

    // Correlate two snapshots of the same root. Never use the index of a
    // visible command as a verb. Unrecognised and ambiguous captions are
    // display-only. Explorer owns the final order, visibility and dividers.
    internal static NativeNode[]? FromExplorer(Scene scene, NativeNode[] shell, NativeNode[] observed,
        params ClassicPopupRule[] active)
    {
        // Only undo a transient caption that this process actually applied
        // to this popup. The editor will overlay the current draft below.
        foreach (var rule in active)
        {
            string label = rule.Group != "" ? rule.Group : rule.Name;
            var originals = shell.Where(n => n.Submenu && rule.Matches(n.Name)).ToArray();
            if (label != "" && originals.Length == 1 && observed.Count(n => n.Submenu && n.Name == label) == 1)
                observed = observed.Select(n => n.Submenu && n.Name == label ? n with { Name = originals[0].Name } : n).ToArray();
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
            string icon = item.IconVisible == false ? "" : match?.Icon ?? "";
            if (item.IconVisible == true && icon.Length == 0 && item.Submenu &&
                item.Name is "火绒安全软件" or "火絨安全軟體")
                icon = shell.FirstOrDefault(n => ClassicLeaf.Identify(n.Name) == "huorong.scan")?.Icon ?? "";
            result.Add(item with { Token = result.Count + 1, Verb = match?.Verb ?? "", Icon = icon,
                Default = item.Default || item.MenuText.Length == 0 && match?.Default == true });
        }
        // A toolbar or submenu may open without changing the selection.
        // Unlike a drive, a mixed selection often has no default Open verb.
        bool Has(string verb) => result.Any(n => Equal(n.Verb, verb));
        if (scene is Scene.Background or Scene.Desktop)
        {
            // A view menu has no selection verbs. Reject nested cascades
            // and toolbars even when they belong to the same window.
            if (Has("cut") || Has("copy") || Has("delete") || Has("open")) return null;
            bool valid = scene == Scene.Desktop
                ? (Has("display") || Has("personalize")) && (Has("new") || Has("display") && Has("personalize"))
                : Has("properties") && Has("new");
            return valid ? [.. result] : null;
        }
        if (!Has("properties")) return null;
        if (scene == Scene.Folder && (!Has("open") || Has("format"))) return null;
        if (scene == Scene.Drive)
        {
            if (!Has("open") || (shell.Any(n => Equal(n.Verb, "format")) ? !Has("format")
                : !Has("link") && !Has("copy"))) return null;
        }
        else if (!Has("copy") || !(Has("cut") || Has("delete") || Has("link"))) return null;
        return [.. result];
    }

    internal static SelectionMenu Project(Scope scope, NativeNode[] menu, IReadOnlyList<MenuEntry> registrations,
        IEnumerable<MenuEntry> applied, IEnumerable<MenuEntry> draft, Func<MenuEntry, MenuEntry> preview)
    {
        var result = new SelectionMenu();
        // VS Code is registered on both surfaces with one shared identity.
        // Prefer the registration from this surface, without duplicating it
        // when hidden or losing its reversible rename operation.
        var sources = registrations.Where(e => e.Scene == scope.Scene && e.ParentId == "" && !e.IsCustom &&
            (scope.Scene != Scene.Extension || Equal(e.Extension, scope.Extension)) &&
            (scope.Surface == e.Surface || scope.Surface == Surface.Classic && e.Kind == EntryKind.Packaged))
            .OrderByDescending(e => e.Surface == scope.Surface).DistinctBy(e => e.Id, StringComparer.OrdinalIgnoreCase).ToArray();
        var byVerb = sources.Where(e => e.Surface == Surface.Classic && e.Kind == EntryKind.Static &&
            e.Id.StartsWith("classic:", StringComparison.OrdinalIgnoreCase))
            .ToLookup(e => e.Id[(e.Id.LastIndexOf('\\') + 1)..], StringComparer.OrdinalIgnoreCase);
        var counts = menu.Where(n => !n.Separator && n.Verb != "")
            .CountBy(n => n.Verb, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cloud = new ClassicPopupRule(ClassicPopupRule.WpsCloud);
        var desktop = new ClassicPopupRule(Coodesker.EntryId);
        MenuEntry? Resolve(NativeNode node)
        {
            if (scope is { Scene: Scene.Desktop, Surface: Surface.Classic } &&
                node is { Verb: "", Submenu: true } && desktop.Matches(node.Name) &&
                menu.Count(n => n.Submenu && desktop.Matches(n.Name)) == 1)
                return sources.FirstOrDefault(Coodesker.IsEntry);
            // The WPS cascade has no canonical verb. A unique submenu can
            // use our transient placement rule, never a registry write based
            // on its caption. Global blocking stays in the inventory.
            if (node.Verb == "" && node.Submenu && cloud.Matches(node.Name) &&
                menu.Count(n => n.Submenu && cloud.Matches(n.Name)) == 1 &&
                sources.FirstOrDefault(e => e.Id == cloud.Provider && ClassicPopupRule.Supports(e)) is { } provider)
                return provider with { Caps = Capability.None };
            if (node.Verb == "" || counts[node.Verb] != 1) return null;
            var verbs = byVerb[node.Verb];
            if (verbs.Any()) return !node.Submenu && verbs.Count() == 1 ? verbs.First() : null;
            if (node.Submenu && Equal(node.Verb, "SevenZip") && Equal(node.Name, "7-Zip"))
                return sources.FirstOrDefault(e => e.Id == ClassicPopupRule.Zip && ClassicPopupRule.Supports(e));
            if (!Guid.TryParse(node.Verb, out var id) || id == Guid.Empty) return null;
            var packages = sources.Where(e => e.Kind == EntryKind.Packaged &&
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
        int section = 0;
        foreach (var node in menu)
        {
            if (node.Separator) { ++section; continue; }
            result.sections[node.Token] = section;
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
                if (row.Icon != original.Icon) display = display with { Icon = "", IconVisible = null };
            }
            else
            {
                // Some bitmaps are only available in Explorer. A product hint
                // is for the icon alone, never a command or a write target.
                string iconId = node.Name.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase)
                    ? "{09A47860-11B0-4DA5-AFA5-26D86198A780}"
                    : node.Name.Contains("Acrobat", StringComparison.OrdinalIgnoreCase)
                    ? "{A6595CD1-BF77-430A-A452-18696685F7C7}"
                    : node.Name is "上传到百度网盘" or "整理网盘快捷入口" or "上傳到百度網盤" or "整理網盤快捷入口"
                    ? "{6D85624F-305A-491D-8848-C1927AA0D790}" : "";
                var hint = iconId == "" ? null : sources.FirstOrDefault(e =>
                    e.Kind == EntryKind.Handler && !e.Hidden && e.Clsid == iconId);
                var icon = hint == null ? null : ProviderNames.IconResources(hint).FirstOrDefault();
                row = new MenuEntry { Id = $"preview:{node.Token}:{node.Name}", Name = node.Name, Icon = icon ?? "",
                    Kind = EntryKind.Native, Scene = scope.Scene, Extension = scope.Extension, Surface = scope.Surface };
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
