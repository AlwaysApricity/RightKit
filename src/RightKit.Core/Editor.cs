using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace RightKit.Core;

public enum MenuLook { Custom, Windows11, Classic, LiquidGlass, Minimal, Aurora }

// Read the optional preset independently so an unrecognized representation
// cannot make a saved layout (including all its commands) unusable.
internal sealed class MenuLookConverter : JsonConverter<MenuLook>
{
    public override MenuLook Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var value))
            return (MenuLook)value;
        reader.Skip();
        return MenuLook.Custom;
    }

    public override void Write(Utf8JsonWriter writer, MenuLook value, JsonSerializerOptions options) =>
        writer.WriteNumberValue((int)value);
}

public sealed record Appearance(int Theme = 0, int Color = 0, int Radius = 12, int Gap = 6, int Transparency = 6,
    [property: JsonConverter(typeof(MenuLookConverter))] MenuLook Look = MenuLook.Custom,
    int Width = 342, int FontSize = 15, int IconSize = 18, bool ShowIcons = true,
    int RowRadius = -1, int Padding = 7, bool Bold = false, bool ShowDividers = true,
    string AccentHex = "", string TintHex = "", bool Glass = false, int BorderWidth = 1,
    int MaxHeight = 0, int RowSpacing = 0)
{
    // Preserve a future numeric preset on disk while displaying the user's
    // existing custom settings in builds that do not support it yet.
    [JsonIgnore]
    public MenuLook ActiveLook => Enum.IsDefined(Look) ? Look : MenuLook.Custom;

    // Bounds are shared by local editing and the stricter portable format.
    // Keep automatic row rounding (-1) and the stored preset independent.
    public Appearance Sanitized() => this with
    {
        Theme = Math.Clamp(Theme, 0, 2), Color = Math.Clamp(Color, 0, 5),
        Radius = Math.Clamp(Radius, 0, 32), Gap = Math.Clamp(Gap, 0, 24),
        Transparency = Math.Clamp(Transparency, 0, 60), Width = Math.Clamp(Width, 240, 520),
        FontSize = Math.Clamp(FontSize, 12, 22), IconSize = Math.Clamp(IconSize, 14, 28),
        RowRadius = Math.Clamp(RowRadius, -1, 20), Padding = Math.Clamp(Padding, 4, 18),
        AccentHex = Hex(AccentHex), TintHex = Hex(TintHex), BorderWidth = Math.Clamp(BorderWidth, 0, 3),
        // Zero lets the monitor's work area set the limit. RowSpacing is
        // outside each row, independent of its internal vertical Gap.
        MaxHeight = MaxHeight <= 0 ? 0 : Math.Clamp(MaxHeight, 160, 1200),
        RowSpacing = Math.Clamp(RowSpacing, 0, 16)
    };

    private static string Hex(string? value) =>
        value is { Length: 6 } && value.All(char.IsAsciiHexDigit) ? value : "";
}

public sealed record Layout
{
    public int Version { get; init; } = 1;
    public Appearance Style { get; init; } = new();
    public List<MenuEntry> Items { get; init; } = [];
    public bool InheritNative { get; init; } = true;
    public List<NativeRule> NativeRules { get; init; } = [];
    public List<NativeOrder> NativeOrder { get; init; } = [];
    public List<ClassicPopupRule> ClassicPopups { get; init; } = [];
    public List<ClassicLeaf> ClassicLeaves { get; init; } = [];
    public List<ClassicOrder> ClassicOrders { get; init; } = [];
    public string Launcher { get; init; } = "";

    public static Layout Parse(string json)
    {
        if (string.IsNullOrEmpty(json)) return new();
        var layout = ReadSavedLayout(json);
        if (layout is not { Version: 1, Style: not null, Items: not null, NativeRules: not null, NativeOrder: not null } ||
            !ClassicPopupRule.ValidSet(layout.ClassicPopups) || !ClassicOrder.ValidSet(layout.ClassicOrders) ||
            !ClassicLeaf.ValidSet(layout.ClassicLeaves) ||
            layout.Items.Any(row => row == null || row.Kind is EntryKind.Native or EntryKind.External ||
                row.Id == Coodesker.EntryId || !ClassicMenus.ValidStateBinding(row)))
            throw new InvalidDataException("Layout");
        NativeLayout.Validate(layout);
        return layout with { Style = layout.Style.Sanitized() };
    }

