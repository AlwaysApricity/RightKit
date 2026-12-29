using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using RightKit.Core;
using static Microsoft.UI.Xaml.HorizontalAlignment;

namespace RightKit;

public sealed partial class MainWindow
{
    private bool CanOrganize => CustomSupported && ClassicMenus.SupportsCustom(scene);

    private void Locate(MenuEntry row)
    {
        scene = row.Scene;
        if (scene is Scene.Extension or Scene.OpenWith) extension = row.Extension;
        selected = row.Id;
        surface = row.Surface;
        opened = row.ParentId;
        filter = "";
        if (row.Hidden) showHidden = true;
        // A hidden group cannot be expanded. Use the editor's flat search view
        // so the selected child remains visible and its parent can be changed.
        if (row.ParentId.Length > 0 && editor.Current.Layout.Items.Any(x => x.Id == row.ParentId && x.Hidden))
        {
            opened = null;
            filter = row.Name;
        }
        verticalOffset = 0;
        lastScope = null;
        Navigate("Editor");
    }

    private async void Organize(IReadOnlyList<MenuEntry>? ordered = null, string parentId = "",
        string? target = null, bool below = false)
    {
        if (busy || !CanOrganize) return;
        busy = true;
        var scope = CurrentScope;
        var cancellation = pageRead?.Token ?? CancellationToken.None;
        try
        {
            var raw = ordered ?? (ShadowMenu
                ? await inventory.ReadAsync(scope with { Surface = Surface.Classic }, cancellation)
                : rows);
            if (scope != CurrentScope || screen != "Editor" || cancellation.IsCancellationRequested) return;
            var candidates = raw.Select(editor.Preview)
                .Where(i => i.Kind == EntryKind.Static && ClassicMenus.TryCopyCommand(i, out _)).ToArray();
            var groups = editor.Current.Layout.Items.Where(i => i.Kind == EntryKind.Group && !i.Hidden &&
                i.Scene == scope.Scene && i.Extension == scope.Extension).ToArray();
            bool canReplace = scope.Surface == Surface.Classic &&
                (ordered == null ? candidates.Any(i => editor.CanImport(i, Surface.Classic, true))
                                 : candidates.All(i => editor.CanImport(i, Surface.Classic, true)));
            bool shared = !canReplace && parentId.Length != 0 && scope.Surface == Surface.Classic && ordered != null;
            var destination = canReplace || shared ? Surface.Classic : Surface.RightKit;
            var panel = Stack(spacing: 8);
            var hint = DialogText("", color: Muted);
            var items = Stack(spacing: 4);
            var check = new List<(CheckBox Box, MenuEntry Entry)>();
            var all = new CheckBox { Content = T("SelectAll") };
            var options = Scroll(items);
            var dialog = CreateDialog(T("ChooseApps"), T("Arrange"), panel, choices: options);
            var where = DialogText("", true, Teal);
            void RefreshList()
            {
                var hide = destination == Surface.Classic && !shared;
                bool checkAll = ordered != null;
                check.Clear();
                items.Children.Clear();
                hint.Text = T(hide ? "OrderHint" : shared ? "CopyCheck" : "ImportAppsHint");
                all.IsChecked = checkAll;
                var group = groups.FirstOrDefault(g => g.Id == parentId && g.Surface == destination);
                where.Text = T(destination.ToString()) + "  /  " + (group?.Name ?? T("TopLevel"));
                foreach (var item in candidates.Where(i => editor.CanImport(i, destination, hide)))
                {
                    var box = new CheckBox
                    {
                        Content = DialogAppLabel(item), IsChecked = checkAll,
                        HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch
                    };
                    Describe(box, item.Name + "\n" + item.Command);
                    check.Add((box, item));
                    void Sync() => dialog.IsPrimaryButtonEnabled = check.Any(v => v.Box.IsChecked == true);
                    box.Checked += (_, _) => Sync();
                    box.Unchecked += (_, _) => Sync();
                    items.Children.Add(box);
                }
                if (check.Count == 0) items.Children.Add(DialogText(T("NoSources"), color: Muted));
                all.Visibility = check.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                if (options.IsLoaded) options.ChangeView(null, 0, null, true);
                dialog.IsPrimaryButtonEnabled = checkAll && check.Count > 0;
            }
            if (canReplace && ordered == null)
            {
                var choice = Combo([T("Classic"), T("RightKit")], 0, index =>
                {
                    destination = index == 0 ? Surface.Classic : Surface.RightKit;
                    RefreshList();
                });
                choice.HorizontalAlignment = HorizontalAlignment.Stretch;
                AutomationProperties.SetName(choice, T("ChooseTarget"));
                panel.Children.Add(choice);
            }
            panel.Children.Add(where);
            panel.Children.Add(hint);
            panel.Children.Add(all);
            all.Click += (_, _) => { foreach (var (box, _) in check) box.IsChecked = all.IsChecked; };
            RefreshList();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            var chosen = check.Where(t => t.Box.IsChecked == true).Select(t => t.Entry).ToArray();
            var result = editor.ImportCommands(chosen, destination, destination == Surface.Classic && !shared,
                groups.Any(g => g.Id == parentId && g.Surface == destination) ? parentId : "",
                destination == scope.Surface ? target : null, below);
            if (result.Count == 0) return;
            if (prefs.Instant && !editor.RequiresReview) ApplyChanges();
            Locate(result[0]);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception e) { Fail(e); }
        finally { busy = false; }
    }

