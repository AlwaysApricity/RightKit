using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RightKit.Core;
using Windows.Foundation;
using Windows.System;
using static Microsoft.UI.Xaml.HorizontalAlignment;

namespace RightKit;

public sealed partial class MainWindow
{
    private Grid? menuHost;
    private ScrollViewer? mainScroll;
    private TextBox? editorSearch;
    private ToggleSwitch? hiddenToggle;
    private string AddDestination => filter.Length == 0 && opened is { Length: > 0 } &&
        rows.Any(r => r.Id == opened && r.Kind == EntryKind.Group && !r.Hidden) ? opened : "";
    private double verticalOffset;
    private Scope ReadScope => scene == Scene.OpenWith ? CurrentScope with { Extension = extension } : CurrentScope;
    private Surface[] EditorSurfaces => prefs.MenuEnabled ? Enum.GetValues<Surface>() : [Surface.Modern, Surface.Classic];
    private bool CustomSupported => ShadowMenu ||
        (surface == Surface.Classic && ClassicMenus.SupportsCustom(scene));
    private bool ShadowMenu => prefs.MenuEnabled && surface == Surface.RightKit;
    private bool DarkMenu => ShadowMenu && (editor.Current.Layout.Style.Theme == 2 ||
        editor.Current.Layout.Style.Theme == 0 && Application.Current.RequestedTheme == ApplicationTheme.Dark);
    private MenuEntry? FindSelected() => rows.FirstOrDefault(i => i.Id == selected);
    private MenuEntry PreviewEntry(MenuEntry entry) => Coodesker.Localize(editor.Preview(entry), lang);

    private async void LoadEditor()
    {
        // A pending navigation (e.g. from a search result) can outlive the
        // setting that made the independent surface available.
        if (!prefs.MenuEnabled && surface == Surface.RightKit)
        {
            navigation.LeaveIndependentMenu();
            ResetSelection();
        }
        if (!InBranch) trail.Clear();
        int id = generation;
        var target = CurrentScope;
        var readScope = ReadScope;
        var cancellation = BeginRead();
        if (filter.Length == 0) verticalOffset = navigation.Offset(readScope);
        rows = [];
        nativeNodes = [];
        nativeLines = [];
        selectionMenu = null;
        previewStatus = null;
        captureButton = null;
        if (!PreviewEnabled) selectionSample = null;
        if (SampleEditor && InventoryOnly) previewStatus = T("DriveInventory");
        exampleStatus = null;
        if (!navigation.Submenu)
        {
            var tabs = Stack(true, 4);
            foreach (Surface kind in EditorSurfaces)
            {
                bool active = surface == kind;
                var b = Segment(T(kind.ToString()), active, narrow ? 8 : 16);
                if (kind == Surface.Modern && !ModernMenus.Supports(scene))
                {
                    b.IsEnabled = false;
                    b.Opacity = .5;
                    AutomationProperties.SetHelpText(b, T("ModernUnsupported"));
                    ToolTipService.SetToolTip(b, T("ModernUnsupported"));
                }
                b.Click += (_, _) =>
                {
                    if (active || id != generation) return;
                    navigation.Open(scene, kind);
                    Notice.IsOpen = false;
                    ResetSelection();
                    Navigate("Editor");
                };
                tabs.Children.Add(b);
            }
            var bar = SegmentBar(tabs);
            bar.HorizontalAlignment = Right;
            PageTitle.Children.Add(bar);
        }

        var shell = new Grid { RowSpacing = 12 };
        shell.RowDefinitions.Add(new() { Height = GridLength.Auto });
        shell.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        shell.Children.Add(Toolbar());
        var area = new Grid { CornerRadius = PanelCorners, AllowDrop = true };
        area.DragOver += TargetDragOver;
        area.Drop += TargetDrop;
        Grid.SetRow(area, 1);
        var landscape = new Landscape { Night = DarkMenu };
        if (!ShadowMenu)
        {
            landscape.Night = Root.ActualTheme == ElementTheme.Dark;
            landscape.ActualThemeChanged += (sender, _) => landscape.Night = sender.ActualTheme == ElementTheme.Dark;
        }
        area.Children.Add(landscape);
        menuHost = new Grid { Margin = new(narrow ? 12 : 20, 16, narrow ? 12 : 20, 16) };
        menuHost.Children.Add(new ProgressRing { IsActive = true, Width = 38, Height = 38 });
        area.Children.Add(menuHost);
        shell.Children.Add(area);
        Body.Children.Add(shell);
        Footer();

        try
        {
            var scanned = ShadowMenu ? null : await ReadEditorInventory(readScope, cancellation);
            if (generation != id || cancellation.IsCancellationRequested) return;
            var found = scanned == null ? await InheritedRows(target, cancellation) :
                [.. editor.Current.Layout.Entries(target),
                    .. scanned.Where(e => !PreviewEnabled || e.Surface == target.Surface).Select(PreviewEntry)];
            if (generation != id || cancellation.IsCancellationRequested) return;
            if (PreviewEnabled && scanned != null)
            {
                found = await SelectionRows(target, scanned, found, cancellation);
                if (generation != id || cancellation.IsCancellationRequested) return;
            }
            displayedInventory = scanned;
            // Coodesker inserts its own entry above the Shell verbs, even
            // when custom classic commands are registered at the top.
            if (target is { Scene: Scene.Desktop, Surface: Surface.Classic } && selectionSample?.Captured == null &&
                Array.FindIndex(found, Coodesker.IsEntry) is > 0 and var index)
            {
                var external = found[index];
                Array.Copy(found, 0, found, 1, index);
                found[0] = external;
            }
            if (target.Surface == Surface.Classic)
            {
                ArrangePreview(found);
                PreviewOrders(found);
            }
            rows = found;
            DrawMenu();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) { if (generation == id && !closing) { DrawMenu(); Fail(ex); } }
    }

