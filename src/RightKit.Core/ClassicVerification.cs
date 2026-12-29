using Microsoft.Win32;

namespace RightKit.Core;

public static partial class ClassicMenus
{
    /// <summary>
    /// Validate the effective shell registration before committing, and again after
    /// writing HKCU, while the transaction can still roll back. The command may be
    /// supplied by HKLM even though one or more display properties are in HKCU.
    /// </summary>
    public static void Verify(EditPair pair, bool applied)
    {
        var original = pair.Before;
        if (original is { Kind: EntryKind.Handler, Surface: Surface.Classic } && NvidiaHandler(original.Clsid))
        {
            // Revalidate the driver binding and effective block state on both
            // sides of the transaction. A matching state produces no edit.
            var current = applied ? pair.After : original;
            _ = ModernMenus.PlanBlock(current, current.Hidden);
            return;
        }
        if (original is not { Kind: EntryKind.Static, Surface: Surface.Classic }) return;
        try
        {
            // Revalidate the scope and verb before using their identifiers to read the registry.
            _ = Plan(original, pair.After);
            string relative = original.Id["classic:".Length..];
            var parts = relative.Split(@"\shell\", StringSplitOptions.None);

            // Never reuse a handle from the inventory or from the HKCU transaction.
            // ReadVerb opens a new HKCR key and checks the current command source.
            var live = ReadVerb(original.Scene, original.Extension, parts[0], parts[1]);
            string inheritedIcon = "";
            if (applied && original.Icon != pair.After.Icon && string.IsNullOrWhiteSpace(pair.After.Icon))
            {
                // Removing a user's icon override may reveal the machine-provided resource.
                using var machine = Registry.LocalMachine.OpenSubKey(Classes + relative);
                inheritedIcon = Read(machine, "Icon");
            }
            VerifyEffective(pair, applied, live, inheritedIcon);
        }
        catch (Exception error) when (ReadError(error))
        {
            throw new InvalidOperationException(original.Source, error);
        }
    }

    internal static void VerifyEffective(EditPair pair, bool applied, MenuEntry? live, string inheritedIcon = "")
    {
        var original = pair.Before;
        var expected = applied ? pair.After : original;
        string expectedName = expected.Name == original.Name ? original.Name : MenuLabel(Label(expected.Name));
        string expectedIcon = expected.Icon == original.Icon ? original.Icon : IconValue(expected.Icon) ?? inheritedIcon;
        if (live is not { Kind: EntryKind.Static, Surface: Surface.Classic }
            || !IgnoreCase.Equals(live.Id, original.Id) || !IgnoreCase.Equals(live.Source, original.Source)
            || string.IsNullOrWhiteSpace(original.Command) || live.Command != original.Command
            || live.CommandStateHandler != original.CommandStateHandler
            || !live.Can(original.Caps) || live.Hidden != expected.Hidden
            || live.Name != expectedName || live.Icon != expectedIcon)
            throw new InvalidOperationException(original.Source);
    }
}
