using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using RightKit.Core;

namespace RightKit;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // A fresh Shell context is required on every click. This helper
        // owns no XAML windows, so skip WinUI startup on the hot path.
        if (args is ["--native-session"])
        {
            try { NativeSession.Run(); }
            catch (Exception) { /* Closing the pipe signals the caller to fall back. */ }
            return;
        }
        XamlGeneratedProgram.XamlGeneratedMain();
    }
}

public partial class App : Application
{
    internal static readonly string DataPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RightKit");
    private Window? window;
    private ManagerInstance? instance;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Log(e.Exception);
    }

    internal static void Log(Exception error)
    {
        try
        {
            Directory.CreateDirectory(DataPath);
            File.WriteAllText(Path.Combine(DataPath, "last-error.log"), $"{DateTimeOffset.Now:O}\n{error}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var cli = Environment.GetCommandLineArgs();
        if (cli is [_, "--classic-host"])
        {
            try { ClassicHost.Run(); }
            catch (Exception) { /* A closed pipe signals fallback to Explorer. */ }
            Exit();
            return;
        }
        var prefs = Preferences.Load(DataPath, Log);
        var store = new TransactionStore(DataPath);
        try
        {
            if (prefs.MenuEnabled && cli.Length == 4 && cli[1] == "--menu" && Enum.TryParse<Scene>(cli[2], out var scene)
                && scene is Scene.File or Scene.Folder or Scene.Background or Scene.Drive)
            {
                if (!Path.IsPathFullyQualified(cli[3])) { Exit(); return; }
                var path = Path.GetFullPath(cli[3]);
                if (scene == Scene.Background && string.Equals(Path.TrimEndingDirectorySeparator(path),
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), StringComparison.OrdinalIgnoreCase))
                    scene = Scene.Desktop;
                window = new PopupWindow(Layout.Parse(store.ReadLayout()), new(prefs.Language), scene, [path]);
            }
            else if (prefs.MenuEnabled && cli.Length > 1 && Launcher.Classify(cli[1..]) is { } selection)
            {
                window = new PopupWindow(Layout.Parse(store.ReadLayout()), new(prefs.Language), selection, cli[1..]);
            }
            else
            {
                bool signIn = cli is [_, "--startup"];
                // An old Run command must not reactivate a previous portable
                // copy after the user has moved or disabled the startup item.
                if (signIn && new LoginStartup(Environment.ProcessPath!).Status != LoginStatus.Enabled)
                {
                    Exit();
                    return;
                }
                instance = ManagerInstance.Acquire(signIn);
                if (instance == null) { Exit(); return; }
                var manager = new MainWindow(store, prefs);
                window = manager;
                var queue = manager.DispatcherQueue;
                instance.Listen(() =>
                {
                    // Another copy may be starting just as the UI thread exits.
                    try
                    {
                        queue.TryEnqueue(DispatcherQueuePriority.High, () =>
                        {
                            try { manager.ShowManager(); }
                            catch (Exception error) { Log(error); }
                        });
                    }
                    catch (Exception error) { Log(error); }
                });
                manager.Closed += (_, _) => instance?.Dispose();
                manager.BeginSession(signIn);
                return;
            }
            window.Activate();
        }
        catch (Exception e)
        {
            Log(e);
            instance?.Dispose();
            window = new Window
            {
                Title = "RightKit",
                Content = new Microsoft.UI.Xaml.Controls.TextBlock
                {
                    Margin = new(32), Text = new Language(prefs.Language)["Unavailable"] + "\n" + DataPath
                }
            };
            window.Activate();
        }
    }
}