    private FrameworkElement Toolbar()
    {
        int id = generation;
        // The extension editor adds a type selector to this row.
        var tight = narrow && (FileScene || DriveEditor || FolderEditor);
        var left = Stack(true, tight ? 4 : 8);
        var right = Stack(true, tight ? 4 : 8);
        if (InBranch)
        {
            var back = Btn("ParentMenu", LeaveSubmenu, "\uE72B", small: true);
            left.Children.Add(back);
            var name = Text(trail[^1].Name, 14, true);
            name.MaxWidth = narrow ? 100 : compact ? 164 : 210;
            ToolTipService.SetToolTip(name, string.Join("  ›  ", trail.Select(row => row.Name)));
            left.Children.Add(name);
        }
        else if (FileScene)
        {
            Scene[] scenes = [Scene.File, Scene.Extension, Scene.Multi, Scene.Mixed];
            var files = ToolbarCombo(T("Files"), scenes.Select(s => T(s.ToString())).ToArray(), Array.IndexOf(scenes, scene), i =>
            {
                if (id != generation || scene == scenes[i]) return;
                navigation.Open(scenes[i]);
                ResetSelection();
                Navigate("Editor");
            });
            if (tight && scene == Scene.Extension) files.MaxWidth = 156;
            left.Children.Add(files);
        }
        if (!InBranch && scene is Scene.Extension or Scene.OpenWith) left.Children.Add(TypeSelector(false));
        if (DriveEditor) DriveControls(left);
        if (SampleEditor) SampleControls(left);
        if (CustomSupported)
        {
            bool mini = compact || FileScene || DriveEditor || FolderEditor;
            if (!InBranch) left.Children.Add(Btn("Software", AddSoftware, "\uE710", small: mini));
            if (CanOrganize && (!ShadowMenu || !editor.Current.Layout.InheritNative))
                left.Children.Add(Btn("ManageApps", () => Organize(parentId: AddDestination), "\uE8CB", small: mini));
            left.Children.Add(Btn("NewGroup", () => AddItem(EntryKind.Group), "\uE8F4", small: mini));
            left.Children.Add(Btn("Separator", () => AddItem(EntryKind.Separator), "\uE738", small: true));
            if (!InBranch) left.Children.Add(Btn("AddCommand", () => AddItem(EntryKind.Custom), "\uE756", small: true));
            if (ShadowMenu && editor.Current.Layout.InheritNative && scene is not (Scene.Computer or Scene.RecycleBin))
            {
                var restore = Btn(InBranch ? "ResetSubmenu" : "RestoreNative", RestoreHere, "\uE777", small: mini);
                restore.IsEnabled = editor.CanRestoreNative(CurrentScope);
                Describe(restore, T(InBranch ? "ResetSubmenuHint" : "RestoreNativeHint"));
                left.Children.Add(restore);
            }
        }
        var shortSearch = compact || FileScene || DriveEditor || FolderEditor;
        var search = editorSearch = new TextBox
        {
            Text = filter, PlaceholderText = shortSearch ? T("SearchShort") : T("Search"),
            Width = tight ? 82 : narrow ? 98 : shortSearch ? 120 : 154,
            MaxLength = 120, VerticalAlignment = VerticalAlignment.Center
        };
        Describe(search, T("Search"));
        search.TextChanged += (_, _) =>
        {
            var query = search.Text.Trim();
            if (id != generation || query == filter) return;
            filter = query;
            verticalOffset = filter.Length == 0 ? navigation.Offset(ReadScope) : 0;
            DrawMenu();
        };
        right.Children.Add(search);
        right.Children.Add(Btn("Refresh", Refresh, "\uE72C", small: true));
        var hidden = hiddenToggle = new ToggleSwitch
        {
            IsOn = showHidden, Header = null, OnContent = "", OffContent = "", MinWidth = 45, Width = 46,
            VerticalAlignment = VerticalAlignment.Center, MinHeight = 32
        };
        Describe(hidden, T("ShowHidden"));
        // The expanded toolbar must also fit at the smallest expanded width.
        // Use the icon when translated button labels leave too little room.
        var iconOnly = compact || FileScene;
        if (!iconOnly)
        {
            left.Language = Root.Language;
            left.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            // Include the refresh button, gaps between groups and page margins.
            double fixedWidth = search.Width + hidden.Width + 34 + 3 * right.Spacing + 12 +
                Body.Margin.Left + Body.Margin.Right + Workspace.BorderThickness.Left;
            iconOnly = left.DesiredSize.Width + LabelWidth(T("ShowHidden")) + fixedWidth > ExpandedWidth - NavWidth.Width.Value;
        }
        if (iconOnly) right.Children.Add(Icon("\uE890"));
        else right.Children.Add(Text(T("ShowHidden"), 14, false, Muted));
        hidden.Toggled += (_, _) => { if (generation == id) { showHidden = hidden.IsOn; DrawMenu(); } };
        right.Children.Add(hidden);
        var toolbar = Row(left, right);
        if (tight) toolbar.ColumnSpacing = 8;
        return toolbar;
    }

