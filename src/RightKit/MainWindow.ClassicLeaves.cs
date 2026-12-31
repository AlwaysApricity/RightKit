using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

namespace RightKit;

public sealed partial class MainWindow
{
    private string LeafTitle(string id) => T(id switch
    {
        "baidu.upload" => "LeafBaiduUpload",
        "baidu.organize" => "LeafBaiduOrganize",
        "huorong.scan" => "LeafHuorongScan",
        "huorong.unlock" => "LeafHuorongUnlock",
        "huorong.shred" => "LeafHuorongShred",
        _ => "Native"
    });

    private ClassicLeaf LeafRule(string id) =>
        editor.Current.Layout.ClassicLeaves.FirstOrDefault(r => r.Id == id) ?? new(id);

    private void SaveLeaf(ClassicLeaf rule)
    {
        // A previous capture can still contain the active alias or omit
        // a hidden command. Return to a fresh preview on the same sample.
        if (selectionSample?.Captured != null) selectionSample = null;
        CommitEdit(() => editor.SetClassicLeaf(rule));
    }

    private void LeafControls(StackPanel panel, string id, string original, InspectorColors colors, bool inventory = false)
    {
        var rule = LeafRule(id);
        void Add(string label, Action click, string glyph, bool primary = false)
        {
            var button = Btn(label, click, glyph, primary);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(button, $"Classic.Leaf.{id}.{label}");
            if (inventory) AutomationProperties.SetName(button, T(label) + " · " + LeafTitle(id));
            panel.Children.Add(button);
        }
        if (!inventory) panel.Children.Add(InspectorNote(colors, T("LeafHint")));
        if (rule.Name != "")
            panel.Children.Add(Text(inventory ? rule.Display(LeafTitle(id)) : original, 14, false, colors.Secondary, true));
        Add(rule.Hidden ? "Reveal" : "Hide", () => SaveLeaf(rule with { Hidden = !rule.Hidden }),
            rule.Hidden ? "\uE890" : "\uED1A", !inventory);
        Add("Rename", () => EditLeafName(id, original), "\uE70F");
        if (!rule.Original)
        {
            if (!inventory && editor.Applied.ClassicLeaves.Contains(rule))
            {
                var status = Text(T(classicPopups.Status(id)), 14, false, colors.Secondary, true);
                liveStatuses.Add((id, status));
                panel.Children.Add(status);
            }
            Add("LeafReset", () => SaveLeaf(new(id)), "\uE7A7");
        }
    }

    private async void EditLeafName(string id, string original)
    {
        if (busy) return;
        busy = true;
        try
        {
            var rule = LeafRule(id);
            var panel = Stack(spacing: 12);
            panel.Children.Add(DialogText(LeafTitle(id), true, Teal));
            var name = new TextBox { Header = T("LeafName"), MaxLength = 60,
                Text = rule.Name != "" ? rule.Name : id == "huorong.shred" ? "" : original };
            AutomationProperties.SetAutomationId(name, "Classic.Leaf.Name");
            panel.Children.Add(name);
            if (id == "huorong.shred") panel.Children.Add(DialogText(T("LeafShredHint"), color: Muted));
            panel.Children.Add(DialogText(T("LeafHint"), color: Muted));
            var error = DialogText(T("LeafConflict"), color: Themed("9F3D19", "FFAF92"));
            error.Visibility = Visibility.Collapsed;
            panel.Children.Add(error);
            var dialog = CreateDialog(T("Rename"), T("Save"), panel);
            dialog.Opened += (_, _) => { name.Focus(FocusState.Programmatic); name.SelectAll(); };
            name.TextChanged += (_, _) => error.Visibility = Visibility.Collapsed;
            ClassicLeaf? update = null;
            dialog.PrimaryButtonClick += (_, e) =>
            {
                string value = name.Text.Trim();
                var next = rule with { Name = value == original ? "" : value };
                var others = editor.Current.Layout.ClassicLeaves.Where(r => r.Id != id);
                if (value == "" || !next.Valid || !next.Original && !ClassicLeaf.ValidSet(others.Append(next).ToArray()) ||
                    rows.Any(r => r.Id != ClassicLeaf.RowId(id) && string.Equals(PopupTitle(r),
                        next.Display(original), StringComparison.OrdinalIgnoreCase)))
                {
                    error.Visibility = Visibility.Visible;
                    e.Cancel = true;
                    return;
                }
                update = next;
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && update != null && update != rule)
                SaveLeaf(update);
        }
        catch (Exception ex) { Fail(ex); }
        finally { busy = false; }
    }
}
