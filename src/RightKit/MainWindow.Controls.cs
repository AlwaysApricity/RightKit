using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using static Microsoft.UI.Xaml.HorizontalAlignment;

namespace RightKit;
public sealed partial class MainWindow
{
    private const string Ink = "172631", Teal = "006C68", Muted = "536675";
    private static SolidColorBrush Brush(string hex, byte alpha = 255)
    {
        int rgb = Convert.ToInt32(hex, 16);
        return new(Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }

    private static TextBlock Text(string str, double size = 14, bool bold = false, string color = Ink, bool wrap = false) =>
        new() { Text = str, FontSize = size, Foreground = Brush(color), VerticalAlignment = VerticalAlignment.Center,
            FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };

    private static FontIcon Icon(string glyph, double size = 16, string color = Ink) =>
        new() { Glyph = glyph, FontSize = size, Foreground = Brush(color) };
    private static StackPanel Stack(bool horizontal = false, double spacing = 10) =>
        new() { Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical, Spacing = spacing };
    private static Border Rule() => new() { Height = 1, Background = Brush("D3DFE3"), Margin = new(5, 6, 5, 6) };
    private static ScrollViewer Scroll(UIElement child) => new()
    {
        Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Disabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalContentAlignment = HorizontalAlignment.Stretch
    };
    private static Border Card(UIElement child, double pad = 20) => new()
    {
        Background = Brush("FFFFFF", 250), BorderBrush = Brush("D4DFE3"), BorderThickness = new(1),
        CornerRadius = new(11), Padding = new(pad), Child = child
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
        var color = primary ? "FFFFFF" : Ink;
        if (glyph != null) content.Children.Add(Icon(glyph, 16, color));
        if (!small) content.Children.Add(Text(label, 14, false, color));
        var button = new Button { Content = content, Padding = new(small ? 8 : 13, 7, small ? 8 : 13, 7),
            CornerRadius = new(6), MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, label);
        if (primary) button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        if (small) Describe(button, label);
        button.Click += (_, _) => Attempt(click);
        return button;
    }

    private static ComboBox Combo(string[] items, int index, Action<int> changed)
    {
        var combo = new ComboBox { ItemsSource = items, SelectedIndex = index, MinWidth = 108 };
        combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) changed(combo.SelectedIndex); };
        return combo;
    }
}
