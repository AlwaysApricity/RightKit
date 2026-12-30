using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace RightKit.Core;

/// <summary>
/// Suggestions for user-confirmed shortcuts. Read only known Applications registrations;
/// never instantiate a handler, execute a registered verb or infer arguments from a package.
/// </summary>
public static class ApplicationCatalog
{
    private static readonly StringComparer Equal = StringComparer.OrdinalIgnoreCase;
    private sealed record Product(string Name, bool OpensDirectories = true, string[]? Extensions = null,
        bool OpensMultiple = false)
    {
        // Multi-path invocation is an explicit product capability. Windows'
        // single-file open command is used only to locate the application.
        public bool Supports(Scene scene, Surface surface) => scene switch
        {
            Scene.Multi => surface == Surface.RightKit && OpensMultiple,
            Scene.Mixed => surface == Surface.RightKit && OpensMultiple && OpensDirectories,
            _ => surface is Surface.Classic or Surface.RightKit && ClassicMenus.SupportsCustom(scene)
                && (OpensDirectories || scene is Scene.File or Scene.Extension)
        };
    }

    // A registered Open verb alone does not imply that an app accepts a directory.
    private static readonly Dictionary<string, Product> Products = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Code.exe"] = new("Visual Studio Code", OpensMultiple: true),
        ["Code - Insiders.exe"] = new("Visual Studio Code Insiders", OpensMultiple: true),
        ["VSCodium.exe"] = new("VSCodium", OpensMultiple: true),
        ["Cursor.exe"] = new("Cursor"),
        ["CodeBuddy.exe"] = new("CodeBuddy"),
        ["Kiro.exe"] = new("Kiro"),
        ["Qoder IDE.exe"] = new("Qoder IDE"),
        ["Trae.exe"] = new("TRAE"),
        ["Trae CN.exe"] = new("TRAE CN"),
        ["Windsurf.exe"] = new("Windsurf"),
        ["Zed.exe"] = new("Zed"),
        ["sublime_text.exe"] = new("Sublime Text", OpensMultiple: true),
        ["idea64.exe"] = new("IntelliJ IDEA"),
        ["webstorm64.exe"] = new("WebStorm"),
        ["clion64.exe"] = new("CLion"),
        ["pycharm64.exe"] = new("PyCharm"),
        ["phpstorm64.exe"] = new("PhpStorm"),
        ["goland64.exe"] = new("GoLand"),
        ["rustrover64.exe"] = new("RustRover"),
        ["rider64.exe"] = new("Rider"),
        ["rebased64.exe"] = new("Rebased"),
        ["notepad++.exe"] = new("Notepad++", OpensDirectories: false, OpensMultiple: true),
        ["Typora.exe"] = new("Typora", false, [".md", ".markdown", ".mdown", ".txt"]),
        ["Acrobat.exe"] = new("Adobe Acrobat", false, [".pdf"]),
        ["Photoshop.exe"] = new("Adobe Photoshop", false, [".psd", ".psb", ".png", ".jpg", ".jpeg", ".tif", ".tiff"]),
        ["Illustrator.exe"] = new("Adobe Illustrator", false, [".ai", ".eps", ".svg", ".pdf"])
    };

    public static IReadOnlyList<MenuEntry> Shortcuts(Scene scene, string extension, Surface surface) =>
        Products.Keys.Select(name => Read(name, scene, extension, surface)).OfType<MenuEntry>()
            .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

    public static MenuEntry? ForPackage(MenuEntry item, Surface surface)
    {
        if (!VSCodeMenu.IsCommand(item)
            || !item.Can(Capability.Block)) return null;
        var code = Read("Code.exe", item.Scene, item.Extension, surface);
        if (code == null) return null;

        // Re-check package identity against the discovered manifest. A same-named
        // executable from a different installation is not a package shortcut.
        var live = ModernMenus.Scan(item.Scene, item.Extension).FirstOrDefault(i =>
            i.Id == item.Id && VSCodeMenu.IsCommand(i) && i.Can(Capability.Block));
        string folder = Path.GetDirectoryName(code.Program)!;
        return live != null && live.Icon.StartsWith(Path.TrimEndingDirectorySeparator(folder) + "\\",
                    StringComparison.OrdinalIgnoreCase)
            ? code with { OriginId = live.Id } : null;
    }

    internal static string? CodeIcon(MenuEntry entry)
    {
        if (!VSCodeMenu.IsCommand(entry) || Read("Code.exe", Scene.File, "", Surface.Classic) is not { } app)
            return null;
        var directory = Path.GetDirectoryName(app.Program);
        return directory != null && entry.Icon.StartsWith(directory + "\\", StringComparison.OrdinalIgnoreCase)
            ? app.Program : null;
    }

    private static MenuEntry? Read(string exe, Scene scene, string extension, Surface surface)
    {
        if (!Products.TryGetValue(exe, out var product) || !product.Supports(scene, surface)) return null;
        try
        {
            using var app = Registry.ClassesRoot.OpenSubKey(@"Applications\" + exe);
            if (app == null || app.GetValue("NoOpenWith") != null) return null;
            using var verb = app.OpenSubKey(@"shell\open");
            if (verb == null || verb.GetSubKeyNames().Any(s => !Equal.Equals(s, "command")) ||
                verb.GetValueNames().Any(s => s.ToLowerInvariant() is "legacydisable" or "programmaticaccessonly"
                    or "hasluashield" or "explorercommandhandler" or "delegateexecute" or "commandstatehandler"
                    or "subcommands" or "extendedsubcommandskey")) return null;
            using var command = verb.OpenSubKey("command");
            if (command == null || command.GetValue("DelegateExecute") != null ||
                command.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string raw)
                return null;
            return Shortcut(exe, raw, scene, extension, surface);
        }
        catch (Exception error) when (Compatibility.ReadFailed(error) || error is ArgumentException)
        {
            return null;
        }
    }

    internal static MenuEntry? Shortcut(string exe, string raw, Scene scene, string extension, Surface surface)
    {
        if (!Products.TryGetValue(exe, out var app) || !app.Supports(scene, surface)
            || raw.Length > 4096 || raw.Any(char.IsControl)) return null;
        string ext = scene == Scene.Extension ? ClassicMenus.FileType(extension) : "";
        if (scene == Scene.Extension && (ext == "" || app.Extensions != null && !app.Extensions.Contains(ext))) return null;

        // Only one whole filename argument. Do not carry switches, protocol
        // handlers, command strings or the registry's quoting into a new verb.
        var match = Regex.Match(raw.Trim(), @"^(?:""([^""]+)""|([^""]+?)) +(?:""%[1lL]""|%[1lL])$");
        if (!match.Success) return null;
        string path = Environment.ExpandEnvironmentVariables(match.Groups[1].Success
            ? match.Groups[1].Value : match.Groups[2].Value);
        if (path.Length is < 4 or > 2048 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\'
            || path.AsSpan(2).Contains(':') || path.IndexOfAny(['%', '"', '|', '*', '?', '/', '<', '>']) >= 0
            || path.Any(char.IsControl) || !Equal.Equals(Path.GetFileName(path), exe)
            || !Equal.Equals(path, Path.GetFullPath(path))
            || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\",
                StringComparison.OrdinalIgnoreCase)
            || path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)
            || new DriveInfo(path[..3]).DriveType != DriveType.Fixed
            || !File.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return null;

        return new MenuEntry
        {
            Id = Guid.NewGuid().ToString("N"), Name = app.Name, Scene = scene, Surface = surface,
            Extension = ext, Kind = EntryKind.Custom, Program = path, Icon = path,
            Arguments = scene is Scene.Multi or Scene.Mixed ? "{paths}" : "{path}",
            Locations = [scene.ToString()],
            Caps = Capability.Hide | Capability.Rename | Capability.Move | Capability.Edit | Capability.Icon
        };
    }
}
