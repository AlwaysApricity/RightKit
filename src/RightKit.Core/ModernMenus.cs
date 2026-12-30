using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Xml;
using System.Xml.Linq;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace RightKit.Core;

/// <summary>
/// Lists declared Explorer commands without loading the handlers. A package can
/// contribute many verbs and item types that all share just one CLSID switch.
/// The Shell may further filter them dynamically for an actual selection.
/// </summary>
public static class ModernMenus
{
    private const string BlockedPath = UserMenuRegistry.Blocked;
    private const string DesktopSchema = "http://schemas.microsoft.com/appx/manifest/desktop/windows10/";
    private const string ComSchema = "http://schemas.microsoft.com/appx/manifest/com/windows10";
    private static Lazy<RegisteredCommand[]> _catalog = NewCatalog();
    private static Lazy<RegisteredCommand[]> NewCatalog() => new(() => Discover().ToArray());

    // Discovery reads many manifests. A refresh on the UI thread must neither
    // wait for that I/O nor let an older scan repopulate the new catalog.
    public static void Invalidate() => Interlocked.Exchange(ref _catalog, NewCatalog());

    private static RegisteredCommand[] Catalog()
    {
        var current = Volatile.Read(ref _catalog);
        try { return current.Value; }
        catch
        {
            Interlocked.CompareExchange(ref _catalog, NewCatalog(), current);
            throw;
        }
    }

    public static bool Supports(Scene scene) =>
        scene is not (Scene.New or Scene.SendTo or Scene.OpenWith or Scene.Computer or Scene.RecycleBin);

