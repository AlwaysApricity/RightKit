using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RightKit.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.System;
using Windows.UI.ViewManagement;
using Launcher = RightKit.Core.Launcher;
using Layout = RightKit.Core.Layout;

namespace RightKit;

/// <summary>
/// Standalone window for the optional Explorer verb and the editor's direct mode.
/// Read the published layout once and run only an explicit selection.
/// </summary>
internal sealed class PopupWindow : Window
{
    private readonly MenuSkin _skin;
    private readonly Language _language;
    private readonly string[] _paths;
    private readonly MenuEntry[] _items;
    private readonly List<(Button Button, MenuEntry? Item)> _actions = [];
    private readonly StackPanel _list = new();
    private readonly ScrollViewer _scroll = new() { IsTabStop = false };
    private readonly Border _frame = new();
    private readonly bool _highContrast = new AccessibilitySettings().HighContrast;
    private readonly nint _hwnd;
    private readonly PointInt32 _anchor;
    private readonly SolidColorBrush _hover;
    private PointInt32? _keyboardCursor;
    private readonly RectInt32 _workArea;
    private MenuEntry? _group;
    private bool _active;
    private bool _closing;
    private bool _launching;
    private readonly Action? _edit;
    private readonly Scene _scene;

    public PopupWindow(Layout layout, Language language, Scene scene, string[] paths,
        PointInt32? anchor = null, Action? edit = null)
    {
        _edit = edit;
        _scene = scene;
        _frame.Language = language.Culture.Name;
        var style = layout.Style;
        _language = language;
        _paths = [.. paths];
        _items = SelectItems(layout, scene, _paths);
        Title = language["RightKit"] + " · " + language[scene.ToString()];
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        GetCursorPos(out var origin);
        _anchor = anchor ?? origin;
        _workArea = DisplayArea.GetFromPoint(_anchor, DisplayAreaFallback.Primary).WorkArea;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsAlwaysOnTop = true;
        }
        AppWindow.IsShownInSwitchers = false;
        // Enter the cursor's monitor before asking Windows for this HWND's DPI.
        AppWindow.Move(new PointInt32(_workArea.X, _workArea.Y));
        bool dark = style.Theme switch
        {
            1 => false,
            2 => true,
            _ => Application.Current.RequestedTheme == ApplicationTheme.Dark
        };
        _skin = new MenuSkin(style, dark);
        _hover = _skin.Highlight();
        bool acrylic = !_highContrast && _skin.FillAlpha < 255 &&
            Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported();
        if (acrylic) SystemBackdrop = new DesktopAcrylicBackdrop();
        _skin.ApplyFrame(_frame, acrylic, _highContrast);

