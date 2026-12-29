using Microsoft.Win32;

namespace RightKit.Core;

public static partial class ClassicMenus
{
    // Oink's command is a normal Shell verb with a separate availability
    // provider. Keep the binding in Explorer, including inside a cascade.
    // RightKit never instantiates the handler or queries the clipboard.
    private const string OinkVerb = "OinkPasteAsFile";
    private const string OinkHandler = "{87D83265-289B-446D-A5F9-E4B9DA83A875}";
    private const Capability OinkCaps = Capability.Hide | Capability.Rename | Capability.Move;
    private static readonly string OinkPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Oink");
    private static readonly string OinkExe = Path.Combine(OinkPath, "oink.exe");
    private static readonly string OinkLibrary = Path.Combine(OinkPath, "OinkPasteMenu.dll");
    private static readonly string OinkIcon = $"\"{OinkLibrary}\",-101";

    private static string OinkRoot(Scene scene) => scene switch
    {
        Scene.Desktop or Scene.Background => Background,
        Scene.Folder => "Directory",
        Scene.File or Scene.Extension => "*",
        _ => ""
    };

    private static string OinkArguments(Scene scene) => scene switch
    {
        Scene.Desktop or Scene.Background => "--paste-as-file \"%V\\.\"",
        Scene.Folder => "--paste-as-file \"%1\\.\"",
        Scene.File or Scene.Extension => "--paste-as-file \"%1\"",
        _ => throw new ArgumentException(nameof(scene))
    };

    private static string OinkCommand(Scene scene) => $"\"{OinkExe}\" {OinkArguments(scene)}";

    private static bool IsOinkRegistration(Scene scene, string root, RegistryKey verb, RegistryKey? action, string command)
    {
        if (action == null || root != OinkRoot(scene) || !LocalPath(OinkExe) ||
            Read(verb, "CommandStateHandler") != OinkHandler || command != OinkCommand(scene) ||
            Read(verb, "Icon") != OinkIcon || action.GetValueKind("") != RegistryValueKind.String ||
            verb.GetValueKind("CommandStateHandler") != RegistryValueKind.String ||
            verb.GetValueKind("Icon") != RegistryValueKind.String ||
            (root == Background ? verb.GetValue("MultiSelectModel") != null : Read(verb, "MultiSelectModel") != "Single") ||
            verb.SubKeyCount != 1 || action.SubKeyCount != 0 || action.ValueCount != 1) return false;
        // Reject new conditions, delegated execution and custom selection
        // models instead of silently losing them in a generated verb.
        string[] allowed = ["", "MUIVerb", "LegacyDisable", "Icon", "MultiSelectModel", "CommandStateHandler"];
        if (verb.GetValueNames().Except(allowed, IgnoreCase).Any()) return false;
        using var server = Registry.ClassesRoot.OpenSubKey($@"CLSID\{OinkHandler}\InprocServer32");
        return Read(server) == OinkLibrary && File.Exists(OinkExe) && File.Exists(OinkLibrary);
    }

    private static bool IsOinkId(string? id) => id?.StartsWith("classic:", StringComparison.OrdinalIgnoreCase) == true &&
        id.EndsWith(@"\shell\" + OinkVerb, StringComparison.OrdinalIgnoreCase);

    private static bool OinkOrigin(string id, Scene scene) => OinkRoot(scene) is { Length: > 0 } root &&
        IgnoreCase.Equals(id, $@"classic:{root}\shell\{OinkVerb}");

    private static bool IsOinkSource(MenuEntry item) =>
        item is { Kind: EntryKind.Static, Surface: Surface.Classic, Clsid: "", CommandStateHandler: OinkHandler } &&
        OinkOrigin(item.Id, item.Scene) && item.Command == OinkCommand(item.Scene) && item.Icon == OinkIcon;

    private static bool TryCopyOink(MenuEntry source, out MenuEntry copy)
    {
        copy = null!;
        if (!IsOinkSource(source)) return false;
        copy = new()
        {
            Id = Guid.NewGuid().ToString("N"), OriginId = source.Id, Name = source.Name,
            Kind = EntryKind.Custom, Scene = source.Scene, Surface = Surface.Classic, Extension = source.Extension,
            CommandStateHandler = OinkHandler, Caps = OinkCaps, Program = OinkExe,
            Arguments = OinkArguments(source.Scene), Icon = OinkIcon,
            Locations = source.Scene switch
            {
                Scene.Desktop or Scene.Extension => [source.Scene.ToString()],
                _ => Locations(OinkRoot(source.Scene))
            }
        };
        return true;
    }

    // This check also runs when reading a saved layout. Never trust a CLSID
    // from disk, or downgrade a saved stateful command to an ordinary one.
    internal static bool ValidStateBinding(MenuEntry row) => row.CommandStateHandler == ""
        ? !IsOinkId(row.OriginId)
        : row is { Kind: EntryKind.Custom, Surface: Surface.Classic, CommandStateHandler: OinkHandler,
            Caps: OinkCaps, Clsid: "", Command: "", Branch: "", WorkingDirectory: "" } &&
            OinkOrigin(row.OriginId, row.Scene) && row.Program == OinkExe && row.Icon == OinkIcon &&
            row.Arguments == OinkArguments(row.Scene);

    private static void AppendOink(MenuEntry row, string key, Action<RegistryEdit> add)
    {
        add(new(key, "Icon", OinkIcon));
        add(new(key, "CommandStateHandler", OinkHandler));
        if (OinkRoot(row.Scene) != Background) add(new(key, "MultiSelectModel", "Single"));
        add(new(key + @"\command", "", OinkCommand(row.Scene)));
    }

    // Copy-only operations do not have a pending source overlay. Check the
    // original registration at apply time even in this case. Deleting stale
    // copies must still work after the provider is uninstalled.
    internal static void VerifyStateBindings(Draft draft, bool applied)
    {
        foreach (var row in draft.Layout.Items)
        {
            if (row.CommandStateHandler == "") continue;
            var edit = draft.Writes.FirstOrDefault(w => w.Value != null &&
                w.Path.EndsWith("." + row.Id, StringComparison.OrdinalIgnoreCase));
            if (edit == null) continue;
            var source = ReadVerb(row.Scene, row.Extension, OinkRoot(row.Scene), OinkVerb);
            if (source == null || !IsOinkSource(source)) throw new InvalidOperationException(row.OriginId);
            if (!applied) continue;
            // A label-only edit does not rewrite the availability handler.
            // If a previous copy drifted, roll back instead of reporting success.
            using var copy = Registry.ClassesRoot.OpenSubKey(edit.Path[Classes.Length..]);
            using var action = copy?.OpenSubKey("command");
            if (copy == null || action == null || Read(copy, "MUIVerb") != Label(row.Name) ||
                Read(copy, "CommandStateHandler") != OinkHandler || Read(action) != OinkCommand(row.Scene) ||
                action.ValueCount != 1 || copy.GetValue("ExplorerCommandHandler") != null ||
                copy.GetValue("LegacyDisable") != null || copy.GetValue("SubCommands") != null)
                throw new InvalidOperationException(edit.Path);
        }
    }
}
