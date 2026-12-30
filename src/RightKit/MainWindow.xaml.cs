using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RightKit.Core;
using Windows.Graphics;
using Windows.System;
using static Microsoft.UI.Xaml.HorizontalAlignment;

namespace RightKit;

public sealed partial class MainWindow : Window
{
    private readonly TransactionStore store;
    private readonly Editor editor;
    private readonly MenuInventory inventory = new();
    private readonly ClassicPopupSession classicPopups = new();
    private CancellationTokenSource? pageRead;
    private readonly Preferences prefs;
    private Language lang;
    private string T(string key) => lang[key];
    private string screen = "Editor";
    private string reviewReturn = "Editor";
    private readonly EditorNavigation navigation = new();
    private Scene scene => navigation.Current;
    private Surface surface => navigation.Source;
    private string extension => navigation.Extension;
    private string? selected, opened;
    private string filter = "";
    private bool showHidden, compact, narrow, closing, busy;
    private int generation;
    private IReadOnlyList<MenuEntry> rows = [];
    private IReadOnlyList<DetectedTool> tools = [];
    private DetectedTool? huorong;
    private IReadOnlyList<MenuEntry>? displayedInventory;
    private bool recheckOnReturn;
    private int activation;
    private Scope RootScope => new(scene, surface, scene == Scene.Extension ? extension : "");
    private Scope CurrentScope => InBranch ? RootScope with { Branch = trail[^1].Id } : RootScope;
    private bool FileScene => navigation.FileScene;
    private string SceneTitle => FileScene ? "Files" : scene.ToString();
    private static string[] Palette => MenuSkin.Palette;

