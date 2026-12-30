using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;
using System.Text.Json;
using static Microsoft.UI.Xaml.HorizontalAlignment;

namespace RightKit;

public sealed partial class MainWindow
{
    private string? historySelection;

    private void Review()
    {
        var back = Btn("Back", () => Navigate(reviewReturn), "\uE72B");
        back.HorizontalAlignment = Right;
        PageTitle.Children.Add(back);

        var draft = editor.Current;
        var main = Stack(false, 16);
        var changes = Stack(false, 12);
        var undo = Btn("Undo", () =>
        {
            editor.Undo();
            Navigate(editor.Dirty ? "Review" : reviewReturn);
        }, "\uE7A7");
        undo.IsEnabled = editor.Dirty;
        changes.Children.Add(Row(Text(T("ChangeList"), 18, true), undo));
        foreach (var step in draft.Steps)
        {
            changes.Children.Add(Rule());
            changes.Children.Add(ChangeRow(step));
        }

        // The steps are the editing gestures. The writes are the smaller set
        // of final physical changes after repeated edits have been combined.
        var writes = draft.Writes.Select(edit => new HistoryValue(edit.Path, edit.Name,
            edit.Expected ?? new(null), edit.Value == null ? new(null) :
                new(edit.Value, edit.Expand, edit.DWord), null))
            .Where(w => w.Before != w.After).ToArray();
        var summary = Stack(spacing: 12);
        summary.Children.Add(Text(T("Locations"), 18, true));
        if (draft.Steps.Any(s => s.Action == "PortableImport")) summary.Children.Add(HistoryNote(T("PortableWarn"), true));
        var locations = draft.Steps.Where(s => s.Scene.HasValue).Select(s => T(s.Scene.ToString()!))
            .Concat(draft.Changes.Values.SelectMany(p => p.Before.Locations).Select(T))
            .Distinct().ToArray();
        if (locations.Length > 0)
            summary.Children.Add(Text(string.Join("  /  ", locations), 14, false, Muted, true));
        if (draft.Changes.Values.Any(p => VSCodeMenu.IsCommand(p.Before) && p.Before.Can(Capability.Rename)))
            summary.Children.Add(HistoryNote(T("VSCodeShared"), true));
        if (draft.Changes.Values.Any(p => p.Before.Can(Capability.Block) && !p.Before.Can(Capability.Rename)))
            summary.Children.Add(HistoryNote(T("Shared"), true));
        if (draft.Changes.Values.Any(p => p.Before.Kind == EntryKind.OpenWith))
            summary.Children.Add(HistoryNote(T("OpenWithWarning"), true));
        if (draft.Changes.Values.Any(p => Coodesker.IsEntry(p.Before)))
            summary.Children.Add(HistoryNote(T("CoodeskerNote"), false));
        if (!draft.Layout.ClassicPopups.SequenceEqual(editor.Applied.ClassicPopups))
        {
            summary.Children.Add(HistoryNote(T("LiveHint"), false));
            foreach (var rule in draft.Layout.ClassicPopups.Except(editor.Applied.ClassicPopups))
                summary.Children.Add(Text(PopupDescription(rule), 14, true, Teal, true));
        }
        if (!draft.Layout.ClassicLeaves.SequenceEqual(editor.Applied.ClassicLeaves))
        {
            summary.Children.Add(HistoryNote(T("LeafHint"), false));
            foreach (var leaf in draft.Layout.ClassicLeaves.Except(editor.Applied.ClassicLeaves))
                summary.Children.Add(Text(LeafTitle(leaf.Id) + " · " + (leaf.Hidden ? T("Hide") :
                    leaf.Display(LeafTitle(leaf.Id))), 14, true, Teal, true));
            foreach (var old in editor.Applied.ClassicLeaves.Where(r => !draft.Layout.ClassicLeaves.Any(n => n.Id == r.Id)))
                summary.Children.Add(Text(T("LeafReset") + " · " + LeafTitle(old.Id), 14, true, Teal, true));
        }
        if (!draft.Layout.ClassicOrders.SequenceEqual(editor.Applied.ClassicOrders))
        {
            summary.Children.Add(HistoryNote(T("OrderNativeHint"), false));
            foreach (var order in draft.Layout.ClassicOrders.Except(editor.Applied.ClassicOrders))
                summary.Children.Add(Text(OrderDescription(order), 14, true, Teal, true));
            foreach (var old in editor.Applied.ClassicOrders.Where(r => !draft.Layout.ClassicOrders.Any(n => n.Key == r.Key)))
                summary.Children.Add(Text(T("OrderReset") + " · " + old.Source, 14, true, Teal, true));
        }
        if (draft.Layout.Style != editor.Applied.Style)
        {
            var style = draft.Layout.Style;
            summary.Children.Add(Text(T("Appearance"), 15, true));
            summary.Children.Add(Text(StyleSummary(style), 14, false, Muted, true));
        }
        if (draft.Layout.InheritNative != editor.Applied.InheritNative)
            summary.Children.Add(Text($"{T("InheritNative")} · {T(draft.Layout.InheritNative ? "Enabled" : "Disabled")}", 14, true, Teal, true));
        var scopes = draft.Layout.Items.Concat(editor.Applied.Items).Select(Scope.Of)
            .Concat(draft.Layout.NativeRules.Concat(editor.Applied.NativeRules).Select(r => r.Scope))
            .Concat(draft.Layout.NativeOrder.Concat(editor.Applied.NativeOrder).Select(o => o.Scope));
        foreach (var scope in scopes.Distinct())
        {
            var updated = draft.Layout.Entries(scope).ToArray();
            var rules = draft.Layout.NativeRules.Where(r => r.Scope == scope).ToArray();
            var order = draft.Layout.NativeOrder.FirstOrDefault(o => o.Scope == scope)?.Ids ?? [];
            bool nativeChanged = !rules.SequenceEqual(editor.Applied.NativeRules.Where(r => r.Scope == scope)) ||
                !order.SequenceEqual(editor.Applied.NativeOrder.FirstOrDefault(o => o.Scope == scope)?.Ids ?? []);
            if (updated.SequenceEqual(editor.Applied.Entries(scope)) && !nativeChanged) continue;
            summary.Children.Add(Rule());
            branchPreviews.TryGetValue(scope, out var branch);
            var path = scope.Branch == "" ? "" : "  /  " + (branch?.Name ?? T("Submenus"));
            summary.Children.Add(Text($"{T(scope.Surface.ToString())}  /  {T(scope.Scene.ToString())} {scope.Extension}{path}",
                14, true, Teal, true));
            if (nativeChanged)
            {
                summary.Children.Add(Text(NativeLayout.HasChanges(draft.Layout, scope)
                    ? $"{T("NativeOverrides")} · {rules.Length}" + (order.Length > 0 ? $" · {T("NativeOrder")}" : "")
                    : T("RestoreNative"), 14, true, Teal, true));
                var preview = lastExample?.Scope == scope && snapshot != null
                    ? InheritedMenu.WithViewCommands(scope.Scene, snapshot, lang) : branch?.Nodes;
                if (preview != null && draft.Layout.InheritNative)
                    updated = NativeLayout.Merge(draft.Layout, scope, InheritedMenu.Describe(scope, preview, out _));
            }
            var children = updated.ToLookup(i => i.ParentId);
            foreach (var item in children[""])
            {
                summary.Children.Add(SummaryItem(item, false));
                if (item.Kind == EntryKind.Group)
                    foreach (var sub in children[item.Id]) summary.Children.Add(SummaryItem(sub, true, item.Hidden));
            }
        }
        summary.Children.Add(Row(Text(T("Changes"), 14, false, Muted, true), Text($"{writes.Length}", 16, true, Teal)));

        if (narrow)
        {
            main.Children.Add(Card(changes, 16));
            main.Children.Add(Card(summary, 16));
        }
        else main.Children.Add(HistoryColumns(Card(changes), Card(summary), .60));
        if (writes.Length != 0) main.Children.Add(RegistryDetails(writes, false));
        main.Children.Add(HistoryNote(T("Safety"), false));
        Body.Children.Add(Scroll(main));

        Bottom.Visibility = Visibility.Visible;
        var buttons = Stack(true, 8);
        buttons.Children.Add(Btn("Cancel", () => Navigate(reviewReturn)));
        buttons.Children.Add(ConfirmButton(true));
        Bottom.Children.Add(Row(Text(editor.Dirty ? lang.Count(draft.Steps.Count) : T("Clean"), 15, false, Teal, true), buttons));
    }

