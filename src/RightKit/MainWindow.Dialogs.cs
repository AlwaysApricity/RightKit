using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RightKit.Core;

namespace RightKit;

public sealed partial class MainWindow
{
    private sealed partial class RightKitDialog : ContentDialog
    {
        public RightKitDialog()
        {
            // The dialog template creates its own standard buttons.
            Opened += (_, _) =>
            {
                foreach (var name in new[] { "PrimaryButton", "SecondaryButton", "CloseButton" })
                    if (GetTemplateChild(name) is Button button)
                        RightKitButton.DisableBackgroundFade(button);
            };
        }
    }

    // The native template owns the title, 24-DIP insets, command bar and focus
    // handling. Constrain only the body so its buttons always stay in view.
    private ContentDialog CreateDialog(string title, string primary, FrameworkElement content,
        string? secondary = null, ContentDialogButton defaultButton = ContentDialogButton.None,
        FrameworkElement? choices = null)
    {
        FrameworkElement body;
        if (choices == null) body = Scroll(content);
        else
        {
            // Keep filters or validation fixed above the scrollable body.
            // A collapsed validation message must not reserve an empty gap.
            var grid = new Grid();
            content.Margin = new(0, 0, 0, 12);
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
            grid.Children.Add(content);
            Grid.SetRow(choices, 1);
            grid.Children.Add(choices);
            body = grid;
        }
        if ((choices ?? body) is ScrollViewer viewer) MenuSkin.ReserveScrollBar(viewer);
        var dialog = new RightKitDialog
        {
            XamlRoot = Root.XamlRoot, Language = Root.Language, RequestedTheme = Root.RequestedTheme, CornerRadius = PanelCorners,
            Title = title, Content = body, PrimaryButtonText = primary, SecondaryButtonText = secondary ?? "",
            CloseButtonText = T("Cancel"), DefaultButton = defaultButton
        };
        void FitBody()
        {
            body.Width = Math.Clamp(Root.ActualWidth - 96, 0, 448);
            body.MaxHeight = Math.Clamp(Root.ActualHeight - 224, 96, 520);
        }
        void ResizeBody(object sender, SizeChangedEventArgs args) => FitBody();
        FitBody();
        dialog.Opened += (_, _) => Root.SizeChanged += ResizeBody;
        dialog.Closed += (_, _) => Root.SizeChanged -= ResizeBody;
        return dialog;
    }

    private Grid SelectionBar(ContentDialog dialog, List<(CheckBox Box, MenuEntry Entry)> choices, out Action sync)
    {
        var all = new CheckBox { Content = T("SelectAll") };
        var count = DialogText("", true, Teal);
        bool changingAll = false;
        void Sync()
        {
            if (changingAll) return;
            int selectedCount = choices.Count(c => c.Box.IsChecked == true);
            count.Text = string.Format(lang.Culture, T("BatchSelected"), selectedCount, choices.Count);
            all.IsEnabled = choices.Count > 0;
            all.IsChecked = selectedCount == 0 ? false : selectedCount == choices.Count ? true : null;
            dialog.IsPrimaryButtonEnabled = selectedCount > 0;
        }
        all.Click += (_, _) =>
        {
            // WinUI toggles the header before Click. Resolve a partial selection
            // from the rows so the next click always selects the remaining rows.
            bool select = choices.Any(c => c.Box.IsChecked != true);
            changingAll = true;
            try { foreach (var (box, _) in choices) box.IsChecked = select; }
            finally { changingAll = false; }
            Sync();
        };
        sync = Sync;
        return Row(all, count);
    }

    private TextBlock DialogText(string text, bool strong = false, SolidColorBrush? color = null)
    {
        var block = Text(text, 14, strong, color, true);
        block.TextTrimming = TextTrimming.None;
        return block;
    }

    private StackPanel DialogSummary(string summary, string description)
    {
        var panel = Stack(spacing: 8);
        panel.Children.Add(DialogText(summary, true));
        panel.Children.Add(DialogText(description, color: Muted));
        return panel;
    }

    private Grid DialogAppLabel(MenuEntry item)
    {
        var label = new Grid { ColumnSpacing = 12 };
        label.ColumnDefinitions.Add(new() { Width = new(20) });
        label.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        label.Children.Add(ShellIcon.Create(item, 20));
        var name = DialogText(item.Name);
        Grid.SetColumn(name, 1);
        label.Children.Add(name);
        return label;
    }
}