    private Border EmptyMenu(int hiddenMatches)
    {
        bool searching = filter.Length > 0;
        bool emptyModern = !searching && FileEditor && surface == Surface.Modern && selectionMenu != null;
        var empty = Stack(spacing: 10);
        var card = ScrollCard(Scroll(empty), 16);
        var colors = StyleInspector(card);
        var heading = hiddenMatches > 0 ? string.Format(lang.Culture, T("HiddenMatches"), hiddenMatches)
            : T(searching ? "NoMatches" : emptyModern ? "FileModernEmpty" : InBranch ? exampleStatus == "NativeUnavailable" ?
                "NativeUnavailable" : "NativeEmpty" : ShadowMenu ? "PrivateEmpty" : "NoItems");
        empty.Children.Add(Text(heading, 18, true, colors.Text, true));
        var actions = Stack(true);
        if (hiddenMatches > 0)
            actions.Children.Add(Btn("ShowHidden", () => hiddenToggle!.IsOn = true, "\uE890", true));
        if (emptyModern)
        {
            empty.Children.Add(Text(T("FileModernHint"), 14, false, colors.Secondary, true));
            actions.Children.Add(Btn("DriveShowInventory", ShowInventory, "\uE8FD"));
        }
        else if (searching)
            actions.Children.Add(Btn("ClearFilter", () =>
            {
                editorSearch!.Text = "";
                editorSearch.Focus(FocusState.Programmatic);
            }, primary: hiddenMatches == 0));
        else if (hiddenMatches == 0 && InBranch)
            actions.Children.Add(Btn("ParentMenu", LeaveSubmenu, "\uE72B"));
        else if (hiddenMatches == 0)
        {
            empty.Children.Add(Text(T(ShadowMenu ? "PrivateHint" : "NoItemsHint"), 14, false, colors.Secondary, true));
            if (CustomSupported) actions.Children.Add(Btn("Software", AddSoftware, "\uE710", true));
            if (CanOrganize) actions.Children.Add(Btn("ManageApps", () => Organize(), "\uE8CB"));
        }
        if (actions.Children.Count > 0)
        {
            actions.Language = Root.Language;
            actions.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            if (actions.DesiredSize.Width > 330) actions.Orientation = Orientation.Vertical;
            empty.Children.Add(actions);
        }
        card.MaxWidth = 380;
        return card;
    }

