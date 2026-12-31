using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;
using Windows.Storage.Pickers;
using static Microsoft.UI.Xaml.HorizontalAlignment;
using Launcher = RightKit.Core.Launcher;

namespace RightKit;

public sealed partial class MainWindow
{
    private bool CanRedoEdit => prefs.MenuEnabled ? editor.CanRedo : editor.CanRedoWithoutMenu;

    private void Footer()
    {
        Bottom.Children.Clear();
        Bottom.Visibility = Visibility.Visible;
        var mode = Stack(true, 12);
        if (!compact) mode.Children.Add(Text(T("ApplyMode"), 14, false, Muted));
        mode.Children.Add(ToolbarCombo(T("ApplyMode"), [T("Staged"), T("Instant")], prefs.Instant ? 1 : 0, async index =>
        {
            if (index == 1 && !await ResolveDraft())
            {
                if (screen != "Review") Footer();
                return;
            }
            prefs.Instant = index == 1;
            Attempt(prefs.Save);
            Navigate(screen == "Review" ? "Editor" : screen);
        }));
        // Give the actions their natural width. Only the status may trim.
        var left = new Grid { ColumnSpacing = 12 };
        left.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        left.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        left.Children.Add(mode);
        if (!narrow || !editor.Dirty)
        {
            string status = editor.Dirty ? lang.Count(editor.Current.Steps.Count) : direct != null ? T("DirectOn") :
                tools.Count > 0 ? tools[0].Name + " " + tools[0].Version + (compact ? "" : "   ·   " + T("Keep")) : T("Clean");
            var label = Text(status, 13, false, Teal);
            Describe(label, status);
            Grid.SetColumn(label, 1);
            left.Children.Add(label);
        }
        var right = Stack(true, 8);
        if (editor.Dirty || CanRedoEdit)
        {
            var undoButton = Btn("Undo", () => { editor.Undo(); Navigate(screen); }, "\uE7A7", small: true);
            undoButton.IsEnabled = editor.Dirty;
            right.Children.Add(undoButton);
            var redoButton = Btn("Redo", RedoEdit, "\uE7A6", small: true);
            redoButton.IsEnabled = CanRedoEdit;
            right.Children.Add(redoButton);
        }
        if (editor.Dirty)
        {
            right.Children.Add(Btn("Discard", () => { editor.Discard(); ResetSelection(); Navigate(screen); }));
            if (editor.CanQuickApply)
                right.Children.Add(Btn("Review", () => Navigate("Review")));
        }
        else if (!compact && tools.Count > 0)
        {
            right.Children.Add(Icon("\uE73E", 15, Teal));
            right.Children.Add(Text(T("Clean"), 14, false, Muted));
        }
        if (editor.Dirty || !prefs.Instant) right.Children.Add(ConfirmButton(false));
        var bar = Row(left, right);
        bar.MaxWidth = Body.MaxWidth;
        Bottom.Children.Add(bar);
    }