        _scroll.HorizontalScrollMode = ScrollMode.Disabled;
        _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _scroll.Content = _list;
        MenuSkin.ReserveScrollBar(_scroll);
        _frame.Child = _scroll;
        _frame.PreviewKeyDown += OnKey;
        _frame.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => ResumeHover()), true);
        _frame.Loaded += (_, _) => { FitWindow(); FocusRow(0); };
        Content = _frame;
        ShowGroup(null);
        Activated += async (_, args) =>
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated)
            {
                _active = true;
                return;
            }
            if (!_active || _launching || _closing) return;
            _active = false;
            // Direct mode handles outside presses immediately in the mouse
            // callback. Allow transient focus transfers to settle before
            // dismissing on deactivation alone (e.g. keyboard task switching).
            if (_edit != null) await Task.Delay(120);
            if (!_active && !_launching && !_closing) Dismiss();
        };
        Closed += (_, _) => _closing = true;
    }

    private static MenuEntry[] SelectItems(Layout layout, Scene scene, string[] paths)
    {
        var extension = scene == Scene.File && paths.Length == 1 ? Path.GetExtension(paths[0]) : "";
        var candidates = layout.Items.Where(i => i.Surface == Surface.RightKit && i.IsCustom && !i.Hidden);
        // An extension-specific rule precedes generic file commands. IDs, not
        // potentially translated or duplicated titles, identify a command.
        var specific = candidates.Where(i => extension.Length > 1 && i.Scene == Scene.Extension &&
            string.Equals(i.Extension, extension, StringComparison.OrdinalIgnoreCase));
        return specific.Concat(candidates.Where(i => i.Scene == scene))
            .DistinctBy(i => i.Id, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void ShowGroup(MenuEntry? group, bool failed = false)
    {
        var previous = _group;
        _group = group;
        _list.Children.Clear();
        _actions.Clear();
        if (failed)
        {
            _list.Children.Add(new TextBlock
            {
                Text = _language["Error"],
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12, 8, 12, 10)
            });
        }
        if (group != null)
        {
            AddAction(group.Name, Glyph("\uE72B"), null, () => ShowGroup(null));
            Separator();
        }
        bool hasItems = false, pendingRule = false;
        foreach (var entry in _items.Where(e => e.ParentId == (group?.Id ?? "")))
        {
            if (entry.Kind == EntryKind.Separator) { pendingRule = hasItems; continue; }
            if (entry.Kind == EntryKind.Group && (group != null ||
                !_items.Any(e => e.ParentId == entry.Id && e.Kind == EntryKind.Custom))) continue;
            if (pendingRule) Separator();
            pendingRule = false;
            hasItems = true;
            AddAction(entry.Name, ShellIcon.Create(entry, _skin.IconSize), entry, () =>
            {
                if (entry.Kind == EntryKind.Group) ShowGroup(entry);
                else Start(entry);
            });
        }
        if (group == null)
        {
            if (hasItems) Separator();
            AddAction(_language["CopyAddress"], Glyph("\uE8C8"), null, () =>
            {
                try
                {
                    var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
                    package.SetText(string.Join(Environment.NewLine, _paths));
                    Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
                    Windows.ApplicationModel.DataTransfer.Clipboard.Flush();
                    Dismiss();
                }
                catch (Exception) { ShowGroup(null, true); }
            });
            AddAction(_language["OpenEditor"], Glyph("\uE713"), null, () => Start(null));
            if (_edit != null && !_skin.Native)
                _list.Children.Add(new TextBlock { Text = _language[_scene.ToString()] + "   ·   " + _language["BypassShort"],
                    Margin = new Thickness(10, 7, 10, 5), Opacity = .75, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        }
        FitWindow();
        if (!_frame.IsLoaded) return;
        _scroll.ChangeView(null, 0, null, true);
        var index = group == null && previous != null ? _actions.FindIndex(e => e.Item?.Id == previous.Id) : 0;
        if (group != null && _actions.Count > 1) index = 1;
        DispatcherQueue.TryEnqueue(() => FocusRow(Math.Max(0, index)));
    }

    private FontIcon Glyph(string glyph) => new()
    {
        Glyph = glyph, FontSize = _skin.Native ? _skin.IconSize : 17, FontFamily = new FontFamily("Segoe Fluent Icons")
    };

    private void Separator() => _list.Children.Add(_skin.Separator(_frame.BorderBrush));

    private void AddAction(string name, FrameworkElement icon, MenuEntry? item, Action run)
    {
        var content = _skin.Row(name, icon, item?.Kind == EntryKind.Group);
        var button = new RightKitButton
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            MinWidth = 0, MinHeight = _skin.RowHeight,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(_skin.RowInset, 2, _skin.RowInset, 2),
            CornerRadius = new CornerRadius(_skin.RowRadius),
            Content = content
        };
        AutomationProperties.SetName(button, name);
        if (!_highContrast)
        {
            // Keyboard focus has its own WinUI outline. Only hover fills a row.
            button.Foreground = _skin.TextBrush();
            button.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            button.Resources["ButtonBackgroundPointerOver"] = _hover;
            button.Resources["ButtonBackgroundPressed"] = _skin.Highlight(pressed: true);
            button.PointerMoved += OnRowMouseMove;
        }
        button.Click += (_, _) => run();
        _actions.Add((button, item));
        _list.Children.Add(button);
    }

    private void ResumeHover()
    {
        if (_keyboardCursor == null) return;
        _keyboardCursor = null;
        _hover.Opacity = 1;
    }

    private void OnRowMouseMove(object sender, PointerRoutedEventArgs args)
    {
        if (sender is not Button button || args.Pointer.IsInContact ||
            args.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse) return;
        // Resizing a group or scrolling to the focused row can generate a move
        // under a stationary cursor. Keep the keyboard target in that case.
        if (_keyboardCursor is { } previous && GetCursorPos(out var current) &&
            previous.X == current.X && previous.Y == current.Y) return;
        ResumeHover();
        if (button.FocusState != FocusState.Pointer) button.Focus(FocusState.Pointer);
    }

    private void BeginKeyboardNavigation()
    {
        if (_highContrast) return;
        GetCursorPos(out var cursor);
        _keyboardCursor = cursor;
        _hover.Opacity = 0;
    }

    private void OnKey(object sender, KeyRoutedEventArgs args)
    {
        int index = _actions.FindIndex(row => row.Button.FocusState != FocusState.Unfocused);
        int count = _actions.Count;
        if (count == 0) return;
        void MoveTo(int target)
        {
            BeginKeyboardNavigation();
            FocusRow(target);
        }
        switch (args.Key)
        {
            case VirtualKey.Up: MoveTo(index <= 0 ? count - 1 : index - 1); break;
            case VirtualKey.Down: MoveTo((index + 1) % count); break;
            case VirtualKey.Home: MoveTo(0); break;
            case VirtualKey.End: MoveTo(count - 1); break;
            case VirtualKey.Right when index >= 0 && _actions[index].Item?.Kind == EntryKind.Group:
                BeginKeyboardNavigation();
                ShowGroup(_actions[index].Item); break;
            case VirtualKey.Back or VirtualKey.Left or VirtualKey.Escape when _group != null:
                BeginKeyboardNavigation();
                ShowGroup(null); break;
            case VirtualKey.Escape: Dismiss(); break;
            case VirtualKey.Tab or VirtualKey.Enter or VirtualKey.Space:
                BeginKeyboardNavigation();
                return; // Keep WinUI tab order and button activation.
            default: return;
        }
        args.Handled = true;
    }

    private void FocusRow(int index)
    {
        if (_closing || index < 0 || index >= _actions.Count) return;
        var button = _actions[index].Button;
        button.Focus(_highContrast || _keyboardCursor != null ? FocusState.Keyboard : FocusState.Pointer);
        button.StartBringIntoView();
    }

    private void Start(MenuEntry? entry)
    {
        if (_launching || _closing) return;
        _launching = true;
        if (entry == null && _edit != null)
        {
            Dismiss();
            _edit();
            return;
        }
        try
        {
            var info = entry == null
                ? new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false }
                : Launcher.Prepare(entry, _paths);
            using var process = Process.Start(info) ?? throw new InvalidOperationException();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException
            or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            _launching = false;
            ShowGroup(_group, failed: true);
            return;
        }
        Dismiss();
    }

    internal void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    private void FitWindow()
    {
        var placement = PopupPlacement.ForWindow(_hwnd);
        double scale = placement.Scale;
        double chrome = 2 * (_skin.Padding + 1);
        _list.Measure(new Windows.Foundation.Size(_skin.MaxWidth - chrome, double.PositiveInfinity));
        double naturalWidth = _list.DesiredSize.Width + chrome;
        int width = placement.Extent(Math.Clamp(naturalWidth, _skin.MinWidth, _skin.MaxWidth), _workArea.Width);
        _list.Measure(new Windows.Foundation.Size(Math.Max(1, width / scale - chrome), double.PositiveInfinity));
        double height = _list.DesiredSize.Height + chrome;
        double desired = placement.MenuWidth(naturalWidth, height, _workArea.Height, _skin.MinWidth, _skin.MaxWidth);
        var bounds = placement.Fit(_anchor, _workArea, desired, height, _frame.CornerRadius.TopLeft);
        AppWindow.MoveAndResize(bounds);
        int diameter = (int)Math.Round(_frame.CornerRadius.TopLeft * 2 * scale);
        if (diameter == 0) return;
        var region = CreateRoundRectRgn(0, 0, bounds.Width + 1, bounds.Height + 1, diameter, diameter);
        // Windows assumes ownership of the clipping region on success.
        if (region != 0 && SetWindowRgn(_hwnd, region, true) == 0) DeleteObject(region);
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PointInt32 point);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int w, int h);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
}
