using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;

namespace RightKit.Core;

// Coodesker can paint its own desktop command without registering a shell
// verb. This inventory entry describes the provider, never an editable verb.
public static partial class Coodesker
{
    public const string EntryId = "external:coodesker:desktop";
    private const string English = "Coodesker", Chinese = "酷呆桌面";
    private static readonly string[] Executables = ["coodesker-x64.exe", "coodesker.exe", "coodesker-x86.exe", "coodesker-arm64.exe"];
    private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;

    public static bool IsEntry(MenuEntry item) => item is
        { Id: EntryId, Kind: EntryKind.External, Scene: Scene.Desktop, Surface: Surface.Classic,
            Caps: Capability.None or Capability.Hide };

    public static string ProductName(Language language) => ProductName(language.Culture);
    private static string ProductName(CultureInfo culture) => culture.TwoLetterISOLanguageName == "zh" ? Chinese : English;
    internal static string Alias(MenuEntry item) => !IsEntry(item) ? "" : item.Name == Chinese ? English : Chinese;

    public static MenuEntry Localize(MenuEntry item, Language language) =>
        IsEntry(item) ? item with { Name = ProductName(language) } : item;

    // Only the classic desktop inventory calls this, on its cached worker.
    // Matching search terms and opening a real popup never probe the system.
    internal static void IncludeDesktop(List<MenuEntry> rows)
    {
        var image = RunningImage();
        IncludeDesktop(rows, image, image == null && Installed(), TryReadVisibility(image));
    }

    internal static void IncludeDesktop(List<MenuEntry> rows, string? image, bool installed,
        RegistrySnapshot? visibility = null)
    {
        if (!IsImage(image)) image = null;
        if (image == null && !installed) return;
        // Preserve genuine registrations and all their existing capabilities.
        // A caption, an arbitrary argument or a generic Native-x64.dll alone
        // is insufficient to identify the owning application.
        foreach (var row in rows)
        {
            if (IsEntry(row)) return;
            if (row.Scene != Scene.Desktop || row.Surface != Surface.Classic) continue;
            if (row.Kind == EntryKind.Static && IsImage(CommandImage(row.Command))) return;
            if (row.Kind == EntryKind.Handler && image != null && IsProduct(row.Name) &&
                IgnoreCase.Equals(Path.GetDirectoryName(row.Icon), Path.GetDirectoryName(image))) return;
        }
        if (image == null || !ValidVisibility(visibility)) visibility = null;
        rows.Insert(0, new()
        {
            Id = EntryId, Name = ProductName(CultureInfo.CurrentUICulture),
            Scene = Scene.Desktop, Surface = Surface.Classic, Kind = EntryKind.External,
            Caps = visibility == null ? Capability.None : Capability.Hide,
            ExternalVisibility = visibility, Hidden = visibility?.Value == "0",
            Locations = [nameof(Scene.Desktop)], Icon = image ?? ""
        });
    }

    private static string CommandImage(string command)
    {
        var value = command.TrimStart();
        if (value.StartsWith('"'))
        {
            int end = value.IndexOf('"', 1);
            return end > 1 ? value[1..end] : "";
        }
        int space = value.IndexOfAny([' ', '\t']);
        return space < 0 ? value : value[..space];
    }

    private static bool IsImage(string? path) => path is { Length: >= 4 } &&
        char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\' &&
        Executables.Contains(Path.GetFileName(path), IgnoreCase);

    private static bool IsProduct(string? name) => IgnoreCase.Equals(name, English) || name == Chinese;

    internal static bool IsInstallation(string? name, string? publisher) =>
        IsProduct(name?.Trim()) && (IsProduct(publisher?.Trim()) || IgnoreCase.Equals(publisher?.Trim(), "www.coodesker.com"));

    private static string? RunningImage()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            int session = self.SessionId;
            foreach (var executable in Executables)
            {
                var candidates = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
                try
                {
                    foreach (var process in candidates)
                    {
                        try
                        {
                            if (process.SessionId != session) continue;
                            var path = process.MainModule?.FileName;
                            if (IsImage(path)) return path;
                        }
                        catch (Exception e) when (Compatibility.ReadFailed(e) ||
                            e is InvalidOperationException or NotSupportedException) { /* exited or inaccessible */ }
                    }
                }
                finally { foreach (var process in candidates) process.Dispose(); }
            }
        }
        catch (Exception e) when (Compatibility.ReadFailed(e) ||
            e is InvalidOperationException or NotSupportedException) { /* fall back to install metadata */ }
        return null;
    }

    private static bool Installed()
    {
        const string uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
        // The Steam edition has a numeric uninstall key. Never follow paths
        // or execute commands taken from an uninstall record.
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                foreach (var id in new[] { "Steam App 2442500", "Coodesker", "Coodesker_is1" })
                {
                    using var key = root.OpenSubKey(uninstall + id);
                    if (key == null) continue;
                    string? Read(string value) => key.GetValue(value, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    if (IsInstallation(Read("DisplayName"), Read("Publisher"))) return true;
                }
            }
            catch (Exception e) when (Compatibility.ReadFailed(e)) { /* optional inventory */ }
        }
        return false;
    }
}