    private Button ConfirmButton(bool reviewed)
    {
        var draft = editor.Current;
        bool reviewFirst = !reviewed && editor.Dirty && !editor.CanQuickApply;
        string key = reviewFirst ? "ReviewApply" : "ConfirmApply";
        var button = Btn(key, () =>
        {
            if (busy || !ReferenceEquals(draft, editor.Current) || !editor.Dirty) return;
            if (!reviewed && !editor.CanQuickApply) { Navigate("Review"); return; }
            if (ApplyChanges()) Navigate(reviewed ? reviewReturn : screen);
        }, reviewFirst ? "\uE8A1" : "\uE73E", primary: true);
        button.IsEnabled = editor.Dirty;
        AutomationProperties.SetAutomationId(button, "Draft." + key);
        if (editor.Dirty)
        {
            var pending = lang.Count(draft.Steps.Count);
            AutomationProperties.SetHelpText(button, pending);
            ToolTipService.SetToolTip(button, pending);
            // On narrow screens the count travels with the action instead of
            // competing for space with the mode picker and translated labels.
            if (narrow && !reviewed && button.Content is StackPanel content)
                content.Children.Add(new TextBlock { Text = $"({draft.Steps.Count.ToString(lang.Culture)})",
                    FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        }
        return button;
    }

    private void RedoEdit()
    {
        if (!CanRedoEdit) return;
        editor.Redo();
        if (screen != "Review" && prefs.Instant && !editor.RequiresReview) ApplyChanges();
        Navigate(screen);
    }

    private Draft? resultDraft;

    private bool ApplyChanges()
    {
        if (!editor.Dirty) return true;
        var draft = editor.Current;
        bool popupChanges = !editor.Applied.ClassicPopups.SequenceEqual(draft.Layout.ClassicPopups) ||
            !editor.Applied.ClassicLeaves.SequenceEqual(draft.Layout.ClassicLeaves) ||
            !editor.Applied.ClassicOrders.SequenceEqual(draft.Layout.ClassicOrders);
        bool committed;
        try { committed = editor.Apply(); }
        catch (Exception error)
        {
            App.Log(error);
            ApplyNotice(InfoBarSeverity.Error, T("ApplyFailed"), ErrorMessage(error));
            return false;
        }
        finally { InvalidateMenuViews(); }

        // A draft counts editing steps, not physical registry values. A
        // net-zero edit has no backup and must not show a success count.
        if (popupChanges && !classicPopups.Configure(editor.Applied))
            ApplyNotice(InfoBarSeverity.Warning, lang.AppliedCount(draft.Steps.Count), T("LiveError"));
        else if (!committed) ApplyNotice(InfoBarSeverity.Informational, "", T("NothingChanged"));
        else
        {
            string message = popupChanges || !prefs.MenuEnabled || draft.Writes.Count != 0 ? T("Applied") :
                direct != null && prefs.Provider == MenuProvider.Layout ? T("LayoutApplied") : T("LayoutInactive");
            if (draft.Changes.TryGetValue(Coodesker.EntryId, out var change) && Coodesker.IsEntry(change.Before))
                message = change.After.Hidden ? T("CoodeskerSaved") : T("Applied") + " " + T("CoodeskerNote");
            if (popupChanges && (draft.Layout.ClassicLeaves.Any(rule => !classicPopups.Includes(rule)) ||
                draft.Layout.ClassicPopups.Any(rule => !classicPopups.Includes(rule)) ||
                draft.Layout.ClassicOrders.Any(rule => !classicPopups.Includes(rule))))
            {
                ApplyNotice(InfoBarSeverity.Warning, lang.AppliedCount(draft.Steps.Count), T("LeafInactive"));
                return true;
            }
            if (popupChanges && (draft.Layout.ClassicPopups.Count > 0 || draft.Layout.ClassicOrders.Count > 0 ||
                draft.Layout.ClassicLeaves.Count > 0))
                message = draft.Writes.Count == 0 ? T("LiveSaved") : message + " " + T("LiveSaved");
            ApplyNotice(InfoBarSeverity.Success, lang.AppliedCount(draft.Steps.Count), message);
        }
        return true;
    }

    private void ApplyNotice(InfoBarSeverity severity, string title, string message)
    {
        resultDraft = editor.Current;
        Notice.Severity = severity;
        Notice.Title = title;
        Notice.Message = message;
        Notice.IsOpen = true;
    }

    private void CommitEdit(Action operation)
    {
        Notice.IsOpen = false;
        if (!Attempt(operation)) return;
        capturedMenus.Clear();
        if (prefs.Instant && !editor.RequiresReview) ApplyChanges();
        Navigate(screen);
    }

    private async Task<bool> ResolveDraft()
    {
        if (!editor.Dirty) return true;
        if (busy) return false;
        busy = true;
        try
        {
            bool reviewFirst = screen != "Review" && !editor.CanQuickApply;
            var dialog = CreateDialog(T("DraftPrompt"), T(reviewFirst ? "ReviewApply" : "ConfirmApply"),
                DialogSummary(lang.Count(editor.Current.Steps.Count), T("Safety")), T("Discard"));
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && reviewFirst) { Navigate("Review"); return false; }
            if (result == ContentDialogResult.Primary) return ApplyChanges();
            if (result != ContentDialogResult.Secondary) return false;
            editor.Discard();
            return true;
        }
        catch (Exception e) { Fail(e); return false; }
        finally { busy = false; }
    }

    private FrameworkElement Inspector(MenuEntry item)
    {
        var panel = Stack(spacing: 12);
        var card = ScrollCard(Scroll(panel), compact ? 16 : 20);
        var colors = StyleInspector(card);
        panel.Children.Add(Row(Text(T("Properties"), 18, true, colors.Text), Btn("Close", () =>
        {
            selected = null;
            DrawMenu();
        }, "\uE8BB", small: true)));
        var divider = Rule();
        divider.Background = colors.Divider;
        panel.Children.Add(divider);
        var sampled = selectionMenu?.Nodes.GetValueOrDefault(item.Id);
        var name = Text(item.Kind == EntryKind.Separator ? T("Separator") : sampled?.Name ?? ProviderNames.Title(item, lang), 16, true, colors.Text, true);
        var title = new Grid { ColumnSpacing = 12 };
        title.ColumnDefinitions.Add(new() { Width = new(28) });
        title.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        nativeNodes.TryGetValue(item.Id, out var native);
        title.Children.Add(EditorIcon(item, sampled, native, 25));
        Grid.SetColumn(name, 1);
        title.Children.Add(name);
        panel.Children.Add(title);
        panel.Children.Add(Text(T(item.Kind.ToString()) + "   ·   " + T(item.Surface.ToString()) +
            (item.Extension.Length > 0 ? "   ·   " + item.Extension : ""), 13, false, colors.Accent, true));
        if (native is { Submenu: true, Enabled: true })
        {
            var explore = Btn("EditSubmenu", () => EnterSubmenu(item), "\uE76C", true);
            explore.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.Children.Add(explore);
        }
        void Info(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var block = Stack(false, 4);
            block.Children.Add(Text(T(key), 13, false, colors.Secondary));
            var valueText = Text(value, 14, false, colors.Text, true);
            valueText.IsTextSelectionEnabled = true;
            block.Children.Add(valueText);
            panel.Children.Add(block);
        }

        if (sampled != null && item.Kind == EntryKind.Native)
        {
            if (selectionMenu?.LeafIds.GetValueOrDefault(item.Id) is { } leafId)
            {
                LeafControls(panel, leafId, item.Name, colors);
                OrderControls(panel, item, colors);
                return card;
            }
            panel.Children.Add(InspectorNote(colors, T(NativeOrderTarget(item) ? "OrderAnchorHint" : "DriveReadOnly")));
            var all = Btn("DriveShowInventory", ShowInventory, "\uE8FD");
            all.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.Children.Add(all);
            return card;
        }
        var managedLeaves = item.Kind == EntryKind.Handler ?
            ClassicLeaf.Ids.Where(id => ClassicLeaf.Available(id, new[] { item })).ToArray() : [];
        if (managedLeaves.Length != 0)
        {
            panel.Children.Add(Text(T("LeafManage"), 15, true, colors.Text, true));
            panel.Children.Add(InspectorNote(colors, T("LeafHint")));
            foreach (var id in managedLeaves)
            {
                panel.Children.Add(Text(LeafTitle(id), 14, true, colors.Text, true));
                LeafControls(panel, id, ClassicLeaf.Caption(id), colors, inventory: true);
            }
            if (!item.Can(Capability.Block)) return card;
            panel.Children.Add(Rule());
        }
        if (selectionMenu != null && (item.Caps != Capability.None || item.IsCustom))
            panel.Children.Add(InspectorNote(colors, PreviewHint));
        if (VSCodeMenu.IsCommand(item) && item.Can(Capability.Rename))
            panel.Children.Add(InspectorNote(colors, T("VSCodeShared"), true));
        else if (item.Can(Capability.Block) || item.Kind == EntryKind.OpenWith && item.Can(Capability.Hide))
        {
            panel.Children.Add(InspectorNote(colors, T(item.Kind == EntryKind.OpenWith ? "OpenWithWarning" : "Shared"), true));
        }
        Info("Locations", lang.JoinList(item.Locations.Select(T)));
        if (ProviderNames.RelatedQuery(item) is { Length: > 0 } product)
        {
            var related = Btn("RelatedMenus", () =>
            {
                findSurface = 0;
                findSelection = null;
                findFilter = MenuFilter.All;
                findQuery = product;
                Navigate("FindMenus");
            }, "\uE721");
            related.HorizontalAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(related, "Inspector.RelatedMenus");
            panel.Children.Add(related);
        }
        if (ClassicPopupRule.Supports(item) && !item.Hidden)
            PopupControls(panel, item, colors);
        if (item.CommandStateHandler.Length != 0)
            panel.Children.Add(InspectorNote(colors, T("LiveStateHint")));
        if (Coodesker.IsEntry(item))
        {
            bool supported = item.Can(Capability.Hide);
            if (supported)
            {
                string state = T(item.Hidden ? "Disabled" : "Enabled");
                if (editor.Current.Changes.ContainsKey(item.Id)) state += "  ·  " + lang.Count(1);
                Info("CoodeskerVisibility", state);
                string action = item.Hidden ? "Reveal" : "Hide";
                var visibility = Btn(action, () =>
                {
                    CommitEdit(() => editor.Update(item, item with { Hidden = !item.Hidden }, action));
                }, item.Hidden ? "\uE890" : "\uED1A", true);
                visibility.HorizontalAlignment = HorizontalAlignment.Stretch;
                AutomationProperties.SetAutomationId(visibility, "Coodesker.Visibility");
                panel.Children.Add(visibility);
            }
            else panel.Children.Add(Text(T("CoodeskerUnavailable"), 14, false, colors.Secondary, true));
            panel.Children.Add(InspectorNote(colors, T("CoodeskerHelp")));
            var guide = Btn("CoodeskerGuideButton", CoodeskerSteps, "\uE946", !supported);
            guide.HorizontalAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(guide, "Coodesker.Guide");
            panel.Children.Add(guide);
            return card;
        }
        if (rows.FirstOrDefault(r => r.Id == item.ParentId && r.Kind == EntryKind.Group && r.Hidden) is { } hiddenGroup)
        {
            panel.Children.Add(InspectorNote(colors, string.Format(lang.Culture, T("HiddenParent"), hiddenGroup.Name), true));
            var parent = Btn("Parent", () => Locate(hiddenGroup), "\uE8F4");
            parent.Content = Row(Text(GroupName(hiddenGroup), 14, true, colors.Accent, true), Icon("\uE76C", 12, colors.Accent));
            parent.HorizontalAlignment = parent.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            Describe(parent, $"{T("OpenEditor")} · {GroupName(hiddenGroup)}");
            panel.Children.Add(parent);
        }
        if (item.Can(Capability.Hide) || item.Can(Capability.Block))
        {
            var key = item.Can(Capability.Block) ? item.Hidden ? "Unblock" : "Block" : item.Hidden ? "Reveal" : "Hide";
            if (item.Kind == EntryKind.Static && !item.Hidden) key = "DeleteEntry";
            var toggle = Btn(key, () =>
            {
                CommitEdit(() => editor.Update(item, item with { Hidden = !item.Hidden }, key));
            }, item.Hidden ? "\uE890" : "\uED1A");
            toggle.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.Children.Add(toggle);
            if (key == "DeleteEntry") panel.Children.Add(Text(T("RemoveHint"), 13, false, colors.Secondary, true));
        }
        if (item.ExternalDisabled)
            panel.Children.Add(InspectorNote(colors, T("ExternalDisabled")));
        else if (item.Caps == Capability.None && !item.IsCustom && !NativeOrderSource(item))
            panel.Children.Add(Text(T(NativeOrderTarget(item) ? "OrderAnchorHint" : "Locked"), 14, false, colors.Secondary, true));
        if (item.Can(Capability.Rename) || item.Can(Capability.Edit))
        {
            var edit = Btn(item.Kind is EntryKind.Static or EntryKind.Native or EntryKind.Packaged || item.CommandStateHandler.Length != 0 ? "Rename" : "Edit",
                () => EditDialog(item, false), "\uE70F", native?.Submenu != true);
            edit.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.Children.Add(edit);
        }
        if (NativeOrderSource(item)) OrderControls(panel, item, colors);
        if (item.IsCustom)
        {
            var siblings = rows.Where(x => x.IsCustom && x.ParentId == item.ParentId).ToList();
            int pos = siblings.IndexOf(item);
            var bar = Stack(true, 8);
            Button MoveBy(int delta)
            {
                var button = Btn(delta > 0 ? "Down" : "Up", () => CommitEdit(() =>
                    editor.Move(item, item.ParentId, siblings[pos + delta].Id, delta > 0)),
                    delta > 0 ? "\uE74B" : "\uE74A", small: true);
                button.IsEnabled = pos + delta >= 0 && pos + delta < siblings.Count;
                return button;
            }
            bar.Children.Add(MoveBy(-1));
            bar.Children.Add(MoveBy(1));
            if (item.Kind != EntryKind.Native) bar.Children.Add(Btn("Remove", () => RemoveFromMenu(item), "\uE74D"));
            panel.Children.Add(bar);
            if (surface == Surface.Classic && item.OriginId.Length > 0)
                panel.Children.Add(Text(T("ImportedHint"), 13, false, colors.Secondary, true));
            var groups = Destinations(rows, item);
            if (groups.Count > 0 && item.Kind != EntryKind.Group)
            {
                var picker = Combo([T("TopLevel"), .. groups.Select(GroupName)], groups.FindIndex(g => g.Id == item.ParentId) + 1, i =>
                {
                    opened = i == 0 ? "" : groups[i - 1].Id;
                    CommitEdit(() => editor.Move(item, opened));
                });
                picker.Header = T("Parent");
                panel.Children.Add(picker);
            }
        }
        else if (ClassicMenus.TryCopyCommand(item, out var copy))
        {
            if (editor.Imported(item, Surface.Classic) is { } managed)
                panel.Children.Add(Btn("AlreadyManaged", () => Locate(managed), "\uE8A7"));
            else
            {
                if (editor.CanImport(item, Surface.Classic, true))
                    panel.Children.Add(Btn("ManageOne", () => Organize(new[] { item }), "\uE8CB"));
                else if (item.Locations.Length > 1)
                    panel.Children.Add(Text(T(prefs.MenuEnabled ? "SharedCopy" : "CustomHint"), 13, false, colors.Secondary, true));
                panel.Children.Add(Btn("CopyClassic", () => EditDialog(copy, true, item), "\uE8F4"));
            }
            if (prefs.MenuEnabled && item.CommandStateHandler.Length == 0)
            {
                if (editor.Imported(item, Surface.RightKit) is { } shortcut)
                    panel.Children.Add(Btn("AlreadyManaged", () => Locate(shortcut), "\uE8C8"));
                else panel.Children.Add(Btn("Import", () => EditDialog(copy with { Surface = Surface.RightKit }, true, item), "\uE8C8"));
            }
        }
        else if (prefs.MenuEnabled && item.Kind == EntryKind.Packaged && !item.ExternalDisabled)
        {
            if (editor.Imported(item, Surface.RightKit) is { } previous)
                panel.Children.Add(Btn("AlreadyManaged", () => Locate(previous), "\uE8C8"));
            else if (ApplicationCatalog.ForPackage(item, Surface.RightKit) is { } app)
                panel.Children.Add(Btn("AddAppCopy", () => EditDialog(app, true), "\uE8C8"));
        }
        if (native != null)
        {
            if (native.Name != item.Name) Info("Native", native.Name);
            panel.Children.Add(InspectorNote(colors, T(native.Submenu ? "NativeSubmenu" : "NativeHint")));
        }
        Info("Program", item.Command.Length > 0 ? item.Command : item.Program);
        Info("Arguments", item.Arguments);
        Info("Source", item.Source);
        Info("CLSID", item.Clsid);
        return card;
    }

    private async void CoodeskerSteps()
    {
        if (busy) return;
        busy = true;
        try
        {
            var dialog = CreateDialog(Coodesker.ProductName(lang), "",
                DialogSummary(T("CoodeskerVisibility"), T("CoodeskerGuide")));
            dialog.CloseButtonText = T("Close");
            await dialog.ShowAsync();
        }
        catch (Exception error) { Fail(error); }
        finally { busy = false; }
    }

    private static List<MenuEntry> Destinations(IEnumerable<MenuEntry> entries, MenuEntry item) =>
        entries.Where(x => x.Kind == EntryKind.Group && (!x.Hidden || x.Id == item.ParentId)).ToList();

    private string GroupName(MenuEntry group) => group.Hidden ? $"{group.Name} · {T("Hidden")}" : group.Name;

    private async Task<string?> ChooseFile(bool program)
    {
        var picker = new FileOpenPicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        picker.FileTypeFilter.Add(".exe");
        if (!program) { picker.FileTypeFilter.Add(".ico"); picker.FileTypeFilter.Add(".dll"); }
        return (await picker.PickSingleFileAsync())?.Path;
    }

    private void AddItem(EntryKind kind, string program = "")
    {
        if (InBranch && kind is not (EntryKind.Group or EntryKind.Separator)) return;
        var item = new MenuEntry
        {
            Id = Guid.NewGuid().ToString("N"), Scene = scene, Surface = surface,
            Extension = CurrentScope.Extension, Branch = CurrentScope.Branch, Kind = kind, Program = program, Icon = program,
            Name = kind == EntryKind.Separator ? T("Separator") : Path.GetFileNameWithoutExtension(program),
            ParentId = kind == EntryKind.Group ? "" : AddDestination,
            Caps = Capability.Move | Capability.Hide | (kind == EntryKind.Separator ? Capability.None :
                    Capability.Edit | Capability.Icon | Capability.Rename),
            Arguments = kind != EntryKind.Custom ? "" : scene is Scene.Multi or Scene.Mixed ? "{paths}" : "{path}",
            Locations = scene == Scene.Background && !ShadowMenu ? ["Background", "Desktop"] : [scene.ToString()]
        };
        if (kind != EntryKind.Separator) EditDialog(item, true);
        else CommitEdit(() => editor.Add(item));
    }

    private async void EditDialog(MenuEntry item, bool adding, MenuEntry? source = null)
    {
        if (!adding && ClassicPopupRule.Supports(item)) { EditPopup(item); return; }
        if (busy || !prefs.MenuEnabled && item.Surface == Surface.RightKit) return;
        busy = true;
        try
        {
            var panel = Stack(false, 12);
            var heading = adding ? item.Kind == EntryKind.Group ? "NewGroup" : "AddCommand" : "Properties";
            panel.Children.Add(DialogText($"{SceneLabel(item)}  /  {T(item.Surface.ToString())}", true, Teal));
            if (source != null) panel.Children.Add(DialogText(T("CopyCheck"), color: Muted));
            if (VSCodeMenu.IsCommand(item)) panel.Children.Add(DialogText(T("VSCodeShared"), color: Muted));
            var name = new TextBox { Header = T("Name"), Text = item.Name, MaxLength = 256 };
            panel.Children.Add(name);
            var file = new TextBox { Header = T("Program"), Text = item.Program, PlaceholderText = @"C:\…\App.exe" };
            var args = new TextBox { Header = T("Arguments"), Text = item.Arguments };
            var icon = new TextBox { Header = T("Icon"), Text = item.Icon };
            void FileField(TextBox target, bool exe)
            {
                var button = Btn("Choose", async () =>
                {
                    try
                    {
                        if (await ChooseFile(exe) is { Length: > 0 } path)
                        {
                            if (exe && (icon.Text.Length == 0 || icon.Text == target.Text)) icon.Text = path;
                            if (exe && (name.Text.Length == 0 || name.Text == Path.GetFileNameWithoutExtension(target.Text)))
                                name.Text = Path.GetFileNameWithoutExtension(path);
                            target.Text = path;
                        }
                    }
                    catch (Exception error) { Fail(error); }
                }, "\uE8B7", small: true);
                Describe(button, $"{T("Choose")} · {target.Header}");
                button.VerticalAlignment = VerticalAlignment.Bottom;
                var field = Row(target, button);
                field.ColumnSpacing = 8;
                panel.Children.Add(field);
            }
            if (item.CommandStateHandler.Length != 0) panel.Children.Add(DialogText(T("LiveStateHint"), color: Muted));
            else if (item.Kind == EntryKind.Custom)
            {
                FileField(file, true);
                var arguments = Stack(spacing: 4);
                arguments.Children.Add(args);
                arguments.Children.Add(DialogText(T(item.Scene is Scene.Multi or Scene.Mixed ? "PathsHint" : "PathHint"), color: Muted));
                panel.Children.Add(arguments);
            }
            if (item.Can(Capability.Icon)) FileField(icon, false);
            var groups = Destinations(editor.Current.Layout.Entries(Scope.Of(item)), item);
            ComboBox? parent = null;
            if (item.Kind is EntryKind.Custom or EntryKind.Native && groups.Count > 0)
            {
                parent = Combo([T("TopLevel"), .. groups.Select(GroupName)], groups.FindIndex(g => g.Id == item.ParentId) + 1, _ => { });
                parent.Header = T("Parent");
                panel.Children.Add(parent);
            }
            var hideOriginal = new CheckBox { Content = T("HideOriginal") };
            if (source is { Hidden: false, Locations.Length: 1 } && parent != null && item.Surface == Surface.Classic)
            {
                void Sync()
                {
                    hideOriginal.IsEnabled = parent.SelectedIndex > 0 && !groups[parent.SelectedIndex - 1].Hidden;
                    if (!hideOriginal.IsEnabled) hideOriginal.IsChecked = false;
                }
                parent.SelectionChanged += (_, _) => Sync();
                Sync();
                panel.Children.Add(hideOriginal);
            }
            var error = DialogText("", color: Themed("9F3D19", "FFAF92"));
            error.Visibility = Visibility.Collapsed;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetLiveSetting(error,
                Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive);
            // Keep validation visible even when the form is taller than the
            // viewport. Scrolling to a newly measured last row can miss it.
            var dialog = CreateDialog(T(heading), T("Save"), error, choices: Scroll(panel));
            foreach (var input in new[] { name, file, args, icon })
                input.TextChanged += (_, _) => error.Visibility = Visibility.Collapsed;
            dialog.Opened += (_, _) => { name.Focus(FocusState.Programmatic); name.SelectAll(); };
            MenuEntry? result = null;
            dialog.PrimaryButtonClick += (_, e) =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(name.Text)) throw new ArgumentException();
                    var updated = item with
                    {
                        Name = name.Text.Trim(), Icon = icon.Text.Trim(), Program = file.Text.Trim().Trim('"'),
                        Arguments = args.Text.Trim(), ParentId = parent?.SelectedIndex > 0 ? groups[parent.SelectedIndex - 1].Id : ""
                    };
                    if (updated.CommandStateHandler.Length != 0)
                        updated = item with { Name = updated.Name, ParentId = updated.ParentId };
                    else if (updated.Kind == EntryKind.Custom)
                    {
                        if (!Launcher.SafeProgram(updated.Program)) throw new ArgumentException();
                        if (updated.Surface == Surface.RightKit)
                            Launcher.Prepare(updated with { Hidden = false }, updated.Scene is Scene.Multi or Scene.Mixed
                                ? new[] { @"C:\a", @"C:\b" } : new[] { @"C:\a" });
                    }
                    if (source != null && hideOriginal.IsChecked == true) editor.CopyAndHide(source, updated);
                    else if (adding) editor.Add(updated);
                    else editor.Update(item, updated, "Edit");
                    result = updated;
                }
                catch (Exception ex)
                {
                    e.Cancel = true;
                    bool missingName = string.IsNullOrWhiteSpace(name.Text);
                    bool invalidFile = item.Kind == EntryKind.Custom && item.CommandStateHandler.Length == 0 &&
                        !Launcher.SafeProgram(file.Text.Trim().Trim('"'));
                    error.Text = T(missingName ? "NameRequired" : invalidFile ? "ProgramRequired" :
                        ex is ArgumentException ? "BadInput" : "Conflict");
                    error.Visibility = Visibility.Visible;
                    if (missingName) name.Focus(FocusState.Programmatic);
                    else if (invalidFile) file.Focus(FocusState.Programmatic);
                }
            };
            await dialog.ShowAsync();
            if (result != null)
            {
                filter = "";
                navigation.Open(scene, result.Surface);
                selected = result.Id;
                bool dropTarget = adding && result.Kind == EntryKind.Group && nativeNodes.Count > 0 &&
                    result.Surface == Surface.RightKit && editor.Current.Layout.InheritNative;
                opened = result.Kind == EntryKind.Group && !dropTarget ? result.Id : result.ParentId;
                CommitEdit(() => { });
            }
        }
        catch (Exception e) { Fail(e); }
        finally { busy = false; }
    }
}
