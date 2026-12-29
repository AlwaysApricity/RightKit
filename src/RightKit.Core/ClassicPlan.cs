using System.Text.RegularExpressions;

namespace RightKit.Core;

public static partial class ClassicMenus
{
    private const string FileAssociations = @"SystemFileAssociations\";

    private static bool EditableClass(string path) => path is
        "DesktopBackground" or Background or "Directory" or "Drive" or "*"
        || path.StartsWith(FileAssociations, StringComparison.Ordinal)
            && path.Length > FileAssociations.Length
            && NormalizeExtension(path[FileAssociations.Length..]) == path[FileAssociations.Length..];

    public static IReadOnlyList<RegistryEdit> Plan(MenuEntry original, MenuEntry updated)
    {
        if (original.ExternalDisabled || updated.ExternalDisabled) throw new InvalidOperationException(original.Source);
        if (original.Id != updated.Id || original.Kind != updated.Kind ||
            original.Surface != Surface.Classic || updated.Surface != original.Surface ||
            original.Scene != updated.Scene || original.Source != updated.Source ||
            original.Command != updated.Command || original.Extension != updated.Extension ||
            original.CommandStateHandler != updated.CommandStateHandler)
            throw new ArgumentException(nameof(updated));

        if ((original.Hidden != updated.Hidden && !original.Can(Capability.Hide)) ||
            (original.Name != updated.Name && !original.Can(Capability.Rename)) ||
            (original.Icon != updated.Icon && !original.Can(Capability.Icon)))
            throw new InvalidOperationException(nameof(Capability));

        if (original.Kind is EntryKind.New or EntryKind.OpenWith or EntryKind.SendTo)
            return PlanSpecial(original, updated);

        if (!StaticRegistration(original, out var relative, out _))
            throw new ArgumentException(nameof(original));
        if ((original.CommandStateHandler != "" || IsOinkId(original.Id)) &&
            (!IsOinkSource(original) || updated != (original with { Hidden = updated.Hidden, Name = updated.Name })))
            throw new InvalidOperationException(nameof(Capability));

        var path = Classes + relative;
        var edits = new List<RegistryEdit>();
        if (original.Hidden != updated.Hidden)
            edits.Add(new(path, "LegacyDisable", updated.Hidden ? "" : null));
        if (original.Name != updated.Name)
            edits.Add(new(path, "MUIVerb", Label(updated.Name)));
        if (original.Icon != updated.Icon)
            edits.Add(new(path, "Icon", IconValue(updated.Icon)));
        return edits;
    }

