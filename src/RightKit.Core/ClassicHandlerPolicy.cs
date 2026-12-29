using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace RightKit.Core;

public static partial class ClassicMenus
{
    // These Windows components live in Program Files, outside the usual
    // Windows directory check. Their CLSIDs must never be offered for blocking.
    private const string PhotoViewer = "{FFE2A43C-56B9-4BF5-9A79-CC6D4285608A}";
    private const string OleDb = "{2206CDB2-19C1-11D1-89E0-00C04FD7A829}";
    internal const string NvidiaPanel = "{3D1975AF-48C6-4F8E-A182-BE0E08FA86A9}";
    private const string NvidiaApp = "{A929C4CE-FD36-4270-B4F5-34ECAC5BD63C}";
    private const string NvidiaOpenGl = "{E97DEC16-A50D-49BB-AE24-CF682282E08D}";

    // Both callers pass the canonical uppercase, brace-delimited identity.
    private static bool NvidiaHandler(string id) => id is NvidiaPanel or NvidiaApp or NvidiaOpenGl;

    internal static bool HandlerLibraryAllowed(string id, string library)
    {
        if (id is PhotoViewer or OleDb || !LocalPath(library) || IsTool(library)) return false;
        if (!NvidiaHandler(id))
            return !IsSystemExecutable(library) && !ContainsAny(library, "Microsoft", "Windows Defender",
                "Antivirus", "Security", "Huorong", "360safe", "ESET", "Kaspersky");

        // A known ID with a different DLL must not fall back to the normal
        // third-party rule. Accept exactly one NVIDIA driver package directory.
        var repository = Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository") + "\\";
        if (!library.StartsWith(repository, StringComparison.OrdinalIgnoreCase)) return false;
        var parts = library[repository.Length..].Split('\\');
        return parts.Length == 2 && IgnoreCase.Equals(parts[1], id == NvidiaPanel ? "nvshext.dll" : "nv3dappshext.dll")
            && Regex.IsMatch(parts[0], @"\Anv[a-z0-9_]{2,16}\.inf_amd64_[0-9a-f]{16}\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    internal static bool BlockIdentityAllowed(MenuEntry row, string id)
    {
        if (id is PhotoViewer or OleDb) return false;
        if (!NvidiaHandler(id)) return true;
        return row is { Kind: EntryKind.Handler, Surface: Surface.Classic } &&
            row.Id == "handler:" + id && row.Clsid == id && HandlerLibraryAllowed(id, row.Icon) &&
            CurrentNvidiaRegistration(id, row.Icon, row.Source);
    }

    private static bool CurrentNvidiaRegistration(string id, string library, string source)
    {
        const string prefix = @"HKLM\" + Classes;
        if (!source.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        string relative = source[prefix.Length..];
        var parts = relative.Split(Handlers + "\\", StringSplitOptions.None);
        if (parts.Length != 2) return false;
        bool match = id switch
        {
            NvidiaPanel => parts[0] == Background && IgnoreCase.Equals(parts[1], "NvCplDesktopContext"),
            NvidiaApp => parts[0].ToLowerInvariant() is "exefile" or "lnkfile" && IgnoreCase.Equals(parts[1], "NvAppShExt"),
            NvidiaOpenGl => ValidSegment(parts[0]) && IgnoreCase.Equals(parts[1], "OpenGLShExt"),
            _ => false
        };
        if (!match) return false;
        try
        {
            // Reject per-user overrides and stale inventory after a driver update.
            // Never activate the handler or change any of its registration keys.
            string cls = $@"CLSID\{id}";
            if (Registry.CurrentUser.OpenSubKeyExists(Classes + relative) ||
                Registry.CurrentUser.OpenSubKeyExists(Classes + cls)) return false;
            using var handler = Registry.LocalMachine.OpenSubKey(Classes + relative);
            using var server = Registry.LocalMachine.OpenSubKey(Classes + cls + @"\InprocServer32");
            return handler != null && server != null &&
                handler.GetValueKind("") == RegistryValueKind.String && IgnoreCase.Equals(Read(handler), id) &&
                server.GetValueKind("") == RegistryValueKind.String && IgnoreCase.Equals(Read(server), library) &&
                File.Exists(library);
        }
        catch (Exception ex) when (ReadError(ex)) { return false; }
    }
}
