using Microsoft.Win32;

namespace RightKit.Core;

public static partial class ClassicMenus
{
    // Some tools append a dash inside the closing brace. Treat this as
    // attribution evidence only, never as a valid, recoverable COM class.
    private sealed record DisabledProvider(Guid Id, string Key, string Title, string LibrarySuffix)
    {
        public string Marker { get; } = "{" + Id.ToString("D") + "-}";
    }

    private static readonly DisabledProvider[] DisabledProviders =
    [
        new(new("2A118EB5-5797-4F5E-8B3D-F4ECBA3C98E4"), "AccExt", "Adobe Creative Cloud (CoreSync)",
            @"\Adobe\CoreSyncExtension\CoreSync_x64.dll"),
        new(new("A6595CD1-BF77-430A-A452-18696685F7C7"), "Adobe.Acrobat.ContextMenu", "Adobe Acrobat",
            @"\Acrobat Elements\ContextMenuShim64.dll")
    ];

    internal static bool TryDisabledHandler(string name, string value, out Guid id)
    {
        foreach (var provider in DisabledProviders)
        {
            if (!IgnoreCase.Equals(name, provider.Key) || !IgnoreCase.Equals(value, provider.Marker)) continue;
            id = provider.Id;
            return true;
        }
        id = Guid.Empty;
        return false;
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
            if (key.ValueCount != 1 || key.SubKeyCount != 0 || key.GetValueKind("") != RegistryValueKind.String ||
                !TryDisabledHandler(relative[(relative.LastIndexOf('\\') + 1)..], Read(key), out var actual) ||
                actual != id) return null;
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
        if (provider == null || !LocalPath(library) || IsSystemExecutable(library) || IsTool(library) ||
            library.AsSpan(2).IndexOfAny(':', '"', '/') >= 0 || library.Contains('%') ||
            !library.EndsWith(provider.LibrarySuffix, StringComparison.OrdinalIgnoreCase) ||
            !IgnoreCase.Equals(library, Path.GetFullPath(library))) return null;

        // Keep Clsid empty: sharing the visibility identity of a real handler
        // would make a pending "unblock" preview look like a repair.
        return new MenuEntry
        {
            Id = "external-disabled:" + id.ToString("B").ToUpperInvariant(),
            Kind = EntryKind.Handler, Scene = scene, Extension = extension, Name = provider.Title,
            Source = source, Locations = locations, Hidden = true, ExternalDisabled = true
        };
    }
}