    // A wrong JSON type in a single optional appearance field should not
    // prevent access to saved commands. Only allocate a DOM for that case.
    private static Layout? ReadSavedLayout(string json)
    {
        const string prefix = "$.Style.";
        JsonObject? repaired = null;
        while (true)
        {
            try { return repaired == null ? JsonSerializer.Deserialize<Layout>(json) : repaired.Deserialize<Layout>(); }
            catch (JsonException error) when (error.Path?.StartsWith(prefix, StringComparison.Ordinal) == true)
            {
                repaired ??= JsonNode.Parse(json)!.AsObject();
                if (repaired[nameof(Style)] is not JsonObject style || !style.Remove(error.Path[prefix.Length..])) throw;
            }
        }
    }

    public IEnumerable<MenuEntry> Entries(Scope scope) => Items.Where(x => Scope.Of(x) == scope);
}

// Use the optional argument for old layouts without Branch. A struct's
// parameterless constructor would otherwise leave that property null.
[method: JsonConstructor]
public readonly record struct Scope(Scene Scene, Surface Surface, string Extension, string Branch = "")
{
    public static Scope Of(MenuEntry entry) => new(entry.Scene, entry.Surface, entry.Extension, entry.Branch);

    internal bool Includes(Scope other) => this == other || Branch == "" && this == (other with { Branch = "" });
}

public record Change(string Action, string Name, Scene? Scene);
public record EditPair(MenuEntry Before, MenuEntry After);
public sealed record Draft(Layout Layout, Dictionary<string, EditPair> Changes, List<Change> Steps)
{
    public IReadOnlyList<RegistryEdit> Writes { get; init; } = [];
}

/// <summary>Stages menu operations without modifying Explorer. All persistence goes through TransactionStore.</summary>
public sealed class Editor
{
    private readonly TransactionStore store;
    private readonly Stack<Draft> undo = new();
    private readonly Stack<Draft> redo = new();
    private Layout applied;
    private string originalJson;
    private Scope nativeScope;
    private MenuEntry[] nativeRows = [];
    public Draft Current { get; private set; }
    public bool Dirty => Current.Steps.Count > 0;
    public bool RequiresReview => Current.Steps.Any(step => step.Action is "PortableImport" or "BatchHide" or "BatchReveal");
    // The footer applies the entire draft, even when the current page shows
    // only the independent menu. Keep system writes behind the review page.
    public bool CanQuickApply => Dirty && !RequiresReview && Current.Writes.Count == 0;
    public bool CanRedo => redo.Count > 0;
    // A fully undone draft can still contain redo steps. Hiding the menu
    // must neither lose them nor replay an invisible layout modification.
    public bool CanRedoWithoutMenu => redo.TryPeek(out var next) &&
        next.Layout.Style == Current.Layout.Style &&
        next.Layout.InheritNative == Current.Layout.InheritNative &&
        (next.Layout.Launcher.Length == 0 || next.Layout.Launcher == Current.Layout.Launcher) &&
        next.Layout.NativeRules.SequenceEqual(Current.Layout.NativeRules) &&
        next.Layout.NativeOrder.SequenceEqual(Current.Layout.NativeOrder) &&
        next.Layout.Items.Where(x => x.Surface == Surface.RightKit)
            .SequenceEqual(Current.Layout.Items.Where(x => x.Surface == Surface.RightKit)) &&
        next.Steps[^1].Action != "PortableImport";
    public Layout Applied => applied;

