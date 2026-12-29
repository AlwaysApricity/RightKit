using Microsoft.Win32;
using System.Text.Json;

namespace RightKit.Core;

public static partial class ClassicMenus
{
    internal static (bool Hidden, bool External, bool CanToggle)? NewTemplateState(
        string suffix, string[] names, string[] siblings)
    {
        bool active = CreationValues.Any(v => names.Contains(v, IgnoreCase));
        bool saved = CreationValues.Any(v => names.Contains(Inactive + v, IgnoreCase));
        if (!active && !saved) return null;

        // A renamed key belongs to another manager. If both keys exist, keep
        // the live one visible, but don't edit either side of a possible move.
        bool external = !IgnoreCase.Equals(suffix, "ShellNew");
        bool conflict = NewKeys.Skip(1).Any(k => siblings.Contains(k, IgnoreCase));
        return (external || !active, external, !external && !conflict && active != saved);
    }

    // Compare the same logical creation values on either side of a hide/show.
    // Keep missing values distinct from empty strings and preserve REG_EXPAND_SZ.
    private static string? TemplateSignature(RegistryKey key, string[] names, string prog, bool hidden)
    {
        var parts = new List<string> { prog };
        foreach (string name in CreationValues)
        {
            string actual = hidden ? Inactive + name : name;
            if (!names.Contains(actual, IgnoreCase)) continue;
            var kind = key.GetValueKind(actual);
            if (kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString) ||
                key.GetValue(actual, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string raw)
                return null;
            parts.Add(name);
            parts.Add(kind.ToString());
            parts.Add(raw);
        }
        return JsonSerializer.Serialize(parts);
    }

    internal static void VerifyNew(EditPair pair, bool applied)
    {
        var original = pair.Before;
        if (original is not { Kind: EntryKind.New, Scene: Scene.New, Surface: Surface.Classic,
                Caps: Capability.Hide, ExternalDisabled: false, NewTemplateSignature: not null }
            || !original.Id.StartsWith("new:", StringComparison.Ordinal)
            || pair.After != (original with { Hidden = !original.Hidden }))
            throw new InvalidOperationException(original.Source);

        string relative = original.Id["new:".Length..];
        if (!UserTemplate(relative, original.Source) || !IgnoreCase.Equals(relative.Split('\\')[0], original.Extension))
            throw new InvalidOperationException(original.Source);

        // Re-read the merged binding just for this extension, including its
        // current ProgID and any competing disabled registration.
        var live = ReadNew(original.Extension).FirstOrDefault(row => IgnoreCase.Equals(row.Id, original.Id));
        VerifyNewEffective(pair, applied, live);
    }

    internal static void VerifyNewEffective(EditPair pair, bool applied, MenuEntry? live)
    {
        var expected = applied ? pair.After : pair.Before;
        if (live is not { Kind: EntryKind.New, Scene: Scene.New, Surface: Surface.Classic,
                Caps: Capability.Hide, ExternalDisabled: false, NewTemplateSignature: not null }
            || !IgnoreCase.Equals(live.Id, expected.Id) || !IgnoreCase.Equals(live.Source, expected.Source)
            || live.NewTemplateSignature != expected.NewTemplateSignature || live.Hidden != expected.Hidden
            || live.Command != expected.Command || live.Name != expected.Name || live.Icon != expected.Icon)
            throw new InvalidOperationException(expected.Source);
    }
}
