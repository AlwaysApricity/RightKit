using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

namespace RightKit;

public sealed partial class MainWindow
{
    // A single inspected command can have separate visibility and order rules.
    private readonly List<(string Id, TextBlock Label)> liveStatuses = [];

    private void RefreshPopupStatus()
    {
        liveStatuses.RemoveAll(status => !status.Label.IsLoaded);
        foreach (var status in liveStatuses) status.Label.Text = T(classicPopups.Status(status.Id));
    }

    private ClassicPopupRule? PopupRule(MenuEntry entry) => ClassicPopupRule.Supports(entry)
        ? editor.Current.Layout.ClassicPopups.FirstOrDefault(r => r.Provider == entry.Id) : null;

    private string PopupTitle(MenuEntry entry)
    {
        if (PopupRule(entry) is not { } rule)
            return selectionMenu?.Nodes.GetValueOrDefault(entry.Id)?.Name ?? ProviderNames.Title(entry, lang);
        if (selectionSample?.Captured != null && editor.Applied.ClassicPopups.Contains(rule) &&
            selectionMenu?.Nodes.GetValueOrDefault(entry.Id) is { MenuText.Length: > 0 } observed)
            return ClassicPopupRule.Normalize(observed.MenuText);
        var name = rule.Name.Length > 0 ? rule.Name : PopupName(entry);
        if (rule.Group.Length == 0) return name;
        return selectionMenu != null ? rule.Group : $"{rule.Group}  ›  {name}";
    }

    private string PopupName(MenuEntry item) => item.Id == ClassicPopupRule.WpsCloud
        ? selectionMenu?.Nodes.GetValueOrDefault(item.Id)?.Name ?? T("WpsCloud") : item.Name;

    private string PopupPosition(ClassicPopupRule rule) => rule.Anchor switch
    {
        "" => T("LiveOriginal"),
        ClassicPopupRule.Top => T("LiveFirst"),
        ClassicPopupRule.Bottom => T("LiveLast"),
        _ => string.Format(lang.Culture, T(rule.After ? "LiveAfter" : "LiveBefore"),
            ClassicLeaf.Identify(rule.Anchor) is { } id ? LeafRule(id).Display(LeafTitle(id)) : rule.Anchor)
    };

    private string PopupDescription(ClassicPopupRule rule)
    {
        string name = rule.Name != "" ? rule.Name : rule.Provider switch
        {
            ClassicPopupRule.Zip => "7-Zip",
            ClassicPopupRule.WpsCloud => T("WpsCloud"),
            _ => Coodesker.ProductName(lang)
        };
        if (rule.Group != "") name = rule.Group + "  ›  " + name;
        return $"{name}  ·  {PopupPosition(rule)}";
    }

    private string AnchorName(MenuEntry entry) => selectionMenu?.Nodes.GetValueOrDefault(entry.Id)?.Name ?? entry.Name;

    private string PopupAnchorTitle(MenuEntry entry) => ClassicOrder.CanonicalTitle(entry.Id, AnchorName(entry));

    private bool PopupAnchor(MenuEntry entry) => (entry.Surface == Surface.Classic || NativeOrderSource(entry)) &&
        entry.ParentId.Length == 0 && !entry.Hidden &&
        (entry.Kind is EntryKind.Static or EntryKind.Custom or EntryKind.Group || VSCodeMenu.IsCommand(entry) ||
            selectionMenu?.Nodes.ContainsKey(entry.Id) == true) &&
        AnchorName(entry).Length > 0 && ClassicPopupRule.TextAllowed(AnchorName(entry), 256);

    private void ArrangePreview(MenuEntry[] found)
    {
        if (selectionSample?.Captured != null && editor.Current.Layout.ClassicPopups.SequenceEqual(editor.Applied.ClassicPopups))
            return;
        foreach (var rule in editor.Current.Layout.ClassicPopups)
        {
            int from = Array.FindIndex(found, e => e.Id == rule.Provider && ClassicPopupRule.Supports(e));
            if (from < 0 || found[from].Hidden) continue;
            var labels = found.Select(e => e.ParentId == "" && !e.Hidden ? PopupAnchorTitle(e) : "").ToArray();
            int to = rule.Destination(labels, from);
            if (to == from) continue;
            var item = found[from];
            if (selectionMenu != null)
            {
                int anchor = rule.Anchor is ClassicPopupRule.Top or ClassicPopupRule.Bottom ? to :
                    Array.FindIndex(labels, title => StringComparer.OrdinalIgnoreCase.Equals(title, rule.Anchor));
                if (anchor >= 0) selectionMenu.JoinSection(item, found[anchor]);
            }
            if (from < to) Array.Copy(found, from + 1, found, from, to - from);
            if (to < from) Array.Copy(found, to, found, to + 1, from - to);
            found[to] = item;
        }
    }

