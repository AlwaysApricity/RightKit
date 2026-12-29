using System.Diagnostics;
using Microsoft.Win32;

namespace RightKit.Core;

public static partial class Coodesker
{
    internal const string ConfigPath = @"Software\Coodesker\config";
    internal const string MenuEntryName = "menuEntry";
    private const string SupportedVersion = "2.2.2.7";

    // This is the only build whose default and persisted switch are known.
    // Installed-only records and other versions remain informational.
    internal static bool SupportedBuild(string? product, string? publisher, string? original,
        string? fileVersion, string? productVersion) =>
        product == English && publisher == "www.coodesker.com" && IgnoreCase.Equals(original, "coodesker.exe") &&
        fileVersion == SupportedVersion && productVersion == SupportedVersion;

    private static bool SupportedImage(string? image)
    {
        if (image == null || !IsImage(image)) return false;
        var info = FileVersionInfo.GetVersionInfo(image);
        return SupportedBuild(info.ProductName, info.CompanyName, info.OriginalFilename,
            info.FileVersion, info.ProductVersion);
    }

    // A missing DWORD on an existing key means the product default (shown).
    // A missing key, unsupported type or unrecognized value is never writable.
    internal static bool ValidVisibility(RegistrySnapshot? value) => value is
        { Expand: false, DWord: true, Value: "0" or "1" } or { Expand: false, DWord: false, Value: null };

    private static RegistrySnapshot? TryReadVisibility(string? image)
    {
        try { return SupportedImage(image) ? ReadVisibility() : null; }
        catch (Exception e) when (Compatibility.ReadFailed(e) || e is InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    internal static RegistrySnapshot ReadVisibility()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ConfigPath) ?? throw Conflict();
        return ReadVisibility(key);
    }

    private static RegistrySnapshot ReadVisibility(RegistryKey key)
    {
        if (!key.GetValueNames().Contains(MenuEntryName, IgnoreCase)) return new(null);
        if (key.GetValueKind(MenuEntryName) != RegistryValueKind.DWord ||
            key.GetValue(MenuEntryName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not int value ||
            value is not (0 or 1)) throw Conflict();
        return new(value == 0 ? "0" : "1", DWord: true);
    }

    internal static void WriteVisibility(RegistrySnapshot expected, RegistrySnapshot target)
    {
        if (!ValidVisibility(expected) || !ValidVisibility(target) || !SupportedImage(RunningImage()))
            throw Conflict();
        // The provider owns the key. Do not create or prune it. Recheck on
        // the same handle after the backup and the live process/version check.
        using var key = Registry.CurrentUser.OpenSubKey(ConfigPath, writable: true) ?? throw Conflict();
        if (ReadVisibility(key) != expected) throw Conflict();
        if (target.Value == null) key.DeleteValue(MenuEntryName);
        else key.SetValue(MenuEntryName, target.Value == "0" ? 0 : 1, RegistryValueKind.DWord);
    }

    internal static RegistryEdit Plan(MenuEntry before, MenuEntry after)
    {
        if (!IsEntry(before) || before.Caps != Capability.Hide || !IsImage(before.Icon) ||
            !ValidVisibility(before.ExternalVisibility) || before.Hidden != (before.ExternalVisibility?.Value == "0") ||
            before.Hidden == after.Hidden || after != (before with { Hidden = after.Hidden }))
            throw new InvalidOperationException(nameof(Capability));
        return new(ConfigPath, MenuEntryName, after.Hidden ? "0" : "1")
        {
            Expected = before.ExternalVisibility, DWord = true
        };
    }

    private static InvalidOperationException Conflict() => new($@"HKCU\{ConfigPath}\{MenuEntryName}");
}
