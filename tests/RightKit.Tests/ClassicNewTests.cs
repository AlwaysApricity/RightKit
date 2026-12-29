using RightKit.Core;

namespace RightKit.Tests;

internal static class ClassicNewTests
{
    public static void Run()
    {
        foreach (string suffix in new[] { "ShellNew.DisabledByUser", "-ShellNew" })
        {
            Check(ClassicMenus.NewTemplateState(suffix, ["FileName"], [suffix]) is
                { Hidden: true, External: true, CanToggle: false });
            Check(ClassicMenus.NewTemplateState("ShellNew", ["NullFile"], ["ShellNew", suffix.ToUpperInvariant()]) is
                { Hidden: false, External: false, CanToggle: false });
        }
        Check(ClassicMenus.NewTemplateState("ShellNew", ["IconPath"], ["ShellNew"]) == null);
        Check(ClassicMenus.NewTemplateState("ShellNew", ["RightKit.Disabled.Command"], ["ShellNew"]) is
            { Hidden: true, External: false, CanToggle: true });
        Check(ClassicMenus.NewTemplateState("ShellNew", ["NullFile", "RightKit.Disabled.Command"], ["ShellNew"]) is
            { Hidden: false, External: false, CanToggle: false });

        var original = new MenuEntry
        {
            Id = @"new:.sample\ShellNew", Scene = Scene.New, Extension = ".sample",
            Source = @"HKCU\Software\Classes\.sample\ShellNew", Name = "Sample", Kind = EntryKind.New,
            Caps = Capability.Hide, NewTemplateSignature = "original", Locations = [nameof(Scene.New)]
        };
        var hidden = original with { Hidden = true };
        var change = new EditPair(original, hidden);
        ClassicMenus.VerifyNewEffective(change, false, original with { Locations = [nameof(Scene.New)] });
        ClassicMenus.VerifyNewEffective(change, true, hidden);
        ClassicMenus.VerifyNewEffective(new(hidden, original), true, original);
        Invalid(() => ClassicMenus.VerifyNewEffective(change, false, null));
        Invalid(() => ClassicMenus.VerifyNewEffective(change, true, original));
        Invalid(() => ClassicMenus.VerifyNewEffective(change, false, original with { NewTemplateSignature = "changed" }));
        Invalid(() => ClassicMenus.VerifyNewEffective(change, true, hidden with { Caps = Capability.None }));
        Invalid(() => ClassicMenus.VerifyNewEffective(change, true, hidden with { ExternalDisabled = true }));
        Invalid(() => ClassicMenus.VerifyNewEffective(change, true, hidden with { Source = "HKLM" }));
        Invalid(() => ClassicMenus.VerifyNew(new(original, hidden with { Name = "other" }), false));

        // Exercise installed markers when present. Do not create test keys.
        foreach (var row in ClassicMenus.Scan(Scene.New, ""))
        {
            if (row.Id.EndsWith(@"\ShellNew.DisabledByUser") || row.Id.EndsWith(@"\-ShellNew"))
            {
                Check(row is { Hidden: true, ExternalDisabled: true, Caps: Capability.None });
                Invalid(() => ClassicMenus.Plan(row, row with { Hidden = false }));
            }
            if (row.Can(Capability.Hide))
            {
                var target = row with { Hidden = !row.Hidden };
                ClassicMenus.Verify(new(row, target), false);
                Check(ClassicMenus.Plan(row, target).Count >= 2);
            }
        }
    }

    private static void Check(bool success)
    {
        if (!success) throw new Exception("Invalid ShellNew state");
    }

    private static void Invalid(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Unsafe ShellNew change accepted");
    }
}
