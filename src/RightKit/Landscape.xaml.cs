using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace RightKit;
public sealed partial class Landscape : UserControl
{
    public Landscape() => InitializeComponent();
    public bool Night { set => Dusk.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }
}
