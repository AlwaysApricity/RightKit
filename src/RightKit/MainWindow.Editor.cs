using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RightKit.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using static Microsoft.UI.Xaml.HorizontalAlignment;

namespace RightKit;

public sealed partial class MainWindow
{
    private Grid? menuHost;
    private ScrollViewer? mainScroll;
    private MenuEntry? dragged;
    private double verticalOffset;
    private Scope? lastScope;
    private bool CustomSupported => surface == Surface.RightKit ||
        (surface == Surface.Classic && ClassicMenus.SupportsCustom(scene));
    private bool ShadowMenu => surface == Surface.RightKit;
    private bool DarkMenu => ShadowMenu && (editor.Current.Layout.Style.Theme == 2 ||
        editor.Current.Layout.Style.Theme == 0 && Application.Current.RequestedTheme == ApplicationTheme.Dark);
    private MenuEntry? FindSelected() => rows.FirstOrDefault(i => i.Id == selected);

    private async void LoadEditor()
    {
        int id = generation;
        var target = CurrentScope;
        var ext = extension;
        if (target != lastScope) verticalOffset = 0;
        lastScope = target;
        rows = [];
        if (!Special)
        {
            var tabs = Stack(true, 3);
            foreach (Surface kind in Enum.GetValues<Surface>())
            {
                bool active = surface == kind;
                var b = new Button
                {
                    Content = Text(T(kind.ToString()), 14, active, active ? Teal : Muted),
                    Background = Brush("FFFFFF", active ? (byte)255 : (byte)0),
                    BorderThickness = new(0), CornerRadius = new(6), Padding = new(narrow ? 9 : 17, 6, narrow ? 9 : 17, 6)
                };
                b.Click += (_, _) =>
                {
                    surface = kind;
                    Notice.IsOpen = false;
                    ResetSelection();
                    Navigate("Editor");
                };
                tabs.Children.Add(b);
            }
            PageTitle.Children.Add(new Border { Background = Brush("E5ECEE"), Padding = new(3),
                Child = tabs, HorizontalAlignment = Right, CornerRadius = new(8) });
        }

        var shell = new Grid { RowSpacing = 13 };
        shell.RowDefinitions.Add(new() { Height = GridLength.Auto });
        shell.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        shell.Children.Add(Toolbar());
        var area = new Grid { CornerRadius = new(13) };
        Grid.SetRow(area, 1);
        area.Children.Add(new Landscape { Night = DarkMenu });
        menuHost = new Grid { Margin = new(narrow ? 12 : 22, 18, narrow ? 12 : 20, 18) };
        menuHost.Children.Add(new ProgressRing { IsActive = true, Width = 38, Height = 38 });
        area.Children.Add(menuHost);
        shell.Children.Add(area);
        Body.Children.Add(shell);
        Footer();

        try
        {
            var found = await Task.Run<IReadOnlyList<MenuEntry>>(() => target.Surface switch
            {
                Surface.Classic => ClassicMenus.Scan(target.Scene, ext),
                Surface.Modern => ModernMenus.Scan(target.Scene, target.Extension),
                _ => []
            });
            if (generation != id) return;
            rows = [.. editor.Current.Layout.Entries(target), .. found.Select(editor.Preview)];
            // Undo, discard or refresh may have removed the destination for the next new item.
            if (opened is { Length: > 0 } && !rows.Any(i => i.Id == opened && i.Kind == EntryKind.Group && !i.Hidden))
                opened = null;
            if (selected != null && FindSelected() == null) selected = null;
            DrawMenu();
        }
        catch (Exception ex) { if (generation == id) { DrawMenu(); Fail(ex); } }
    }

