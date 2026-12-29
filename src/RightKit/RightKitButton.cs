using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace RightKit;

internal sealed partial class RightKitButton : Button
{
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        DisableBackgroundFade(this);
    }

    // Default, accent and subtle buttons fade their template root independently.
    // Keep WinUI's state changes and focus visuals, but clear hover immediately.
    internal static void DisableBackgroundFade(Button button)
    {
        if (VisualTreeHelper.GetChildrenCount(button) > 0 &&
            VisualTreeHelper.GetChild(button, 0) is ContentPresenter { Name: "ContentPresenter" } presenter)
            presenter.BackgroundTransition = null;
    }
}
