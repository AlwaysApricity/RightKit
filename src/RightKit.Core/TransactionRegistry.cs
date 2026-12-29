using Microsoft.Win32;
using System.Globalization;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("RightKit.Tests")]

namespace RightKit.Core;

public sealed partial record RegistryEdit
{
    // An absent expectation means "capture at Apply". A snapshot with a null
    // value means "this value must still be absent", distinct from REG_SZ "".
    public RegistrySnapshot? Expected { get; init; }
    public bool DWord { get; init; }
}

public sealed record RegistrySnapshot(string? Value, bool Expand = false, bool DWord = false);

internal interface ITransactionRegistry
{
    RegistrySnapshot Read(string path, string name);
    bool KeyExists(string path);
    void Write(string path, string name, RegistrySnapshot value);
    void WriteChecked(string path, string name, RegistrySnapshot expected, RegistrySnapshot value)
        => Write(path, name, value);
    void PruneEmptyKey(string path);
}

internal sealed class UserMenuRegistry(SendToTargets? sendTo = null) : ITransactionRegistry
{
    internal const string Classes = @"Software\Classes\";
    internal const string Blocked = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
    private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;

    internal static void Validate(string path, string name, RegistrySnapshot value)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        if (path == SendToTargets.EditPath)
        {
            SendToTargets.Validate(name, value);
            return;
        }
        if (path == Coodesker.ConfigPath)
        {
            if (name != Coodesker.MenuEntryName || !Coodesker.ValidVisibility(value))
                throw new ArgumentException("Invalid Coodesker registry edit.");
            return;
        }
        bool blocked = IgnoreCase.Equals(path, Blocked);
        if ((!blocked && !path.StartsWith(Classes, StringComparison.OrdinalIgnoreCase)) ||
            path.Split('\\').Any(p => p.Length is 0 or > 255 || p is "." or "..") ||
            path.IndexOfAny(['/', '\0']) >= 0 || name.Contains('\0') || name.Length > 16383 ||
            value.Value?.Contains('\0') == true ||
            (blocked && (!Guid.TryParseExact(name, "B", out _) || value.Expand || value.DWord)) ||
            (value.DWord && (value.Expand || !IgnoreCase.Equals(name, "CommandFlags")
                || !uint.TryParse(value.Value, NumberStyles.None, CultureInfo.InvariantCulture, out _))))
            throw new ArgumentException("Invalid menu registry edit.");
    }

    public RegistrySnapshot Read(string path, string name)
    {
        if (path == SendToTargets.EditPath) return (sendTo ?? SendToTargets.ForUser()).Read(name);
        if (path == Coodesker.ConfigPath)
        {
            Validate(path, name, new(null));
            return Coodesker.ReadVisibility();
        }
        using var key = Registry.CurrentUser.OpenSubKey(path);
        if (key is null || !key.GetValueNames().Contains(name, IgnoreCase))
            return new(null);

        // Never expand environment variables in a backup.
        var kind = key.GetValueKind(name);
        var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return (kind, raw) switch
        {
            (RegistryValueKind.String, string s) => new(s),
            (RegistryValueKind.ExpandString, string s) => new(s, Expand: true),
            (RegistryValueKind.DWord, int n) when IgnoreCase.Equals(name, "CommandFlags")
                => new(unchecked((uint)n).ToString(CultureInfo.InvariantCulture), DWord: true),
            _ => throw new InvalidOperationException($"Unsupported menu value: {path}\\{name}")
        };
    }

    public bool KeyExists(string path)
    {
        if (path == SendToTargets.EditPath) return true;
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key != null;
    }

    public void WriteChecked(string path, string name, RegistrySnapshot expected, RegistrySnapshot value)
    {
        if (path != Coodesker.ConfigPath)
        {
            Write(path, name, value);
            return;
        }
        Validate(path, name, value);
        Coodesker.WriteVisibility(expected, value);
    }

    public void Write(string path, string name, RegistrySnapshot value)
    {
        Validate(path, name, value);
        if (path == Coodesker.ConfigPath) throw new InvalidOperationException(nameof(RegistryEdit.Expected));
        if (path == SendToTargets.EditPath)
        {
            (sendTo ?? SendToTargets.ForUser()).Write(name, value);
            return;
        }
        if (value.Value is null)
        {
            using var existing = Registry.CurrentUser.OpenSubKey(path, writable: true);
            existing?.DeleteValue(name, throwOnMissingValue: false);
            return;
        }
        using var key = Registry.CurrentUser.CreateSubKey(path);
        if (value.DWord)
            key.SetValue(name, unchecked((int)uint.Parse(value.Value, CultureInfo.InvariantCulture)), RegistryValueKind.DWord);
        else
            key.SetValue(name, value.Value, value.Expand ? RegistryValueKind.ExpandString : RegistryValueKind.String);
    }

    public void PruneEmptyKey(string path)
    {
        if (path == SendToTargets.EditPath || IgnoreCase.Equals(path, Coodesker.ConfigPath)) return;
        // Only a non-recursive delete on a previously absent key is allowed.
        using var key = Registry.CurrentUser.OpenSubKey(path);
        if (key is { SubKeyCount: 0, ValueCount: 0 })
            Registry.CurrentUser.DeleteSubKey(path, throwOnMissingSubKey: false);
    }
}
