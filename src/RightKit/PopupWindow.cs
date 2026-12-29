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
internal sealed partial class PopupWindow : Window
{
    private readonly MenuSkin _skin;
    private readonly Language _language;
    private readonly string[] _paths;
    private readonly MenuEntry[] _custom;
    private MenuEntry[] Items => _inherited?.Rows ?? _custom;
    internal string VisibleExtension => _inherited?.Scope.Extension is { Length: > 0 } edited
        ? edited : MenuTarget.PopupExtension(_custom);
    private readonly List<(Button Button, MenuEntry? Item, NativeNode? Node, Action? Expand)> _actions = [];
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
        PointInt32? anchor = null, Action? edit = null, Action<Scene, string[], NativeNode[]>? remember = null,
        Action? original = null, ExplorerTarget? viewTarget = null)
    {
        _edit = edit;
        _original = original;
        _viewTarget = viewTarget;
        _scene = scene;
        _frame.Language = language.Culture.Name;
        var style = layout.Style;
        _language = language;
        _paths = [.. paths];
        _custom = MenuTarget.PopupItems(layout, scene, _paths);
        if (layout.InheritNative) _nativeStatus = "NativeLoading";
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
        _frame.Loaded += Loaded;
        async void Loaded(object sender, RoutedEventArgs args)
        {
            _frame.Loaded -= Loaded;
            if (_closing) return;
            FitWindow();
            FocusRow(0);
            if (layout.InheritNative) await LoadNative(layout, remember);
        }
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
        Closed += (_, _) =>
        {
            _closing = true;
            if (_focusHandler != null) RemoveWindowSubclass(_hwnd, _focusHandler, 1);
            _ = _lifetime.CancelAsync();
            _session?.Dispose();
        };
    }

    private void ShowGroup(MenuEntry? group, bool failed = false, int? restoreToken = null)
    {
        var previous = _group;
        _group = group;
        _list.Children.Clear();
        _actions.Clear();
        if (failed) Notice("Error");
        if (group == null && _nativeStatus != null) Notice(_nativeStatus);
        if (group != null)
        {
            AddAction(group.Name, Glyph("\uE72B"), null, () => ShowGroup(null));
            Separator();
        }
        bool hasItems = false, pendingRule = false;
        // Do not put custom commands under the pointer while we wait for
        // the actual Shell order. Pointer-down must never target a stale row.
        foreach (var entry in Items)
        {
            if (_nativeStatus == "NativeLoading") break;
            if (entry.ParentId != (group?.Id ?? "")) continue;
            if (entry.Kind == EntryKind.Separator) { pendingRule = hasItems; continue; }
            if (entry.Kind == EntryKind.Group && (group != null || !MenuTarget.HasCommands(Items, entry))) continue;
            if (pendingRule) Separator();
            pendingRule = false;
            hasItems = true;
            if (entry.Kind == EntryKind.Native)
            {
                if (_inherited?.Nodes.TryGetValue(entry.Id, out var node) == true) AddNative(node, entry);
                continue;
            }
            AddAction(entry.Name, ShellIcon.Create(entry, _skin.IconSize), entry, () =>
            {
                if (entry.Kind == EntryKind.Group) ShowGroup(entry);
                else Start(entry);
            });
        }
        if (group == null)
        {
            if (hasItems) Separator();
            if (!_shellCopy && _nativeStatus != "NativeLoading")
                AddAction(_language["CopyAddress"], Glyph("\uE8C8"), null, CopyAddress);
            if (_original != null) AddAction(_language["OriginalMenu"], Glyph("\uE712"), null, ShowOriginal);
            AddAction(_language["OpenEditor"], Glyph("\uE713"), null, () => Start(null));
            if (_edit != null && (!_skin.Native || _nativeStatus is "NativeFallback" or "NativeFailed"))
                _list.Children.Add(new TextBlock { Text = _language[_scene.ToString()] + "   ·   " + _language["BypassShort"],
                    Margin = new Thickness(10, 7, 10, 5), Opacity = .75, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        }
        var index = group == null && previous != null ? _actions.FindIndex(e => e.Item?.Id == previous.Id) : 0;
        if (group != null && _actions.Count > 1) index = 1;
        FinishPage(index, restoreToken);
    }

    private void CopyAddress()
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
    }

    private void FinishPage(int index, int? restoreToken)
    {
        FitWindow();
        if (!_frame.IsLoaded) return;
        _scroll.ChangeView(null, 0, null, true);
        if (restoreToken is int token) index = _actions.FindIndex(a => a.Node?.Token == token);
        index = Math.Max(0, index);
        if (index >= _actions.Count) return;
        var button = _actions[index].Button;
        // The loading row may own focus when the Shell reply arrives. A
        // dispatcher callback can run before the replacement row is attached.
        if (button.IsLoaded) FocusRow(index);
        else button.Loaded += OnLoaded;
        void OnLoaded(object sender, RoutedEventArgs args)
        {
            button.Loaded -= OnLoaded;
            if (button.Parent == _list) FocusRow(index);
        }
    }

    private FontIcon Glyph(string glyph) => new()
    {
        Glyph = glyph, FontSize = _skin.Native ? _skin.IconSize : 17, FontFamily = new FontFamily("Segoe Fluent Icons")
    };

    private void Separator() => _list.Children.Add(_skin.Separator(_frame.BorderBrush));

    private void AddAction(string name, FrameworkElement icon, MenuEntry? item, Action run, NativeNode? node = null)
    {
        bool submenu = item?.Kind == EntryKind.Group || node?.Submenu == true;
        var content = _skin.Row(name, icon, submenu);
        var button = new RightKitButton
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            MinWidth = 0, MinHeight = _skin.RowHeight,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(_skin.RowInset, 2, _skin.RowInset, 2),
            CornerRadius = new CornerRadius(_skin.RowRadius),
            Content = content, IsEnabled = node?.Enabled != false
        };
        AutomationProperties.SetName(button, name);
        if (node?.Checked == true) AutomationProperties.SetItemStatus(button, "✓");
        if (!_highContrast)
        {
            // Keyboard focus has its own WinUI outline. Only hover fills a row.
            button.Foreground = _skin.TextBrush();
            button.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            button.Resources["ButtonBackgroundPointerOver"] = _hover;
            button.Resources["ButtonBackgroundPressed"] = _skin.Highlight(pressed: true);
            button.PointerMoved += OnRowMouseMove;
        }
        if (button.IsEnabled)
        {
            button.Click += (_, _) =>
            {
                if (!_closing && !_launching && button.Parent == _list) run();
            };
            _actions.Add((button, item, node, submenu ? run : null));
        }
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
        if (_closing || _launching) return;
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
            case VirtualKey.Right when index >= 0 && _actions[index].Expand is { } expand:
                BeginKeyboardNavigation();
                expand(); break;
            case VirtualKey.Back or VirtualKey.Left or VirtualKey.Escape when _pages.Count > 0:
                BeginKeyboardNavigation();
                BackFromNative(); break;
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
        button.Focus(_highContrast || _keyboardCursor != null ? FocusState.Keyboard : FocusState.Programmatic);
        if (index == 0) _scroll.ChangeView(null, 0, null, true);
        else if (index == _actions.Count - 1) _scroll.ChangeView(null, _scroll.ScrollableHeight, null, true);
        else button.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
    }

    // An Explorer click sometimes activates just the borderless host.
    // Keep input in this foreground window and its own WinUI content.
    private PopupProc? _focusHandler;
    private nint ForwardFocus(nint window, uint message, nuint w, nint l, nuint id, nuint data)
    {
        var result = DefSubclassProc(window, message, w, l);
        if (message == 7 /* WM_SETFOCUS */ && !_closing && !_launching && GetFocus() == window)
        {
            var child = FindWindowExW(window, 0, "Microsoft.UI.Content.DesktopChildSiteBridge", null);
            if (child != 0) SetFocus(child);
        }
        return result;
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

    internal void ShowDirect()
    {
        _focusHandler = ForwardFocus;
        SetWindowSubclass(_hwnd, _focusHandler, 1, 0);
        Activate();
        // This is still the user's right-click. Ask for keyboard focus now,
        // never when a slow extension finishes loading after a focus change.
        if (!_closing) SetForegroundWindow(_hwnd);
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
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    private delegate nint PopupProc(nint hwnd, uint message, nuint w, nint l, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint window, PopupProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint window, PopupProc proc, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint window, uint message, nuint w, nint l);
    [DllImport("user32.dll")] private static extern nint GetFocus();
    [DllImport("user32.dll")] private static extern nint SetFocus(nint window);
    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint FindWindowExW(nint parent, nint after, string name, string? title);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int w, int h);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
}