    private void PopupControls(StackPanel panel, MenuEntry item, InspectorColors colors)
    {
        void ActionButton(string key, Action action, string symbol)
        {
            var button = Btn(key, action, symbol);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(button, "Classic." + key);
            panel.Children.Add(button);
        }
        ActionButton("LiveEdit", () => EditPopup(item), "\uE8CB");
        if (PopupRule(item) is { } rule)
        {
            panel.Children.Add(Text(PopupDescription(rule), 14, true, colors.Accent, true));
            if (editor.Applied.ClassicPopups.Contains(rule))
            {
                var label = Text(T(classicPopups.Status(item.Id)), 13, false, colors.Secondary, true);
                liveStatuses.Add((item.Id, label));
                panel.Children.Add(label);
            }
            ActionButton("LiveReset", () => SetPopup(item, new(item.Id)), "\uE7A7");
        }
        panel.Children.Add(Text(T("LiveHint"), 13, false, colors.Secondary, true));
    }

    private void SetPopup(MenuEntry item, ClassicPopupRule rule)
    {
        selected = item.Id;
        opened = null;
        if (selectionSample?.Captured != null) selectionSample = selectionSample with { Captured = null };
        CommitEdit(() => editor.ArrangePopup(item with { Name = PopupName(item) }, rule));
    }

    private async void EditPopup(MenuEntry item, ClassicPopupRule? proposed = null, bool groupFocus = false)
    {
        if (busy || item.Hidden || !ClassicPopupRule.Supports(item)) return;
        busy = true;
        try
        {
            var rule = proposed ?? PopupRule(item) ?? new(item.Id);
            var stack = Stack(spacing: 12);
            var original = PopupName(item);
            stack.Children.Add(DialogText(original + "  ·  " + T("LiveStatus"), true, Teal));
            var name = new TextBox { Header = T("Name"), MaxLength = 64,
                Text = rule.Name.Length == 0 ? original : rule.Name };
            var group = new TextBox { Header = T("LiveGroup"), MaxLength = 64, Text = rule.Group };
            AutomationProperties.SetAutomationId(name, "Classic.LiveName");
            AutomationProperties.SetAutomationId(group, "Classic.LiveGroup");
            stack.Children.Add(name);
            stack.Children.Add(group);
            var positions = new List<ClassicPopupRule>
            {
                new(item.Id), new(item.Id, Anchor: ClassicPopupRule.Top), new(item.Id, Anchor: ClassicPopupRule.Bottom)
            };
            if (rule.Anchor is not ("" or ClassicPopupRule.Top or ClassicPopupRule.Bottom)) positions.Add(rule);
            int index = positions.FindIndex(p => p.Anchor == rule.Anchor && p.After == rule.After);
            var choice = Combo(positions.Select(PopupPosition).ToArray(), index, _ => { });
            choice.Header = T("LiveOrder");
            AutomationProperties.SetAutomationId(choice, "Classic.LiveOrder");
            stack.Children.Add(choice);
            if (item.Kind == EntryKind.Handler)
                stack.Children.Add(DialogText(string.Format(lang.Culture, T("LiveAll"), original), color: Muted));
            stack.Children.Add(DialogText(T("LiveHint"), color: Muted));
            var error = DialogText(T("BadInput"), color: Themed("9F3D19", "FFAF92"));
            error.Visibility = Visibility.Collapsed;
            stack.Children.Add(error);
            var dialog = CreateDialog(T("LiveEdit"), T("Save"), stack);
            var input = groupFocus ? group : name;
            dialog.Opened += (_, _) => { input.Focus(FocusState.Programmatic); input.SelectAll(); };
            ClassicPopupRule? result = null;
            dialog.PrimaryButtonClick += (_, args) =>
            {
                var value = name.Text.Trim();
                if (choice.SelectedIndex < 0) { args.Cancel = true; return; }
                var updated = positions[choice.SelectedIndex] with
                {
                    Name = value == original ? "" : value, Group = group.Text.Trim()
                };
                if (value.Length == 0 || !updated.Valid)
                {
                    args.Cancel = true;
                    error.Text = T(value.Length == 0 ? "NameRequired" : "BadInput");
                    error.Visibility = Visibility.Visible;
                }
                else result = updated;
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && result != null) SetPopup(item, result);
        }
        catch (Exception e) { Fail(e); }
        finally { busy = false; }
    }
}
