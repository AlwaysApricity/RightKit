using System.Text.Json;
using Microsoft.UI.Xaml;
using RightKit.Core;

namespace RightKit;

public partial class App : Application
{
    internal static readonly string DataPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RightKit");
    private Window? window;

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
        var prefs = Preferences.Load();
        var store = new TransactionStore(DataPath);
        var cli = Environment.GetCommandLineArgs();
        try
        {
            if (cli.Length == 4 && cli[1] == "--menu" && Enum.TryParse<Scene>(cli[2], out var scene)
                && scene is Scene.File or Scene.Folder or Scene.Background or Scene.Drive)
            {
                if (!Path.IsPathFullyQualified(cli[3])) { Exit(); return; }
                var path = Path.GetFullPath(cli[3]);
                if (scene == Scene.Background && string.Equals(Path.TrimEndingDirectorySeparator(path),
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), StringComparison.OrdinalIgnoreCase))
                    scene = Scene.Desktop;
                window = new PopupWindow(Layout.Parse(store.ReadLayout()), new(prefs.Language), scene, [path]);
            }
            else if (cli.Length > 1 && Launcher.Classify(cli[1..]) is { } selection)
            {
                window = new PopupWindow(Layout.Parse(store.ReadLayout()), new(prefs.Language), selection, cli[1..]);
            }
            else
            {
                window = new MainWindow(store, prefs);
            }
            window.Activate();
        }
        catch (Exception e)
        {
            Log(e);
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

internal sealed class Preferences
{
    public string Language { get; set; } = "";
    public bool Instant { get; set; }
    private static string FilePath => Path.Combine(App.DataPath, "preferences.json");
    internal static Preferences Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            App.Log(error);
            return new();
        }
    }

    internal void Save()
    {
        Directory.CreateDirectory(App.DataPath);
        var temp = FilePath + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, FilePath, true);
    }
}
