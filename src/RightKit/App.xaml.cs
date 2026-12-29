using Microsoft.UI.Xaml;
namespace RightKit;
public partial class App : Application
{
    private Window? window;
    public App() { InitializeComponent(); }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window = new Window { Title = "RightKit" };
        window.Activate();
    }
}
