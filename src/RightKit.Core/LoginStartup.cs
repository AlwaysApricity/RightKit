using Microsoft.Win32;

namespace RightKit.Core;

public enum LoginStatus { Off, Enabled, Moved, Conflict, Disabled }

/// <summary>Manages only the current user's RightKit logon command.</summary>
public sealed class LoginStartup(string executable)
{
    internal const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string Name = "RightKit";
    private const string Suffix = "\" --startup";
    private readonly RegistryKey _root = Registry.CurrentUser;

    internal LoginStartup(string executable, RegistryKey testRoot) : this(executable) =>
        _root = testRoot ?? throw new ArgumentNullException(nameof(testRoot));

    public LoginStatus Status
    {
        get
        {
            using var key = _root.OpenSubKey(Run);
            return Inspect(key);
        }
    }

    public void SetEnabled(bool enabled)
    {
        // Recheck ownership on the writable key instead of trusting a UI snapshot.
        using var key = enabled ? _root.CreateSubKey(Run) : _root.OpenSubKey(Run, writable: true);
        var status = Inspect(key);
        if (status == LoginStatus.Conflict)
            throw new InvalidOperationException("RightKit startup name is in use by another command.");
        if (!enabled)
        {
            if (status != LoginStatus.Off) key!.DeleteValue(Name, throwOnMissingValue: false);
            return;
        }
        if (status is LoginStatus.Enabled or LoginStatus.Disabled) return;

        string command = "\"" + executable + Suffix;
        if (!IsExecutable(executable))
            throw new InvalidOperationException("Expected a full path to RightKit.exe.");
        if (command.Length > 260)
            throw new PathTooLongException("Windows Run commands cannot exceed 260 characters.");
        key!.SetValue(Name, command, RegistryValueKind.String);
    }

    private LoginStatus Inspect(RegistryKey? key)
    {
        if (key == null || !key.GetValueNames().Contains(Name, StringComparer.OrdinalIgnoreCase))
            return LoginStatus.Off;
        // Only accept the exact form written here. Extra switches, expandable
        // strings and similarly named executables belong to someone else.
        if (key.GetValueKind(Name) != RegistryValueKind.String ||
            key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string command ||
            command.Length <= 1 + Suffix.Length || command[0] != '"' ||
            !command.EndsWith(Suffix, StringComparison.Ordinal))
            return LoginStatus.Conflict;
        var path = command[1..^Suffix.Length];
        if (!IsExecutable(path)) return LoginStatus.Conflict;

        // Explorer owns these flags. Never clear a user's Task Manager choice.
        using var approved = _root.OpenSubKey(Approved);
        if (approved?.GetValue(Name) is byte[] { Length: > 0 } data && (data[0] & 1) != 0)
            return LoginStatus.Disabled;
        return path.Equals(executable, StringComparison.OrdinalIgnoreCase) ? LoginStatus.Enabled : LoginStatus.Moved;
    }

    private static bool IsExecutable(string path) =>
        Path.IsPathFullyQualified(path) && path.IndexOfAny(['"', '\0', '\r', '\n']) < 0 &&
        string.Equals(Path.GetFileName(path), "RightKit.exe", StringComparison.OrdinalIgnoreCase);
}
