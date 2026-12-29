using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RightKit.Core;
using Windows.UI;

namespace RightKit;

/// <summary>Shared geometry and materials for the popup, sample and menu editor. Sizes are in DIPs.</summary>
internal sealed partial class MenuSkin
{
    internal static readonly string[] Palette = ["006C68", "3079BD", "5D55AB", "B75584", "C86834", "4F647C"];
    private readonly Appearance style;
    private readonly bool dark;
    private readonly bool Classic;
    public bool Native { get; }
    public bool Glass => style.Glass;
    public bool ShowIcons => style.ShowIcons;
    public bool ShowDividers => style.ShowDividers;
    public bool Bold => style.Bold;
    public double BorderWidth => style.BorderWidth;
    public double Radius => style.Radius;
    public double RowRadius => style.RowRadius < 0 ? Math.Min(Radius / 2, 8) : style.RowRadius;
    public double FontSize => style.FontSize;
    public double IconSize => style.IconSize;
    public double Padding => style.Padding;
    public double MaxHeight => style.MaxHeight == 0 ? double.PositiveInfinity : style.MaxHeight;
    public double RowSpacing => style.RowSpacing;

    // A square hover/focus outline must still follow the inside of the
    // frame at either end, even with maximum rounding and minimum padding.
    public void FitEndRows(StackPanel panel)
    {
        double outer = Math.Max(RowRadius, Radius - Padding - BorderWidth);
        if (outer <= RowRadius || panel.Children.Count == 0) return;
        void End(UIElement item, bool first, bool last)
        {
            double top = first ? outer : RowRadius, bottom = last ? outer : RowRadius;
            var corners = new CornerRadius(top, top, bottom, bottom);
            if (item is Button button) button.CornerRadius = corners;
            else if (item is Border { Child: Grid } tile) tile.CornerRadius = corners;
        }
        End(panel.Children[0], true, panel.Children.Count == 1);
        if (panel.Children.Count > 1) End(panel.Children[^1], false, true);
    }
    // Preserve the original 34 + gap default, but let small fonts pack more
    // tightly. Oversized icons always get clearance above and below.
    public double RowHeight => Math.Max(ShowIcons ? IconSize + 6 : 0,
        FontSize + Math.Min(19, 11 + (FontSize - 12) * 3)) + style.Gap;
    public double ColumnSpacing => Native ? Classic ? 8 : 12 : FontSize <= 13 ? 8 : 11;
    public double RowInset => Native ? Classic ? 6 : 8 : FontSize <= 13 ? 7 : 10;
    public double IconColumnWidth => Native ? IconSize : Math.Max(IconSize, FontSize + 7);
    public double MinWidth => Native ? Classic ? 216 : 260 : style.Width;
    public double MaxWidth => Native ? 448 : style.Width;
    public string Foreground => Native ? dark ? "FFFFFF" : Classic ? "000000" : "1A1A1A" : dark ? "F4F7FB" : "172631";
    public string Fill { get; }
    public string Stroke { get; }
    public string Accent { get; }
    public byte FillAlpha => Native ? (byte)(Classic ? 96 : 128) : (byte)Math.Round(255 * (1 - style.Transparency / 100d));

    public MenuSkin(Appearance source, bool dark)
    {
        this.dark = dark;
        Classic = source.ActiveLook == MenuLook.Classic;
        Native = Classic || source.ActiveLook == MenuLook.Windows11;
        style = Customize(source);
        Accent = style.AccentHex.Length == 0 ? Palette[style.Color] : style.AccentHex;
        Fill = Native ? dark ? "282828" : "F9F9F9" : dark ? "172437" : "FBFDFE";
        Stroke = Native ? dark ? "494949" : "D4D4D4" : dark ? "8092A7" : "C1CDD2";
        if (style.TintHex.Length > 0)
        {
            Fill = Hex(Mix(Rgb(Fill), Rgb(style.TintHex), dark ? .15 : .12));
            Stroke = Hex(Mix(Rgb(Stroke), Rgb(style.TintHex), .3));
        }
    }

    // Presets never mutate the saved custom settings. Render the same values
    // we hand to the editor, so a copied glass preset retains its material.
    public static Appearance Customize(Appearance source)
    {
        var theme = Math.Clamp(source.Theme, 0, 2);
        return source.ActiveLook switch
        {
            MenuLook.Classic => new(theme, Radius: 5, Gap: 0, Transparency: 60, Width: 264, FontSize: 12,
                IconSize: 16, RowRadius: 2, Padding: 4, AccentHex: "0067C0"),
            MenuLook.Windows11 => new(theme, Radius: 8, Gap: 1, Transparency: 50, Width: 316, FontSize: 14,
                IconSize: 16, RowRadius: 4, Padding: 4, AccentHex: "0067C0"),
            MenuLook.LiquidGlass => new(theme, Radius: 22, Gap: 7, Transparency: 34, Width: 364, IconSize: 19,
                RowRadius: 13, Padding: 10, AccentHex: "237BC9", TintHex: "83CAE9", Glass: true),
            MenuLook.Minimal => new(theme, Radius: 8, Gap: 0, Transparency: 0, Width: 292, FontSize: 13,
                IconSize: 16, RowRadius: 4, Padding: 5, ShowDividers: false, AccentHex: "48617B", TintHex: "858E98"),
            MenuLook.Aurora => new(theme, Radius: 18, Gap: 5, Transparency: 17, Width: 360, IconSize: 19,
                RowRadius: 10, Padding: 9, AccentHex: "186AC6", TintHex: "986CE8", Glass: true),
            _ => source.Sanitized() with { Look = MenuLook.Custom }
        };
    }