    public Editor(TransactionStore store)
    {
        this.store = store;
        originalJson = store.ReadLayout();
        applied = Layout.Parse(originalJson);
        Current = new(applied, new(StringComparer.OrdinalIgnoreCase), []);
    }

    public void Reload()
    {
        var text = store.ReadLayout();
        var layout = Layout.Parse(text);
        originalJson = text;
        applied = layout;
        Discard();
    }

    public void Discard()
    {
        Current = new(applied, new(StringComparer.OrdinalIgnoreCase), []);
        undo.Clear();
        redo.Clear();
    }

    public void Undo()
    {
        if (!undo.TryPop(out var old)) return;
        redo.Push(Current);
        Current = old;
    }

    public void Redo()
    {
        if (!redo.TryPop(out var next)) return;
        undo.Push(Current);
        Current = next;
    }

    // Keep a single transient editor snapshot. A menu open in Explorer has its
    // own lifetime, and may have different verbs for the same location.
    public void SetNative(Scope scope, IReadOnlyList<MenuEntry> native)
    {
        NativeLayout.CheckSnapshot(scope, native);
        nativeScope = scope;
        nativeRows = [.. native];
    }

    public bool CanRestoreNative(Scope scope) => NativeLayout.HasChanges(Current.Layout, scope);

    public void RestoreNative(Scope scope)
    {
        if (!CanRestoreNative(scope)) return;
        var layout = Current.Layout with
        {
            // Root groups belong to the user's independent layout. Branch
            // groups and separators exist solely to organize these verbs.
            Items = Current.Layout.Items.Where(i => i.Branch == "" || !scope.Includes(Scope.Of(i))).ToList(),
            NativeRules = Current.Layout.NativeRules.Where(r => !scope.Includes(r.Scope)).ToList(),
            NativeOrder = Current.Layout.NativeOrder.Where(o => !scope.Includes(o.Scope)).ToList()
        };
        Stage(Current with { Layout = layout }, new("RestoreNative", scope.Extension, scope.Scene));
    }

    public void SetInheritNative(bool enabled)
    {
        if (Current.Layout.InheritNative == enabled) return;
        Stage(Current with { Layout = Current.Layout with { InheritNative = enabled } },
            new("InheritNative", "", null));
    }

    public static string Identity(MenuEntry item) =>
        item.Can(Capability.Block) && Guid.TryParse(item.Clsid, out var id) ? "block:" + id.ToString("N") : item.Id;

    // Handler and packaged entries read the same Blocked value even when only
    // one of them can write it. Never use this display key to authorize edits.
    internal static string VisibilityKey(MenuEntry item) =>
        item.Kind is EntryKind.Handler or EntryKind.Packaged &&
        Guid.TryParse(item.Clsid, out var id) && id != Guid.Empty ? "block:" + id.ToString("N") : item.Id;

    public MenuEntry Preview(MenuEntry item)
    {
        if (item.ExternalDisabled) return item;
        if (!Current.Changes.TryGetValue(VisibilityKey(item), out var pair)) return item;
        if (VSCodeMenu.IsCommand(item) && VSCodeMenu.IsCommand(pair.Before) && pair.Before.Name != pair.After.Name)
            return item with { Hidden = pair.After.Hidden, Name = pair.After.Name };
        return pair.Before.Can(Capability.Block) || pair.Before.Kind == EntryKind.External
            ? item with { Hidden = pair.After.Hidden }
            : item with { Hidden = pair.After.Hidden, Name = pair.After.Name, Icon = pair.After.Icon,
                ShellCaption = pair.Before.Name == pair.After.Name ? item.ShellCaption : "" };
    }

