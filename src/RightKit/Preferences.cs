using System.Text.Json;

namespace RightKit;

// Persisted values. The original classic host stays opt-in independently of
// the route that asks Explorer itself to expand its context menu.
internal enum MenuProvider { Layout = 0, Explorer = 1, Classic = 2, ExplorerClassic = 3 }
internal enum ManagerTheme { System = 0, Light = 1, Dark = 2 }

internal sealed class Preferences
{
    public string Language { get; set; } = "";
    // Existing installations used an always-light manager. Menu themes live in Layout.
    public ManagerTheme AppTheme { get; set; } = ManagerTheme.Light;
    public bool Instant { get; set; }
    // Nullable only during deserialization. Older profiles did not have the
    // master switch, but an explicit default takeover is an existing opt-in.
    private bool? menuEnabled;
    public bool MenuEnabled { get => menuEnabled == true; set => menuEnabled = value; }
    public bool DefaultDirect { get; set; }
    public bool MinimizeToTray { get; set; }
    public MenuProvider Provider { get; set; }
    // Zero follows the window's compact or regular width. A narrow window
    // can temporarily display less without changing the preferred width.
    internal const int InspectorMin = 260, InspectorMax = 640;
    public int InspectorWidth { get; set; }

    private string _directory = "";

    public static Preferences Load(string directory, Action<Exception> log)
    {
        Preferences? result = null;
        var path = Path.Combine(directory, "preferences.json");
        try
        {
            if (File.Exists(path)) result = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path));
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            log(error);
        }
        result ??= new();
        result.menuEnabled ??= result.DefaultDirect;
        if (!result.MenuEnabled) result.DefaultDirect = false;
        if (!Enum.IsDefined(result.Provider)) result.Provider = MenuProvider.Explorer;
        if (!Enum.IsDefined(result.AppTheme)) result.AppTheme = ManagerTheme.Light;
        if (result.InspectorWidth is < InspectorMin or > InspectorMax) result.InspectorWidth = 0;
        result._directory = directory;
        return result;
    }

    public void Save()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "preferences.json");
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