    private async void AddSoftware()
    {
        if (busy) return;
        var scope = CurrentScope;
        busy = true;
        MenuEntry? draft = null;
        bool browse = false;
        try
        {
            var apps = await Task.Run(() => ApplicationCatalog.Shortcuts(scope.Scene, scope.Extension, scope.Surface));
            if (screen != "Editor" || scope != CurrentScope) return;
            var panel = Stack(spacing: 12);
            panel.Children.Add(DialogText(T("AppExplain"), color: Muted));
            var search = new TextBox { PlaceholderText = T("AppSearch") };
            AutomationProperties.SetName(search, T("AppSearch"));
            panel.Children.Add(search);
            var list = new ListView { SelectionMode = ListViewSelectionMode.Single };
            AutomationProperties.SetName(list, T("Software"));
            var empty = DialogText(T("NoItems"), color: Muted);
            var options = new Grid();
            options.Children.Add(list);
            options.Children.Add(empty);
            var dialog = CreateDialog(T("Software"), T("Next"), panel, T("ChooseExe"), choices: options);
            dialog.Opened += (_, _) => search.Focus(FocusState.Programmatic);
            void Fill()
            {
                list.Items.Clear();
                dialog.IsPrimaryButtonEnabled = false;
                foreach (var entry in apps.Where(a => a.Name.Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    var item = new ListViewItem
                    {
                        Tag = entry, Content = DialogAppLabel(entry), HorizontalContentAlignment = HorizontalAlignment.Stretch
                    };
                    Describe(item, entry.Name + "\n" + entry.Program);
                    list.Items.Add(item);
                }
                empty.Visibility = list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            Fill();
            search.TextChanged += (_, _) => Fill();
            list.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = list.SelectedItem is ListViewItem;
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && list.SelectedItem is ListViewItem { Tag: MenuEntry app })
                draft = app with { ParentId = opened ?? "" };
            else browse = result == ContentDialogResult.Secondary;
        }
        catch (Exception ex) { Fail(ex); }
        finally { busy = false; }
        if (draft != null) EditDialog(draft, true);
        else if (browse) AddItem(EntryKind.Custom);
    }

    private void RemoveFromMenu(MenuEntry item)
    {
        if (item.IsCustom)
        {
            CommitEdit(() => editor.Remove(item));
            return;
        }
        if (item.Kind == EntryKind.Static && item.Can(Capability.Hide) && !item.Hidden)
            CommitEdit(() => editor.Update(item, item with { Hidden = true }, "DeleteEntry"));
    }
}
