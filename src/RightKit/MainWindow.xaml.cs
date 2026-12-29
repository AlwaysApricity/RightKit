using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
    private CancellationTokenSource? pageRead;
    private readonly Preferences prefs;
    private Language lang;
    private string T(string key) => lang[key];
    private string screen = "Editor";
    private Scene scene = Scene.Folder;
    private Surface surface = Surface.Classic;
    private string extension = ".md";
    private string? selected, opened;
    private string filter = "";
    private bool showHidden, compact, narrow, closing, busy;
    private int generation;
    private IReadOnlyList<MenuEntry> rows = [];
    private IReadOnlyList<DetectedTool> tools = [];
    private Scope CurrentScope => new(scene, surface, scene == Scene.Extension ? extension : "");
    private bool Special => scene is Scene.New or Scene.OpenWith or Scene.SendTo;
    private bool FileScene => scene is Scene.File or Scene.Extension or Scene.Multi or Scene.Mixed;
    private static string[] Palette => MenuSkin.Palette;

    internal MainWindow(TransactionStore store, Preferences prefs)
    {
        this.store = store;
        this.prefs = prefs;
        lang = new(prefs.Language);
        store.Recover();
        editor = new(store);
        InitializeComponent();
        Workspace.CornerRadius = new(PanelCorners.TopLeft, 0, 0, 0);
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleArea);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "RightKit.ico"));
        AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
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
        Closed += (_, _) =>
        {
            closing = true;
            CancelRead();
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
        Shortcut(VirtualKey.Z, true, () => { if (editor.Dirty) { editor.Undo(); Navigate("Editor"); } });
        Shortcut(VirtualKey.Y, true, () => { editor.Redo(); Navigate("Editor"); });
        Shortcut(VirtualKey.F5, false, Refresh);
        Shortcut(VirtualKey.F, true, () => Navigate("FindMenus"));
        Shortcut(VirtualKey.Delete, false, () =>
        {
            if (screen == "Editor" && FindSelected() is { } entry &&
                (showHidden || !entry.Hidden) && filter.Length == 0) RemoveFromMenu(entry);
        });
        Shortcut(VirtualKey.F2, false, () =>
        {
            if (screen == "Editor" && FindSelected() is { } entry && entry.Can(Capability.Rename))
                EditDialog(entry, false);
        });
        Shortcut(VirtualKey.Escape, false, () =>
        {
            if (screen == "Review") Navigate("Editor");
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
            if (busy || key is not (VirtualKey.F or VirtualKey.F5) &&
                FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox) return;
            args.Handled = true;
            action();
        };
        Root.KeyboardAccelerators.Add(k);
    }

    private bool Resize()
    {
        bool was = compact, old = narrow;
        compact = Root.ActualWidth < 1130 || Root.ActualHeight < 675;
        narrow = Root.ActualWidth < 1030;
        NavWidth.Width = new(compact ? 65 : lang.Code == "en" ? 227 : 202);
        return was != compact || old != narrow;
    }

    private async void Detect()
    {
        try
        {
            tools = await Task.Run(Compatibility.Detect);
            if (screen is "Settings" or "Appearance") Navigate(screen);
            else if (screen is "Editor" or "FindMenus") Footer();
        }
        catch (Exception e) { Fail(e); }
    }

    private void Refresh()
    {
        inventory.Invalidate();
        Notice.IsOpen = false;
        if (!editor.Dirty) Attempt(editor.Reload);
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
        CancelRead();
        optionsOffset = next == screen ? optionsViewer?.VerticalOffset ?? 0 : 0;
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
        var name = screen == "Editor" ? FileScene ? "Files" : scene.ToString() : next;
        bool settingsPage = screen == "Settings" || screen == "Appearance" && prefs.Provider != MenuProvider.Layout;
        PageTitle.MaxWidth = Body.MaxWidth = Notice.MaxWidth = settingsPage ? SettingsMaxWidth : double.PositiveInfinity;
        PageTitle.Children.Add(Text(T(name), narrow ? 24 : 28, true));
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

    private void Sidebar()
    {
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
            bool active = target.HasValue
                ? (screen is "Editor" or "Review") && (target == scene || target == Scene.File && FileScene)
                : screen == name;
            var content = Stack(true, 12);
            content.Children.Add(Icon(glyph, 16, active ? Teal : Ink));
            if (!compact) content.Children.Add(Text(T(name), 14, active, active ? Teal : Ink));
            var btn = new Button
            {
                Content = content, Background = Brush(active ? "D0E6E5" : "000000", active ? (byte)255 : (byte)0),
                BorderThickness = new(0), HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = ControlCorners,
                HorizontalContentAlignment = compact ? Center : Left, MinHeight = compact ? 32 : 36,
                Padding = compact ? new(4) : new(12, 4, 4, 4)
            };
            btn.Click += (_, _) =>
            {
                Notice.IsOpen = false;
                if (target.HasValue)
                {
                    scene = target.Value;
                    if (Special) surface = Surface.Classic;
                    ResetSelection();
                    Navigate("Editor");
                }
                else Navigate(name);
            };
            Describe(btn, T(name));
            var holder = new Grid();
            holder.Children.Add(btn);
            if (active) holder.Children.Add(new Border
            {
                Background = Brush(Teal), Width = 3, Height = 20, CornerRadius = new(2),
                HorizontalAlignment = Left, IsHitTestVisible = false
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
        Nav.Children.Add(Rule());
        Label("Submenus");
        Link("New", "\uE710", Scene.New);
        Link("SendTo", "\uE724", Scene.SendTo);
        Link("OpenWith", "\uE8A7", Scene.OpenWith);
        Utilities.Children.Add(Rule());
        Link("Appearance", "\uE790");
        Link("History", "\uE81C");
        Link("Settings", "\uE713");
    }

    private void ResetSelection() { selected = opened = null; filter = ""; }

    private void Alert(string message, bool error = false)
    {
        Notice.Severity = error ? InfoBarSeverity.Warning : InfoBarSeverity.Informational;
        Notice.Message = message;
        Notice.IsOpen = true;
    }

    private void Fail(Exception error)
    {
        App.Log(error);
        Alert(T(error is InvalidOperationException ? "Conflict" : error is ArgumentException ? "BadInput" : "Error"), true);
    }

    private bool Attempt(Action action)
    {
        try { action(); return true; }
        catch (Exception error) { Fail(error); return false; }
    }
}
