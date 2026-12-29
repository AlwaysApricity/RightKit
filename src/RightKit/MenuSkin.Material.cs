using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace RightKit;

internal sealed partial class MenuSkin
{
    public void ApplyFrame(Border frame, bool translucent, bool highContrast, bool inspector = false, bool preview = false)
    {
        frame.CornerRadius = new(Radius);
        if (!inspector) frame.Padding = new(Padding);
        frame.BorderThickness = new(highContrast ? Math.Max(1, BorderWidth) : BorderWidth);
        frame.BackgroundSizing = Glass ? BackgroundSizing.OuterBorderEdge : BackgroundSizing.InnerBorderEdge;
        var ui = new UISettings();
        if (highContrast)
        {
            frame.RequestedTheme = ElementTheme.Default;
            frame.Background = new SolidColorBrush(ui.GetColorValue(UIColorType.Background));
            frame.BorderBrush = new SolidColorBrush(ui.GetColorValue(UIColorType.Foreground));
            RemoveLights(frame);
            return;
        }
        frame.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        byte alpha = translucent && ui.AdvancedEffectsEnabled ? FillAlpha : (byte)255;
        // The in-app landscape has no desktop blur behind the native styles.
        // Increase opacity there, without undoing the system's opaque fallback.
        if (preview && Native) alpha = Math.Max(alpha, (byte)235);
        if (inspector) alpha = Math.Max(alpha, Glass ? (byte)232 : (byte)246);
        if (!Glass)
        {
            frame.BorderBrush = Brush(Stroke, (byte)(Native ? 220 : dark ? 150 : 200));
            frame.Background = Brush(Fill, alpha);
            RemoveLights(frame);
            return;
        }

        // A passive, fixed number of brushes per frame. The desktop supplies
        // the actual blur in the popup. The sample uses the same tinted film
        // and highlights over its landscape, without sampling screen pixels.
        Color fill = Rgb(Fill), tint = Rgb(style.TintHex.Length > 0 ? style.TintHex : "89CBE8");
        Color cool = Rgb(Accent);
        // Long paths and small explanatory labels in the inspector need a
        // quieter surface than the larger menu rows beside it.
        Color Film(Color tone, double weight, int extra = 0) =>
            Mix(fill, tone, inspector ? weight * .3 : weight, (byte)Math.Min(255, alpha + extra));
        frame.Background = new LinearGradientBrush
        {
            StartPoint = new(0, 0), EndPoint = new(.88, 1),
            GradientStops =
            {
                new() { Offset = 0, Color = Film(tint, .18, 36) },
                new() { Offset = .29, Color = Film(tint, .05, 12) },
                new() { Offset = .53, Color = Film(cool, .07) },
                new() { Offset = .81, Color = Film(tint, .19, 17) },
                new() { Offset = 1, Color = Film(cool, .08, 32) }
            }
        };
        frame.BorderBrush = new LinearGradientBrush
        {
            StartPoint = new(.25, 0), EndPoint = new(.68, 1),
            GradientStops =
            {
                new() { Offset = 0, Color = Rgb("F2FCFF", dark ? (byte)184 : (byte)252) },
                new() { Offset = .23, Color = Mix(tint, Rgb("F2FCFF"), .58, 168) },
                new() { Offset = .62, Color = Rgb(Stroke, 128) },
                new() { Offset = 1, Color = Mix(tint, Rgb("D5FAFF"), .68, 215) }
            }
        };
        AddLights(frame, inspector);
    }

    // Keep both reflections behind the scroll viewer so they never move
    // with the commands or interfere with pointer capture and drag targets.
    private const string LightsTag = "RightKit.Glass";
    private static void RemoveLights(Border frame)
    {
        if (frame.Child is not Grid { Tag: LightsTag } layers) return;
        var viewer = layers.Children[2];
        layers.Children.RemoveAt(2);
        frame.Child = viewer;
    }

    private void AddLights(Border frame, bool inspector)
    {
        if (frame.Child == null) return;
        if (frame.Child is not Grid { Tag: LightsTag } layers)
        {
            var viewer = frame.Child;
            frame.Child = null;
            layers = new Grid { Tag = LightsTag, Children = { new Border(), new Border(), viewer } };
            frame.Child = layers;
        }
        var pad = frame.Padding;
        void Light(int index, Point center, double radius, string hex, byte alpha)
        {
            var layer = (Border)layers.Children[index];
            layer.IsHitTestVisible = false;
            layer.Margin = new(-pad.Left, -pad.Top, -pad.Right, -pad.Bottom);
            layer.CornerRadius = new(Math.Max(0, Radius - BorderWidth));
            layer.Background = new RadialGradientBrush
            {
                Center = center, GradientOrigin = center, RadiusX = radius, RadiusY = radius * .64,
                GradientStops =
                {
                    new() { Offset = 0, Color = Rgb(hex, inspector ? (byte)(alpha / 2) : alpha) },
                    new() { Offset = 1, Color = Rgb(hex, 0) }
                }
            };
        }
        Light(0, new(.1, 0), .94, "F3FCFF", dark ? (byte)34 : (byte)192);
        Light(1, new(.94, 1), .89, "41E4D6", dark ? (byte)46 : (byte)85);
    }
}
