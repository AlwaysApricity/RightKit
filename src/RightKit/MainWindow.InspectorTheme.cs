using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace RightKit;

public sealed partial class MainWindow
{
    private sealed record InspectorColors(SolidColorBrush Text, SolidColorBrush Secondary,
        SolidColorBrush Accent, SolidColorBrush Divider, SolidColorBrush? Note = null, bool Contrast = false);

    private InspectorColors StyleInspector(Border card)
    {
        if (!ShadowMenu) return new(Ink, Muted, Teal, Hairline);
        if (new AccessibilitySettings().HighContrast)
        {
            var system = new UISettings();
            var ink = new SolidColorBrush(system.GetColorValue(UIColorType.Foreground));
            var fill = new SolidColorBrush(system.GetColorValue(UIColorType.Background));
            card.Background = fill;
            card.BorderBrush = ink;
            return new(ink, ink, ink, ink, fill, true);
        }

        bool dark = DarkMenu;
        var skin = new MenuSkin(editor.Current.Layout.Style, dark);
        card.CornerRadius = new(skin.Radius);
        card.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        // Cap translucency over the landscape so small, selectable paths stay legible.
        card.Background = Brush(skin.Fill, Math.Max(skin.FillAlpha, (byte)246));
        card.BorderBrush = Brush(skin.Stroke, dark ? (byte)132 : (byte)196);
        var secondary = Brush(dark ? "CFDBE6" : "536675");
        var divider = Brush(skin.Stroke, dark ? (byte)96 : (byte)158);

        // Menu swatches are translucent hover fills. Lift them for dark surfaces
        // or deepen them for light ones before using them for text and buttons.
        var swatch = skin.Highlight().Color;
        byte Tone(byte value) => (byte)Math.Round(dark ? Math.Min(255, 82 + value * .92) : value * .73);
        var color = skin.Native ? Rgb(dark ? "60CDFF" : "00599D") :
            Color.FromArgb(255, Tone(swatch.R), Tone(swatch.G), Tone(swatch.B));
        SolidColorBrush Tint(byte alpha) => new(Color.FromArgb(alpha, color.R, color.G, color.B));
        var accent = new SolidColorBrush(color);
        var note = Tint(28);

        // Keep WinUI's templates, focus indicators and disabled states. Limit
        // overrides to this card, including the picker flyout and scroll viewer.
        var resources = card.Resources;
        resources["AccentButtonBackground"] = accent;
        resources["AccentButtonBackgroundPointerOver"] = Tint(234);
        resources["AccentButtonBackgroundPressed"] = Tint(220);
        resources["AccentButtonForeground"] = resources["AccentButtonForegroundPointerOver"] =
            resources["AccentButtonForegroundPressed"] = Brush(dark ? "151515" : "FFFFFF");
        resources["ComboBoxBorderBrush"] = card.BorderBrush;
        resources["ComboBoxBorderBrushPointerOver"] = accent;
        resources["ComboBoxDropDownGlyphForeground"] = secondary;
        resources["ComboBoxDropDownBackground"] = Brush(skin.Fill);
        resources["ComboBoxItemPillFillBrush"] = accent;
        resources["ComboBoxItemBackgroundSelected"] = resources["ComboBoxItemBackgroundSelectedUnfocused"] = note;
        resources["ComboBoxItemBackgroundSelectedPointerOver"] = Tint(42);
        resources["ComboBoxItemBackgroundSelectedPressed"] = Tint(58);
        resources["ScrollBarPanningThumbBackground"] = Tint(174);
        resources["ScrollBarThumbBackground"] = accent;
        resources["ScrollBarTrackFill"] = Tint(12);
        resources["ScrollBarTrackFillPointerOver"] = Tint(20);
        return new(skin.TextBrush(), secondary, accent, divider, note);
    }

    private Border InspectorNote(InspectorColors colors, string message, bool warning = false)
    {
        if (colors.Note == null) return HistoryNote(message, warning);
        var caution = warning && !colors.Contrast;
        var ink = caution ? Brush(DarkMenu ? "FFD798" : "855214") : colors.Accent;
        return new Border
        {
            Background = caution ? Brush(DarkMenu ? "43331C" : "FFF3DD") : colors.Note,
            CornerRadius = PanelCorners, Padding = new(16, 12, 16, 12),
            Child = WithHistoryIcon(Icon(warning ? "\uE7BA" : "\uE81C", 18, ink), Text(message, 14, false, ink, true))
        };
    }
}