    public void Update(MenuEntry before, MenuEntry after, string action)
    {
        if (before.Id != after.Id || before.Kind != after.Kind || before.Surface != after.Surface)
            throw new ArgumentException(nameof(after));
        if (before == after) return;
        if (before.CommandStateHandler != after.CommandStateHandler ||
            before.CommandStateHandler != "" && after != (before with
                { Name = after.Name, Hidden = after.Hidden, ParentId = before.IsCustom ? after.ParentId : before.ParentId }))
            throw new InvalidOperationException(nameof(Capability));
        if (before.Kind == EntryKind.External && (!Coodesker.IsEntry(before) || !before.Can(Capability.Hide) ||
            after != (before with { Hidden = after.Hidden })))
            throw new InvalidOperationException(nameof(Capability));
        if (before.IsCustom)
        {
            Replace(Scope.Of(before), items =>
            {
                var index = items.FindIndex(i => i.Id == before.Id);
                if (index < 0) throw new InvalidOperationException("Missing");
                if (items[index].CommandStateHandler != after.CommandStateHandler)
                    throw new InvalidOperationException(nameof(Capability));
                items[index] = after;
            }, new(action, after.Kind == EntryKind.Native && before.Name == after.Name ? "" : after.Name, after.Scene));
            return;
        }
        var changes = new Dictionary<string, EditPair>(Current.Changes, StringComparer.OrdinalIgnoreCase);
        MergeUpdate(changes, before, after);
        var layout = Current.Layout;
        if (before.Name != after.Name && layout.ClassicOrders.Count > 0)
            layout = layout with { ClassicOrders = layout.ClassicOrders.Select(r => r.Renamed(before.Id, after.Name)).ToList() };
        Stage(Current with { Changes = changes, Layout = layout }, new(action, before.Name, before.Scene));
    }

    private static void MergeUpdate(Dictionary<string, EditPair> changes, MenuEntry before, MenuEntry after)
    {
        var key = Identity(before);
        var source = changes.TryGetValue(key, out var pending) ? pending.Before : before;
        var target = source with { Hidden = after.Hidden, Name = after.Name, Icon = after.Icon };
        if (source.Can(Capability.Block) || source.Kind == EntryKind.External)
            target = source with { Hidden = after.Hidden };
        if (VSCodeMenu.IsCommand(source))
        {
            var name = VSCodeMenu.IsCommand(before) && before.Name != after.Name
                ? after.Name : pending?.After.Name ?? source.Name;
            target = target with { Name = name };
        }
        if (target == source) changes.Remove(key);
        else changes[key] = new(source, target);
    }

    public static bool CanBatchVisibility(MenuEntry item) =>
        item is { Surface: Surface.Classic, Kind: EntryKind.Static, Clsid.Length: 0, ExternalDisabled: false } &&
        item.Can(Capability.Hide) && !item.Can(Capability.Block);