    private static Grid HistoryColumns(FrameworkElement first, FrameworkElement second, double ratio)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new() { Width = new(ratio, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(1 - ratio, GridUnitType.Star) });
        grid.Children.Add(first);
        Grid.SetColumn(second, 1);
        grid.Children.Add(second);
        return grid;
    }

    private static Grid WithHistoryIcon(FrameworkElement icon, FrameworkElement body)
    {
        var grid = new Grid { ColumnSpacing = 13 };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.Children.Add(icon);
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);
        return grid;
    }

    private FrameworkElement SummaryItem(MenuEntry item, bool nested, bool parentHidden = false)
    {
        if (item.Kind == EntryKind.Separator) return Rule();
        var row = WithHistoryIcon(ShellIcon.Create(item), Text(item.Name, 14, item.Kind == EntryKind.Group,
            item.Hidden || parentHidden ? Muted : Ink, true));
        if (nested) row.Margin = new(24, 0, 0, 0);
        if (item.Hidden || parentHidden) return Row(row, Text(T("Hidden"), 12, false, Muted));
        return row;
    }

    private string ChangeLabel(Change step)
    {
        if (string.IsNullOrEmpty(step.Name)) return T(step.Action);
        var name = step.Action is "LeafEdit" or "LeafReset" && ClassicLeaf.Identify(step.Name) is { } id
            ? LeafTitle(id) : step.Name;
        return $"{T(step.Action)}  ·  {name}";
    }

    private Grid ChangeRow(Change step)
    {
        var glyph = step.Action switch
        {
            "Move" or "Up" or "Down" => "\uE8CB",
            "Add" or "Import" or "EnableLauncher" => "\uE710",
            "Appearance" => "\uE790",
            "Hide" or "Block" or "BatchHide" => "\uED1A",
            "Remove" or "DisableLauncher" => "\uE74D",
            "Reveal" or "Unblock" or "BatchReveal" => "\uE890",
            _ => "\uE8AC"
        };
        var image = new Border
        {
            Width = 44, Height = 44, Background = AccentTint,
            CornerRadius = PanelCorners, Child = Icon(glyph, 20, Teal)
        };
        var info = Stack(false, 4);
        info.VerticalAlignment = VerticalAlignment.Center;
        info.Children.Add(Text(ChangeLabel(step), 16, true, Ink, true));
        if (step.Scene is { } location) info.Children.Add(Text(T(location.ToString()), 14, false, Muted, true));
        return WithHistoryIcon(image, info);
    }

    private Border HistoryNote(string message, bool warning)
    {
        var color = warning ? Themed("855214", "FFD798") : Teal;
        return new Border
        {
            Background = warning ? Themed("FFF3DD", "43331C") : AccentTint,
            CornerRadius = PanelCorners, Padding = new(16, 12, 16, 12),
            Child = WithHistoryIcon(Icon(warning ? "\uE7BA" : "\uE81C", 18, color),
                Text(message, 14, false, color, true))
        };
    }

    private Expander RegistryDetails(IReadOnlyList<HistoryValue> edits, bool showCurrent)
    {
        var details = new Expander
        {
            CornerRadius = PanelCorners,
            Header = Text($"{T("Changes")}  ·  {edits.Count}", 14, true),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        details.Expanding += (_, _) =>
        {
            if (details.Content != null) return;
            var group = Stack(false, 9);
            foreach (var edit in edits)
            {
                if (group.Children.Count > 0) group.Children.Add(Rule());
                bool sendTo = edit.Path == SendToTargets.EditPath;
                string location = sendTo ? $"{T("SendTo")}  ·  {edit.Name}" :
                    $@"HKCU\{edit.Path}" + (edit.Name.Length == 0 ? "  ·  \"\"" : "  ·  " + edit.Name);
                var header = Text(location, 13, true, Ink, true);
                header.IsTextSelectionEnabled = true;
                group.Children.Add(header);
                State("BeforeValue", edit.Before, sendTo);
                State("AfterValue", edit.After, sendTo);
                if (showCurrent) State("CurrentValue", edit.Current, sendTo);
            }
            details.Content = group;

            void State(string key, RegistrySnapshot? snapshot, bool sendTo)
            {
                string value = snapshot switch
                {
                    null => T("Error"),
                    { Value: null } => T("NotPresent"),
                    _ when sendTo => T(SendToTargets.IsHidden(snapshot.Value) ? "Hidden" : "Visible"),
                    { DWord: true } => "REG_DWORD  " + snapshot.Value,
                    { Expand: true } => $"REG_EXPAND_SZ  \"{snapshot.Value}\"",
                    _ => $"REG_SZ  \"{snapshot.Value}\""
                };
                var line = Text($"{T(key)}   {value}", 13, false, Muted, true);
                line.IsTextSelectionEnabled = true;
                group.Children.Add(line);
            }
        };
        return details;
    }

    private static List<Change> HistorySteps(HistoryItem item)
    {
        try { return JsonSerializer.Deserialize<List<Change>>(item.Label) ?? []; }
        catch (JsonException) { return []; }
    }

    private string HistoryTime(HistoryItem item) =>
        item.Time.ToLocalTime().ToString("g", lang.Culture);

    private void History()
    {
        var records = store.History();
        var restoreAll = Btn("RestoreAll", () => RestoreHistory(null), "\uE72C");
        restoreAll.HorizontalAlignment = Right;
        restoreAll.IsEnabled = records.Any(record => !record.Undone);
        PageTitle.Children.Add(restoreAll);
        if (records.Count == 0)
        {
            var empty = Stack(false, 15);
            empty.HorizontalAlignment = Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            empty.Children.Add(Icon("\uE81C", 38, Muted));
            empty.Children.Add(Text(T("EmptyHistory"), 17, true, Muted, true));
            Body.Children.Add(empty);
            return;
        }

        var batches = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single, HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        var left = new Grid { RowSpacing = 12 };
        left.RowDefinitions.Add(new() { Height = GridLength.Auto });
        left.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        left.Children.Add(Text(T("Records"), 18, true));
        Grid.SetRow(batches, 1);
        left.Children.Add(batches);
        int selectedIndex = 0;
        foreach (var record in records)
        {
            var steps = HistorySteps(record);
            string title = steps.Count == 0 ? record.Label : ChangeLabel(steps[0]);
            var label = Stack(false, 6);
            label.Margin = new(0, 8, 0, 8);
            label.Children.Add(Text(HistoryTime(record), 13, false, Muted));
            var titleText = Text(title, 15, true, record.Undone ? Muted : Ink, true);
            titleText.MaxLines = 2;
            label.Children.Add(titleText);
            string message = record.Undone ? T("Undone") :
                $"{T("Records")}  ·  {(steps.Count == 0 ? record.Count : steps.Count)}";
            label.Children.Add(Text(message, 13, false, record.Undone ? Muted : Teal));
            var item = new ListViewItem { Content = label, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            Describe(item, $"{title}  ·  {HistoryTime(record)}  ·  {message}");
            if (historySelection == record.Id) selectedIndex = batches.Items.Count;
            batches.Items.Add(item);
        }
        var pane = Card(new Grid(), compact ? 16 : 20);
        Body.Children.Add(HistoryColumns(Card(left, narrow ? 12 : 16), pane, narrow ? .38 : .33));
        batches.SelectionChanged += (_, _) =>
        {
            int index = batches.SelectedIndex;
            if (index >= 0 && index < records.Count)
            {
                var record = records[index];
                historySelection = record.Id;
                pane.Child = null;
                Attempt(() => pane.Child = Scroll(HistoryDetail(record)));
            }
        };
        batches.SelectedIndex = selectedIndex;
        batches.Loaded += (_, _) => batches.ScrollIntoView(batches.SelectedItem);
        Bottom.Visibility = Visibility.Visible;
        Bottom.Children.Add(WithHistoryIcon(Icon("\uE946", 16, Muted), Text(T("RestoreHint"), 14, false, Muted, true)));
    }

    private StackPanel HistoryDetail(HistoryItem record)
    {
        var edits = store.Describe(record.Id);
        var body = Stack(spacing: 16);
        var steps = HistorySteps(record);
        body.Children.Add(Text(HistoryTime(record), 18, true));
        if (record.Undone) body.Children.Add(Text(T("Undone"), 14, true, Teal));
        if (steps.Count == 0) body.Children.Add(Text(record.Label, 15, true, Ink, true));
        foreach (var step in steps)
        {
            body.Children.Add(Rule());
            body.Children.Add(ChangeRow(step));
        }
        bool conflict = !record.Undone && edits.Any(e => e.Current != e.After);
        if (conflict) body.Children.Add(HistoryNote(T("Conflict"), true));
        if (edits.Count > 0) body.Children.Add(RegistryDetails(edits, true));
        if (!record.Undone)
        {
            var button = conflict
                ? Btn("Refresh", Refresh, "\uE72C", primary: true)
                : Btn("Restore", () => RestoreHistory(record.Id), "\uE7A7", primary: true);
            button.HorizontalAlignment = Right;
            body.Children.Add(button);
        }
        return body;
    }

    private async void RestoreHistory(string? id)
    {
        if (busy) return;
        try
        {
            if (!await ResolveDraft()) return;
            busy = true;
            var targets = store.History().Where(record => !record.Undone && (id == null || record.Id == id)).ToArray();
            if (targets.Length == 0) { Navigate("History"); return; }
            string title = T(id == null ? "RestoreAll" : "Restore");
            var first = targets[0];
            string what = id == null ? $"{T("Records")}  ·  {targets.Length}" :
                $"{HistoryTime(first)}\n{(HistorySteps(first).FirstOrDefault() is { } step ? ChangeLabel(step) : first.Label)}";
            var summary = DialogSummary(what, T("RestoreHint"));
            var progress = new ProgressRing { IsActive = false, Width = 32, Height = 32, Visibility = Visibility.Collapsed };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(progress, title);
            summary.Children.Add(progress);
            var dialog = CreateDialog(title, title, summary, defaultButton: ContentDialogButton.Close);
            Exception? problem = null;
            string? lastAttempt = null;
            dialog.PrimaryButtonClick += async (_, args) =>
            {
                var deferral = args.GetDeferral();
                try
                {
                    dialog.IsPrimaryButtonEnabled = false;
                    progress.Visibility = Visibility.Visible;
                    progress.IsActive = true;
                    await Task.Run(() =>
                    {
                        foreach (var record in targets)
                        {
                            lastAttempt = record.Id;
                            store.Undo(record.Id);
                        }
                    });
                }
                catch (Exception e) { problem = e; }
                finally { deferral.Complete(); }
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                Navigate("History");
                return;
            }
            // Even a partial multi-batch undo must refresh the live layout and history.
            InvalidateMenuViews();
            editor.Reload();
            bool active = classicPopups.Configure(editor.Applied);
            historySelection = lastAttempt;
            ResetSelection();
            Navigate("History");
            if (problem != null) Fail(problem);
            else if (!active) Alert(T("LiveError"), true);
            else Alert(T("Applied"));
        }
        catch (Exception e) { Fail(e); }
        finally { busy = false; }
    }
}
