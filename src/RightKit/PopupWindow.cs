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
using Windows.UI;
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
    private readonly Appearance _style;
    private readonly Language _language;
    private readonly string[] _paths;
    private readonly MenuEntry[] _items;
    private readonly List<(Button Button, MenuEntry? Item)> _actions = [];
    private readonly StackPanel _list = new();
    private readonly ScrollViewer _scroll = new() { IsTabStop = false };
    private readonly Border _frame = new() { Padding = new Thickness(7), BorderThickness = new Thickness(1) };
    private readonly bool _highContrast = new AccessibilitySettings().HighContrast;
    private readonly nint _hwnd;
    private readonly PointInt32 _anchor;
    private readonly RectInt32 _workArea;
    private readonly bool _dark;
    private readonly Color _accent;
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
        _style = layout.Style;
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
        _dark = _style.Theme switch
        {
            1 => false,
            2 => true,
            _ => Application.Current.RequestedTheme == ApplicationTheme.Dark
        };
        _accent = _style.Color switch
        {
            1 => Color.FromArgb(255, 48, 121, 189),
            2 => Color.FromArgb(255, 93, 85, 171),
            3 => Color.FromArgb(255, 183, 85, 132),
            4 => Color.FromArgb(255, 200, 104, 52),
            5 => Color.FromArgb(255, 79, 100, 124),
            _ => Color.FromArgb(255, 0, 108, 104)
        };
        var radius = Math.Clamp(_style.Radius, 0, 32);
        _frame.CornerRadius = new CornerRadius(radius);
        if (!_highContrast)
        {
            _frame.RequestedTheme = _dark ? ElementTheme.Dark : ElementTheme.Light;
            _frame.BorderBrush = new SolidColorBrush(_dark
                ? Color.FromArgb(150, 128, 146, 167) : Color.FromArgb(200, 193, 205, 210));
            var fill = new SolidColorBrush(_dark
                ? Color.FromArgb(255, 23, 36, 55) : Color.FromArgb(255, 251, 253, 254));
            if (_style.Transparency > 0 && Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported())
            {
                SystemBackdrop = new DesktopAcrylicBackdrop();
                fill.Opacity = 1 - Math.Clamp(_style.Transparency, 0, 60) / 100d;
            }
            _frame.Background = fill;
        }
        else
        {
            var ui = new UISettings();
            _frame.Background = new SolidColorBrush(ui.GetColorValue(UIColorType.Background));
            _frame.BorderBrush = new SolidColorBrush(ui.GetColorValue(UIColorType.Foreground));
        }

        _scroll.HorizontalScrollMode = ScrollMode.Disabled;
        _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _scroll.Content = _list;
        _frame.Child = _scroll;
        _frame.PreviewKeyDown += OnKey;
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
            AddAction(entry.Name, ShellIcon.Create(entry, 18), entry, () =>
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
            if (_edit != null)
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

    private static FontIcon Glyph(string glyph, double size = 17) => new()
    {
        Glyph = glyph, FontSize = size, FontFamily = new FontFamily("Segoe Fluent Icons")
    };

    private void Separator()
    {
        _list.Children.Add(new Border
        {
            Background = _frame.BorderBrush,
            Height = 1,
            Margin = new Thickness(9, 6, 9, 6)
        });
    }

    private void AddAction(string name, FrameworkElement icon, MenuEntry? item, Action run)
    {
        var content = new Grid { ColumnSpacing = 11 };
        content.ColumnDefinitions.Add(new() { Width = new GridLength(22) });
        content.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new() { Width = new GridLength(16) });
        content.Children.Add(icon);
        var title = new TextBlock
        {
            Text = name, FontSize = 15, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(title, 1);
        content.Children.Add(title);
        if (item?.Kind == EntryKind.Group)
        {
            var arrow = Glyph("\uE76C", 13);
            Grid.SetColumn(arrow, 2);
            content.Children.Add(arrow);
        }
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            MinHeight = 34 + Math.Clamp(_style.Gap, 0, 24),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 4, 10, 4),
            CornerRadius = new CornerRadius(Math.Clamp(_style.Radius / 2d, 0, 8)),
            Content = content
        };
        AutomationProperties.SetName(button, name);
        if (name.Length > 30) ToolTipService.SetToolTip(button, name);
        if (!_highContrast)
        {
            var active = new SolidColorBrush(_accent) { Opacity = _dark ? .43 : .16 };
            var idle = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            button.Background = idle;
            button.Resources["ButtonBackgroundPointerOver"] = active;
            button.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(_accent) { Opacity = .36 };
            button.GotFocus += (_, _) => button.Background = button.FocusState == FocusState.Keyboard ? active : idle;
            button.LostFocus += (_, _) => button.Background = idle;
        }
        button.Click += (_, _) => run();
        _actions.Add((button, item));
        _list.Children.Add(button);
    }

    private void OnKey(object sender, KeyRoutedEventArgs args)
    {
        int index = _actions.FindIndex(row => row.Button.FocusState != FocusState.Unfocused);
        int count = _actions.Count;
        if (count == 0) return;
        switch (args.Key)
        {
            case VirtualKey.Up: FocusRow(index <= 0 ? count - 1 : index - 1); break;
            case VirtualKey.Down: FocusRow((index + 1) % count); break;
            case VirtualKey.Home: FocusRow(0); break;
            case VirtualKey.End: FocusRow(count - 1); break;
            case VirtualKey.Right when index >= 0 && _actions[index].Item?.Kind == EntryKind.Group:
                ShowGroup(_actions[index].Item); break;
            case VirtualKey.Back or VirtualKey.Left or VirtualKey.Escape when _group != null:
                ShowGroup(null); break;
            case VirtualKey.Escape: Dismiss(); break;
            default: return; // Let Button handle Enter and Space.
        }
        args.Handled = true;
    }

    private void FocusRow(int index)
    {
        if (_closing || index < 0 || index >= _actions.Count) return;
        var button = _actions[index].Button;
        button.Focus(FocusState.Keyboard);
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
        double scale = Math.Max(1, GetDpiForWindow(_hwnd) / 96d);
        int width = Math.Min(_workArea.Width, (int)Math.Ceiling(342 * scale));
        _list.Measure(new Windows.Foundation.Size(Math.Max(1, width / scale - 16), double.PositiveInfinity));
        int height = Math.Min(_workArea.Height, (int)Math.Ceiling((_list.DesiredSize.Height + 16) * scale));
        // Put the pointer over the non-actionable frame, clear of the rounded
        // cutout. Otherwise Explorer keeps hovering the file underneath and
        // its delayed tooltip covers the first command.
        int insetX = (int)Math.Ceiling((_frame.CornerRadius.TopLeft + 2) * scale);
        int insetY = (int)Math.Ceiling(4 * scale);
        int x = _anchor.X - insetX;
        int y = _anchor.Y - insetY;
        if (x + width > _workArea.X + _workArea.Width) x = _anchor.X - width + insetX;
        if (y + height > _workArea.Y + _workArea.Height) y = _anchor.Y - height + insetY;
        AppWindow.MoveAndResize(new RectInt32(
            Math.Clamp(x, _workArea.X, _workArea.X + _workArea.Width - width),
            Math.Clamp(y, _workArea.Y, _workArea.Y + _workArea.Height - height), width, height));
        int diameter = (int)Math.Round(_frame.CornerRadius.TopLeft * 2 * scale);
        if (diameter == 0) return;
        var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, diameter, diameter);
        // Windows assumes ownership of the clipping region on success.
        if (region != 0 && SetWindowRgn(_hwnd, region, true) == 0) DeleteObject(region);
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PointInt32 point);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int w, int h);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
}
