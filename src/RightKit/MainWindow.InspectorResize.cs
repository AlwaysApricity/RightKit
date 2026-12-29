using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.ViewManagement;

namespace RightKit;

internal sealed partial class InspectorGrip : Grid
{
    public InspectorGrip() => ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}

public sealed partial class MainWindow
{
    private void AddInspector(Grid host, FrameworkElement properties, bool twoMenus)
    {
        // The full gutter is the hit target. Resizing changes just the column
        // width, keeping scroll positions, focus and editor state intact.
        int gap = compact ? 16 : 24;
        var column = new ColumnDefinition();
        host.ColumnDefinitions.Add(new() { Width = new(gap) });
        host.ColumnDefinitions.Add(column);
        var grip = new InspectorGrip
        {
            Background = Brush("000000", 0), IsTabStop = true, UseSystemFocusVisuals = true,
            IsDoubleTapEnabled = true, CornerRadius = ControlCorners
        };
        var contrast = new AccessibilitySettings().HighContrast;
        var line = new Border
        {
            Width = 4, Height = 48, CornerRadius = new(2), IsHitTestVisible = false,
            Background = contrast ? new SolidColorBrush(new UISettings().GetColorValue(UIColorType.Foreground)) :
                ShadowMenu ? Brush(DarkMenu ? "DEF4FF" : "0D3647") : Themed("0D3647", "DEF4FF")
        };
        grip.Children.Add(line);
        AutomationProperties.SetAutomationId(grip, "Editor.ResizeInspector");
        AutomationProperties.SetName(grip, T("ResizeInspector"));
        AutomationProperties.SetHelpText(grip, T("ResizeInspectorHint"));
        ToolTipService.SetToolTip(grip, T("ResizeInspectorHint"));
        Grid.SetColumn(grip, 1);
        Grid.SetColumn(properties, 2);
        host.Children.Add(grip);
        host.Children.Add(properties);

        var sizing = new InspectorSizing(narrow, twoMenus);
        int Current() => (int)column.Width.Value;
        void ResizeTo(int requested)
        {
            int width = sizing.Fit(requested, (int)host.ActualWidth - gap);
            if (column.Width.IsAbsolute && Current() == width) return;
            column.Width = new(width);
            AutomationProperties.SetItemStatus(grip, $"{width} px");
        }

        void Finish(bool reset = false)
        {
            if (sizing.Finish(Current(), reset) is not int width) return;
            int previous = prefs.InspectorWidth;
            if (width != previous)
            {
                prefs.InspectorWidth = width;
                if (!Attempt(prefs.Save)) prefs.InspectorWidth = previous;
            }
            ResizeTo(prefs.InspectorWidth);
        }

        uint? pointer = null;
        double anchor = 0;
        bool over = false;
        void Feedback() => line.Opacity = contrast || pointer != null || grip.FocusState == FocusState.Keyboard
            ? 1 : over ? .85 : .48;
        void Fit(object sender, SizeChangedEventArgs e)
        {
            if (e.NewSize.Width == e.PreviousSize.Width) return;
            sizing.Cancel();
            ResizeTo(prefs.InspectorWidth);
        }
        ResizeTo(prefs.InspectorWidth);
        Feedback();
        grip.Loaded += (_, _) => { host.SizeChanged += Fit; ResizeTo(prefs.InspectorWidth); };
        grip.Unloaded += (_, _) => host.SizeChanged -= Fit;
        grip.PointerEntered += (_, _) => { over = true; Feedback(); };
        grip.PointerExited += (_, _) => { over = false; Feedback(); };
        grip.GotFocus += (_, _) => Feedback();
        grip.LostFocus += (_, _) => { if (pointer == null) Finish(); Feedback(); };
        grip.PointerPressed += (_, e) =>
        {
            var point = e.GetCurrentPoint(host);
            if (pointer != null || !point.Properties.IsLeftButtonPressed || !grip.CapturePointer(e.Pointer)) return;
            pointer = e.Pointer.PointerId;
            anchor = point.Position.X;
            sizing.Begin(Current());
            grip.Focus(FocusState.Pointer);
            Feedback();
            e.Handled = true;
        };
        void Drag(double x)
        {
            if (sizing.Drag(anchor - x) is int requested) ResizeTo(requested);
        }
        grip.PointerMoved += (_, e) =>
        {
            if (pointer != e.Pointer.PointerId) return;
            Drag(e.GetCurrentPoint(host).Position.X);
            e.Handled = true;
        };
        grip.PointerReleased += (_, e) =>
        {
            if (pointer != e.Pointer.PointerId) return;
            Drag(e.GetCurrentPoint(host).Position.X);
            pointer = null;
            grip.ReleasePointerCapture(e.Pointer);
            Finish();
            Feedback();
            e.Handled = true;
        };
        void Cancel(uint id)
        {
            if (pointer != id) return;
            pointer = null;
            sizing.Cancel();
            over = false;
            ResizeTo(prefs.InspectorWidth);
            Feedback();
        }
        grip.PointerCanceled += (_, e) => Cancel(e.Pointer.PointerId);
        grip.PointerCaptureLost += (_, e) => Cancel(e.Pointer.PointerId);
        grip.DoubleTapped += (_, e) => { Finish(reset: true); e.Handled = true; };
        grip.KeyDown += (_, e) =>
        {
            if (pointer != null || e.Key is not (VirtualKey.Left or VirtualKey.Right or VirtualKey.Enter)) return;
            if (e.Key == VirtualKey.Enter) Finish(reset: true);
            else
            {
                sizing.Begin(Current());
                ResizeTo(Current() + (e.Key == VirtualKey.Left ? 4 : -4));
            }
            e.Handled = true;
        };
        grip.KeyUp += (_, e) => { if (pointer == null && e.Key is VirtualKey.Left or VirtualKey.Right) Finish(); };
    }
}
