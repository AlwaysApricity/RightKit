using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using static Microsoft.UI.Xaml.HorizontalAlignment;

namespace RightKit;
public sealed partial class MainWindow
{
    private const double SettingsMaxWidth = 1080;

    // Use the geometry of the installed XamlControlsResources for programmatic
    // content too. The fallback matches the Windows 11 baseline in DIPs.
    private static CornerRadius Corners(string resource, double fallback) =>
        Application.Current.Resources.TryGetValue(resource, out var value) && value is CornerRadius radius
            ? radius : new(fallback);
    private static CornerRadius PanelCorners { get; } = Corners("OverlayCornerRadius", 8);
    private static CornerRadius ControlCorners { get; } = Corners("ControlCornerRadius", 4);

    private static Color Rgb(string hex, byte alpha = 255)
    {
        int rgb = Convert.ToInt32(hex, 16);
        return Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    private static SolidColorBrush Brush(string hex, byte alpha = 255) => new(Rgb(hex, alpha));

    private TextBlock Text(string str, double size = 14, bool bold = false, SolidColorBrush? color = null, bool wrap = false) =>
        new() { Text = str, FontSize = size, Foreground = color ?? Ink, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };

    private FontIcon Icon(string glyph, double size = 16, SolidColorBrush? color = null) =>
        new() { Glyph = glyph, FontSize = size, Foreground = color ?? Ink };
    private static StackPanel Stack(bool horizontal = false, double spacing = 8) =>
        new() { Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical, Spacing = spacing };
    private Border Rule(double inset = 4) => new() { Height = 1, Background = Hairline, Margin = new(0, inset, 0, inset) };
    private static ScrollViewer Scroll(UIElement child) => new()
    {
        Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Disabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalContentAlignment = HorizontalAlignment.Stretch
    };
    private Border Card(UIElement child, double pad = 20) => new()
    {
        Background = CardFill, BorderBrush = Hairline, BorderThickness = new(1),
        CornerRadius = PanelCorners, Padding = new(pad), Child = child
    };

    private Border ScrollCard(ScrollViewer viewer, double pad)
    {
        // Put the native scrollbar in the card inset. The controls keep
        // their positions when the bar fades or expands under the pointer.
        var card = Card(viewer, pad);
        card.Padding = new(pad, pad, Math.Max(4, pad - PopupPlacement.ScrollBarWidth), pad);
        viewer.Padding = new(0, 0, PopupPlacement.ScrollBarWidth, 0);
        return card;
    }

    private Border SegmentBar(UIElement child) => new()
    {
        Child = child, Padding = new(4), CornerRadius = PanelCorners, Background = Themed("E7EDEF", "252525")
    };

    // A selected option remains selected through WinUI's pointer states.
    // Leave the system high-contrast resources in charge when enabled.
    private void OptionFeedback(Button button, bool selected)
    {
        if (selected) AutomationProperties.SetItemStatus(button, T("Selected"));
        if (new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast) return;
        button.Resources["ButtonBackgroundPointerOver"] = selected
            ? Themed("D2EEE9", "27504C") : Themed("DCE8EA", "3A3A3A");
        button.Resources["ButtonBackgroundPressed"] = Themed("C6E6E1", "34615C");
        if (!selected || button.BorderBrush == null) return;
        button.Resources["ButtonBorderBrushPointerOver"] = button.BorderBrush;
        button.Resources["ButtonBorderBrushPressed"] = button.BorderBrush;
    }

    private Button Segment(string label, bool active, double inset)
    {
        var button = new RightKitButton
        {
            Content = Text(label, 14, active, active ? Teal : Muted),
            Background = active ? Themed("FFFFFF", "22423F") : Brush("000000", 0),
            BorderThickness = new(0), CornerRadius = ControlCorners, MinHeight = 32,
            HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new(inset, 4, inset, 4)
        };
        AutomationProperties.SetName(button, label);
        OptionFeedback(button, active);
        return button;
    }

    private static Border PreviewCaption(UIElement child) => new()
    {
        Background = Brush("133D50", 217), CornerRadius = ControlCorners, Padding = new(12, 8, 12, 8),
        Child = child, HorizontalAlignment = Left, VerticalAlignment = VerticalAlignment.Bottom
    };

    private static Grid Row(FrameworkElement start, FrameworkElement end)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Grid.SetColumn(end, 1);
        grid.Children.Add(start);
        grid.Children.Add(end);
        return grid;
    }

    private static void Describe(FrameworkElement element, string name)
    {
        AutomationProperties.SetName(element, name);
        ToolTipService.SetToolTip(element, name);
    }

    private Button Btn(string key, Action click, string? glyph = null, bool primary = false, bool small = false)
    {
        var label = T(key);
        var content = Stack(true, 8);
        // Let the Button template supply foreground for hover, disabled and contrast states.
        if (glyph != null) content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
        if (!small) content.Children.Add(new TextBlock { Text = label, FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var button = new RightKitButton { Content = content, Padding = new(small ? 8 : 12, 4, small ? 8 : 12, 4),
            CornerRadius = ControlCorners, MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, label);
        if (primary) button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        if (small) Describe(button, label);
        button.Click += (_, _) => Attempt(click);
        return button;
    }

    // Measure with the same glyph fallback as the view, even before a control
    // is attached to the visual tree (notably Japanese on Chinese Windows).
    private double LabelWidth(string text, bool bold = false)
    {
        var sample = Text(text, bold: bold);
        sample.Language = Root.Language;
        sample.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        return sample.DesiredSize.Width;
    }

    private ComboBox ToolbarCombo(string label, string[] items, int index, Action<int> changed)
    {
        var combo = Combo(items, index, changed);
        AutomationProperties.SetName(combo, label);
        // WinUI can move the selection into the popup. Keep the toolbar stable
        // while it is open, including when a longer translation is selected.
        double longest = items.Max(item => LabelWidth(item));
        // Allow for the native glyph column, borders and a small text gutter.
        combo.Width = Math.Max(120, Math.Ceiling((longest + combo.Padding.Left + 44) / 4) * 4);
        return combo;
    }

    private static ComboBox Combo(string[] items, int index, Action<int> changed)
    {
        var combo = new ComboBox
        {
            ItemsSource = items, SelectedIndex = index, MinHeight = 32, FontSize = 14,
            // Align with the item text inside the flyout border and selection inset.
            Padding = new(16, 5, 0, 7), CornerRadius = ControlCorners,
            ItemContainerStyle = (Style)Application.Current.Resources["PickerItemStyle"],
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) changed(combo.SelectedIndex); };
        return combo;
    }
}
