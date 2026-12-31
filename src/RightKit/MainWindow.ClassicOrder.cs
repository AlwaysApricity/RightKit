using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

namespace RightKit;

public sealed partial class MainWindow
{
    // Packaged commands can keep their Modern inventory identity even when
    // projected onto the classic menu. Require an actual leaf in this view.
    private bool NativeOrderSource(MenuEntry item) => surface == Surface.Classic && !FolderEditor &&
        selectionMenu?.Nodes.GetValueOrDefault(item.Id) is { Enabled: true, Submenu: false, Default: false } &&
        (item.Kind != EntryKind.Native || selectionMenu.LeafIds.TryGetValue(item.Id, out var id) && !LeafRule(id).Hidden) &&
        ClassicOrder.Supports(item);

    // A Shell verb identifies a read-only landmark, not a movable command.
    // Its preview token is valid only for this selection and is never saved.
    private string? OrderTargetId(MenuEntry item)
    {
        if (surface != Surface.Classic || FolderEditor || item.Hidden || item.ExternalDisabled || item.IsCustom ||
            item.ParentId != "" || item.Branch != "" ||
            selectionMenu?.Nodes.GetValueOrDefault(item.Id) is not { Enabled: true } node) return null;
        if (NativeOrderSource(item) || node.Submenu && item.Id is ClassicPopupRule.Zip or ClassicPopupRule.WpsCloud &&
            ClassicPopupRule.Supports(item)) return item.Id;
        return item.Kind is EntryKind.Static or EntryKind.Native && !node.Checked
            ? ClassicOrder.SystemAnchor(node.Verb, node.Submenu) : null;
    }

    private bool NativeOrderTarget(MenuEntry item) => OrderTargetId(item) != null;

    private string OrderTitle(MenuEntry item) => PopupRule(item) is { } rule ?
        rule.Group != "" ? rule.Group : rule.Name != "" ? rule.Name : AnchorName(item) : AnchorName(item);

    private string OrderLabel(string id, string original) => ClassicLeaf.FromRowId(id) is { } leaf
        ? LeafRule(leaf).Display(LeafTitle(leaf)) : original;

    private string OrderDescription(ClassicOrder order) => OrderLabel(order.SourceId, order.Source) + "  ·  " +
        string.Format(lang.Culture, T(order.After ? "LiveAfter" : "LiveBefore"), OrderLabel(order.AnchorId, order.Anchor));

    private bool LocateOrder(ClassicOrder order, IReadOnlyList<MenuEntry> items, out int from, out int anchor, out int to)
    {
        // The label in the preview can be an alias. Resolve it only through
        // the verified leaf identity and still reject duplicate visible names.
        var labels = items.Select(r => r.Hidden || r.ParentId != "" ? "" :
            ClassicOrder.CanonicalTitle(r.Id, OrderTitle(r))).ToArray();
        return order.Locate(labels, out from, out anchor, out to) &&
            StringComparer.OrdinalIgnoreCase.Equals(items[from].Id, order.SourceId) && NativeOrderSource(items[from]) &&
            StringComparer.OrdinalIgnoreCase.Equals(OrderTargetId(items[anchor]), order.AnchorId) &&
            UniqueTitle(items[from], items) && UniqueTitle(items[anchor], items);
    }

    private IEnumerable<ClassicOrder> SelectionOrders(RightKit.Core.Layout layout)
    {
        if (surface != Surface.Classic || selectionMenu == null) return [];
        var type = scene == Scene.Extension ? extension :
            scene == Scene.File && selectionSample is { Paths.Length: 1 } sample ? Path.GetExtension(sample.Paths[0]) : "";
        return ClassicOrder.ForSelection(layout.ClassicOrders, scene, type);
    }

    private void PreviewOrders(MenuEntry[] found)
    {
        if (selectionMenu == null) return;
        var draft = editor.Current.Layout;
        // A captured popup is evidence of the actual outcome. Never mask a
        // skipped move by applying the saved order a second time in the UI.
        if (selectionSample?.Captured != null && draft.ClassicOrders.SequenceEqual(editor.Applied.ClassicOrders)) return;
        foreach (var order in SelectionOrders(draft))
        {
            if (!LocateOrder(order, found, out int from, out int anchor, out int to)) continue;
            selectionMenu.JoinSection(found[from], found[anchor]);
            if (from == to) continue;
            var row = found[from];
            if (from < to) Array.Copy(found, from + 1, found, from, to - from);
            else Array.Copy(found, to, found, to + 1, from - to);
            found[to] = row;
        }
    }

    private bool UniqueTitle(MenuEntry item, IReadOnlyList<MenuEntry>? items = null)
    {
        var title = OrderTitle(item);
        return title.Length > 0 && ClassicPopupRule.TextAllowed(title, 256) &&
            (ClassicLeaf.Identify(title) == null || selectionMenu?.LeafIds.ContainsKey(item.Id) == true) &&
            (items ?? rows).Count(r => !r.Hidden && r.ParentId.Length == 0 &&
                string.Equals(OrderTitle(r), title, StringComparison.OrdinalIgnoreCase)) == 1;
    }

