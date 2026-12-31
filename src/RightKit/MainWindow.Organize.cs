using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using RightKit.Core;
using static Microsoft.UI.Xaml.HorizontalAlignment;

namespace RightKit;

public sealed partial class MainWindow
{
    private bool CanOrganize => !InBranch && CustomSupported && ClassicMenus.SupportsCustom(scene);

    private void Locate(MenuEntry row)
    {
        if (!prefs.MenuEnabled && row.Surface == Surface.RightKit) return;
        if (row.Branch == "") trail.Clear();
        navigation.Open(row.Scene, row.Surface);
        if (DriveEditor && !row.IsCustom) driveRoot = "";
        if (SampleEditor && !row.IsCustom) inventoryScenes.Add(scene);
        if (scene is Scene.Extension or Scene.OpenWith)
            navigation.SetType(row.Extension, surface == Surface.RightKit
                ? ClassicMenus.FileType(Path.GetExtension("file" + row.Extension)) : null);
        selected = row.Id;
        opened = row.ParentId;
        filter = "";
        if (row.Hidden || editor.Current.Layout.Items.Any(x => x.Id == row.ParentId && x.Hidden)) showHidden = true;
        navigation.RememberOffset(ReadScope, 0);
        verticalOffset = 0;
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
            var groups = editor.Current.Layout.Items.Where(i => i.Branch == "" && i.Kind == EntryKind.Group && !i.Hidden &&
                i.Scene == scope.Scene && i.Extension == scope.Extension).ToArray();
            bool canReplace = scope.Surface == Surface.Classic &&
                (ordered == null ? candidates.Any(i => editor.CanImport(i, Surface.Classic, true))
                                 : candidates.All(i => editor.CanImport(i, Surface.Classic, true)));
            // A shared verb cannot be hidden at just this location. Never
            // redirect it to a disabled surface or silently hide the original.
            bool copyOnly = !canReplace && scope.Surface == Surface.Classic &&
                (!prefs.MenuEnabled || parentId.Length != 0 && ordered != null ||
                 ordered != null && candidates.Any(i => i.CommandStateHandler.Length > 0));
            var destination = canReplace || copyOnly ? Surface.Classic : Surface.RightKit;
            var panel = Stack(spacing: 8);
            var hint = DialogText("", color: Muted);
            var items = Stack(spacing: 4);
            var check = new List<(CheckBox Box, MenuEntry Entry)>();
            var options = Scroll(items);
            var dialog = CreateDialog(T("ChooseApps"), T("Arrange"), panel, choices: options);
            var where = DialogText("", true, Teal);
            var selection = SelectionBar(dialog, check, out var sync);
            void RefreshList()
            {
                var hide = destination == Surface.Classic && !copyOnly;
                bool checkAll = ordered != null;
                check.Clear();
                items.Children.Clear();
                hint.Text = T(hide ? "OrderHint" : copyOnly ? "CopyCheck" : "ImportAppsHint");
                var group = groups.FirstOrDefault(g => g.Id == parentId && g.Surface == destination);
                where.Text = $"{SceneLabel(scope.Scene, scope.Extension)}  /  {T(destination.ToString())}  /  {group?.Name ?? T("TopLevel")}";
                foreach (var item in candidates.Where(i => editor.CanImport(i, destination, hide)))
                {
                    var box = new CheckBox
                    {
                        Content = DialogAppLabel(item), IsChecked = checkAll,
                        HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch
                    };
                    Describe(box, item.Name + "\n" + item.Command);
                    check.Add((box, item));
                    box.Checked += (_, _) => sync();
                    box.Unchecked += (_, _) => sync();
                    items.Children.Add(box);
                }
                if (check.Count == 0) items.Children.Add(DialogText(T("NoSources"), color: Muted));
                if (options.IsLoaded) options.ChangeView(null, 0, null, true);
                sync();
            }
            if (prefs.MenuEnabled && canReplace && ordered == null)
            {
                var choice = Combo([T("Classic"), T("RightKit")], 0, index =>
                {
                    destination = index == 0 ? Surface.Classic : Surface.RightKit;
                    RefreshList();
                });
                AutomationProperties.SetName(choice, T("ChooseTarget"));
                panel.Children.Add(choice);
            }
            panel.Children.Add(where);
            panel.Children.Add(hint);
            panel.Children.Add(selection);
            RefreshList();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            var chosen = check.Where(t => t.Box.IsChecked == true).Select(t => t.Entry).ToArray();
            var result = editor.ImportCommands(chosen, destination, destination == Surface.Classic && !copyOnly,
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
        string? program = null;
        try
        {
            var apps = await Task.Run(() => ApplicationCatalog.Shortcuts(scope.Scene, scope.Extension, scope.Surface));
            if (screen != "Editor" || scope != CurrentScope) return;
            var panel = Stack(spacing: 8);
            panel.Children.Add(DialogText($"{SceneLabel(scope.Scene, scope.Extension)}  /  {T(scope.Surface.ToString())}", true, Teal));
            panel.Children.Add(DialogText(T(scope.Scene is Scene.Multi or Scene.Mixed ? "AppMultiHint" : "AppExplain"), color: Muted));
            var search = new TextBox { PlaceholderText = T("AppSearch") };
            AutomationProperties.SetName(search, T("AppSearch"));
            panel.Children.Add(search);
            var list = new ListView { SelectionMode = ListViewSelectionMode.Single };
            AutomationProperties.SetName(list, T("Software"));
            var empty = DialogText(T("AppNone"), color: Muted);
            var options = new Grid { Height = Math.Clamp(Root.ActualHeight - 410, 90, 350) };
            options.Children.Add(list);
            options.Children.Add(empty);
            var dialog = CreateDialog(T("Software"), T("Next"), panel, T("ChooseExe"),
                defaultButton: ContentDialogButton.Primary, choices: options);
            dialog.Opened += (_, _) => search.Focus(FocusState.Programmatic);
            void Fill()
            {
                list.Items.Clear();
                dialog.IsPrimaryButtonEnabled = false;
                var matches = MenuSearch.Match(search.Text);
                foreach (var entry in apps.Where(matches))
                {
                    var item = new ListViewItem
                    {
                        Tag = entry, Content = DialogAppLabel(entry), HorizontalContentAlignment = HorizontalAlignment.Stretch
                    };
                    Describe(item, entry.Name + "\n" + entry.Program);
                    list.Items.Add(item);
                }
                empty.Visibility = list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (list.Items.Count == 1 && !string.IsNullOrWhiteSpace(search.Text)) list.SelectedIndex = 0;
            }
            list.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = list.SelectedItem is ListViewItem;
            Fill();
            search.TextChanged += (_, _) => Fill();
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && list.SelectedItem is ListViewItem { Tag: MenuEntry app })
                draft = app with { ParentId = AddDestination };
            else if (result == ContentDialogResult.Secondary) program = await ChooseFile(true);
        }
        catch (Exception ex) { Fail(ex); }
        finally { busy = false; }
        if (screen != "Editor" || scope != CurrentScope) return;
        if (draft != null) EditDialog(draft, true);
        else if (program is { Length: > 0 }) AddItem(EntryKind.Custom, program);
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
