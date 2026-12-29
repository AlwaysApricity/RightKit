using Microsoft.Win32;
using System.Diagnostics;
using System.Security;

namespace RightKit.Core;

/// <summary>
/// Read-only inventory. Neither an installation record nor a file on disk proves
/// that a tool paints a particular context menu. Do not use this as an activation flag.
/// </summary>
public static class Compatibility
{
    private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    public static IReadOnlyList<DetectedTool> Detect()
    {
        var result = new Dictionary<string, DetectedTool>(StringComparer.OrdinalIgnoreCase);
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = root.OpenSubKey(Uninstall);
                if (uninstall == null) continue;
                foreach (var id in uninstall.GetSubKeyNames())
                {
                    try
                    {
                        using var item = uninstall.OpenSubKey(id);
                        if (item == null) continue;
                        var name = Identify(Read(item, "DisplayName"), Read(item, "Publisher"));
                        if (name == null) continue;
                        var version = Read(item, "DisplayVersion");
                        if (!result.TryGetValue(name, out var existing) || existing.Version.Length == 0)
                            result[name] = new(name, version);
                    }
                    catch (Exception error) when (ReadFailed(error)) { /* Uninstall in progress. */ }
                }
            }
            catch (Exception error) when (ReadFailed(error)) { /* Check remaining registry views. */ }
        }

        // Use only fixed installation locations. Never launch the uninstaller or
        // follow an executable path supplied by a third-party uninstall record.
        foreach (var scope in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ProgramFiles })
        {
            if (result.TryGetValue("StartAllBack", out var tool) && tool.Version.Length != 0) break;
            var root = Environment.GetFolderPath(scope);
            if (root.Length == 0) continue;
            var file = Path.Combine(root, "StartAllBack", "StartAllBackX64.dll");
            try
            {
                if (File.Exists(file))
                    result["StartAllBack"] = new("StartAllBack", FileVersionInfo.GetVersionInfo(file).ProductVersion ?? "");
            }
            catch (Exception error) when (ReadFailed(error)) { }
        }
        return result.Values.OrderByDescending(t => t.Name == "StartAllBack").ThenBy(t => t.Name).ToArray();
    }

    internal static string? Identify(string displayName, string publisher)
    {
        var title = displayName.Trim();
        foreach (var name in new[] { "StartAllBack", "StartIsBack", "ExplorerPatcher", "Nilesoft Shell", "Open-Shell", "Open Shell", "Classic Shell" })
        {
            if (!title.StartsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
            if (title.Length > name.Length && !char.IsWhiteSpace(title[name.Length]) && title[name.Length] is not ('+' or '-'))
                continue;
            return name == "Open Shell" ? "Open-Shell" : name;
        }
        return title.Equals("Shell", StringComparison.OrdinalIgnoreCase) &&
               publisher.Contains("Nilesoft", StringComparison.OrdinalIgnoreCase) ? "Nilesoft Shell" : null;
    }

    private static string Read(RegistryKey key, string name) =>
        (key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string)?.Trim() ?? "";

    internal static bool ReadFailed(Exception error) =>
        error is UnauthorizedAccessException or SecurityException or IOException or System.ComponentModel.Win32Exception;
}