    // Only selected, reversible classic verbs. A shared path is one write and
    // the whole operation is one undo step, including pending names and icons.
    public void SetVisibility(IReadOnlyList<MenuEntry> selected, bool hidden)
    {
        if (selected.Count == 0 || selected.Any(e => !CanBatchVisibility(e))) throw new ArgumentException(nameof(selected));
        var changes = new Dictionary<string, EditPair>(Current.Changes, StringComparer.OrdinalIgnoreCase);
        var names = new List<string>();
        foreach (var row in selected.DistinctBy(Identity, StringComparer.OrdinalIgnoreCase))
        {
            var item = Preview(row);
            if (item.Hidden == hidden) continue;
            MergeUpdate(changes, item, item with { Hidden = hidden });
            names.Add(item.Name);
        }
        if (names.Count == 0) return;
        var summary = names.GroupBy(name => name).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} × {g.Count()}");
        Stage(Current with { Changes = changes }, new(hidden ? "BatchHide" : "BatchReveal", string.Join(" / ", summary), null));
    }

    public void SetStyle(Appearance style)
    {
        style = style.Sanitized();
        if (style == Current.Layout.Style) return;
        Stage(Current with { Layout = Current.Layout with { Style = style } }, new("Appearance", "", null));
    }

    public void SetClassicLeaf(ClassicLeaf rule)
    {
        if (!rule.Valid) throw new ArgumentException(nameof(rule));
        var previous = Current.Layout.ClassicLeaves;
        var prior = previous.FirstOrDefault(r => r.Id == rule.Id);
        if (prior == rule || prior == null && rule.Original) return;
        var next = previous.Where(r => r.Id != rule.Id).ToList();
        if (!rule.Original) next.Add(rule);
        if (!ClassicLeaf.ValidSet(next)) throw new ArgumentException(nameof(rule));
        next.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        var layout = Current.Layout with { ClassicLeaves = next };
        Push(Current with { Layout = layout }, new(rule.Original ? "LeafReset" : "LeafEdit",
            ClassicLeaf.Caption(rule.Id), null));
    }

    public void ArrangePopup(MenuEntry entry, ClassicPopupRule rule)
    {
        if (!ClassicPopupRule.Supports(entry) || rule.Provider != entry.Id || !rule.Valid)
            throw new ArgumentException(nameof(rule));
        var prior = Current.Layout.ClassicPopups.FirstOrDefault(r => r.Provider == entry.Id);
        if (prior == rule || prior == null && rule.Original) return;
        var rules = Current.Layout.ClassicPopups.Where(r => r.Provider != entry.Id).ToList();
        if (!rule.Original) rules.Add(rule);
        rules.Sort((a, b) => string.CompareOrdinal(a.Provider, b.Provider));
        var layout = Current.Layout with { ClassicPopups = rules };
        if (layout.ClassicOrders.Any(o => o.AnchorId == entry.Id))
        {
            // A group replaces the provider at the root. Remember the Shell
            // caption, even when a later reset comes from the inventory.
            var replacement = rule.Group != "" ? rule.Group : rule.Name;
            ClassicOrder UpdateAnchor(ClassicOrder order)
            {
                if (order.AnchorId != entry.Id) return order;
                var original = order.OriginalAnchor != "" ? order.OriginalAnchor :
                    rule.Matches(order.Anchor) ? order.Anchor : entry.Name;
                if (!rule.Matches(original)) return order;
                var revised = order.Renamed(entry.Id, replacement != "" ? replacement : original);
                return revised with { OriginalAnchor = revised.Anchor == original ? "" : original };
            }
            layout = layout with { ClassicOrders = layout.ClassicOrders.Select(UpdateAnchor).ToList() };
        }
        Push(Current with { Layout = layout }, new(rule.Original ? "LiveReset" : "LiveEdit",
            string.Join(" › ", new[] { rule.Group, rule.Name.Length > 0 ? rule.Name : entry.Name }
                .Where(s => s.Length > 0)), entry.Scene));
    }

    public void OrderClassic(MenuEntry item, string title, MenuEntry anchor, string anchorTitle, bool after)
    {
        var order = new ClassicOrder(item.Scene, item.Extension, item.Id, title, anchor.Id, anchorTitle, after);
        if (order.AnchorSubmenu && anchor.Name != anchorTitle && new ClassicPopupRule(anchor.Id).Matches(anchor.Name))
            order = order with { OriginalAnchor = anchor.Name };
        if (!ClassicOrder.Supports(item) || anchor.Hidden ||
            !(order.AnchorSubmenu ? ClassicPopupRule.Supports(anchor) : ClassicOrder.Supports(anchor)) ||
            !order.InScope(anchor.Scene, anchor.Extension) || !order.Valid)
            throw new ArgumentException(nameof(order));
        var existing = Current.Layout.ClassicOrders;
        if (existing.LastOrDefault() == order) return;
        // A reverse drag between the same two commands supersedes the
        // previous relationship. Keep every unrelated scene intact.
        var same = StringComparer.OrdinalIgnoreCase;
        var next = existing.Where(r => !r.InScope(order.Scene, order.Extension) ||
            !(same.Equals(r.SourceId, item.Id) || same.Equals(r.SourceId, anchor.Id) && same.Equals(r.AnchorId, item.Id))).ToList();
        next.Add(order);
        if (!ClassicOrder.ValidSet(next)) throw new ArgumentException(nameof(order));
        Push(Current with { Layout = Current.Layout with { ClassicOrders = next } },
            new("OrderNative", after ? $"{anchorTitle} → {title}" : $"{title} → {anchorTitle}", item.Scene));
    }

    public void ResetClassicOrder(ClassicOrder order)
    {
        var next = Current.Layout.ClassicOrders.Where(r => r != order).ToList();
        if (next.Count == Current.Layout.ClassicOrders.Count) return;
        Push(Current with { Layout = Current.Layout with { ClassicOrders = next } },
            new("OrderReset", order.Source, order.Scene));
    }

    public void ImportPortable(PortableLayout backup)
    {
        var layout = backup.Merge(Current.Layout);
        // Independent rows cannot affect registry plans. Keep pending edits and
        // their captured originals exactly as they were before the import.
        Push(Current with { Layout = layout }, new("PortableImport", "", null));
    }

    public void SetLauncher(string program)
    {
        if (program == Current.Layout.Launcher) return;
        Stage(Current with { Layout = Current.Layout with { Launcher = program } },
            new(program.Length > 0 ? "EnableLauncher" : "DisableLauncher", "", null));
    }

    public void Add(MenuEntry item) => Replace(Scope.Of(item), items =>
    {
        // Keep a new drop target visible even with dozens of inherited verbs.
        if (item.Kind == EntryKind.Group && items.Any(i => i.Kind == EntryKind.Native))
            items.Insert(0, item);
        else items.Add(item);
    }, new("Add", item.Name, item.Scene), newGroup: item.Kind == EntryKind.Group);

    // A command may be present independently on each surface and file type, but
    // moving or renaming it inside one layout must not make it importable twice.
    public MenuEntry? Imported(MenuEntry source, Surface destination) =>
        Current.Layout.Entries(new(source.Scene, destination, source.Extension)).FirstOrDefault(i =>
            i.OriginId.Length != 0 && StringComparer.OrdinalIgnoreCase.Equals(i.OriginId, source.Id));

    public bool CanImport(MenuEntry source, Surface destination, bool hideOriginals) =>
        Imported(source, destination) == null &&
        TryImport(Preview(source), destination, hideOriginals, out _);

    private static bool TryImport(MenuEntry source, Surface destination, bool hideOriginals, out MenuEntry copy)
    {
        copy = null!;
        if (destination is not (Surface.Classic or Surface.RightKit)) return false;
        if (source.CommandStateHandler != "" && destination != Surface.Classic) return false;
        if (hideOriginals && (destination != Surface.Classic || source.Hidden ||
            !ClassicMenus.SingleLocation(source))) return false;
        return ClassicMenus.TryCopyCommand(source, out copy);
    }

    private static void HideSource(Dictionary<string, EditPair> changes, MenuEntry source)
    {
        var key = Identity(source);
        var original = changes.TryGetValue(key, out var pending) ? pending.Before : source;
        var hidden = original with { Hidden = true, Name = source.Name, Icon = source.Icon };
        if (hidden == original) changes.Remove(key);
        else changes[key] = new(original, hidden);
    }

    /// <summary>
    /// Insert an ordered batch before/after a managed sibling, or append to the group.
    /// No underlying registration changes until Apply. A failed conversion rejects
    /// the whole batch; existing copies are kept in place and never hidden implicitly.
    /// </summary>
    public IReadOnlyList<MenuEntry> ImportCommands(IReadOnlyList<MenuEntry> sources, Surface destination,
        bool hideOriginals, string parentId = "", string? targetId = null, bool below = false)
    {
        if (sources.Count == 0) return [];
        var scope = Scope.Of(sources[0]);
        var target = scope with { Surface = destination };
        var changes = new Dictionary<string, EditPair>(Current.Changes, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var copies = new List<MenuEntry>();
        foreach (var row in sources)
        {
            if (Scope.Of(row) != scope) throw new InvalidOperationException("Mixed sources");
            if (!seen.Add(row.Id) || Imported(row, destination) != null) continue;
            var source = Preview(row);
            if (!TryImport(source, destination, hideOriginals, out var copy))
                throw new InvalidOperationException("Import is not available");
            copies.Add(copy with { Surface = destination, ParentId = parentId });
            if (hideOriginals) HideSource(changes, source);
        }
        if (copies.Count == 0) return [];

        string action = hideOriginals ? "CopyAndHide" : destination == Surface.Classic ? "CopyClassic" : "Import";
        Replace(target, items =>
        {
            if (parentId != "" && !items.Any(i => i.Id == parentId && i.Kind == EntryKind.Group && !i.Hidden))
                throw new InvalidOperationException("Invalid group");
            int index = targetId == null ? items.Count : items.FindIndex(i => i.Id == targetId && i.ParentId == parentId);
            if (index < 0) throw new InvalidOperationException("Missing");
            items.InsertRange(index + (below && index < items.Count ? 1 : 0), copies);
        }, new(action, string.Join(", ", copies.Select(i => i.Name)), scope.Scene), changes);
        return copies;
    }

    public void CopyAndHide(MenuEntry source, MenuEntry copy)
    {
        // Only a verified, single-location static verb can be replaced. Never
        // implicitly block a whole handler or hide commands in other locations.
        if (!CanImport(source, Surface.Classic, true) ||
            copy.Kind != EntryKind.Custom || copy.Surface != Surface.Classic || Scope.Of(copy) != Scope.Of(source) ||
            !Current.Layout.Items.Any(g => g.Id == copy.ParentId && g.Kind == EntryKind.Group && !g.Hidden &&
                Scope.Of(g) == Scope.Of(copy))) throw new InvalidOperationException("Replacement is not available");
        var changes = new Dictionary<string, EditPair>(Current.Changes, StringComparer.OrdinalIgnoreCase);
        HideSource(changes, Preview(source));
        Replace(Scope.Of(copy), list => list.Add(copy with { OriginId = source.Id }),
            new("CopyAndHide", source.Name, source.Scene), changes);
    }

    public void Remove(MenuEntry item)
    {
        if (item.Kind == EntryKind.Native)
        {
            Update(item, item with { Hidden = true }, "Hide");
            return;
        }
        Replace(Scope.Of(item), items =>
        {
            for (int i = 0; i < items.Count; i++)
                if (items[i].ParentId == item.Id) items[i] = items[i] with { ParentId = "" };
            items.RemoveAll(i => i.Id == item.Id);
        }, new("Remove", item.Name, item.Scene));
    }

    public void Move(MenuEntry item, string parent, string? targetId = null, bool below = false)
    {
        if (item.Id == targetId || item.Id == parent) return;
        Replace(Scope.Of(item), items =>
        {
            var existing = items.Single(i => i.Id == item.Id);
            items.Remove(existing);
            var index = targetId == null ? items.Count : items.FindIndex(i => i.Id == targetId && i.ParentId == parent);
            if (index < 0) throw new InvalidOperationException("Missing");
            items.Insert(index + (below && index < items.Count ? 1 : 0), existing with { ParentId = parent });
        }, new("Move", item.Kind == EntryKind.Native ? "" : item.Name, item.Scene));
    }

    private void Replace(Scope scope, Action<List<MenuEntry>> mutate, Change step,
        Dictionary<string, EditPair>? changes = null, bool newGroup = false)
    {
        var layout = Current.Layout;
        var native = scope == nativeScope && layout.InheritNative ? nativeRows : [];
        var items = native.Length == 0 ? layout.Entries(scope).ToList()
            : NativeLayout.Merge(layout, scope, native).ToList();
        mutate(items);
        if (items.Any(i => !i.IsCustom || i.Id.Length == 0 || Scope.Of(i) != scope ||
            i.Kind != EntryKind.Native && (!NativeLayout.ValidItem(i) || !ClassicMenus.ValidStateBinding(i)) ||
            (i.ParentId != "" && (i.Kind == EntryKind.Group || !items.Any(p => p.Id == i.ParentId && p.Kind == EntryKind.Group)))))
            throw new InvalidOperationException("Invalid group");
        if (items.Where(i => i.OriginId.Length != 0).GroupBy(i => i.OriginId, StringComparer.OrdinalIgnoreCase)
            .Any(g => g.Count() > 1)) throw new InvalidOperationException("Duplicate source");
        var all = layout.Items.Where(i => Scope.Of(i) != scope).Concat(items.Where(i => i.Kind != EntryKind.Native)).ToList();
        if (all.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != all.Count)
            throw new InvalidOperationException("Duplicate ID");
        if (scope.Surface == Surface.RightKit)
            layout = NativeLayout.StoreEdits(layout, scope, native, items, step.Action == "Move" ||
                newGroup && native.Length > 0);
        Stage(Current with { Changes = changes ?? Current.Changes, Layout = layout with { Items = all } }, step);
    }

    private void Stage(Draft next, Change step)
    {
        var plans = new List<RegistryEdit>();
        foreach (var pair in next.Changes.Values)
        {
            if (pair.Before.Kind == EntryKind.External) plans.Add(Coodesker.Plan(pair.Before, pair.After));
            else if (pair.Before.Can(Capability.Block))
            {
                plans.AddRange(ModernMenus.PlanBlock(pair.Before, pair.After.Hidden));
                if (pair.Before.Name != pair.After.Name) plans.Add(VSCodeMenu.Rename(pair));
            }
            else plans.AddRange(ClassicMenus.Plan(pair.Before, pair.After));
        }

        foreach (var scope in applied.Items.Concat(next.Layout.Items).Select(Scope.Of).Distinct())
        {
            if (scope.Surface != Surface.Classic) continue;
            var before = applied.Entries(scope).ToArray();
            var after = next.Layout.Entries(scope).ToArray();
            if (!before.SequenceEqual(after)) plans.AddRange(ClassicMenus.PlanCustom(scope.Scene, scope.Extension, before, after));
        }
        if (next.Layout.Launcher != applied.Launcher)
            plans.AddRange(Launcher.Plan(applied.Launcher, next.Layout.Launcher));

        // Keep the first observed value even if the user re-edits the same field.
        var old = Current.Writes.ToDictionary(Key, StringComparer.OrdinalIgnoreCase);
        var writes = plans.GroupBy(Key, StringComparer.OrdinalIgnoreCase).Select(group =>
        {
            var edit = group.Last();
            if (group.Any(other => other.Value != edit.Value || other.Expand != edit.Expand || other.DWord != edit.DWord))
                throw new InvalidOperationException("Conflicting edits");
            return old.TryGetValue(group.Key, out var captured)
                ? captured with { Value = edit.Value, Expand = edit.Expand, DWord = edit.DWord } : TransactionStore.Capture(edit);
        }).ToArray();

        Push(next with { Writes = writes }, step);
    }

    private void Push(Draft next, Change step)
    {
        undo.Push(Current);
        redo.Clear();
        Current = next with { Steps = [.. Current.Steps, step] };
    }

    private static string Key(RegistryEdit edit) => edit.Path + "\0" + edit.Name;

    public bool Apply()
    {
        if (!Dirty) return false;
        string updated = Current.Layout == applied ? originalJson : JsonSerializer.Serialize(Current.Layout);
        // Moving a row away and back can create different List instances.
        // Do not turn that into an edit to a legacy or empty layout file.
        if (updated != originalJson && updated == JsonSerializer.Serialize(applied)) updated = originalJson;
        ClassicMenus.VerifyStateBindings(Current, false);
        foreach (var pair in Current.Changes.Values) ClassicMenus.Verify(pair, false);
        bool committed = store.Apply(JsonSerializer.Serialize(Current.Steps), originalJson, updated, Current.Writes, () =>
        {
            foreach (var pair in Current.Changes.Values) ClassicMenus.Verify(pair, true);
            ClassicMenus.VerifyStateBindings(Current, true);
        });
        Reload();
        return committed;
    }
}