    internal MainWindow(TransactionStore store, Preferences prefs)
    {
        this.store = store;
        this.prefs = prefs;
        lang = new(prefs.Language);
        store.Recover();
        editor = new(store);
        if (prefs.MenuEnabled && prefs.Provider == MenuProvider.Layout && prefs.DefaultDirect)
            navigation.Open(Scene.Folder, Surface.RightKit);
        InitializeComponent();
        if (!classicPopups.Configure(editor.Applied.ClassicPopups)) Alert(T("LiveError"), true);
        Root.Language = lang.Culture.Name;
        Workspace.CornerRadius = new(PanelCorners.TopLeft, 0, 0, 0);
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleArea);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "RightKit.ico"));
        AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        InitializeTheme();
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96d;
        int width = Math.Min(area.Width - 36, (int)(1440 * dpi));
        int height = Math.Min(area.Height - 32, (int)(910 * dpi));
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = Math.Min(width, (int)(845 * dpi));
            p.PreferredMinimumHeight = Math.Min(height, (int)(560 * dpi));
        }
        Root.Loaded += (_, _) => { Navigate(screen); Detect(); };
        Activated += (_, args) =>
        {
            activation++;
            if (args.WindowActivationState == WindowActivationState.Deactivated)
            {
                recheckOnReturn = !closing && !busy && huorong != null;
                return;
            }
            if (recheckOnReturn)
            {
                recheckOnReturn = false;
                CheckMenuChanges(activation);
            }
            if (!closing) RefreshPopupStatus();
            // Windows may change the startup permission while Settings is open.
            if (Root.IsLoaded && !closing && !busy && screen == "Settings" && ReadLoginStatus() != displayedLogin)
                Navigate("Settings");
        };
        Closed += (_, _) =>
        {
            closing = true;
            CancelRead();
            classicPopups.Dispose();
            StopDirect();
            tray?.Dispose();
            tray = null;
        };
        Root.SizeChanged += (_, _) => { if (Root.IsLoaded && Resize()) Navigate(screen); };
        AppWindow.Closing += (_, args) =>
        {
            if (closing) return;
            if (busy) { args.Cancel = true; return; }
            if (prefs.MinimizeToTray)
            {
                args.Cancel = true;
                if (EnsureTray()) HideManager();
                else DispatcherQueue.TryEnqueue(TrayUnavailable);
                return;
            }
            if (!editor.Dirty) return;
            args.Cancel = true;
            DispatcherQueue.TryEnqueue(() => ExitManager());
        };
        Shortcut(VirtualKey.Z, true, () =>
        {
            if (!editor.Dirty) return;
            editor.Undo();
            Navigate(screen == "Review" && !editor.Dirty ? reviewReturn : screen);
        });
        Shortcut(VirtualKey.Y, true, RedoEdit);
        Shortcut(VirtualKey.F5, false, Refresh);
        Shortcut(VirtualKey.F, true, () => Navigate("FindMenus"));
        Shortcut(VirtualKey.O, true, () => PickTarget(screen == "FindMenus"));
        Shortcut(VirtualKey.Delete, false, () =>
        {
            if (screen == "Editor" && FindSelected() is { } entry &&
                (showHidden || !entry.Hidden) && filter.Length == 0) RemoveFromMenu(entry);
        });
        Shortcut(VirtualKey.F2, false, () =>
        {
            if (screen == "Editor" && FindSelected() is { } entry &&
                (entry.Can(Capability.Rename) || ClassicPopupRule.Supports(entry)))
                EditDialog(entry, false);
        });
        Shortcut(VirtualKey.Escape, false, () =>
        {
            if (screen == "Review") Navigate(reviewReturn);
            else if (screen == "Editor" && InBranch && opened == null) LeaveSubmenu();
            else if (screen == "Editor") { selected = opened = null; DrawMenu(); }
        });
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    private void Shortcut(VirtualKey key, bool ctrl, Action action)
    {
        var k = new KeyboardAccelerator { Key = key, Modifiers = ctrl ? VirtualKeyModifiers.Control : VirtualKeyModifiers.None };
        k.Invoked += (_, args) =>
        {
            if (busy || key is not (VirtualKey.F or VirtualKey.F5 or VirtualKey.O) &&
                FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox) return;
            args.Handled = true;
            action();
        };
        Root.KeyboardAccelerators.Add(k);
    }

    private const double ExpandedWidth = 1130;

    private bool Resize()
    {
        bool was = compact, old = narrow;
        compact = Root.ActualWidth < ExpandedWidth || Root.ActualHeight < 675;
        narrow = Root.ActualWidth < 1030;
        // Fit all locations above the pinned tools at the minimum window
        // height. Keep each button's hit area and the scroll fallback intact.
        Nav.Spacing = Utilities.Spacing = Root.ActualHeight < (compact ? 600 : 730) ? 2 : 4;
        return was != compact || old != narrow;
    }

    private async void Detect()
    {
        try
        {
            var detected = await Task.Run(Compatibility.Detect);
            huorong = detected.FirstOrDefault(t => t.Name == "Huorong");
            tools = detected.Where(t => t.Name != "Huorong").ToArray();
            if (screen is "Settings" or "Appearance") Navigate(screen);
            else if (screen is "Editor" or "FindMenus") Footer();
        }
        catch (Exception e) { Fail(e); }
    }

    private void InvalidateMenuViews()
    {
        selectionSample = null;
        snapshot = null;
        branchPreviews.Clear();
        inventory.Invalidate();
    }

    // Recheck on return to the manager, never on the Explorer popup path.
    // Compare the raw inventory, not a preview overlaid with pending edits.
    private async void CheckMenuChanges(int revision)
    {
        if (closing || busy || !Root.IsLoaded) return;
        var token = pageRead?.Token ?? default;
        try
        {
            await Task.Delay(250, token);
            if (closing || busy || revision != activation || dragSource != null || token.IsCancellationRequested) return;
            inventory.Invalidate();
            if (displayedInventory is not { } previous || screen is not ("Editor" or "FindMenus")) return;
            IReadOnlyList<MenuEntry> current;
            if (screen == "FindMenus")
            {
                var result = await MenuSearch.ReadAsync(inventory, navigation.ShellExtension, token);
                if (result.Unavailable.Count > 0) return;
                current = result.Entries;
            }
            else current = await ReadEditorInventory(ReadScope, token);
            if (closing || busy || revision != activation || dragSource != null || token.IsCancellationRequested ||
                !ReferenceEquals(previous, displayedInventory) || MenuInventory.SameEntries(previous, current)) return;
            selectionSample = null;
            Navigate(screen);
            if (editor.Dirty) Alert(T("ExternalDraft"), true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!closing && !token.IsCancellationRequested) Fail(ex); }
    }

    private void Refresh()
    {
        InvalidateMenuViews();
        Notice.IsOpen = false;
        if (!editor.Dirty) Attempt(editor.Reload);
        classicPopups.Configure(editor.Applied.ClassicPopups, refresh: true);
        Navigate(screen);
        Detect();
    }

    private CancellationToken BeginRead()
    {
        CancelRead();
        pageRead = new();
        return pageRead.Token;
    }

    private void CancelRead()
    {
        pageRead?.Cancel();
        pageRead?.Dispose();
        pageRead = null;
    }

    private void Navigate(string next)
    {
        displayedInventory = null;
        if (!prefs.MenuEnabled && next == "Appearance") next = "Settings";
        if (next == "Review" && screen != "Review") reviewReturn = screen;
        if (resultDraft != null && !ReferenceEquals(resultDraft, editor.Current))
        {
            Notice.IsOpen = false;
            resultDraft = null;
        }
        CancelRead();
        ResetDrag();
        dropTargets.Clear();
        dragHint = null;
        mainScroll = null;
        optionsOffset = 0;
        if (next == screen && optionsViewer is { VerticalOffset: > 0 } viewer)
        {
            // Translated hints can reflow. Preserve the bottom edge when the
            // user is there, otherwise restore the previous absolute position.
            optionsOffset = viewer.ScrollableHeight - viewer.VerticalOffset < 1
                ? double.PositiveInfinity : viewer.VerticalOffset;
        }
        optionsViewer = null;
        screen = next;
        generation++;
        observationLabel = observationAdvice = null;
        menuHost = null;
        Resize();
        Sidebar();
        PageTitle.Children.Clear();
        Body.Children.Clear();
        Bottom.Children.Clear();
        Bottom.Visibility = Visibility.Collapsed;
        var name = screen == "Editor" ? SceneTitle : next;
        bool settingsPage = screen == "Settings" || screen == "Appearance" && prefs.Provider != MenuProvider.Layout;
        PageTitle.MaxWidth = Body.MaxWidth = Notice.MaxWidth = settingsPage ? SettingsMaxWidth : double.PositiveInfinity;
        var heading = Text(T(name), narrow ? 24 : 28, true);
        if (next == "Editor" && scene is not (Scene.Extension or Scene.OpenWith))
        {
            var header = Stack(true, 12);
            header.HorizontalAlignment = Left;
            header.Children.Add(heading);
            var locate = Btn("LocateTarget", () => PickTarget(), "\uE8B7", small: compact);
            Describe(locate, $"{T("LocateTarget")}  (Ctrl+O)\n{T("TargetDrop")}");
            header.Children.Add(locate);
            PageTitle.Children.Add(header);
        }
        else PageTitle.Children.Add(heading);
        switch (next)
        {
            case "Editor": LoadEditor(); break;
            case "FindMenus": FindMenus(); break;
            case "Settings": Settings(); break;
            case "Appearance": AppearancePage(); break;
            case "Review": Review(); break;
            case "History": Attempt(History); break;
        }
    }

    private readonly Dictionary<string, Action<bool>> sidebarSelection = [];
    private (bool Compact, string Language, bool MenuEnabled)? sidebarLayout;
    private string? activeLink;

    private void Sidebar()
    {
        // Keep the focused button and the ScrollViewer's content alive while
        // changing pages. Only the compact layout and translated labels vary.
        if (sidebarLayout != (compact, lang.Code, prefs.MenuEnabled))
        {
            BuildSidebar();
            sidebarLayout = (compact, lang.Code, prefs.MenuEnabled);
            activeLink = null;
        }
        var page = screen == "Review" ? reviewReturn : screen;
        var key = page == "Editor" ? SceneTitle : page;
        if (activeLink == key) return;
        if (activeLink != null) sidebarSelection[activeLink](false);
        sidebarSelection[key](true);
        activeLink = key;
    }

    private void OpenSidebarItem(string name, Scene? target)
    {
        if (target is Scene requested)
        {
            if (navigation.SelectSidebar(requested)) ResetSelection();
            else if (screen == "Editor") return;
        }
        else if (screen == name) return;

        Notice.IsOpen = false;
        Navigate(target.HasValue ? "Editor" : name);
    }

    private void BuildSidebar()
    {
        sidebarSelection.Clear();
        Nav.Children.Clear();
        Utilities.Children.Clear();
        void Label(string key)
        {
            if (compact) return;
            var label = Text(T(key), 12, true, Muted);
            label.Margin = new(12, 12, 0, 4);
            Nav.Children.Add(label);
        }
        void Link(string name, string glyph, Scene? target = null)
        {
            var icon = Icon(glyph, 16);
            var label = compact ? null : Text(T(name));
            var content = Stack(true, 12);
            content.Children.Add(icon);
            if (label != null) content.Children.Add(label);
            var btn = new RightKitButton
            {
                Content = content, Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
                BorderThickness = new(0), HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = ControlCorners,
                HorizontalContentAlignment = compact ? Center : Left, MinHeight = compact ? 32 : 36,
                Padding = compact ? new(4) : new(12, 4, 4, 4)
            };
            btn.Click += (_, _) => OpenSidebarItem(name, target);
            AutomationProperties.SetAutomationId(btn, "Sidebar." + name);
            AutomationProperties.SetName(btn, T(name));
            if (compact)
            {
                ToolTipService.SetPlacement(btn, PlacementMode.Right);
                ToolTipService.SetToolTip(btn, T(name));
            }

            // The selection is behind the native, translucent hover/press layer.
            var marker = new Border
            {
                Background = Teal, Width = 3, Height = 20, CornerRadius = new(2),
                HorizontalAlignment = Left, IsHitTestVisible = false, Visibility = Visibility.Collapsed
            };
            var holder = new Grid { CornerRadius = ControlCorners, Children = { btn, marker } };
            sidebarSelection.Add(name, active =>
            {
                holder.Background = active ? Themed("D0E6E5", "203E3C") : null;
                marker.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                icon.Foreground = active ? Teal : Ink;
                if (label != null)
                {
                    label.Foreground = icon.Foreground;
                    label.FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
                }
                AutomationProperties.SetItemStatus(btn, active ? T("Selected") : "");
                if (active && btn.IsLoaded) btn.StartBringIntoView();
            });
            (target.HasValue || name == "FindMenus" ? Nav : Utilities).Children.Add(holder);
        }
        Link("FindMenus", "\uE721");
        Label("Scenes");
        Link("Desktop", "\uE7F4", Scene.Desktop);
        Link("Background", "\uE838", Scene.Background);
        Link("Folder", "\uE8B7", Scene.Folder);
        Link("Files", "\uE8A5", Scene.File);
        Link("Drive", "\uEDA2", Scene.Drive);
        Link("Computer", "\uE770", Scene.Computer);
        Link("RecycleBin", "\uE74D", Scene.RecycleBin);
        Nav.Children.Add(Rule(2));
        Label("Submenus");
        Link("New", "\uE710", Scene.New);
        Link("SendTo", "\uE724", Scene.SendTo);
        Link("OpenWith", "\uE8A7", Scene.OpenWith);
        Utilities.Children.Add(Rule(2));
        if (prefs.MenuEnabled) Link("Appearance", "\uE790");
        Link("History", "\uE81C");
        Link("Settings", "\uE713");
        // Reserve space for the icon, gutter and insets. Include the selected
        // font weight so switching pages never changes the rail width.
        NavWidth.Width = new(compact ? 65 : Math.Clamp(
            Math.Ceiling(sidebarSelection.Keys.Max(key => LabelWidth(T(key), bold: true))) + 72, 202, 252));
    }

    private void ResetSelection() { trail.Clear(); ClearRowSelection(); }
    private void ClearRowSelection() { selected = opened = null; filter = ""; }

    private void Alert(string message, bool error = false)
    {
        resultDraft = null;
        Notice.Title = "";
        Notice.Severity = error ? InfoBarSeverity.Warning : InfoBarSeverity.Informational;
        Notice.Message = message;
        Notice.IsOpen = true;
    }

    private string ErrorMessage(Exception error) =>
        T(error is InvalidOperationException ? "Conflict" : error is ArgumentException ? "BadInput" : "Error");

    private void Fail(Exception error)
    {
        App.Log(error);
        Alert(ErrorMessage(error), true);
    }

    private bool Attempt(Action action)
    {
        try { action(); return true; }
        catch (Exception error) { Fail(error); return false; }
    }
}
