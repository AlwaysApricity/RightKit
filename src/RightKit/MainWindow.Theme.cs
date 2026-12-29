using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace RightKit;

public sealed partial class MainWindow
{
    private const string DarkBackground = "181818";
    private SolidColorBrush Ink => Themed("172631", "F3F3F3");
    private SolidColorBrush Muted => Themed("536675", "B9C4CA");
    private SolidColorBrush Teal => Themed("006C68", "7DE1D5");
    private SolidColorBrush Hairline => Themed("DCE4E7", "3A3A3A");
    private SolidColorBrush CardFill => Themed("FFFFFF", "242424");
    private SolidColorBrush AccentTint => Themed("E1F3EF", "1E3936");

    // Share the small manager palette, not the user's menu colors. Updating
    // brushes in place preserves focus, scrolling and uncommitted text.
    private readonly Dictionary<(string Light, string Dark, byte Alpha), SolidColorBrush> themeBrushes = [];

    private SolidColorBrush Themed(string light, string dark, byte alpha = 255)
    {
        var key = (light, dark, alpha);
        if (!themeBrushes.TryGetValue(key, out var brush))
            themeBrushes[key] = brush = Brush(Root.ActualTheme == ElementTheme.Dark ? dark : light, alpha);
        return brush;
    }

    private void InitializeTheme()
    {
        var lightBackground = Root.Background;
        var darkBackground = Brush(DarkBackground);
        Workspace.Background = Themed("F8FAFB", DarkBackground);
        Workspace.BorderBrush = Themed("D5DFE2", "353535");
        Bottom.BorderBrush = Hairline;
        void RefreshTheme()
        {
            bool dark = Root.ActualTheme == ElementTheme.Dark;
            foreach (var (key, brush) in themeBrushes)
                brush.Color = Rgb(dark ? key.Dark : key.Light, key.Alpha);
            Root.Background = dark ? darkBackground : lightBackground;
            var title = AppWindow.TitleBar;
            title.ButtonForegroundColor = title.ButtonHoverForegroundColor = Ink.Color;
            title.ButtonInactiveForegroundColor = title.ButtonPressedForegroundColor = Muted.Color;
            title.ButtonHoverBackgroundColor = Rgb(dark ? "343434" : "D6E2E5");
            title.ButtonPressedBackgroundColor = Rgb(dark ? "404040" : "C8DADC");
        }
        Root.ActualThemeChanged += (_, _) => RefreshTheme();
        ApplyManagerTheme();
        RefreshTheme();
    }

    private void ApplyManagerTheme() => Root.RequestedTheme = prefs.AppTheme switch
    {
        ManagerTheme.Light => ElementTheme.Light,
        ManagerTheme.Dark => ElementTheme.Dark,
        _ => ElementTheme.Default
    };
}
