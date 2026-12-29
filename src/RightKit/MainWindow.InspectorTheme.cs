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
        skin.ApplyFrame(card, true, false, inspector: true);
        var secondary = Brush(dark ? "DDE8F2" : "374B5C");
        var divider = Brush(skin.Stroke, dark ? (byte)96 : (byte)158);

        var color = skin.ReadableAccent();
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
        resources["ComboBoxBorderBrush"] = Brush(skin.Stroke, dark ? (byte)132 : (byte)196);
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
            Child = WithHistoryIcon(Icon(warning ? "\uE7BA" : "\uE81C", 18, ink),
                Text(message, 14, false, caution ? ink : colors.Text, true))
        };
    }
}
