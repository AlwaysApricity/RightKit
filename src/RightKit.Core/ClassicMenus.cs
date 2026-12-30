using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace RightKit.Core;

/// <summary>Reads shell registrations without creating shell objects or invoking commands.</summary>
public static partial class ClassicMenus
{
    private const string Classes = @"Software\Classes\";
    private const string Computer = @"CLSID\{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
    private const string Bin = @"CLSID\{645FF040-5081-101B-9F08-00AA002F954E}";
    private const string Background = @"Directory\Background";
    private const string Objects = "AllFilesystemObjects";
    private const string Handlers = @"\shellex\ContextMenuHandlers";
    private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
    private static readonly string[] HandlerClasses = ["DesktopBackground", Background, "Directory",
        "Folder", "*", Objects, "Drive", Computer, Bin];

    public static IReadOnlyList<MenuEntry> Scan(Scene scene, string extension)
    {
        string ext = "";
        if (scene is Scene.Extension or Scene.OpenWith)
        {
            ext = NormalizeExtension(extension);
            if (ext.Length == 0) return [];
        }
        if (scene == Scene.SendTo) return ReadSendTo();
        if (scene == Scene.New) return ReadNew();
        if (scene == Scene.OpenWith) return ReadOpenWith(ext);

        string[] roots = scene switch
        {
            Scene.Desktop => ["DesktopBackground", Background],
            Scene.Background => [Background],
            Scene.Folder => ["Directory", "Folder", Objects],
            Scene.File or Scene.Multi => ["*", Objects],
            Scene.Mixed => [Objects],
            Scene.Drive => ["Drive", "Folder", Objects],
            Scene.Computer => [Computer],
            Scene.RecycleBin => [Bin],
            Scene.Extension => ExtensionClasses(ext),
            _ => []
        };
        var rows = new List<MenuEntry>();
        foreach (string root in roots.Distinct(IgnoreCase))
        {
            string path = root + @"\shell";
            foreach (string verb in Keys(Registry.ClassesRoot, path))
            {
                // User-created rows are supplied by the layout, not scanned a second time.
                if (verb.StartsWith("RightKit.", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var row = ReadVerb(scene, ext, root, verb);
                    if (row != null) rows.Add(row);
                }
                catch (Exception ex) when (ReadError(ex)) { /* an individual registration is unavailable */ }
            }
        }
        // Explorer also exposes VS Code's packaged command in the classic
        // menu. Reuse its one switch, without synthesizing a shell verb.
        if (ModernMenus.ClassicCode(scene, ext) is { } code)
            VSCodeMenu.Include(rows, code);
        rows.AddRange(ReadHandlers(scene, ext, roots));
        if (scene == Scene.Desktop) Coodesker.IncludeDesktop(rows);
        return rows;
    }

    private static string[] ExtensionClasses(string ext)
    {
        string perceived = Text(Registry.ClassesRoot, ext, "PerceivedType");
        var paths = new List<string> { @"SystemFileAssociations\" + ext, ext };
        string prog = DefaultProgram(ext);
        if (prog.Length > 0) paths.Add(prog);
        if (ValidSegment(perceived)) paths.Add(@"SystemFileAssociations\" + perceived);
        paths.Add("*");
        paths.Add(Objects);
        return paths.ToArray();
    }

    private static string DefaultProgram(string ext)
    {
        string id = Text(Registry.CurrentUser, FileExts + ext + @"\UserChoice", "ProgId");
        if (!ValidSegment(id)) id = Text(Registry.ClassesRoot, ext);
        return ValidSegment(id) ? id : "";
    }

    private static MenuEntry? ReadVerb(Scene scene, string ext, string root, string verb)
    {
        string relative = $@"{root}\shell\{verb}";
        using var key = Registry.ClassesRoot.OpenSubKey(relative);
        if (key == null || key.GetValue("ProgrammaticAccessOnly") != null) return null;
        using var action = key.OpenSubKey("command");
        string command = Read(action);
        string model = Read(key, "MultiSelectModel");
        // Never present a command restricted to one object as a mixed selection action.
        if (scene is Scene.Multi or Scene.Mixed && !IgnoreCase.Equals(model, "Player")) return null;
        using var user = Registry.CurrentUser.OpenSubKey(Classes + relative);
        using var machine = Registry.LocalMachine.OpenSubKey(Classes + relative);
        var (name, shellCaption) = VerbCaption(root, verb, command, Read(key), Read(key, "MUIVerb"));
        bool hidden = key.GetValue("LegacyDisable") != null;
        // A user override cannot restore a machine-level disablement. Do
        // not offer partial edits to a command another tool has switched off.
        bool externallyDisabled = hidden && machine?.GetValue("LegacyDisable") != null &&
            (command.Length > 0 && !IsSystemExecutable(command) ||
             Guid.TryParse(Read(key, "ExplorerCommandHandler"), out _));
        var caps = Capability.None;
        // An allowlisted state provider can retain its own availability check.
        // Never turn arbitrary DLL-backed commands into static shortcuts.
        bool oink = IgnoreCase.Equals(verb, OinkVerb);
        bool supported = oink && IsOinkRegistration(scene, root, key, action, command);
        if (!externallyDisabled && scene is not (Scene.Mixed or Scene.Multi) && EditableClass(root)
            && IsEditableVerb(verb) && command.Length > 0
            && key.GetValue("ExplorerCommandHandler") == null
            && (supported || !oink && key.GetValue("CommandStateHandler") == null)
            && action?.GetValue("DelegateExecute") == null && key.GetValue("SubCommands") == null
            && key.GetValue("ExtendedSubCommandsKey") == null
            && !IsTool(command) && !IsSystemExecutable(command))
        {
            if (machine?.GetValue("LegacyDisable") == null && StringOrMissing(user, "LegacyDisable"))
                caps |= Capability.Hide;
            if (StringOrMissing(user, "MUIVerb")) caps |= Capability.Rename;
            if (!supported && StringOrMissing(user, "Icon")) caps |= Capability.Icon;
        }
        return new MenuEntry
        {
            Id = "classic:" + relative,
            Name = name, ShellCaption = shellCaption,
            Kind = EntryKind.Static, Scene = scene, Extension = ext, Caps = caps,
            Source = ((user?.OpenSubKeyExists("command") == true || machine == null) ? @"HKCU\" : @"HKLM\") + Classes + relative,
            Command = command, Icon = Read(key, "Icon"), Hidden = hidden, ExternalDisabled = externallyDisabled,
            CommandStateHandler = supported ? OinkHandler : "",
            Clsid = Read(key, "ExplorerCommandHandler"), Locations = Locations(root)
        };
    }

    private static bool OpenSubKeyExists(this RegistryKey key, string path)
    {
        using var child = key.OpenSubKey(path);
        return child != null;
    }

    private static List<MenuEntry> ReadHandlers(Scene scene, string ext, string[] roots)
    {
        // Resolve registrations to identifiers only. Unknown COM classes are never activated.
        var map = new Dictionary<Guid, List<(string Root, string Name)>>();
        var disabled = new Dictionary<Guid, List<(string Root, string Name)>>();
        foreach (var root in HandlerClasses.Concat(roots).Distinct(IgnoreCase))
        {
            string path = root + Handlers;
            foreach (var name in Keys(Registry.ClassesRoot, path))
            {
                var target = map;
                if (!Guid.TryParse(name, out var id))
                {
                    string value = Text(Registry.ClassesRoot, path + "\\" + name);
                    if (name.EndsWith("-}", StringComparison.Ordinal) || !Guid.TryParse(value, out id))
                    {
                        if (!TryDisabledHandler(name, value, out id)) continue;
                        target = disabled;
                    }
                }
                if (!target.TryGetValue(id, out var refs)) target[id] = refs = [];
                refs.Add((root, name));
            }
        }
        var result = new List<MenuEntry>();
        var states = ModernMenus.ReadBlocks(map.Keys.Select(id => id.ToString("B")));
        foreach (var (clsid, refs) in map)
        {
            if (MatchHandler(scene, roots, refs) is not { } match) continue;
            string id = clsid.ToString("B").ToUpperInvariant();
            var (root, name) = match;
            string key = root + Handlers + "\\" + name;
            string lib = Environment.ExpandEnvironmentVariables(Text(Registry.ClassesRoot, $@"CLSID\{id}\InprocServer32")).Trim('"');
            string label = Guid.TryParse(name, out _) ? Text(Registry.ClassesRoot, $@"CLSID\{id}") : name.Trim();
            if (label.Length == 0) label = Text(Registry.ClassesRoot, key);
            if (label.Length == 0) label = id;
            string source = SourceOf(key);
            bool eligible = HandlerLibraryAllowed(id, lib) &&
                (!NvidiaHandler(id) || CurrentNvidiaRegistration(id, lib, source));
            var state = states[id];
            result.Add(new MenuEntry
            {
                Id = "handler:" + id, Kind = EntryKind.Handler, Scene = scene, Extension = ext,
                Name = Resolve(label, name), Source = source, Icon = lib, Clsid = id,
                Hidden = state.Hidden, Caps = eligible && state.Editable ? Capability.Block : Capability.None,
                ExternalDisabled = state.Hidden && !state.Editable,
                HandlerRegistrations = refs.Select(r => r.Root + Handlers + "\\" + r.Name).ToArray(),
                Locations = refs.SelectMany(r => Locations(r.Root)).Distinct().ToArray()
            });
        }
        // A wildcard handler can coexist with a disabled file-type registration.
        // Suppress stale markers only where the same class is still registered.
        foreach (var (clsid, refs) in disabled)
        {
            if (map.TryGetValue(clsid, out var active))
                refs.RemoveAll(d => active.Any(a => IgnoreCase.Equals(a.Root, d.Root)));
            if (MatchHandler(scene, roots, refs) is not { } match) continue;
            var library = Text(Registry.ClassesRoot, $@"CLSID\{clsid:B}\InprocServer32");
            var row = ReadDisabledHandler(clsid, Environment.ExpandEnvironmentVariables(library).Trim('"'),
                match.Root + Handlers + "\\" + match.Name, scene, ext, refs);
            if (row != null) result.Add(row);
        }
        return result;
    }

    internal static (string Root, string Name)? MatchHandler(Scene scene, string[] roots,
        List<(string Root, string Name)>? refs)
    {
        if (refs == null) return null;
        foreach (var reference in refs)
            if (roots.Contains(reference.Root, IgnoreCase)) return reference;
        if (scene == Scene.Mixed && refs.Any(r => r.Root is "Directory" or "Folder"))
            foreach (var reference in refs)
                if (reference.Root == "*") return reference;
        return null;
    }

    private static string[] Locations(string root) => root switch
    {
        "DesktopBackground" => [nameof(Scene.Desktop)],
        Background => [nameof(Scene.Background), nameof(Scene.Desktop)],
        "Directory" => [nameof(Scene.Folder)],
        "Folder" => [nameof(Scene.Folder), nameof(Scene.Drive), nameof(Scene.Computer), nameof(Scene.RecycleBin)],
        "*" => [nameof(Scene.File), nameof(Scene.Extension), nameof(Scene.Multi)],
        Objects => [nameof(Scene.File), nameof(Scene.Extension), nameof(Scene.Multi), nameof(Scene.Mixed),
            nameof(Scene.Folder), nameof(Scene.Drive)],
        "Drive" => [nameof(Scene.Drive)],
        Computer => [nameof(Scene.Computer)],
        Bin => [nameof(Scene.RecycleBin)],
        _ => [nameof(Scene.Extension)]
    };

    private static bool IsEditableVerb(string name) => ValidSegment(name) &&
        !name.StartsWith("RightKit.", StringComparison.OrdinalIgnoreCase) &&
        name.ToLowerInvariant() is not ("open" or "openwith" or "openas" or "edit" or "explore" or "runas" or
        "runasuser" or "cmd" or "powershell" or "find" or "print" or "printto" or "properties" or "delete"
        or "rename" or "paste" or "copy" or "cut" or "format" or "eject" or "empty" or "pin" or "wsl");

    private static bool IsTool(string path) => Compatibility.IsMenuProvider(path) ||
        path.Contains("RightKit.exe", StringComparison.OrdinalIgnoreCase);

    private static bool ContainsAny(string source, params string[] values) =>
        values.Any(v => source.Contains(v, StringComparison.OrdinalIgnoreCase));

    private static bool IsSystemExecutable(string command)
    {
        string path = Environment.ExpandEnvironmentVariables(command).TrimStart(' ', '"');
        return path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase)
            || ContainsAny(path, "System32\\", "SysWOW64\\", "Windows Defender\\");
    }

    private static string SourceOf(string relative)
    {
        try
        {
            if (Registry.CurrentUser.OpenSubKeyExists(Classes + relative)) return @"HKCU\" + Classes + relative;
        }
        catch (Exception e) when (ReadError(e)) { return @"HKCR\" + relative; }
        return @"HKLM\" + Classes + relative;
    }

    private static bool LocalPath(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) &&
        path[1] == ':' && path[2] == '\\' && !path.Any(char.IsControl);

    private static bool ReadError(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException or ArgumentException;

    private static bool ValidSegment(string name) => name.Length is > 0 and <= 255 &&
        name is not ("." or "..") && !name.Any(char.IsControl) && !name.Contains('\\') && !name.Contains('/');

    private static string NormalizeExtension(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension)) return "";
        var value = extension.Trim().ToLowerInvariant();
        if (value[0] != '.') value = "." + value;
        return value.Length <= 64 && Regex.IsMatch(value, @"^\.[\p{L}\d_+-]+(?:\.[\p{L}\d_+-]+)*\z") ? value : "";
    }

    private static string[] Keys(RegistryKey hive, string path)
    {
        try
        {
            using var key = hive.OpenSubKey(path);
            return key?.GetSubKeyNames() ?? [];
        }
        catch (Exception e) when (ReadError(e)) { return []; }
    }

    private static bool StringOrMissing(RegistryKey? key, string name) =>
        key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is null or string;

    private static string Read(RegistryKey? key, string name = "") =>
        key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";

    private static string Text(RegistryKey hive, string path, string name = "")
    {
        try
        {
            using var key = hive.OpenSubKey(path);
            return Read(key, name);
        }
        catch (Exception e) when (ReadError(e)) { return ""; }
    }

    private static string MenuLabel(string value) => StripAccelerators(Regex.Replace(value, @"\(&[a-zA-Z]\)", ""));

    private static string StripAccelerators(string value) => value
        .Replace("&&", "\0").Replace("&", "").Replace("\0", "&").Trim();

    // Only resolve MUI resources from the Windows system directory, never arbitrary shell extensions.
    public static string Resolve(string value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        if (!value.StartsWith('@')) return value;
        var pieces = Environment.ExpandEnvironmentVariables(value[1..]).Split(',', 2);
        if (pieces.Length != 2 || !int.TryParse(pieces[1], out var index) || index >= 0) return fallback;
        var path = pieces[0].Trim('"');
        if (path.Length == 0 || path.IndexOfAny(['\r', '\n', '\0', '/']) >= 0) return fallback;
        if (Path.GetFileName(path) == path) path = Path.Combine(Environment.SystemDirectory, path);
        if (!IgnoreCase.Equals(Path.GetDirectoryName(path), Environment.SystemDirectory)) return fallback;
        var buffer = new StringBuilder(1024);
        return SHLoadIndirectString($"@{path},{index}", buffer, buffer.Capacity, IntPtr.Zero) == 0 && buffer.Length > 0
            ? buffer.ToString() : fallback;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHLoadIndirectString(string source, StringBuilder output, int size, IntPtr reserved);
}
