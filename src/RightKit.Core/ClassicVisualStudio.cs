using System.Text;

namespace RightKit.Core;

public static partial class ClassicMenus
{
    private static readonly string[] VisualStudioCommonFolders =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles)
    ];

    // AnyCode is the registry verb, not the text shown by Explorer. Limit
    // this exception to the matching launcher and its own localized resource.
    internal static bool IsVisualStudioVerb(string root, string verb, string command, string resource)
    {
        const string suffix = @"\VSLauncherUI.dll,-1002";
        if (!IgnoreCase.Equals(verb, "AnyCode") || !resource.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            return false;
        string arguments = root switch
        {
            Background => "\"%V\" source:ExplorerBackground",
            "Directory" => "\"%1\" source:Explorer",
            _ => ""
        };
        if (arguments.Length == 0) return false;
        foreach (var common in VisualStudioCommonFolders)
        {
            if (!LocalPath(common)) continue;
            var folder = Path.Combine(common, @"Microsoft Shared\MSEnv");
            if (!IgnoreCase.Equals(command, $"\"{folder}\\VSLauncher.exe\" {arguments}")) continue;
            string prefix = $"@{folder}\\";
            int length = resource.Length - prefix.Length - suffix.Length;
            if (length is not (4 or 5) || !resource.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            var locale = resource.AsSpan(prefix.Length, length);
            return locale[0] != '0' && !locale.ContainsAnyExceptInRange('0', '9') && ushort.TryParse(locale, out _);
        }
        return false;
    }

    internal static (string Name, string ShellCaption) VerbCaption(string root, string verb, string command,
        string defaultValue, string muiVerb)
    {
        string overridden = Resolve(muiVerb, "");
        if (overridden.Length != 0) return (MenuLabel(overridden), "");
        if (IgnoreCase.Equals(verb, "AnyCode"))
        {
            string? resource = IsVisualStudioVerb(root, verb, command, muiVerb) ? muiVerb
                : IsVisualStudioVerb(root, verb, command, defaultValue) ? defaultValue : null;
            if (resource != null && VisualStudioCaption(resource) is { } caption)
                return (MenuLabel(caption), StripAccelerators(caption));
        }
        return (MenuLabel(Resolve(defaultValue, verb)), "");
    }

    private static string? VisualStudioCaption(string resource)
    {
        // Keep a missing language pack or a redirected file from making
        // the registration disappear. The generic resolver stays system-only.
        try
        {
            string path = resource[1..resource.LastIndexOf(',')];
            for (string? current = path; current != null && current.Length > 3; current = Path.GetDirectoryName(current))
                if ((File.GetAttributes(current) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    return null;
            var buffer = new StringBuilder(1024);
            return SHLoadIndirectString(resource, buffer, buffer.Capacity, IntPtr.Zero) == 0 && buffer.Length > 0
                ? buffer.ToString() : null;
        }
        catch (Exception ex) when (ReadError(ex)) { return null; }
    }
}