    private void PlaceCommand(MenuEntry item, MenuEntry anchor, bool after)
    {
        if (!NativeOrderSource(item) || OrderTargetId(anchor) is not { } anchorId || item.Id == anchor.Id)
        {
            Alert(T("OrderUnsupported"), true);
            return;
        }
        if (!UniqueTitle(item) || !UniqueTitle(anchor))
        {
            Alert(T("OrderAmbiguous"), true);
            return;
        }
        selected = item.Id;
        opened = null;
        var target = anchorId != anchor.Id ? new MenuEntry
        {
            Id = anchorId, Name = AnchorName(anchor), Scene = anchor.Scene, Extension = anchor.Extension,
            Kind = EntryKind.Native, Surface = Surface.Classic
        } : ClassicPopupRule.Supports(anchor) ? anchor with { Name = AnchorName(anchor) } : anchor;
        // A captured menu already includes previous moves. Replaying a
        // replacement on top of it can strand neighbours at stale positions.
        if (selectionSample?.Captured != null) selectionSample = selectionSample with { Captured = null };
        CommitEdit(() => editor.OrderClassic(item, AnchorName(item), target, OrderTitle(anchor), after));
    }

    private void OrderControls(StackPanel panel, MenuEntry item, InspectorColors colors)
    {
        // The sample can inherit an order from another scope. Only edit or
        // reset a rule owned by the current page, never that inherited rule.
        var rule = editor.Current.Layout.ClassicOrders.FirstOrDefault(r =>
            r.InScope(item.Scene, item.Extension) && StringComparer.OrdinalIgnoreCase.Equals(r.SourceId, item.Id));
        bool movable = NativeOrderSource(item);
        if (movable)
        {
            var arrange = Btn("OrderNative", () => EditOrder(item, rule), "\uE8CB");
            arrange.HorizontalAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(arrange, "Classic.Order");
            panel.Children.Add(arrange);
        }
        if (rule != null)
        {
            panel.Children.Add(Text(OrderDescription(rule), 14, true, colors.Accent, true));
            if (!LocateOrder(rule, rows, out _, out _, out _))
                panel.Children.Add(Text(T("OrderInactive"), 14, false, colors.Secondary, true));
            else if (editor.Applied.ClassicOrders.Contains(rule))
            {
                var status = Text(T(classicPopups.Status(rule.Key)), 14, false, colors.Secondary, true);
                liveStatuses.Add((rule.Key, status));
                panel.Children.Add(status);
            }
            var reset = Btn("OrderReset", () =>
            {
                selectionSample = null;
                CommitEdit(() => editor.ResetClassicOrder(rule));
            }, "\uE7A7");
            reset.HorizontalAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(reset, "Classic.ResetOrder");
            panel.Children.Add(reset);
        }
        if (movable) panel.Children.Add(Text(T("OrderNativeHint"), 14, false, colors.Secondary, true));
    }

    private async void EditOrder(MenuEntry item, ClassicOrder? order)
    {
        if (busy || !NativeOrderSource(item)) return;
        if (!UniqueTitle(item)) { Alert(T("OrderAmbiguous"), true); return; }
        var targets = rows.Where(r => r.Id != item.Id && NativeOrderTarget(r) && UniqueTitle(r)).ToArray();
        if (targets.Length == 0) { Alert(T("OrderNoTarget"), true); return; }
        busy = true;
        try
        {
            var panel = Stack(spacing: 12);
            panel.Children.Add(DialogText(AnchorName(item), true, Teal));
            int index = order == null ? 0 : Array.FindIndex(targets, r =>
                StringComparer.OrdinalIgnoreCase.Equals(OrderTargetId(r), order.AnchorId));
            var target = Combo(targets.Select(OrderTitle).ToArray(), index, _ => { });
            target.Header = T("OrderTarget");
            if (index < 0) target.PlaceholderText = T("OrderTarget");
            AutomationProperties.SetAutomationId(target, "Classic.OrderTarget");
            var position = Combo([T("MoveBefore"), T("MoveAfter")], order?.After == true ? 1 : 0, _ => { });
            position.Header = T("LiveOrder");
            panel.Children.Add(target);
            panel.Children.Add(position);
            panel.Children.Add(DialogText(T("OrderNativeHint"), color: Muted));
            var dialog = CreateDialog(T("OrderNative"), T("Save"), panel);
            dialog.IsPrimaryButtonEnabled = index >= 0;
            target.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = target.SelectedIndex >= 0;
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && target.SelectedIndex >= 0)
                PlaceCommand(item, targets[target.SelectedIndex], position.SelectedIndex == 1);
        }
        catch (Exception error) { Fail(error); }
        finally { busy = false; }
    }
}