    private static Color Rgb(string hex, byte alpha = 255)
    {
        var rgb = Convert.ToInt32(hex, 16);
        return Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    private static SolidColorBrush Brush(string hex, byte alpha = 255) => new(Rgb(hex, alpha));
    private static string Hex(Color color) => $"{color.R:X2}{color.G:X2}{color.B:X2}";

    private static Color Mix(Color a, Color b, double amount, byte alpha = 255)
    {
        byte Channel(byte x, byte y) => (byte)Math.Round(x + (y - x) * amount);
        return Color.FromArgb(alpha, Channel(a.R, b.R), Channel(a.G, b.G), Channel(a.B, b.B));
    }

    public SolidColorBrush TextBrush() => Brush(Foreground);

    // Text and visual markers need a stronger contrast than a translucent
    // hover swatch. Account for the raised highlights on tinted glass, too.
    public Color ReadableAccent()
    {
        if (Native) return Rgb(dark ? "60CDFF" : "00599D");
        static double Linear(byte value)
        {
            var s = value / 255d;
            return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4);
        }
        var color = Rgb(Accent);
        var end = dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
        for (int i = 0; i < 12; i++)
        {
            double luminance = .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
            if (dark ? luminance >= (Glass ? .62 : .48) : luminance <= (Glass ? .061 : .09)) break;
            color = Mix(color, end, .15);
        }
        return color;
    }

    public SolidColorBrush Highlight(bool pressed = false)
    {
        if (Native)
            return Brush(dark ? "FFFFFF" : "000000", (byte)(dark ? pressed ? 26 : 16 : pressed ? 18 : 11));
        // A white accent on a dark menu (or the opposite) still needs a
        // legible label. Limit the opacity of custom swatches accordingly.
        var color = Rgb(Accent);
        var brightness = (color.R * .21 + color.G * .72 + color.B * .07) / 255;
        if (dark && brightness < .32) color = Mix(color, Microsoft.UI.Colors.White, (.32 - brightness) / (1 - brightness));
        if (!dark && brightness > .55) color = Mix(color, Microsoft.UI.Colors.Black, 1 - .55 / brightness);
        var alpha = dark ? (pressed ? 132 : 90) * (1 - .8 * brightness)
            : (pressed ? 44 : 29) * (1 + .75 * brightness);
        color.A = (byte)alpha;
        return new(color);
    }

    public Border Separator(Brush fallback) => new()
    {
        Background = Native ? Brush(dark ? "FFFFFF" : "000000", 25) :
            Glass ? Brush(Stroke, dark ? (byte)105 : (byte)164) : fallback,
        Height = 1, Visibility = ShowDividers ? Visibility.Visible : Visibility.Collapsed,
        Margin = Native ? Classic ? new(6, 3, 6, 3) : new(-4, 4, -4, 4) : new(9, 6, 9, 6)
    };

    // The native scrollbar overlays the viewport. Keep its whole hit target
    // clear of menu rows, even while the thumb is collapsed or fading out.
    public static void ReserveScrollBar(ScrollViewer view)
    {
        static void Update(ScrollViewer viewer)
        {
            bool overflow = viewer.ComputedVerticalScrollBarVisibility == Visibility.Visible;
            viewer.Padding = new(0, 0, overflow ? PopupPlacement.ScrollBarWidth : 0, 0);
            // Reuse part of the frame inset, leaving space at the rounded edge.
            viewer.Margin = new(0, 0, overflow ? -PopupPlacement.ScrollBarOverhang : 0, 0);
        }
        Update(view);
        view.RegisterPropertyChangedCallback(ScrollViewer.ComputedVerticalScrollBarVisibilityProperty,
            static (sender, _) => Update((ScrollViewer)sender));
    }

    public static void ShowFullTitleWhenTrimmed(TextBlock label)
    {
        label.IsTextTrimmedChanged += static (text, _) =>
            ToolTipService.SetToolTip(text, text.IsTextTrimmed ? text.Text : null);
    }

    public Grid Row(string name, FrameworkElement icon, bool group, bool check = false, bool back = false)
    {
        var row = new Grid { ColumnSpacing = ColumnSpacing };
        if (ShowIcons || back)
        {
            row.ColumnDefinitions.Add(new() { Width = new(IconColumnWidth) });
            row.Children.Add(icon);
        }
        int textColumn = row.ColumnDefinitions.Count;
        row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new() { Width = new(Native ? 12 : 16) });
        var title = new TextBlock
        {
            Text = name, FontSize = FontSize, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        if (Classic) title.FontFamily = new FontFamily("Segoe UI");
        if (Bold) title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        ShowFullTitleWhenTrimmed(title);
        Grid.SetColumn(title, textColumn);
        row.Children.Add(title);
        if (group || check && !ShowIcons)
        {
            var arrow = new FontIcon
            {
                Glyph = group ? "\uE76C" : "\uE73E", FontSize = Native ? 11 : 13, FontFamily = new FontFamily("Segoe Fluent Icons")
            };
            Grid.SetColumn(arrow, textColumn + 1);
            row.Children.Add(arrow);
        }
        return row;
    }
}