    public static IReadOnlyList<MenuEntry> Scan(Scene scene, string extension)
    {
        if (!Supports(scene)) return [];

        var matches = Catalog().Where(command => command.Matches(scene, extension)).ToArray();
        var states = ReadBlocks(matches.Select(command => command.Clsid));
        var entries = matches.Select(command => Entry(command, scene, extension, states[command.Clsid]));
        return entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Id).ToList();
    }

    internal static MenuEntry? ClassicCode(Scene scene, string extension)
    {
        if (!Supports(scene) || scene == Scene.Drive) return null;
        try
        {
            // Avoid initializing the package catalog during classic scans on
            // systems without an OpenWithCode registration.
            if (VSCodeMenu.ReadTitle() is not { } title) return null;
            var command = Catalog().FirstOrDefault(c => c.Family == VSCodeMenu.Family &&
                c.Clsid == VSCodeMenu.Clsid && (c.Verified || c.ExternalDisabled) && c.Matches(scene, extension));
            return command == null ? null : Entry(command, scene, extension, ReadBlock(command.Clsid), title);
        }
        catch (Exception ex) when (PackageUnavailable(ex) || ex is XmlException)
        {
            // A package update must never prevent the classic scan.
            return null;
        }
    }

    private static MenuEntry Entry(RegisteredCommand command, Scene scene, string extension,
        (bool Hidden, bool Editable) status, RegistrySnapshot? codeTitle = null)
    {
        var entry = new MenuEntry
        {
            Id = "packaged:" + command.Clsid,
            Clsid = command.Clsid,
            Name = command.Title,
            Source = command.Family,
            Icon = command.Icon,
            Scene = scene,
            Surface = Surface.Modern,
            Extension = scene == Scene.Extension ? NormalizeExtension(extension) : "",
            Kind = EntryKind.Packaged,
            Caps = command.Verified && status.Editable ? Capability.Block : Capability.None,
            Locations = command.AffectedLocations(),
            Hidden = status.Hidden || command.ExternalDisabled,
            ExternalDisabled = command.ExternalDisabled || status.Hidden && !status.Editable
        };
        return VSCodeMenu.IsCommand(entry) && (command.Verified || command.ExternalDisabled)
            ? VSCodeMenu.WithTitle(entry, codeTitle ?? VSCodeMenu.ReadTitle()) : entry;
    }

    public static bool IsBlocked(string clsid) => TryId(clsid, out var id) && ReadBlock(id).Hidden;

    public static bool CanBlock(string clsid) => TryId(clsid, out var id) && ReadBlock(id).Editable;

    // Only class and package identities cross into the disposable Shell process.
    // Never send server paths, activation instructions or previously observed state.
    public sealed record Candidate(string Clsid, string PackageFullName);

    public static Candidate[] Candidates(Scene scene, string[] paths)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ||
            paths.Length is < 1 or > MenuTarget.MaxSelection || !Supports(scene) ||
            scene is Scene.Background or Scene.Desktop) return [];
        try
        {
            var types = SelectionTypes(scene, paths);
            var matches = Catalog().Where(c => c.Verified && c.Accepts(types)).ToArray();
            var blocks = ReadBlocks(matches.Select(c => c.Clsid));
            return matches.Where(c => blocks[c.Clsid] == (false, true))
                .Select(c => new Candidate(c.Clsid, c.PackageFullName)).ToArray();
        }
        catch (Exception ex) when (PackageUnavailable(ex) || ex is XmlException) { return []; }
    }

    private static string[] SelectionTypes(Scene scene, string[] paths) => scene switch
    {
        Scene.File or Scene.Extension or Scene.Multi or Scene.Mixed => paths.Select(path =>
            scene == Scene.Mixed && Directory.Exists(path) ? nameof(Scene.Folder) :
            NormalizeExtension(Path.GetExtension(path))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
        _ => [scene.ToString()]
    };

    public static bool Enabled(string clsid, string? package = null) => TryId(clsid, out var id) &&
        ReadBlock(id) == (false, true) && (package == null || HasUniqueOwner(id, package));

    // A cached match may be stale. Re-read only those packages absent from the
    // classic menu, using the registered identity instead of trusting IPC input.
    public static IEnumerable<Candidate> Confirm(IEnumerable<Candidate> candidates, Scene scene, string[] paths)
    {
        if (paths.Length is < 1 or > MenuTarget.MaxSelection || !Supports(scene) ||
            scene is Scene.Background or Scene.Desktop) yield break;
        var types = SelectionTypes(scene, paths);
        PackageManager? manager = null;
        foreach (var group in candidates.Where(c => c != null && TryId(c.Clsid, out var id) && id == c.Clsid)
            .DistinctBy(c => c.Clsid).GroupBy(c => c.PackageFullName))
        {
            var valid = group.Where(c => !string.IsNullOrEmpty(c.PackageFullName) &&
                Enabled(c.Clsid, c.PackageFullName)).ToArray();
            if (valid.Length == 0) continue;
            IReadOnlyList<RegisteredCommand> commands;
            try
            {
                manager ??= new PackageManager();
                var package = manager.FindPackageForUser("", group.Key);
                if (package == null || package.IsBundle || package.IsFramework || package.IsResourcePackage) continue;
                using var manifest = File.OpenRead(Path.Combine(package.InstalledLocation.Path, "AppxManifest.xml"));
                commands = ParseManifest(manifest, package.Id.FamilyName, package.Id.Name);
            }
            catch (Exception ex) when (PackageUnavailable(ex) || ex is XmlException) { continue; }
            foreach (var entry in valid)
                if (commands.Any(c => c.Clsid == entry.Clsid && c.Verified && c.Accepts(types))) yield return entry;
        }
    }

    public static IReadOnlyList<RegistryEdit> PlanBlock(MenuEntry original, bool hide)
    {
        if (original.Kind is not (EntryKind.Handler or EntryKind.Packaged) ||
            original.ExternalDisabled || !original.Can(Capability.Block) || !TryId(original.Clsid, out var id)
            || !ClassicMenus.BlockIdentityAllowed(original, id))
            throw new InvalidOperationException("InvalidHandler");
        if (original.Kind == EntryKind.Packaged)
        {
            var owner = Catalog().FirstOrDefault(x => x.Clsid == id && x.Verified && x.Family == original.Source);
            if (owner == null || !HasUniqueOwner(id, owner.PackageFullName))
                throw new InvalidOperationException("UnverifiedHandler");
        }

        var current = ReadBlock(id);
        if (!current.Editable || current.Hidden != original.Hidden)
            throw new InvalidOperationException("BlockStateChanged");
        return hide == current.Hidden ? [] : [new(BlockedPath, id, hide ? "" : null)];
    }

    private static (bool Hidden, bool Editable) ReadBlock(string id) => ReadBlocks([id])[id];

    // The Blocked keys apply across every package and scene. Enumerate each
    // hive once per scan, but always take a fresh snapshot before planning.
    internal static IReadOnlyDictionary<string, (bool Hidden, bool Editable)> ReadBlocks(IEnumerable<string> clsids)
    {
        var result = new Dictionary<string, (bool Hidden, bool Editable)>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in clsids) result.TryAdd(id, (false, false));
        if (result.Count == 0) return result;
        try
        {
            using var machine = Registry.LocalMachine.OpenSubKey(BlockedPath);
            using var user = Registry.CurrentUser.OpenSubKey(BlockedPath);
            var machineNames = machine?.GetValueNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var userNames = user?.GetValueNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var id in result.Keys)
            {
                if (machineNames?.Contains(id) == true) result[id] = (true, false);
                else if (user != null && userNames!.Contains(id))
                {
                    // RightKit writes an empty REG_SZ. Preserve another
                    // manager's annotations and unexpected value types.
                    result[id] = (true, false);
                    try
                    {
                        result[id] = (true, IsPlainBlock(user.GetValueKind(id),
                            user.GetValue(id, null, RegistryValueOptions.DoNotExpandEnvironmentNames)));
                    }
                    catch (Exception ex) when (Compatibility.ReadFailed(ex)) { }
                }
                else result[id] = (false, true);
            }
        }
        catch (Exception ex) when (Compatibility.ReadFailed(ex))
        {
            // An inaccessible hive leaves all entries read-only.
        }
        return result;
    }

    internal static bool IsPlainBlock(RegistryValueKind kind, object? value) =>
        kind == RegistryValueKind.String && value is "";

    private static bool TryId(string? text, out string id)
    {
        if ((Guid.TryParseExact(text, "D", out var guid) || Guid.TryParseExact(text, "B", out guid))
            && guid != Guid.Empty)
        {
            id = guid.ToString("B").ToUpperInvariant();
            return true;
        }
        id = "";
        return false;
    }

    private static string NormalizeExtension(string extension) => ClassicMenus.FileType(extension);

    internal sealed record RegisteredCommand(
        string Family, string Title, string Icon, string Clsid, string[] Locations, bool Verified, string? AppLabel)
    {
        internal string PackageFullName { get; init; } = "";
        internal bool ExternalDisabled { get; init; }

        // Explorer can show verified Directory\Background verbs on the desktop.
        // This is a derived management view, never an additional activation type.
        private bool AlsoOnDesktop => Verified && Locations.Contains(nameof(Scene.Background));

        // A file-only registration cannot be used on a folder in a mixed
        // selection, and every selected suffix must be explicitly supported.
        internal bool Accepts(string[] types) => types.Length > 0 && types.All(type =>
            type.Length == 0 || type.StartsWith('.')
                ? Locations.Contains(nameof(Scene.File)) || Locations.Contains(type, StringComparer.OrdinalIgnoreCase)
                : Locations.Contains(type));

        internal bool Matches(Scene scene, string extension)
        {
            var files = Locations.Contains(nameof(Scene.File));
            var specific = scene is Scene.Mixed or Scene.Multi && string.IsNullOrWhiteSpace(extension)
                ? Locations.Any(x => x.StartsWith('.'))
                : Locations.Contains(NormalizeExtension(extension), StringComparer.OrdinalIgnoreCase);
            return scene switch
            {
                Scene.Desktop => AlsoOnDesktop || Locations.Contains(nameof(Scene.Desktop)),
                Scene.Extension or Scene.Multi => files || specific,
                Scene.Mixed => (files || specific) && Locations.Contains(nameof(Scene.Folder)),
                _ => Locations.Contains(scene.ToString())
            };
        }

        // Keep declared types separate from derived views. E.g. a PDF-only verb
        // may appear in a multi-selection, but never in the .txt view.
        internal string[] AffectedLocations()
        {
            var all = new HashSet<string>(Locations, StringComparer.OrdinalIgnoreCase);
            if (AlsoOnDesktop) all.Add(nameof(Scene.Desktop));
            if (all.Contains(nameof(Scene.File))) all.Add(nameof(Scene.Extension));
            if (Matches(Scene.Multi, "")) all.Add(nameof(Scene.Multi));
            if (Matches(Scene.Mixed, "")) all.Add(nameof(Scene.Mixed));
            return [.. all];
        }
    }

    private static IEnumerable<RegisteredCommand> Discover()
    {
        // Only the current user's live registrations are considered. An elevated
        // process must not discover a different user's staged package as active.
        string[]? packageNames = null;
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(@"PackagedCom\Package");
            packageNames = key?.GetSubKeyNames();
        }
        catch (Exception ex) when (Compatibility.ReadFailed(ex)) { }
        var manager = new PackageManager();
        var commands = new List<RegisteredCommand>();
        if (packageNames is not { Length: > 0 })
            packageNames = manager.FindPackagesForUser("").Select(p => p.Id.FullName).ToArray();
        foreach (var name in packageNames)
        {
            try
            {
                var package = manager.FindPackageForUser("", name);
                if (package == null || package.IsBundle || package.IsFramework || package.IsResourcePackage) continue;
                var file = Path.Combine(package.InstalledLocation.Path, "AppxManifest.xml");
                if (!File.Exists(file)) continue;
                using var manifest = File.OpenRead(file);
                var info = ParseManifest(manifest, package.Id.FamilyName, package.Id.Name);
                if (info.Count == 0) continue;

                var displayName = PackageLabel(package);
                var icon = PackageIcon(package);
                foreach (var item in info)
                {
                    var label = displayName == package.Id.Name ? item.AppLabel ?? displayName : displayName;
                    var title = info.Count == 1 ? label : $"{label} · {item.Title}";
                    var owner = item.Verified ? ReadOwnership(item.Clsid, name, checkDisabled: true) : default;
                    commands.Add(item with
                    {
                        PackageFullName = name,
                        Verified = owner.Verified,
                        ExternalDisabled = owner.ExternalDisabled,
                        Icon = icon.Length > 0 ? icon : ServerIcon(package, item.Icon),
                        Title = title
                    });
                }
            }
            catch (Exception ex) when (PackageUnavailable(ex) || ex is XmlException)
            {
                // An unavailable or updating package must not hide unrelated commands.
            }
        }
        return MergeCommands(commands);
    }

    // Another installed package can share a COM class without declaring any
    // Explorer verbs. A manifest alone is not enough to authorize a global block.
    private static bool HasUniqueOwner(string clsid, string packageFullName) =>
        ReadOwnership(clsid, packageFullName, checkDisabled: false).Verified;

    private static (bool Verified, bool ExternalDisabled) ReadOwnership(
        string clsid, string packageFullName, bool checkDisabled)
    {
        try
        {
            using var index = Registry.ClassesRoot.OpenSubKey($@"PackagedCom\ClassIndex\{clsid}");
            if (index == null && !checkDisabled) return default;
            // Some tools rename {GUID} to {GUID-}. Only inspect that exact form
            // during discovery. Never use it to authorize a block or activation.
            using var disabled = index == null
                ? Registry.ClassesRoot.OpenSubKey(@"PackagedCom\ClassIndex\" + clsid[..^1] + "-}")
                : null;
            if (index == null && disabled == null) return default;
            using var registration = Registry.ClassesRoot.OpenSubKey($@"PackagedCom\Package\{packageFullName}\Class\{clsid}");
            return ClassifyOwnership(packageFullName, index?.GetSubKeyNames(), disabled?.GetSubKeyNames(),
                registration != null);
        }
        catch (Exception ex) when (Compatibility.ReadFailed(ex)) { return default; }
    }

    internal static (bool Verified, bool ExternalDisabled) ClassifyOwnership(
        string packageFullName, string[]? activeOwners, string[]? disabledOwners, bool registered)
    {
        // A stale copy from an earlier version can coexist with a live class.
        // Even an empty active key precludes inferring an external disablement.
        if (!registered || string.IsNullOrWhiteSpace(packageFullName) ||
            (activeOwners ?? disabledOwners) is not [var owner] ||
            !packageFullName.Equals(owner, StringComparison.OrdinalIgnoreCase)) return default;
        return (activeOwners != null, activeOwners == null);
    }

    internal static IEnumerable<RegisteredCommand> MergeCommands(IEnumerable<RegisteredCommand> commands)
    {
        // Keep one global switch per CLSID, but never attribute a shared class
        // to whichever package happened to be enumerated first.
        foreach (var group in commands.GroupBy(x => x.Clsid, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() == 1)
            {
                yield return group.First();
                continue;
            }
            var owners = group.OrderBy(x => x.Family, StringComparer.OrdinalIgnoreCase).ToArray();
            yield return owners[0] with
            {
                Family = string.Join(" / ", owners.Select(x => x.Family).Distinct(StringComparer.OrdinalIgnoreCase)),
                Title = string.Join(" / ", owners.Select(x => x.Title).Distinct(StringComparer.OrdinalIgnoreCase)),
                AppLabel = null,
                Icon = "",
                PackageFullName = "",
                Verified = false,
                ExternalDisabled = false,
                Locations = owners.SelectMany(x => x.Locations).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
            };
        }
    }

    private static bool PackageUnavailable(Exception ex) => Compatibility.ReadFailed(ex) ||
        ex is ArgumentException or COMException or InvalidOperationException or NotSupportedException;

    private static string PackageLabel(Package package)
    {
        try
        {
            var name = package.DisplayName;
            if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                return name;
        }
        catch (Exception ex) when (PackageUnavailable(ex)) { }
        return package.Id.Name;
    }

    private static string PackageIcon(Package package)
    {
        try
        {
            var uri = package.Logo;
            if (uri is { IsFile: true, IsUnc: false } && File.Exists(uri.LocalPath)) return uri.LocalPath;
        }
        catch (Exception ex) when (PackageUnavailable(ex)) { }
        return "";
    }

    private static string ServerIcon(Package package, string relative)
    {
        // Sparse packages sometimes reference logos missing from their install
        // directory. Offer only a package-local resource to the icon reader.
        if (relative.Length == 0 || Path.IsPathRooted(relative) || relative.Contains(':')) return "";
        try
        {
            var root = Path.TrimEndingDirectorySeparator(package.EffectiveLocation.Path) + '\\';
            if (root.Length < 3 || root[1] != ':') return "";
            var absolute = Path.GetFullPath(relative, root);
            return absolute.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? absolute : "";
        }
        catch (Exception ex) when (PackageUnavailable(ex)) { return ""; }
    }

    // The container is desktop4, but item types/verbs may be desktop4, desktop5
    // or desktop10 in a single manifest. Match by namespace URI, not XML prefix.
    // https://learn.microsoft.com/uwp/schemas/appxpackage/uapmanifestschema/element-desktop10-itemtype
    internal static IReadOnlyList<RegisteredCommand> ParseManifest(Stream stream, string family, string packageName)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8 * 1024 * 1024
        });
        var manifest = XDocument.Load(reader);
        static bool Versioned(string uri, string prefix) =>
            uri.Length > prefix.Length && uri.StartsWith(prefix, StringComparison.Ordinal) &&
            uri.AsSpan(prefix.Length).IndexOfAnyExceptInRange('0', '9') < 0;
        static bool IsDesktop(XElement element, string name) => element.Name.LocalName == name &&
            Versioned(element.Name.NamespaceName, DesktopSchema);
        static bool IsCom(XElement element, string name) => element.Name.LocalName == name &&
            (element.Name.NamespaceName == ComSchema || Versioned(element.Name.NamespaceName, ComSchema + "/"));

        var classes = new Dictionary<string, string?>();
        foreach (var server in manifest.Descendants().Where(x => IsCom(x, "ComServer")))
        {
            if ((string?)server.Parent?.Attribute("Category") != "windows.comServer") continue;
            foreach (var cls in server.Descendants().Where(x => IsCom(x, "Class")))
            {
                if (!TryId((string?)cls.Attribute("Id"), out var id)) continue;
                var resource = (string?)cls.Attribute("Path") ?? (string?)cls.Parent?.Attribute("Executable");
                if (!classes.TryAdd(id, resource)) classes[id] = null;
            }
        }

        var verbs = new List<(string Clsid, string Id, string Type, string? Label)>();
        foreach (var menu in manifest.Descendants().Where(x => IsDesktop(x, "FileExplorerContextMenus")))
        {
            if ((string?)menu.Parent?.Attribute("Category") != "windows.fileExplorerContextMenus") continue;
            var app = menu.Ancestors().FirstOrDefault(x => x.Name.LocalName == "Application") ?? manifest.Root!;
            var label = ((string?)app.Elements().FirstOrDefault(x => x.Name.LocalName == "VisualElements")
                ?.Attribute("DisplayName"))?.Trim();
            if (string.IsNullOrWhiteSpace(label) || label.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                label = null;
            foreach (var item in menu.Elements().Where(x => IsDesktop(x, "ItemType")))
            {
                var type = ((string?)item.Attribute("Type"))?.Trim();
                if (string.IsNullOrWhiteSpace(type)) continue;
                foreach (var verb in item.Elements().Where(x => IsDesktop(x, "Verb")))
                {
                    if (!TryId((string?)verb.Attribute("Clsid"), out var id)) continue;
                    verbs.Add((id, (string?)verb.Attribute("Id") ?? packageName, type, label));
                }
            }
        }

        var result = new List<RegisteredCommand>();
        foreach (var group in verbs.GroupBy(x => x.Clsid))
        {
            var verified = classes.TryGetValue(group.Key, out var resource) &&
                !string.IsNullOrWhiteSpace(resource) && !ProtectedPackage(packageName);
            var locations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (_, _, type, _) in group)
            {
                var location = type.ToLowerInvariant() switch
                {
                    "*" => nameof(Scene.File),
                    "directory" => nameof(Scene.Folder),
                    @"directory\background" => nameof(Scene.Background),
                    "desktopbackground" => nameof(Scene.Desktop),
                    "drive" => nameof(Scene.Drive),
                    _ when type.StartsWith('.') && NormalizeExtension(type) is { Length: > 0 } suffix => suffix,
                    _ => null
                };
                if (location == null) verified = false;
                locations.Add(location ?? type);
            }
            var labels = group.Select(x => x.Label).Distinct().ToArray();
            result.Add(new(family, group.First().Id, resource ?? "", group.Key, locations.ToArray(),
                verified, labels.Length == 1 ? labels[0] : null));
        }
        return result;
    }

    // Keep the shell owner and security integrations outside the editable surface.
    private static bool ProtectedPackage(string name) =>
        name.Equals("HRContextMenu", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("SecHealth", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Defender", StringComparison.OrdinalIgnoreCase) ||
        Compatibility.IsMenuProvider(name);
}