    private void DrawMenu()
    {
        if (menuHost == null) return;
        mainScroll = null;
        ResetDrag();
        liveStatuses.Clear();
        dropTargets.Clear();
        menuHost.Children.Clear();
        menuHost.ColumnDefinitions.Clear();
        var view = new EditorView(rows, filter, showHidden, selected, opened, PopupTitle);
        var (selection, group, visible) = (view.Selection, view.Group, view.Visible);
        selected = selection?.Id;
        opened = group?.Id;
        var left = new Grid();
        left.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        left.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var roots = visible.Where(x => x.ParentId == "" || filter.Length > 0).ToList();
        var skin = new MenuSkin(editor.Current.Layout.Style, DarkMenu);
        // Share the remaining width with the inspector. Fixed-size borders
        // get clipped when a group and its parent are visible side by side.
        var area = new Grid { ColumnSpacing = 5, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center,
                              MaxWidth = group != null ? 605 : 480 };
        area.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        if (roots.Count == 0)
        {
            area.Children.Add(EmptyMenu(view.HiddenMatches));
        }
        else
        {
            bool drill = group != null && filter.Length == 0 && (narrow || compact && selection != null);
            if (ShadowMenu && !skin.Native)
                area.MaxWidth = group != null && !drill ? 2 * skin.MaxWidth + area.ColumnSpacing : skin.MaxWidth;
            if (!drill) area.Children.Add(MenuCard(roots, null, view.HiddenGroups, skin));
            if (group != null && filter.Length == 0)
            {
                var other = MenuCard(visible.Where(x => x.ParentId == group.Id).ToList(), group, view.HiddenGroups, skin);
                if (!drill)
                {
                    area.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
                    Grid.SetColumn(other, 1);
                }
                area.Children.Add(other);
            }
        }
        left.Children.Add(area);
        var info = new Grid { ColumnSpacing = 8 };
        info.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        info.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var hint = exampleStatus ?? (ShadowMenu
            ? scene is Scene.Computer or Scene.RecycleBin ? "OnlyPreview" :
              scene is Scene.Multi or Scene.Mixed ? "DropFiles" : "DragHint"
            : CanOrganize && rows.Any(i => i.IsCustom || i.Kind == EntryKind.Static && i.Can(Capability.Hide))
                ? "DragApps" : "Preview");
        info.Children.Add(Icon("\uE946", 14, Brush("F5FEFF")));
        dragHint = Text((previewStatus ?? T(hint)) + "   ·   " + visible.Count, 13, false, Brush("F5FEFF"));
        dragHint.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(dragHint, 1);
        info.Children.Add(dragHint);
        defaultHint = dragHint.Text;
        var tip = previewTip = PreviewCaption(info);
        tip.Margin = new(0, 12, 0, 0);
        Grid.SetRow(tip, 1);
        ToolTipService.SetToolTip(tip, previewStatus != null ? previewStatus + "\n" + PreviewHint :
            exampleStatus != null ? T("NativeHint") + "\n" + T("GroupDrop") :
            T(surface == Surface.Modern ? "NoItemsHint" : ShadowMenu ? "GroupDrop" : "BatchNote"));
        left.Children.Add(tip);
        liveGroupDrop = null;
        if (surface == Surface.Classic && rows.Any(x => !x.Hidden && ClassicPopupRule.Supports(x)))
        {
            liveGroupDrop = PreviewCaption(Text(T("LiveDrop"), 13, true, Brush("F5FEFF"), true));
            liveGroupDrop.Visibility = Visibility.Collapsed;
            liveGroupDrop.HorizontalAlignment = HorizontalAlignment.Stretch;
            liveGroupDrop.VerticalAlignment = VerticalAlignment.Bottom;
            liveGroupDrop.Margin = new(0, 12, 0, 0);
            Grid.SetRow(liveGroupDrop, 1);
            left.Children.Add(liveGroupDrop);
            BindDrop(liveGroupDrop, null);
        }
        menuHost.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        menuHost.Children.Add(left);
        if (selection != null) AddInspector(menuHost, Inspector(selection), area.ColumnDefinitions.Count > 1);
    }