    // Neither an editable label nor a caller's list of locations determines the write scope.
    private static bool StaticRegistration(MenuEntry source, out string relative, out string root)
    {
        const string prefix = "classic:";
        relative = root = "";
        if (source.Kind != EntryKind.Static || source.Surface != Surface.Classic ||
            !source.Id.StartsWith(prefix, StringComparison.Ordinal)) return false;
        relative = source.Id[prefix.Length..];
        var parts = relative.Split(@"\shell\", StringSplitOptions.None);
        root = parts[0];
        return parts.Length == 2 && EditableClass(root) && IsEditableVerb(parts[1])
            && Locations(root).Contains(source.Scene.ToString()) && SourceMatches(source.Source, relative)
            && (!root.StartsWith(FileAssociations, StringComparison.Ordinal)
                || root == FileAssociations + NormalizeExtension(source.Extension));
    }

    public static bool SingleLocation(MenuEntry source) =>
        source.Locations is [var location] && location == source.Scene.ToString()
        && StaticRegistration(source, out _, out var root) && Locations(root).Length == 1;

    private static bool SourceMatches(string source, string relative) =>
        IgnoreCase.Equals(source, @"HKCU\" + Classes + relative)
        || IgnoreCase.Equals(source, @"HKLM\" + Classes + relative);

    public static bool SupportsCustom(Scene scene) =>
        scene is Scene.Desktop or Scene.Background or Scene.Folder or Scene.File or Scene.Extension or Scene.Drive;

    public static string FileType(string extension) => NormalizeExtension(extension);

    /// <summary>
    /// Produce an editable, independent shortcut only when its single-object invocation
    /// can be represented. The caller decides where to put it and whether to hide the original.
    /// </summary>
    public static bool TryCopyCommand(MenuEntry source, out MenuEntry command)
    {
        command = null!;
        if (!StaticRegistration(source, out _, out _) || !SupportsCustom(source.Scene)
            || !source.Can(Capability.Hide) || source.Clsid.Length != 0 || source.Command.Length > 32000) return false;
        if (source.CommandStateHandler != "" || IsOinkId(source.Id)) return TryCopyOink(source, out command);
        var match = Regex.Match(source.Command.Trim(), "^\\s*(?:\"([^\"]+)\"|(\\S+))\\s+(.+)$");
        if (!match.Success) return false;
        string program = Environment.ExpandEnvironmentVariables(
            match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value);
        if (!LocalPath(program) || !program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(program)) return false;
        program = Path.GetFullPath(program);
        string executable = Path.GetFileName(program).ToLowerInvariant();
        if (IsSystemExecutable(program) || IsTool(program) ||
            executable is "cmd.exe" or "powershell.exe" or "pwsh.exe" or "cscript.exe" or "wscript.exe" or
                "mshta.exe" or "rundll32.exe" or "regsvr32.exe") return false;

        // Only known file/directory placeholders are portable. Do not copy arbitrary
        // command interpreter scripts, expansions, implicit multi-selection or DDE verbs.
        string args = match.Groups[3].Value.Trim();
        if (args.Contains('{') || args.Contains('}')) return false;
        bool git = executable is "git-bash.exe" or "git-gui.exe";
        if (git) args = Regex.Replace(args, "%[vV]\\.", "%V");
        if (source.Scene is Scene.Desktop or Scene.Background or Scene.Drive or Scene.Folder)
            args = Regex.Replace(args, @"%[1lLvV]\\\.(?=""| |$)", "%V");
        args = Regex.Replace(args, "%[1lLvV](?![0-9])", "{path}");
        if (!args.Contains("{path}")) return false;
        if (git && args == "\"--cd={path}\"") args = "--cd={path}";
        string icon = Environment.ExpandEnvironmentVariables(source.Icon).Replace("\"", "");
        var copy = new MenuEntry
        {
            Id = Guid.NewGuid().ToString("N"), OriginId = source.Id, Name = source.Name, Scene = source.Scene,
            Kind = EntryKind.Custom, Surface = Surface.Classic, Extension = source.Extension,
            Caps = Capability.Edit | Capability.Hide | Capability.Rename | Capability.Icon | Capability.Move,
            Program = program, Arguments = args,
            Icon = LocalPath(icon) ? icon : program, Locations = [source.Scene.ToString()]
        };
        try
        {
            _ = CommandLine(copy.Scene, copy);
            _ = Label(copy.Name);
            _ = IconValue(copy.Icon);
        }
        catch (ArgumentException) { return false; }
        command = copy;
        return true;
    }

    public static IReadOnlyList<RegistryEdit> PlanCustom(Scene scene, string extension,
        IReadOnlyList<MenuEntry> before, IReadOnlyList<MenuEntry> after)
    {
        string ext = NormalizeExtension(extension);
        string root = scene switch
        {
            Scene.Desktop => "DesktopBackground",
            Scene.Background => Background,
            Scene.Folder => "Directory",
            Scene.File => "*",
            Scene.Extension when ext.Length != 0 => FileAssociations + ext,
            Scene.Drive => "Drive",
            _ => throw new ArgumentException(nameof(scene))
        };
        var previous = BuildValues(scene, root, before);
        var current = BuildValues(scene, root, after);
        var writes = new List<RegistryEdit>();
        // Updating one label should not rewrite all siblings. Remove only the values we owned.
        foreach (var (key, value) in previous.Reverse())
            if (!current.ContainsKey(key))
                writes.Add(new(value.Path, value.Name, null) { Expected = Snapshot(value) });
        foreach (var (key, value) in current)
            if (!previous.TryGetValue(key, out var old) || old != value)
                writes.Add(value with { Expected = Snapshot(old) });
        return writes;
    }

    private static RegistrySnapshot Snapshot(RegistryEdit? value) =>
        value == null ? new(null) : new(value.Value, value.Expand, value.DWord);

    private static Dictionary<string, RegistryEdit> BuildValues(Scene scene, string root, IReadOnlyList<MenuEntry> items)
    {
        var values = new Dictionary<string, RegistryEdit>(IgnoreCase);
        var ids = new HashSet<string>(IgnoreCase);
        foreach (var row in items)
        {
            if (!row.IsCustom || row.Surface != Surface.Classic || row.Scene != scene || !ValidStateBinding(row)
                || !Guid.TryParseExact(row.Id, "N", out _) || !ids.Add(row.Id)
                || (row.ParentId.Length != 0 && (row.Kind == EntryKind.Group ||
                    !items.Any(parent => parent.Id == row.ParentId && parent.Kind == EntryKind.Group))))
                throw new ArgumentException(nameof(items));
        }

        // The default value of the containing shell key controls opening files. Never change
        // it to control ordering. Numeric prefixes order only our own generated verbs.
        var children = items.Where(i => !i.Hidden).ToLookup(i => i.ParentId);
        Append("", Classes + root + @"\shell");
        return values;

        void Add(RegistryEdit value) => values.Add(value.Path + "\0" + value.Name, value);

        void Append(string parent, string path)
        {
            var index = 0;
            bool separator = false;
            string? previousPath = null;
            foreach (var row in children[parent])
            {
                if (row.Kind == EntryKind.Separator)
                {
                    separator = previousPath != null;
                    continue;
                }
                if (row.Kind == EntryKind.Group && !children[row.Id].Any(i => i.Kind == EntryKind.Custom))
                    continue;
                if (separator)
                {
                    Add(new(previousPath!, "CommandFlags", "64") { DWord = true });
                    separator = false;
                }
                var key = $@"{path}\RightKit.{index++:D5}.{row.Id.ToLowerInvariant()}";
                previousPath = key;
                Add(new(key, "MUIVerb", Label(row.Name)));
                if (row.CommandStateHandler != "")
                {
                    AppendOink(row, key, Add);
                    continue;
                }
                if (IconValue(row.Icon) is string icon) Add(new(key, "Icon", icon));
                if (row.Kind == EntryKind.Group)
                {
                    Add(new(key, "SubCommands", ""));
                    Append(row.Id, key + @"\shell");
                }
                else
                {
                    // These static verbs accept one path. Never silently truncate a selection.
                    Add(new(key, "MultiSelectModel", "Single"));
                    Add(new(key + @"\command", "", CommandLine(scene, row)));
                }
            }
        }
    }

    private static string Label(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(char.IsControl) ||
            name.TrimStart().StartsWith('@')) throw new ArgumentException(nameof(name));
        return name.Trim().Replace("&", "&&");
    }

    private static string? IconValue(string icon)
    {
        if (string.IsNullOrWhiteSpace(icon)) return null;
        string path = icon.Trim();
        if (!LocalPath(path) || path.Contains('"') || path.Length > 2048)
            throw new ArgumentException(nameof(icon));
        return path;
    }

    private static string CommandLine(Scene scene, MenuEntry row)
    {
        string program = row.Program.Trim();
        if (!LocalPath(program) || program.IndexOfAny(['"', '%', '|', '?', '*', '<', '>']) >= 0 ||
            !program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            program.AsSpan(2).Contains(':') || row.WorkingDirectory.Length > 0)
            throw new ArgumentException(nameof(row.Program));

        string args = row.Arguments.Trim();
        if (args.Any(char.IsControl) || args.Contains('%') || args.Contains("{paths}")
            || args.Length + program.Length > 32000)
            throw new ArgumentException(nameof(row.Arguments));
        const string token = "{path}";
        args = args.Replace("\"{path}\"", token);
        bool directoryOption = args == "--cd={path}";
        if (directoryOption) args = token;
        int at = args.IndexOf(token, StringComparison.Ordinal);
        if (at >= 0)
        {
            // A path is always a separate, quoted argument, never concatenated into script text.
            int end = at + token.Length;
            if ((at > 0 && args[at - 1] != ' ') || (end < args.Length && args[end] != ' ')
                || args.LastIndexOf(token, StringComparison.Ordinal) != at
                || args[..at].Count(ch => ch == '"') % 2 != 0)
                throw new ArgumentException(nameof(row.Arguments));
            string parameter = scene switch
            {
                // A trailing backslash can escape the closing quote during argv parsing.
                // Append the current-directory segment for both root and non-root paths.
                Scene.Desktop or Scene.Background => "\"%V\\.\"",
                Scene.Drive => "\"%1.\"",
                _ => "\"%1\""
            };
            args = directoryOption ? "--cd=" + parameter : args.Replace(token, parameter);
        }
        return $"\"{program}\"" + (args.Length > 0 ? " " + args : "");
    }
}
