using Microsoft.Win32;

namespace RightKit.Core;

public static partial class ClassicMenus
{
    // Some tools append a dash inside the closing brace. Treat this as
    // attribution evidence only, never as a valid, recoverable COM class.
    private sealed record DisabledProvider(Guid Id, string Key, string Title, string LibrarySuffix, bool System = false);

    private static readonly DisabledProvider[] DisabledProviders =
    [
        new(new("2A118EB5-5797-4F5E-8B3D-F4ECBA3C98E4"), "AccExt", "Adobe Creative Cloud (CoreSync)",
            @"\Adobe\CoreSyncExtension\CoreSync_x64.dll"),
        new(new("A6595CD1-BF77-430A-A452-18696685F7C7"), "Adobe.Acrobat.ContextMenu", "Adobe Acrobat",
            @"\Acrobat Elements\ContextMenuShim64.dll"),
        new(new("23170F69-40C1-278A-1000-000100020000"), "7-Zip", "7-Zip", @"\7-zip.dll"),
        new(new("E2BF9676-5F8F-435C-97EB-11607A5BEDF7"), "modernsharing", "modernsharing", "ntshrui.dll", true),
        new(new("D6791A63-E7E2-4FEE-BF52-5DED8E86E9B8"), "{D6791A63-E7E2-4FEE-BF52-5DED8E86E9B8-}",
            "Portable Devices Menu", "wpdshext.dll", true)
    ];

    internal static bool TryDisabledHandler(string name, string value, out Guid id)
    {
        id = Guid.Empty;
        if (!ValidSegment(name) || string.IsNullOrWhiteSpace(name) || Guid.TryParse(name, out _)) return false;
        var marker = value.Length == 0 ? name : value;
        if (marker.Length != 39 || marker[0] != '{' || !marker.EndsWith("-}", StringComparison.Ordinal) ||
            !Guid.TryParseExact(marker.AsSpan(1, 36), "D", out var parsed) || parsed == Guid.Empty ||
            !IgnoreCase.Equals(marker, "{" + parsed.ToString("D") + "-}")) return false;
        if (value.Length != 0 && name.AsSpan().IndexOfAny('{', '}') >= 0) return false;
        // A known key or ID must not be attributed to a different provider.
        foreach (var provider in DisabledProviders)
            if (IgnoreCase.Equals(name, provider.Key) != (parsed == provider.Id)) return false;
        id = parsed;
        return true;
    }

    private static MenuEntry? ReadDisabledHandler(Guid id, string library, string relative,
        Scene scene, string extension, List<(string Root, string Name)> refs)
    {
        try
        {
            // An HKCU overlay can mask a different live registration in HKLM.
            // Do not infer an inactive registration from merged evidence.
            using var user = Registry.CurrentUser.OpenSubKey(Classes + relative);
            using var machine = Registry.LocalMachine.OpenSubKey(Classes + relative);
            if ((user == null) == (machine == null)) return null;
            var key = user ?? machine!;
            var name = relative[(relative.LastIndexOf('\\') + 1)..];
            if (key.SubKeyCount != 0 || key.GetValueNames() is not [var only] ||
                key.GetValueKind(only) != RegistryValueKind.String ||
                !TryDisabledHandler(name, Read(key), out var actual) || actual != id) return null;
            // A renamed GUID key carries its old name as the sole value name.
            // A renamed default value instead has an ordinary named parent key.
            if (!IgnoreCase.Equals(only, name.EndsWith("-}", StringComparison.Ordinal) ? id.ToString("B") : ""))
                return null;
            var source = (user != null ? @"HKCU\" : @"HKLM\") + Classes + relative;
            return DescribeDisabledHandler(id, library, source, scene, extension,
                refs.SelectMany(r => Locations(r.Root)).Distinct().ToArray());
        }
        catch (Exception ex) when (ReadError(ex)) { return null; }
    }

    internal static MenuEntry? DescribeDisabledHandler(Guid id, string library, string source,
        Scene scene, string extension, string[] locations)
    {
        var provider = DisabledProviders.FirstOrDefault(p => p.Id == id);
        if (!LocalPath(library) || IsTool(library) ||
            library.AsSpan(2).IndexOfAny(':', '"', '/') >= 0 || library.Contains('%') ||
            !library.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
            !IgnoreCase.Equals(library, Path.GetFullPath(library))) return null;
        if (provider is { System: true })
        {
            if (!IgnoreCase.Equals(library, Path.Combine(Environment.SystemDirectory, provider.LibrarySuffix))) return null;
        }
        else if (IsSystemExecutable(library) || provider != null &&
            !library.EndsWith(provider.LibrarySuffix, StringComparison.OrdinalIgnoreCase)) return null;
        var name = source[(source.LastIndexOf('\\') + 1)..];
        if (id == Guid.Empty || !ValidSegment(name) || string.IsNullOrWhiteSpace(name) ||
            provider != null && !IgnoreCase.Equals(name, provider.Key)) return null;
        var title = provider?.Title ?? (name.StartsWith('{') ? Path.GetFileNameWithoutExtension(library) : name.Trim());

        // Keep Clsid empty: sharing the visibility identity of a real handler
        // would make a pending "unblock" preview look like a repair.
        return new MenuEntry
        {
            Id = "external-disabled:" + id.ToString("B").ToUpperInvariant(),
            Kind = EntryKind.Handler, Scene = scene, Extension = extension, Name = title,
            Source = source, Locations = locations, Hidden = true, ExternalDisabled = true
        };
    }
}