    private FrameworkElement Toolbar()
    {
        var left = Stack(true, 7);
        var right = Stack(true, 6);
        if (FileScene)
        {
            Scene[] scenes = [Scene.File, Scene.Extension, Scene.Multi, Scene.Mixed];
            left.Children.Add(Combo(scenes.Select(s => T(s.ToString())).ToArray(), Array.IndexOf(scenes, scene), i =>
            {
                scene = scenes[i];
                ResetSelection();
                Navigate("Editor");
            }));
        }
        if (scene is Scene.Extension or Scene.OpenWith)
        {
            var type = new TextBox { Width = 78, MaxLength = 42, Text = extension, PlaceholderText = ".md" };
            Describe(type, T("FileType"));
            void Accept()
            {
                var value = "." + type.Text.Trim().TrimStart('.').ToLowerInvariant();
                if (!System.Text.RegularExpressions.Regex.IsMatch(value, @"^\.[\p{L}\d_+-]+(\.[\p{L}\d_+-]+)*$"))
                { Alert(T("BadExtension"), true); return; }
                extension = value;
                ResetSelection();
                Navigate("Editor");
            }
            type.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) Accept(); };
            left.Children.Add(type);
            left.Children.Add(Btn("Reload", Accept, "\uE72A", small: true));
        }
        if (CustomSupported)
        {
            bool mini = narrow || FileScene || lang.Code == "en" && Root.ActualWidth < 1340;
            left.Children.Add(Btn("AddCommand", () => AddItem(EntryKind.Custom), "\uE710", small: mini));
            left.Children.Add(Btn("NewGroup", () => AddItem(EntryKind.Group), "\uE8F4", small: mini));
            left.Children.Add(Btn("Separator", () => AddItem(EntryKind.Separator), "\uE738", small: mini));
        }
        var search = new TextBox { Text = filter, PlaceholderText = T("Search"), Width = narrow ? 118 : 166, MaxLength = 120 };
        Describe(search, T("Search"));
        search.TextChanged += (_, _) => { filter = search.Text.Trim(); verticalOffset = 0; DrawMenu(); };
        right.Children.Add(search);
        right.Children.Add(Btn("Refresh", Refresh, "\uE72C", small: true));
        var hidden = new ToggleSwitch
        {
            IsOn = showHidden, Header = null, OnContent = "", OffContent = "", MinWidth = 45, Width = 46,
            VerticalAlignment = VerticalAlignment.Center
        };
        Describe(hidden, T("ShowHidden"));
        if (narrow || compact && FileScene || lang.Code == "en" && FileScene) right.Children.Add(Icon("\uE890"));
        else right.Children.Add(Text(T("ShowHidden"), 14, false, Muted));
        hidden.Toggled += (_, _) => { showHidden = hidden.IsOn; DrawMenu(); };
        right.Children.Add(hidden);
        return Row(left, right);
    }

    private void DrawMenu()
    {
        if (menuHost == null) return;
        menuHost.Children.Clear();
        menuHost.ColumnDefinitions.Clear();
        var selection = FindSelected();
        var left = new Grid();
        left.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        left.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var group = rows.FirstOrDefault(r => r.Id == opened && !r.Hidden);
        var visible = rows.Where(x => showHidden || !x.Hidden).Where(x =>
            filter.Length == 0 || x.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
            || x.Source.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
        var roots = visible.Where(x => x.ParentId == "" || filter.Length > 0).ToList();
        var area = new Grid { ColumnSpacing = 5, HorizontalAlignment = Center, VerticalAlignment = VerticalAlignment.Center,
                              MaxWidth = group != null ? 750 : 480 };
        area.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        if (roots.Count == 0)
        {
            var empty = Stack(false, 14);
            empty.Children.Add(Icon(ShadowMenu ? "\uE8F4" : "\uE721", 32, Teal));
            empty.Children.Add(Text(T(ShadowMenu && !rows.Any() ? "PrivateEmpty" : "NoItems"), 20, true, Ink, true));
            empty.Children.Add(Text(T(ShadowMenu ? "PrivateHint" : "NoItemsHint"), 15, false, Muted, true));
            if (CustomSupported) empty.Children.Add(Btn("AddCommand", () => AddItem(EntryKind.Custom), "\uE710", true));
            var card = Card(empty, 25);
            card.MaxWidth = 375;
            area.Children.Add(card);
        }
        else
        {
            bool drill = group != null && filter.Length == 0 && (narrow || compact && selection != null);
            if (!drill) area.Children.Add(MenuCard(roots, null));
            if (group != null && filter.Length == 0)
            {
                var other = MenuCard(visible.Where(x => x.ParentId == group.Id).ToList(), group);
                if (!drill)
                {
                    area.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
                    Grid.SetColumn(other, 1);
                }
                area.Children.Add(other);
            }
        }
        left.Children.Add(area);
        var info = Stack(true, 7);
        var hint = ShadowMenu
            ? scene is Scene.Computer or Scene.RecycleBin ? "OnlyPreview" :
              scene is Scene.Multi or Scene.Mixed ? "DropFiles" : "DragHint"
            : "Preview";
        info.Children.Add(Icon("\uE946", 14, "F5FEFF"));
        info.Children.Add(Text(T(hint) + "   ·   " + visible.Count, 13, false, "F5FEFF"));
        var tip = new Border { Background = Brush("133D50", 217), CornerRadius = new(6), Padding = new(12, 7, 12, 7),
            Child = info, HorizontalAlignment = Left, Margin = new(0, 12, 0, 0) };
        Grid.SetRow(tip, 1);
        ToolTipService.SetToolTip(tip, T(surface == Surface.Modern ? "NoItemsHint" : "CustomHint"));
        left.Children.Add(tip);
        menuHost.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        menuHost.Children.Add(left);
        if (selection != null)
        {
            menuHost.ColumnSpacing = compact ? 16 : 26;
            menuHost.ColumnDefinitions.Add(new() { Width = new(narrow ? 300 : 350) });
            var props = Inspector(selection);
            Grid.SetColumn(props, 1);
            menuHost.Children.Add(props);
        }
    }

    private FrameworkElement MenuCard(List<MenuEntry> list, MenuEntry? parent)
    {
        var panel = Stack(false, 1);
        var style = editor.Current.Layout.Style;
        bool dark = DarkMenu;
        string tone = dark ? "F4FAFF" : Ink;
        if (parent != null)
        {
            var back = Btn("TopLevel", () => { opened = selected = null; DrawMenu(); }, "\uE72B", small: true);
            panel.Children.Add(Row(Text(parent.Name, 15, true, tone), back));
            panel.Children.Add(Rule());
            if (list.Count == 0)
            {
                var empty = Text(T("EmptyGroup"), 14, false, tone, true);
                empty.Margin = new(10, 15, 10, 15);
                panel.Children.Add(empty);
            }
        }
        foreach (var row in list)
        {
            bool focused = row.Id == selected;
            var content = new Grid { ColumnSpacing = 12 };
            content.ColumnDefinitions.Add(new() { Width = new(20) });
            content.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            var title = row.Kind == EntryKind.Separator ? T("Separator") : row.Name;
            if (row.Kind == EntryKind.Separator)
            {
                var line = Rule();
                Grid.SetColumn(line, 1);
                content.Children.Add(line);
            }
            else
            {
                content.Children.Add(ShellIcon.Create(row));
                var label = Text(title, 15, focused, focused ? dark ? "FFFFFF" : Teal : tone);
                Grid.SetColumn(label, 1);
                content.Children.Add(label);
            }
            string suffix = row.Hidden ? "\uED1A" : row.Kind == EntryKind.Group ? "\uE76C" :
                row.IsCustom ? "\uE700" : row.Caps == Capability.None ? "\uE72E" : row.Can(Capability.Block) ? "\uE71B" : "";
            if (suffix != "")
            {
                var symbol = Icon(suffix, 13, dark ? "CFDBE6" : Muted);
                Grid.SetColumn(symbol, 2);
                content.Children.Add(symbol);
            }
            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = content,
                BorderThickness = new(focused ? 3 : 0, 0, 0, 0),
                BorderBrush = Brush(ShadowMenu ? Palette[Math.Clamp(style.Color, 0, Palette.Length - 1)] : Teal),
                Padding = new(focused ? 9 : 12, 0, 12, 0), CornerRadius = new(5),
                Height = row.Kind == EntryKind.Separator ? 21 : ShadowMenu ? 31 + style.Gap : 38,
                Background = Brush(focused ? dark ? "305A75" : "D4EDE9" : row.Id == opened ? "E5EBEE" : "000000",
                    focused || opened == row.Id ? (byte)255 : (byte)0),
                Opacity = row.Hidden ? 0.61 : 1
            };
            Describe(button, title + (row.Hidden ? " · " + T("Hidden") : ""));
            button.Click += (_, _) =>
            {
                if (focused && row.Kind != EntryKind.Group && row.Can(Capability.Rename))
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
            if (row.Can(Capability.Rename))
                button.DoubleTapped += (_, e) => { e.Handled = true; EditDialog(row, false); };
            if (row.IsCustom || row.Kind == EntryKind.Static && row.Can(Capability.Hide) &&
                rows.Any(r => r.Kind == EntryKind.Group) && ClassicMenus.TryCopyCommand(row, out _))
            {
                button.CanDrag = true;
                button.DragStarting += (_, e) =>
                {
                    dragged = row;
                    e.Data.RequestedOperation = row.IsCustom ? DataPackageOperation.Move : DataPackageOperation.Copy;
                    e.Data.SetText(row.Id);
                };
                button.DropCompleted += (_, _) => dragged = null;
                if (row.IsCustom) BindDrop(button, row);
            }
            panel.Children.Add(button);
        }
        if (parent != null) BindDrop(panel, parent);
        if (parent == null && opened != null && rows.Any(x => x.ParentId.Length > 0))
        {
            var drop = Text(T("Drop"), 13, false, tone);
            drop.Margin = new(12);
            BindDrop(drop, null);
            panel.Children.Add(drop);
        }
        var scroll = Scroll(panel);
        if (parent == null)
        {
            mainScroll = scroll;
            double offset = verticalOffset;
            scroll.Loaded += (_, _) => { if (offset > 0) scroll.ChangeView(null, offset, null, true); };
            scroll.ViewChanged += (_, _) => { if (mainScroll == scroll) verticalOffset = scroll.VerticalOffset; };
        }
        var frame = Card(scroll, 7);
        frame.VerticalAlignment = VerticalAlignment.Center;
        frame.Width = parent != null || opened != null && opened != "" ? narrow ? 294 : 300 : narrow ? 315 : 387;
        frame.CornerRadius = new(ShadowMenu ? style.Radius : 10);
        frame.Background = Brush(dark ? "172437" : "FCFDFE",
            ShadowMenu ? (byte)Math.Clamp(255 - style.Transparency * 2.55, 128, 255) : (byte)249);
        if (dark) frame.RequestedTheme = ElementTheme.Dark;
        frame.Shadow = new ThemeShadow();
        frame.Translation = new(0, 0, 22);
        return frame;
    }

    private void BindDrop(FrameworkElement el, MenuEntry? target)
    {
        el.AllowDrop = true;
        bool Valid() => dragged is { } item && target?.Id != item.Id &&
            (item.IsCustom || target is { Kind: EntryKind.Group, Hidden: false }) &&
            !(item.Kind == EntryKind.Group && (target?.Kind == EntryKind.Group || target?.ParentId.Length > 0));
        el.DragOver += (_, args) =>
        {
            args.Handled = true;
            bool copy = dragged?.IsCustom == false;
            args.AcceptedOperation = !Valid() ? DataPackageOperation.None : copy ? DataPackageOperation.Copy : DataPackageOperation.Move;
            if (Valid()) args.DragUIOverride.Caption = T(copy ? "CopyClassic" : "Move") + "  ·  " + (target?.Name ?? T("TopLevel"));
        };
        el.Drop += (_, args) =>
        {
            args.Handled = true;
            if (!Valid() || dragged is not { } item) return;
            dragged = null;
            var parent = target?.Kind == EntryKind.Group ? target.Id : target?.ParentId ?? "";
            if (!item.IsCustom)
            {
                if (ClassicMenus.TryCopyCommand(item, out var copy))
                    DispatcherQueue.TryEnqueue(() => EditDialog(copy with { ParentId = parent }, true, item));
                return;
            }
            var before = target?.Kind == EntryKind.Group ? null : target?.Id;
            bool below = args.GetPosition(el).Y > el.ActualHeight / 2;
            selected = item.Id;
            opened = parent;
            CommitEdit(() => editor.Move(item, parent, before, below));
        };
    }
}
