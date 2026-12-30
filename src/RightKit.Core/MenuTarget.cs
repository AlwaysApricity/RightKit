namespace RightKit.Core;

/// <summary>Editor destinations only. The selected paths never become menu commands or saved settings.</summary>
public sealed record MenuTarget(Scene[] Scenes, string Extension)
{
    public const int MaxSelection = 512;
    // Windows associations use the last suffix of an actual file. A type
    // explicitly entered by the user is kept verbatim on all surfaces.
    public string ShellExtension { get; init; } = Extension;

    public static MenuTarget? Resolve(string input, Layout layout)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var text = input.Trim();
        if (text is ['"', .., '"']) return FromPaths([text[1..^1]], layout);
        var extension = ClassicMenus.FileType(text);
        if (extension.Length != 0)
            return DeviceName(text) ? null : ForFile(extension);
        return FromPaths([text], layout);
    }

    public static MenuTarget? FromPaths(IReadOnlyList<string> paths, Layout layout, Func<bool>? shouldStop = null)
    {
        if (paths.Count is < 1 or > MaxSelection) return null;
        int folders = 0;
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var checkedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (shouldStop?.Invoke() == true || LocalDirectory(path, checkedFolders, shouldStop) is not bool directory ||
                paths.Count > 1 && (path.Length == 3 || !unique.Add(Path.TrimEndingDirectorySeparator(path.Replace('/', '\\')))))
                return null;
            if (directory) folders++;
        }
        // ExplorerTarget has no independent multi-folder scene. Never send
        // those edits to the single-folder menu.
        if (paths.Count > 1)
            return folders == paths.Count ? null : new([folders == 0 ? Scene.Multi : Scene.Mixed], "");
        if (folders == 0) return ForFile(PreferredExtension(layout, paths[0])) with
        {
            ShellExtension = ClassicMenus.FileType(Path.GetExtension(paths[0]))
        };
        return paths[0].Length == 3 ? new([Scene.Drive], "") : new([Scene.Folder, Scene.Background], "");
    }

    private static MenuTarget ForFile(string extension) => extension.Length == 0
        ? new([Scene.File], "") : new([Scene.Extension, Scene.OpenWith, Scene.File], extension);

    // A single path component can address a DOS device even with a suffix.
    private static bool DeviceName(string part)
    {
        int dot = part.IndexOf('.');
        var stem = (dot < 0 ? part : part[..dot]).TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or "CLOCK$" ||
            stem.Length == 4 && (stem[..3] is "COM" or "LPT") && "0123456789¹²³".Contains(stem[3]);
    }

    // Reject mapped drives and links before looking up descendants. A closed
    // popup must not leave its worker looking up the rest of a selection.
    private static bool? LocalDirectory(string path, HashSet<string> checkedFolders, Func<bool>? shouldStop)
    {
        if (string.IsNullOrEmpty(path) || path.Length is < 3 or > 32767 || !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' || path[2] is not ('\\' or '/') || path.AsSpan(2).ContainsAny(":*?\"<>|".AsSpan()) ||
            path.Any(char.IsControl)) return null;
        path = path.Replace('/', '\\');
        try
        {
            var current = path[..3];
            if (checkedFolders.Add(current) &&
                new DriveInfo(current).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.CDRom or DriveType.Ram))
                return null;
            if (path.Length == 3) return shouldStop?.Invoke() != true && Directory.Exists(current) ? true : null;

            var parts = Path.TrimEndingDirectorySeparator(path)[3..].Split('\\');
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (part.Length is 0 or > 255 || part[^1] is '.' or ' ' || DeviceName(part)) return null;
                current = Path.Combine(current, part);
                if (checkedFolders.Contains(current)) continue;
                if (shouldStop?.Invoke() == true) return null;
                var attributes = File.GetAttributes(current);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device)) != 0)
                    return null;
                if ((attributes & FileAttributes.Directory) == 0)
                    return i == parts.Length - 1 && !path.EndsWith('\\') ? false : null;
                checkedFolders.Add(current);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool Matches(MenuEntry item, string name) =>
        item.Scene == Scene.Extension && item.Extension.Length > 1 && item.Extension[0] == '.' &&
        name.EndsWith(item.Extension, StringComparison.OrdinalIgnoreCase);

    public static string PreferredExtension(Layout layout, string path)
    {
        var name = Path.GetFileName(path);
        var selected = Path.GetExtension(name);
        // Include hidden rules so the editor can find them for recovery.
        foreach (var item in layout.Items)
            if (item.Surface == Surface.RightKit && item.IsCustom && item.Extension.Length > selected.Length &&
                Matches(item, name) && ClassicMenus.FileType(item.Extension).Length > 0)
                selected = item.Extension;
        foreach (var scope in NativeLayout.Scopes(layout))
            if (scope.Scene == Scene.Extension && scope.Extension.Length > selected.Length &&
                name.EndsWith(scope.Extension, StringComparison.OrdinalIgnoreCase)) selected = scope.Extension;
        return ClassicMenus.FileType(selected);
    }

    public static MenuEntry[] PopupItems(Layout layout, Scene scene, string[] paths)
    {
        var candidates = layout.Items.Where(i => i.Surface == Surface.RightKit && i.Branch == "" && i.IsCustom &&
            i.Kind != EntryKind.Native && !i.Hidden);
        IEnumerable<MenuEntry> items = candidates.Where(i => i.Scene == scene);
        if (scene == Scene.File && paths.Length == 1)
        {
            var name = Path.GetFileName(paths[0]);
            // Stable ordering preserves user-defined positions within each
            // suffix. Only the basename is inspected on the right-click path.
            items = candidates.Where(i => Matches(i, name)).OrderByDescending(i => i.Extension.Length).Concat(items);
        }
        return items.DistinctBy(i => i.Id, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static bool HasCommands(MenuEntry[] items, MenuEntry group) =>
        !group.Hidden && items.Any(e => !e.Hidden && e.ParentId == group.Id && Scope.Of(e) == Scope.Of(group) &&
            e.Kind is EntryKind.Custom or EntryKind.Native);

    // "Edit this menu" follows what was actually painted. The explicit
    // locator can still find a hidden rule when recovering it.
    public static string PopupExtension(MenuEntry[] items) =>
        items.FirstOrDefault(e => e.Scene == Scene.Extension && e.Branch == "" && !e.Hidden && e.ParentId.Length == 0 &&
            (e.Kind is EntryKind.Custom or EntryKind.Native || e.Kind == EntryKind.Group && HasCommands(items, e)))?.Extension ?? "";
}
