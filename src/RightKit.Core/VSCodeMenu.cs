using Microsoft.Win32;

namespace RightKit.Core;

/// <summary>One OpenWithCode command can appear in both Explorer menu surfaces.</summary>
public static class VSCodeMenu
{
    internal const string Family = "Microsoft.VisualStudioCode_8wekyb3d8bbwe";
    internal const string Clsid = "{1C6DF0C0-192A-4451-BE36-6A59A86A692E}";
    private const string CommandId = "packaged:" + Clsid;
    internal const string TitlePath = @"Software\Classes\VSCodeContextMenu";
    private const string TitleValue = "Title";

    public static bool IsCommand(MenuEntry entry) =>
        entry is { Kind: EntryKind.Packaged, Surface: Surface.Modern or Surface.Classic,
            Source: Family, Clsid: Clsid, Id: CommandId };

    internal static RegistrySnapshot? ReadTitle()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(TitlePath);
            if (key?.GetValue(TitleValue, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string value)
                return null;
            return key.GetValueKind(TitleValue) switch
            {
                RegistryValueKind.String => new(value),
                RegistryValueKind.ExpandString => new(value, Expand: true),
                _ => null
            };
        }
        catch (Exception ex) when (Compatibility.ReadFailed(ex)) { return null; }
    }

    private static bool Valid(string? name, bool expand) =>
        name is { Length: > 0 and <= 256 } && !name.StartsWith('@') &&
        (!expand || !name.Contains('%')) && ClassicPopupRule.TextAllowed(name, 256);

    internal static MenuEntry WithTitle(MenuEntry entry, RegistrySnapshot? title)
    {
        if (!IsCommand(entry) || title is not { Value: { } value, DWord: false } ||
            !Valid(value, title.Expand)) return entry;
        return entry with
        {
            Name = value, CodeTitle = title,
            Caps = entry.Can(Capability.Block) && !entry.ExternalDisabled
                ? entry.Caps | Capability.Rename : entry.Caps
        };
    }

    internal static void Include(List<MenuEntry> rows, MenuEntry code)
    {
        if (!IsCommand(code) || code.CodeTitle == null || rows.Any(r =>
            r.Id == code.Id || r.Clsid.Equals(Clsid, StringComparison.OrdinalIgnoreCase))) return;

        int index = rows.FindIndex(r => r.Id.EndsWith(@"\shell\AnyCode", StringComparison.OrdinalIgnoreCase));
        rows.Insert(index < 0 ? rows.Count : index, code with { Surface = Surface.Classic });
    }

    // PlanBlock verifies current package ownership before we get here. Only
    // edit an existing user title and retain the original registry value kind.
    internal static RegistryEdit Rename(EditPair pair)
    {
        var row = pair.Before;
        if (!IsCommand(row) || row.ExternalDisabled || !row.Can(Capability.Block | Capability.Rename) ||
            row.CodeTitle is not { Value: { } original, DWord: false } title ||
            original != row.Name || !Valid(original, title.Expand) ||
            pair.After != (row with { Name = pair.After.Name, Hidden = pair.After.Hidden }))
            throw new InvalidOperationException(nameof(Capability));
        if (!Valid(pair.After.Name, title.Expand)) throw new ArgumentException(nameof(MenuEntry.Name));
        return new(TitlePath, TitleValue, pair.After.Name, title.Expand) { Expected = title };
    }

    internal static void VerifyRename(EditPair pair, bool applied)
    {
        var edit = Rename(pair);
        var expected = applied ? new RegistrySnapshot(edit.Value, edit.Expand) : edit.Expected;
        if (ReadTitle() != expected) throw new InvalidOperationException(TitlePath);
    }
}
