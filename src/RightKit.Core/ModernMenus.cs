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
    private static readonly object Sync = new();
    private static RegisteredCommand[]? _catalog;

    public static void Invalidate()
    {
        lock (Sync) _catalog = null;
    }

    private static RegisteredCommand[] Catalog()
    {
        lock (Sync) return _catalog ??= Discover().ToArray();
    }

    public static IReadOnlyList<MenuEntry> Scan(Scene scene, string extension)
    {
        if (scene is Scene.New or Scene.SendTo or Scene.OpenWith or Scene.Computer or Scene.RecycleBin)
            return [];

        var entries = new List<MenuEntry>();
        foreach (var command in Catalog())
        {
            if (!command.Matches(scene, extension)) continue;
            var status = ReadBlock(command.Clsid);
            entries.Add(new MenuEntry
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
                Locations = [.. command.Locations],
                Hidden = status.Hidden
            });
        }
        return entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Id).ToList();
    }

    public static bool IsBlocked(string clsid) => TryId(clsid, out var id) && ReadBlock(id).Hidden;

    public static bool CanBlock(string clsid) => TryId(clsid, out var id) && ReadBlock(id).Editable;

    public static IReadOnlyList<RegistryEdit> PlanBlock(MenuEntry original, bool hide)
    {
        if (original.Kind is not (EntryKind.Handler or EntryKind.Packaged) ||
            !original.Can(Capability.Block) || !TryId(original.Clsid, out var id))
            throw new InvalidOperationException("InvalidHandler");
        if (original.Kind == EntryKind.Packaged && !Catalog().Any(x => x.Clsid == id && x.Verified))
            throw new InvalidOperationException("UnverifiedHandler");

        var current = ReadBlock(id);
        if (!current.Editable || current.Hidden != original.Hidden)
            throw new InvalidOperationException("BlockStateChanged");
        return hide == current.Hidden ? [] : [new(BlockedPath, id, hide ? "" : null)];
    }

    private static (bool Hidden, bool Editable) ReadBlock(string id)
    {
        try
        {
            using var machine = Registry.LocalMachine.OpenSubKey(BlockedPath);
            using var user = Registry.CurrentUser.OpenSubKey(BlockedPath);
            if (machine?.GetValueNames().Contains(id, StringComparer.OrdinalIgnoreCase) == true)
                return (true, false);
            if (user?.GetValueNames().Contains(id, StringComparer.OrdinalIgnoreCase) != true)
                return (false, true);
            return (true, user.GetValueKind(id) == RegistryValueKind.String);
        }
        catch (Exception ex) when (Compatibility.ReadFailed(ex))
        {
            // Access denied or a concurrent deletion. Never offer to overwrite such a value.
            return (false, false);
        }
    }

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

    private static string NormalizeExtension(string extension)
    {
        var suffix = extension.Trim().TrimStart('.');
        return suffix.Length > 0 ? "." + suffix.ToLowerInvariant() : "";
    }

    internal sealed record RegisteredCommand(
        string Family, string Title, string Icon, string Clsid, string[] Locations, bool Verified, string? AppLabel)
    {
        internal bool Matches(Scene scene, string extension)
        {
            var files = Locations.Contains(nameof(Scene.File));
            var specific = Locations.Contains(NormalizeExtension(extension), StringComparer.OrdinalIgnoreCase);
            return scene switch
            {
                Scene.Extension or Scene.Multi => files || specific,
                Scene.Mixed => (files || specific) && Locations.Contains(nameof(Scene.Folder)),
                _ => Locations.Contains(scene.ToString())
            };
        }
    }

    private static IEnumerable<RegisteredCommand> Discover()
    {
        // Only the current user's live registrations are considered. An elevated
        // process must not discover a different user's staged package as active.
        using var key = Registry.ClassesRoot.OpenSubKey(@"PackagedCom\Package");
        var packageNames = key?.GetSubKeyNames();
        var manager = new PackageManager();
        var commands = new List<RegisteredCommand>();
        packageNames ??= manager.FindPackagesForUser("").Select(p => p.Id.FullName).ToArray();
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
                    commands.Add(item with
                    {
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
        // A duplicated class across packages has ambiguous ownership. Still show
        // the impacted locations, but do not offer a per-package toggle.
        return commands.GroupBy(x => x.Clsid).Select(group =>
        {
            var first = group.First();
            return group.Count() == 1 ? first : first with
            {
                Verified = false,
                Locations = group.SelectMany(x => x.Locations).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
            };
        });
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
        static bool IsDesktop(XElement element, string name) => element.Name.LocalName == name &&
            element.Name.NamespaceName.StartsWith(DesktopSchema, StringComparison.Ordinal);

        var classes = new Dictionary<string, string>();
        foreach (var server in manifest.Descendants().Where(x => x.Name.LocalName == "ComServer" &&
                     x.Name.NamespaceName.StartsWith(ComSchema, StringComparison.Ordinal)))
        {
            foreach (var cls in server.Descendants().Where(x => x.Name.LocalName == "Class"))
                if (TryId((string?)cls.Attribute("Id"), out var id))
                    classes[id] = (string?)cls.Attribute("Path") ?? (string?)cls.Parent?.Attribute("Executable") ?? "";
        }
        string? appLabel = (string?)manifest.Descendants().FirstOrDefault(x => x.Name.LocalName == "VisualElements")
            ?.Attribute("DisplayName");
        if (string.IsNullOrWhiteSpace(appLabel) || appLabel.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
            appLabel = null;

        var verbs = new List<(string Clsid, string Id, string Type)>();
        foreach (var menu in manifest.Descendants().Where(x => IsDesktop(x, "FileExplorerContextMenus")))
        {
            if ((string?)menu.Parent?.Attribute("Category") != "windows.fileExplorerContextMenus") continue;
            foreach (var item in menu.Elements().Where(x => IsDesktop(x, "ItemType")))
            {
                var type = (string?)item.Attribute("Type");
                if (string.IsNullOrWhiteSpace(type)) continue;
                foreach (var verb in item.Elements().Where(x => IsDesktop(x, "Verb")))
                {
                    if (!TryId((string?)verb.Attribute("Clsid"), out var id)) continue;
                    verbs.Add((id, (string?)verb.Attribute("Id") ?? packageName, type));
                }
            }
        }

        var result = new List<RegisteredCommand>();
        foreach (var group in verbs.GroupBy(x => x.Clsid))
        {
            var verified = classes.TryGetValue(group.Key, out var resource) && !ProtectedPackage(packageName);
            var locations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (_, _, type) in group)
            {
                var location = type.ToLowerInvariant() switch
                {
                    "*" => nameof(Scene.File),
                    "directory" => nameof(Scene.Folder),
                    @"directory\background" => nameof(Scene.Background),
                    "desktopbackground" => nameof(Scene.Desktop),
                    "drive" => nameof(Scene.Drive),
                    _ when type.StartsWith('.') && type.Length > 1 => type.ToLowerInvariant(),
                    _ => null
                };
                if (location == null) verified = false;
                locations.Add(location ?? type);
            }
            result.Add(new(family, group.First().Id, resource ?? "", group.Key, locations.ToArray(), verified, appLabel));
        }
        return result;
    }

    // Keep the shell owner and security integrations outside the editable surface.
    private static bool ProtectedPackage(string name) =>
        name.Equals("HRContextMenu", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("SecHealth", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Defender", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("StartAllBack", StringComparison.OrdinalIgnoreCase);
}
