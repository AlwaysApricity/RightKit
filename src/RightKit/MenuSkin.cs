using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RightKit.Core;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace RightKit;

/// <summary>Shared geometry and materials for the popup, sample and menu editor. Sizes are in DIPs.</summary>
internal sealed class MenuSkin(Appearance style, bool dark)
{
    internal static readonly string[] Palette = ["006C68", "3079BD", "5D55AB", "B75584", "C86834", "4F647C"];
    private bool Classic => style.ActiveLook == MenuLook.Classic;
    public bool Native => style.ActiveLook != MenuLook.Custom;
    public double Radius => Native ? Classic ? 5 : 8 : Math.Clamp(style.Radius, 0, 32);
    public double RowRadius => Native ? Classic ? 2 : 4 : Math.Clamp(Radius / 2, 0, 8);
    public double RowHeight => Native ? Classic ? 23 : 32 : 34 + Math.Clamp(style.Gap, 0, 24);
    public double FontSize => Native ? Classic ? 12 : 14 : 15;
    public double IconSize => Native ? 16 : 18;
    public double Padding => Native ? 4 : 7;
    public double ColumnSpacing => Native ? Classic ? 8 : 12 : 11;
    public double RowInset => Native ? Classic ? 6 : 8 : 10;
    public double MinWidth => Native ? Classic ? 216 : 260 : 342;
    public double MaxWidth => Native ? 448 : 342;
    public string Foreground => Native ? dark ? "FFFFFF" : Classic ? "000000" : "1A1A1A" : dark ? "F4F7FB" : "172631";
    public string Fill => Native ? dark ? "282828" : "F9F9F9" : dark ? "172437" : "FBFDFE";
    public string Stroke => Native ? dark ? "494949" : "D4D4D4" : dark ? "8092A7" : "C1CDD2";
    public byte FillAlpha => Native ? (byte)(Classic ? 96 : 128)
        : (byte)Math.Round(255 * (1 - Math.Clamp(style.Transparency, 0, 60) / 100d));

    private static SolidColorBrush Brush(string hex, byte alpha = 255)
    {
        var rgb = Convert.ToInt32(hex, 16);
        return new(Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }

    public SolidColorBrush TextBrush() => Brush(Foreground);

    public SolidColorBrush Highlight(bool pressed = false)
    {
        if (Native)
            return Brush(dark ? "FFFFFF" : "000000", (byte)(dark ? pressed ? 26 : 16 : pressed ? 18 : 11));
        return Brush(Palette[Math.Clamp(style.Color, 0, Palette.Length - 1)],
            (byte)(dark ? pressed ? 166 : 116 : pressed ? 92 : 41));
    }

    public void ApplyFrame(Border frame, bool translucent, bool highContrast)
    {
        frame.CornerRadius = new(Radius);
        frame.Padding = new(Padding);
        frame.BorderThickness = new(1);
        if (highContrast)
        {
            var ui = new UISettings();
            frame.Background = new SolidColorBrush(ui.GetColorValue(UIColorType.Background));
            frame.BorderBrush = new SolidColorBrush(ui.GetColorValue(UIColorType.Foreground));
            return;
        }
        frame.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        frame.BorderBrush = Brush(Stroke, (byte)(Native ? 220 : dark ? 150 : 200));
        frame.Background = Brush(Fill, translucent ? FillAlpha : (byte)255);
    }

    public Border Separator(Brush fallback) => new()
    {
        Background = Native ? Brush(dark ? "FFFFFF" : "000000", 25) : fallback,
        Height = 1,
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

    public Grid Row(string name, FrameworkElement icon, bool group)
    {
        var row = new Grid { ColumnSpacing = ColumnSpacing };
        row.ColumnDefinitions.Add(new() { Width = new(Native ? IconSize : 22) });
        row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new() { Width = new(Native ? 12 : 16) });
        row.Children.Add(icon);
        var title = new TextBlock
        {
            Text = name, FontSize = FontSize, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        if (Classic) title.FontFamily = new FontFamily("Segoe UI");
        ShowFullTitleWhenTrimmed(title);
        Grid.SetColumn(title, 1);
        row.Children.Add(title);
        if (group)
        {
            var arrow = new FontIcon
            {
                Glyph = "\uE76C", FontSize = Native ? 11 : 13, FontFamily = new FontFamily("Segoe Fluent Icons")
            };
            Grid.SetColumn(arrow, 2);
            row.Children.Add(arrow);
        }
        return row;
    }
}