    private FrameworkElement MenuCard(List<MenuEntry> list, MenuEntry? parent, HashSet<string> hiddenGroups, MenuSkin skin)
    {
        bool dark = DarkMenu;
        bool preset = ShadowMenu && skin.Native;
        bool classicPreview = surface == Surface.Classic && selectionMenu != null;
        var contrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        // Standard button hover is nearly white on the light preview card.
        var hoverFill = ShadowMenu ? skin.Highlight() : Themed("EFF3F5", "383838");
        var pressedFill = ShadowMenu ? skin.Highlight(true) : Themed("DBE6EA", "444444");
        var panel = Stack(false, ShadowMenu ? skin.RowSpacing : classicPreview ? 0 : 1);
        panel.Background = Brush("000000", 0);
        // The independent menu preview always uses the chosen menu theme,
        // including when the manager itself uses the opposite theme.
        var tone = !ShadowMenu ? Ink : contrast ? new SolidColorBrush(new Windows.UI.ViewManagement.UISettings()
            .GetColorValue(Windows.UI.ViewManagement.UIColorType.Foreground)) : skin.TextBrush();
        var secondary = !ShadowMenu ? Muted : preset || contrast ? tone : Brush(dark ? "CFDBE6" : "536675");
        var selectedText = ShadowMenu ? tone : Teal;
        var selectedFill = ShadowMenu ? pressedFill : AccentTint;
        var openedFill = ShadowMenu ? hoverFill : Themed("E5EBEE", "343C40");
        var disabledText = contrast ? new SolidColorBrush(new Windows.UI.ViewManagement.UISettings()
            .UIElementColor(Windows.UI.ViewManagement.UIElementType.GrayText)) : Themed("586970", "A8B5BA");
        double fontSize = ShadowMenu ? skin.FontSize : classicPreview ? 14 : 15;
        double inset = ShadowMenu ? skin.RowInset : classicPreview ? 8 : 12;
        double iconSize = ShadowMenu ? skin.IconSize : classicPreview ? 16 : 18;
        double iconColumn = ShadowMenu ? skin.IconColumnWidth : classicPreview ? 16 : 20;
        double spacing = ShadowMenu ? skin.ColumnSpacing : classicPreview ? 10 : 12;
        bool icons = !ShadowMenu || skin.ShowIcons;
        bool dividers = !ShadowMenu || skin.ShowDividers;
        var marker = !ShadowMenu ? Teal : contrast ? tone : new SolidColorBrush(skin.ReadableAccent());
        Border Divider()
        {
            var line = Rule(classicPreview ? 2 : 4);
            if (ShadowMenu) line.Background = contrast ? tone : Brush(skin.Stroke, skin.Glass ? (byte)130 : (byte)255);
            return line;
        }
        if (parent != null)
        {
            var back = Btn("TopLevel", () => { opened = selected = null; DrawMenu(); }, "\uE72B", small: true);
            if (ShadowMenu) back.Content = Icon("\uE72B", Math.Min(skin.IconSize, 18), tone);
            panel.Children.Add(Row(Text(GroupName(parent), fontSize, true, tone), back));
            if (dividers) panel.Children.Add(Divider());
            if (list.Count == 0)
            {
                var empty = Text(T("EmptyGroup"), 14, false, tone, true);
                empty.Margin = new(10, 15, 10, 15);
                panel.Children.Add(empty);
            }
        }
        NativeNode? previous = null;
        foreach (var row in list)
        {
            nativeNodes.TryGetValue(row.Id, out var native);
            var sampled = selectionMenu?.Nodes.GetValueOrDefault(row.Id);
            var visual = sampled ?? native;
            if (dividers && parent == null && previous != null && visual != null &&
                (selectionMenu?.HasDivider(previous.Token, visual.Token) ?? nativeLines.Contains((previous.Token, visual.Token))))
                panel.Children.Add(Divider());
            previous = visual;
            bool focused = row.Id == selected;
            bool disabled = sampled is { Enabled: false };
            bool hidden = row.Hidden || hiddenGroups.Contains(row.ParentId);
            bool live = ClassicPopupRule.Supports(row) && !hidden;
            bool draggable = live || NativeOrderSource(row) || row.IsCustom || !row.Hidden && row.Kind == EntryKind.Static &&
                editor.Imported(row, Surface.Classic) == null && ClassicMenus.TryCopyCommand(row, out _);
            var content = new Grid { ColumnSpacing = spacing };
            if (icons) content.ColumnDefinitions.Add(new() { Width = new(iconColumn) });
            int textColumn = content.ColumnDefinitions.Count;
            content.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            var title = row.Kind == EntryKind.Separator ? T("Separator") : PopupTitle(row);
            var (caption, shortcut) = classicPreview && sampled != null ? sampled.DisplayText(title) : (title, "");
            if (row.Kind == EntryKind.Separator && dividers)
            {
                var line = Divider();
                Grid.SetColumn(line, textColumn);
                content.Children.Add(line);
            }
            else
            {
                // Keep a user-created separator editable even when its line
                // is suppressed by the style. Do not synthesize a menu action.
                bool suppressed = row.Kind == EntryKind.Separator;
                if (icons && !suppressed)
                {
                    // A handler's registration icon (e.g. 7-Zip) need not
                    // appear in Explorer. Keep the empty column aligned.
                    bool fallback = sampled?.IconVisible != false && row.Icon.Length > 0 && (row.Can(Capability.Icon) ||
                        row.Kind is EntryKind.Native or EntryKind.Packaged or EntryKind.External ||
                        row.Id == ClassicPopupRule.WpsCloud || !classicPreview && row.Kind == EntryKind.Handler);
                    if (sampled == null || sampled.Icon != "" || sampled.Checked || fallback)
                    {
                        var icon = EditorIcon(row, sampled, native, iconSize);
                        if (disabled && !contrast) icon.Opacity = .6;
                        content.Children.Add(icon);
                    }
                }
                var label = Text(caption, suppressed ? 12 : fontSize, focused || sampled?.Default == true || ShadowMenu && skin.Bold,
                    disabled ? disabledText : focused && !preset ? selectedText : hidden || suppressed ? secondary : tone);
                if (classicPreview && sampled?.Default == true) label.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
                MenuSkin.ShowFullTitleWhenTrimmed(label);
                Grid.SetColumn(label, textColumn);
                content.Children.Add(label);
            }
            string suffix = hidden ? "\uED1A" : row.Kind == EntryKind.Group || visual?.Submenu == true ? "\uE76C" :
                !icons && native?.Checked == true ? "\uE73E" :
                draggable ? "\uE700" : selectionMenu?.LeafIds.ContainsKey(row.Id) == true ? "\uE70F" :
                row.Kind == EntryKind.External ? "\uE713" :
                row.Caps == Capability.None ? "\uE72E" : row.Can(Capability.Block) ? "\uE71B" : "";
            if (shortcut != "")
            {
                var keys = Text(shortcut, fontSize, false, disabled ? disabledText : secondary);
                Grid.SetColumn(keys, textColumn + 1);
                content.Children.Add(keys);
            }
            else if (suffix != "")
            {
                var symbol = Icon(suffix, 13, disabled ? disabledText : secondary);
                Grid.SetColumn(symbol, textColumn + 1);
                content.Children.Add(symbol);
            }
            var button = new RightKitButton
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = content,
                BorderThickness = new(focused ? 3 : 0, 0, 0, 0),
                BorderBrush = marker,
                Padding = new(focused ? Math.Max(0, inset - 3) : inset, 0, inset, 0),
                CornerRadius = ShadowMenu ? new(skin.RowRadius) : ControlCorners,
                Height = row.Kind == EntryKind.Separator ? 21 : ShadowMenu ? skin.RowHeight : 38
            };
            if (classicPreview && row.Kind != EntryKind.Separator)
            {
                // Keep the drop halves usable and let Windows text scaling
                // expand a row rather than clipping the label.
                button.Height = double.NaN;
                button.MinHeight = 30;
            }
            if (ShadowMenu)
            {
                button.MinHeight = 0;
                button.Foreground = tone;
            }
            button.Background = focused ? selectedFill : row.Id == opened ? openedFill : Brush("000000", 0);
            if (!contrast)
            {
                // Preserve the current selection and drag marker while hovering.
                button.Resources["ButtonBackgroundPointerOver"] = focused || row.Id == opened ? button.Background : hoverFill;
                button.Resources["ButtonBackgroundPressed"] = pressedFill;
                button.Resources["ButtonBorderBrushPointerOver"] = marker;
                button.Resources["ButtonBorderBrushPressed"] = marker;
            }
            AutomationProperties.SetName(button, title + (hidden ? " · " + T("Hidden") : ""));
            if (shortcut != "") AutomationProperties.SetAcceleratorKey(button, shortcut);
            // Disabled in Explorer, still selectable for inspection here.
            if (disabled) AutomationProperties.SetItemStatus(button, T("Disabled"));
            if (row.Kind == EntryKind.External)
                Describe(button, title + " · " + T(hidden ? "Hidden" : "External"));
            button.Click += (_, _) =>
            {
                if (dragging) return;
                if (focused && native is { Submenu: true, Enabled: true })
                {
                    EnterSubmenu(row);
                    return;
                }
                if (focused && selectionMenu?.LeafIds.GetValueOrDefault(row.Id) is { } leafId)
                {
                    EditLeafName(leafId, row.Name);
                    return;
                }
                if (focused && row.Kind != EntryKind.Group && (live || row.Can(Capability.Rename)))
                {
                    EditDialog(row, false);
                    return;
                }
                selected = row.Id;
                opened = row.Kind == EntryKind.Group ? (opened == row.Id ? null : row.Id) : row.ParentId;
                DrawMenu();
            };
            if (focused) button.Loaded += (_, _) =>
            {
                if (FocusManager.GetFocusedElement(Root.XamlRoot) is not TextBox { Text.Length: > 0 })
                    button.Focus(FocusState.Programmatic);
            };
            if (native is { Submenu: true, Enabled: true })
            {
                AutomationProperties.SetHelpText(button, T("NativeSubmenu"));
                button.DoubleTapped += (_, e) => { e.Handled = true; EnterSubmenu(row); };
                button.KeyDown += (_, e) =>
                {
                    if (e.Key != VirtualKey.Right) return;
                    e.Handled = true;
                    EnterSubmenu(row);
                };
            }
            else if (live || row.Can(Capability.Rename))
                button.DoubleTapped += (_, e) => { e.Handled = true; EditDialog(row, false); };
            if (draggable)
            {
                BindSource(button, row);
                if (!hiddenGroups.Contains(row.ParentId)) BindDrop(button, row);
            }
            else if (PopupAnchor(row) || selectionMenu != null) BindDrop(button, row, true);
            panel.Children.Add(button);
        }
        if (parent is { Hidden: false }) BindDrop(panel, parent);
        if (parent == null && opened != null && rows.Any(x => x.ParentId.Length > 0))
        {
            var drop = Text(T("Drop"), 13, false, tone);
            drop.Margin = new(12);
            BindDrop(drop, null);
            panel.Children.Add(drop);
        }
        var scroll = Scroll(panel);
        MenuSkin.ReserveScrollBar(scroll);
        if (parent == null)
        {
            mainScroll = scroll;
            var scope = ReadScope;
            double offset = verticalOffset;
            scroll.Loaded += (_, _) =>
            {
                if (offset > 0 && mainScroll == scroll)
                    scroll.ChangeView(null, Math.Min(offset, scroll.ScrollableHeight), null, true);
            };
            scroll.ViewChanged += (_, _) =>
            {
                if (mainScroll != scroll) return;
                verticalOffset = scroll.VerticalOffset;
                if (filter.Length == 0) navigation.RememberOffset(scope, verticalOffset);
            };
        }
        var frame = Card(scroll, ShadowMenu ? skin.Padding : 7);
        frame.VerticalAlignment = VerticalAlignment.Center;
        frame.MaxWidth = parent != null || !string.IsNullOrEmpty(opened) ? narrow ? 294 : 300 : narrow ? 315 : 387;
        if (ShadowMenu)
        {
            if (!preset) frame.MaxWidth = skin.MaxWidth;
            frame.MaxHeight = skin.MaxHeight;
            skin.FitEndRows(panel);
            skin.ApplyFrame(frame, true, contrast, preview: true);
        }
        else frame.Background = Themed("FCFDFE", "242424", 249);
        frame.Shadow = new ThemeShadow();
        frame.Translation = new(0, 0, 22);
        return frame;
    }

    // Use in-window pointer capture rather than exporting a system drag payload.
    // The button still handles normal clicks, focus and keyboard activation.
    private sealed record DropTarget(FrameworkElement Element, MenuEntry? Row, Thickness Idle, bool LiveOnly);
    private readonly List<DropTarget> dropTargets = [];
    private DropTarget? hoverTarget;
    private Button? dragSource;
    private Point pressPoint;
    private Point dragPoint;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? edgeScroll;
    private int edgeDirection;
    private uint pointer;
    private bool dragging;
    private TextBlock? dragHint;
    private FrameworkElement? liveGroupDrop;
    private FrameworkElement? previewTip;
    private string defaultHint = "";

    private void BindDrop(FrameworkElement element, MenuEntry? row, bool liveOnly = false) =>
        dropTargets.Add(new(element, row, element is Button b ? b.BorderThickness : default, liveOnly));

    private void ResetDrag()
    {
        StopEdgeScroll();
        if (liveGroupDrop != null) liveGroupDrop.Visibility = Visibility.Collapsed;
        if (previewTip != null) previewTip.Visibility = Visibility.Visible;
        if (hoverTarget?.Element is Button target) target.BorderThickness = hoverTarget.Idle;
        if (dragSource != null) dragSource.Opacity = 1;
        if (dragHint != null) dragHint.Text = defaultHint;
        hoverTarget = null;
        dragSource = null;
        dragging = false;
    }

    private void StopEdgeScroll()
    {
        edgeScroll?.Stop();
        edgeScroll = null;
        edgeDirection = 0;
    }

    // A short dwell lets users drop on the first/last visible row without
    // moving it. Longer drags can reach commands outside the viewport.
    private void ScrollAtEdge(ScrollViewer scroll, Point point, Action refresh)
    {
        int direction = point.X < 0 || point.X >= scroll.ActualWidth ? 0 :
            point.Y is >= 0 and < 22 && scroll.VerticalOffset > 0 ? -1 :
            point.Y >= scroll.ActualHeight - 22 && point.Y < scroll.ActualHeight &&
                scroll.VerticalOffset < scroll.ScrollableHeight ? 1 : 0;
        if (edgeDirection == direction) return;
        StopEdgeScroll();
        if (direction == 0) return;
        edgeDirection = direction;
        var timer = edgeScroll = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(320);
        timer.Tick += (_, _) =>
        {
            if (timer != edgeScroll) return;
            if (!dragging || mainScroll != scroll || !scroll.IsLoaded ||
                (direction < 0 ? scroll.VerticalOffset <= 0 : scroll.VerticalOffset >= scroll.ScrollableHeight))
            {
                StopEdgeScroll();
                return;
            }
            timer.Interval = TimeSpan.FromMilliseconds(65);
            scroll.ChangeView(null, Math.Clamp(scroll.VerticalOffset + direction * 16, 0, scroll.ScrollableHeight), null, true);
            DispatcherQueue.TryEnqueue(() => { if (timer == edgeScroll) refresh(); });
        };
        timer.Start();
    }

    private void BindSource(Button source, MenuEntry item)
    {
        bool orderable = NativeOrderSource(item);
        source.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            var point = e.GetCurrentPoint(Root);
            if (busy || !point.Properties.IsLeftButtonPressed) return;
            ResetDrag();
            pointer = e.Pointer.PointerId;
            dragSource = source;
            pressPoint = point.Position;
        }), true);

        void Process(PointerRoutedEventArgs e, bool release)
        {
            if (dragSource != source || e.Pointer.PointerId != pointer) return;
            var pos = e.GetCurrentPoint(Root);
            if (!release && !pos.Properties.IsLeftButtonPressed) { ResetDrag(); return; }
            if (!dragging && Math.Abs(pos.Position.X - pressPoint.X) < 5 && Math.Abs(pos.Position.Y - pressPoint.Y) < 5)
            {
                if (release) ResetDrag();
                return;
            }
            dragging = true;
            dragPoint = pos.Position;
            if (!release && orderable && mainScroll is { ScrollableHeight: > 0 } scroll)
                ScrollAtEdge(scroll, e.GetCurrentPoint(scroll).Position, () => UpdateDrop(null, false));
            else StopEdgeScroll();
            UpdateDrop(e, release);
        }

        void UpdateDrop(PointerRoutedEventArgs? e, bool release)
        {
            // A scroll tick has no new pointer event. Recompute the target
            // from the last point on the root instead of retaining event args.
            Point RelativeTo(FrameworkElement element) => e != null ? e.GetCurrentPoint(element).Position :
                Root.TransformToVisual(element).TransformPoint(dragPoint);
            bool live = ClassicPopupRule.Supports(item);
            if (live && liveGroupDrop != null)
            {
                if (previewTip != null) previewTip.Visibility = Visibility.Collapsed;
                liveGroupDrop.Visibility = Visibility.Visible;
            }
            source.Opacity = .52;
            if (hoverTarget?.Element is Button old) old.BorderThickness = hoverTarget.Idle;
            hoverTarget = null;
            if (dragHint != null) dragHint.Text = defaultHint;

            // Rows are registered before their containing group panel. The
            // first visible hit is the most specific valid drop position.
            bool inside = false, below = false, nativeOrder = false;
            string? rejected = null;
            foreach (var target in dropTargets)
            {
                var element = target.Element;
                if (live ? element != liveGroupDrop && (target.Row == null || !PopupAnchor(target.Row))
                    : element == liveGroupDrop || !orderable && (target.LiveOnly ||
                        target.Row is { } candidate && ClassicPopupRule.Supports(candidate))) continue;
                if (!element.IsLoaded || !element.IsHitTestVisible) continue;
                var point = RelativeTo(element);
                if (point.X < 0 || point.Y < 0 || point.X >= element.ActualWidth || point.Y >= element.ActualHeight) continue;
                if (element is Button or TextBlock && element.Parent is StackPanel parent &&
                    parent.Parent is FrameworkElement viewport)
                {
                    double y = RelativeTo(viewport).Y;
                    if (y < 0 || y >= viewport.ActualHeight) continue;
                }
                var row = target.Row;
                if (row != null && row.Id != item.Id && !live && !item.IsCustom &&
                    (orderable && !row.IsCustom || item.Kind is EntryKind.Packaged or EntryKind.Native ||
                        row.Kind == EntryKind.Packaged || selectionMenu?.LeafIds.ContainsKey(row.Id) == true))
                {
                    if (!orderable || !NativeOrderTarget(row)) rejected = "OrderUnsupported";
                    else if (!UniqueTitle(item) || !UniqueTitle(row)) rejected = "OrderAmbiguous";
                    if (rejected != null)
                    {
                        if (dragHint != null) dragHint.Text = T(rejected);
                        break;
                    }
                    nativeOrder = true;
                }
                if (live && element == liveGroupDrop)
                {
                    hoverTarget = target;
                    break;
                }
                if (row?.Id == item.Id || (item.IsCustom ? row?.IsCustom == false : row == null) ||
                    item.Kind == EntryKind.Group && (row?.ParentId.Length > 0 || element is StackPanel)) break;
                double fraction = point.Y / Math.Max(1, element.ActualHeight);
                inside = !live && row is { Kind: EntryKind.Group, Hidden: false } && item.Kind != EntryKind.Group &&
                    (element is StackPanel || fraction is > .22 and < .78);
                if (!live && !item.IsCustom && row?.IsCustom == true && !ClassicMenus.SingleLocation(item) && !inside &&
                    row.ParentId.Length == 0) break;
                below = fraction > .5;
                hoverTarget = target;
                if (element is Button button) button.BorderThickness = inside ? new Thickness(2) :
                    below ? new Thickness(0, 0, 0, 3) : new Thickness(0, 3, 0, 0);
                if (dragHint != null) dragHint.Text = T(inside ? "MoveInto" : below ? "MoveAfter" : "MoveBefore") +
                    "  ·  " + (row == null ? T("TopLevel") : PopupTitle(row));
                break;
            }
            if (!release) return;
            var drop = hoverTarget;
            int revision = generation;
            // Finish Button input handling before replacing the visual tree.
            DispatcherQueue.TryEnqueue(() =>
            {
                if (source != dragSource || generation != revision) return;
                ResetDrag();
                if (rejected != null) { Alert(T(rejected), true); return; }
                if (drop == null) return;
                var row = drop.Row;
                if (nativeOrder && row != null)
                {
                    PlaceCommand(item, row, below);
                    return;
                }
                if (live)
                {
                    var rule = PopupRule(item) ?? new ClassicPopupRule(item.Id);
                    if (drop.Element == liveGroupDrop) EditPopup(item, rule, true);
                    else if (row != null) EditPopup(item, rule with { Anchor = PopupAnchorTitle(row), After = below });
                    return;
                }
                string parentId = inside ? row!.Id : row?.ParentId ?? "";
                string? anchor = inside ? null : row?.Id;
                if (!item.IsCustom)
                {
                    if (row is { IsCustom: false }) Organize(below ? new[] { row, item } : new[] { item, row });
                    else Organize(new[] { item }, parentId, anchor, below);
                    return;
                }
                selected = item.Id;
                opened = parentId;
                CommitEdit(() => editor.Move(item, parentId, anchor, below));
            });
        }
        source.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, e) => Process(e, false)), true);
        source.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) => Process(e, true)), true);
        source.PointerCaptureLost += (_, _) => { if (dragSource == source) StopEdgeScroll(); };
        source.PointerCanceled += (_, _) => { if (dragSource == source) ResetDrag(); };
    }
}
