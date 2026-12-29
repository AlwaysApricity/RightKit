using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace RightKit.Core;

/// <summary>
/// SendTo entries are files, not registry values. An edit carries only the
/// leaf name and an identity stamp, never a caller-supplied directory.
/// </summary>
public sealed class SendToTargets
{
    public const string EditPath = "RightKit.SendTo";
    private const string Hidden = "hidden:", Visible = "visible:";
    private const int StampLength = 64;
    private readonly string _folder, _backup;
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    public static bool IsHidden(string? value) => value?.StartsWith(Hidden, StringComparison.Ordinal) == true;

    internal static SendToTargets ForUser() => new(Environment.GetFolderPath(
        Environment.SpecialFolder.SendTo, Environment.SpecialFolderOption.DoNotVerify));

    internal SendToTargets(string folder)
    {
        if (folder.Length < 4 || !char.IsAsciiLetter(folder[0]) || !folder.AsSpan(1).StartsWith(@":\") ||
            !Path.IsPathFullyQualified(folder) || Path.GetFullPath(folder) != folder ||
            new DriveInfo(folder[..3]).DriveType != DriveType.Fixed)
            throw new InvalidOperationException(nameof(Scene.SendTo));
        _folder = Path.TrimEndingDirectorySeparator(folder);
        _backup = Path.Combine(Path.GetDirectoryName(_folder)!, "RightKit.SendTo.Backup");
        if (Names.Equals(_folder, _backup)) throw new InvalidOperationException(nameof(Scene.SendTo));
    }

    private static bool Approved(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 - StampLength - 1 ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name))) return false;
        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            (stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789¹²³".Contains(stem[3]))) return false;
        return Path.GetExtension(name).ToUpperInvariant() is ".LNK" or ".DESKLINK" or ".ZFSENDTOTARGET";
    }

    private static bool StampValid(string token) => token.Length == StampLength && token.All(char.IsAsciiHexDigitUpper);

    internal static void Validate(string name, RegistrySnapshot state)
    {
        if (!Approved(name) || state.Expand || state.DWord || state.Value is not { } value ||
            (!IsHidden(value) && !value.StartsWith(Visible, StringComparison.Ordinal)) ||
            !StampValid(value[(IsHidden(value) ? Hidden.Length : Visible.Length)..]))
            throw new ArgumentException(nameof(Scene.SendTo));
    }

    private sealed record Target(FileSystemInfo File, string Name, bool Saved);

    private IEnumerable<Target> Entries(bool hasBackup)
    {
        foreach (var file in new DirectoryInfo(_folder).EnumerateFileSystemInfos())
            if (!Names.Equals(file.Name, "desktop.ini")) yield return new(file, file.Name, false);
        if (!hasBackup) yield break;
        foreach (var file in new DirectoryInfo(_backup).EnumerateFileSystemInfos())
        {
            var name = file.Name;
            if (name.Length > StampLength + 1 && name[StampLength] == '.' &&
                StampValid(name[..StampLength]) && Approved(name[(StampLength + 1)..]))
                yield return new(file, name[(StampLength + 1)..], true);
        }
    }

    internal IReadOnlyList<MenuEntry> Scan()
    {
        using var guard = new Directories(_folder);
        var rows = new List<MenuEntry>();
        foreach (var group in Entries(guard.Pin(_backup, optional: true)).GroupBy(t => t.Name, Names))
        {
            var entry = group.First();
            string name = entry.Name;
            string? stamp = null;
            if (group.Count() == 1 && Approved(name))
            {
                try { stamp = Inspect(entry, null); }
                catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
                { /* Unreadable, replaced or redirected entries remain read-only. */ }
            }
            string title = entry.File is DirectoryInfo ? name : Path.GetFileNameWithoutExtension(name);
            rows.Add(new MenuEntry
            {
                Id = $"sendto:{stamp}:{name}", Name = title.Length == 0 ? name : title,
                Scene = Scene.SendTo, Kind = EntryKind.SendTo, Source = entry.File.FullName,
                Hidden = entry.Saved || entry.File.Attributes.HasFlag(FileAttributes.Hidden),
                Caps = stamp == null ? Capability.None : Capability.Hide,
                Locations = [nameof(Scene.SendTo)]
            });
        }
        return rows;
    }

    internal RegistryEdit Plan(MenuEntry original, bool hide)
    {
        if (original is not { Scene: Scene.SendTo, Kind: EntryKind.SendTo } ||
            !original.Can(Capability.Hide) || original.Hidden == hide ||
            !original.Id.StartsWith("sendto:", StringComparison.Ordinal))
            throw new ArgumentException(nameof(original));
        var parts = original.Id.Split(':', 3);
        if (parts.Length != 3 || !StampValid(parts[1]) || !Approved(parts[2]))
            throw new ArgumentException(nameof(original));
        string name = parts[2], token = parts[1];
        if (!Names.Equals(original.Source, Location(name, token, original.Hidden)))
            throw new InvalidOperationException(nameof(original.Source));
        return new(EditPath, name, (hide ? Hidden : Visible) + token)
        {
            Expected = new((original.Hidden ? Hidden : Visible) + token)
        };
    }

    internal RegistrySnapshot Read(string name) => Access(name, null);

    internal void Write(string name, RegistrySnapshot target)
    {
        Validate(name, target);
        Access(name, target.Value);
    }

    private RegistrySnapshot Access(string name, string? desired)
    {
        if (!Approved(name)) throw new ArgumentException(nameof(name));
        using var guard = new Directories(_folder);
        bool saved = guard.Pin(_backup, optional: true);
        if (!saved && IsHidden(desired))
        {
            Directory.CreateDirectory(_backup);
            saved = guard.Pin(_backup);
        }
        var matches = Entries(saved).Where(e => Names.Equals(e.Name, name)).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Name != name) throw new InvalidOperationException(name);
        var entry = matches[0];
        string token = Inspect(entry, desired);
        return new((entry.Saved ? Hidden : Visible) + token);
    }

    private string Location(string name, string token, bool saved) => saved
        ? Path.Combine(_backup, token + "." + name) : Path.Combine(_folder, name);

    private string Inspect(Target entry, string? desired)
    {
        // FILE_FLAG_OPEN_REPARSE_POINT and no delete/write sharing. The handle
        // used for identity, digest and rename is the same throughout.
        const uint read = 0x80000000, delete = 0x10000;
        using var file = Open(entry.File.FullName, read | (desired != null ? delete : 0), FileShare.Read, 0);
        var info = Info(file);
        if ((info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint |
                  FileAttributes.Device | FileAttributes.Offline | FileAttributes.Hidden)) != 0 ||
            info.Links != 1 || info.SizeHigh != 0 || info.SizeLow > 8 * 1024 * 1024 ||
            (info.IndexHigh | info.IndexLow) == 0)
            throw new InvalidOperationException(entry.Name);

        using var stream = new FileStream(file, FileAccess.Read);
        var identity = $"{info.Volume:X8}{info.IndexHigh:X8}{info.IndexLow:X8}{info.CreatedHigh:X8}{info.CreatedLow:X8}";
        var digest = Convert.ToHexString(SHA256.HashData(stream));
        var token = Convert.ToHexString(SHA256.HashData(
            Encoding.Unicode.GetBytes(identity + digest + _folder + "\\" + entry.Name)));
        if (entry.File.FullName != Location(entry.Name, token, entry.Saved))
            throw new InvalidOperationException(entry.Name);
        if (desired != null)
        {
            if (desired != (entry.Saved ? Visible : Hidden) + token)
                throw new InvalidOperationException(entry.Name);
            Rename(file, Location(entry.Name, token, !entry.Saved));
        }
        return token;
    }

    // Open ancestors in order, refusing junctions including those above the
    // SendTo directory. Keep the handles until the final file is closed.
    private sealed class Directories : IDisposable
    {
        private readonly List<SafeFileHandle> _pins = [];

        internal Directories(string folder)
        {
            var chain = new Stack<string>();
            for (var d = new DirectoryInfo(folder); d.Parent != null; d = d.Parent) chain.Push(d.FullName);
            try { foreach (string path in chain) Pin(path); }
            catch { Dispose(); throw; }
        }

        internal bool Pin(string path, bool optional = false)
        {
            const uint backupSemantics = 0x02000000;
            SafeFileHandle handle;
            try { handle = Open(path, 0, FileShare.ReadWrite, backupSemantics); }
            catch (FileNotFoundException) when (optional) { return false; }
            _pins.Add(handle);
            var attributes = Info(handle).Attributes;
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new InvalidOperationException(nameof(Scene.SendTo));
            return true;
        }

        public void Dispose() { foreach (var handle in _pins) handle.Dispose(); }
    }

    private static SafeFileHandle Open(string path, uint access, FileShare share, uint flags)
    {
        const uint openReparsePoint = 0x00200000;
        var handle = CreateFileW(path, access, share, 0, FileMode.Open, flags | openReparsePoint, 0);
        if (!handle.IsInvalid) return handle;
        int code = Marshal.GetLastWin32Error();
        handle.Dispose();
        if (code == 2) throw new FileNotFoundException(null, path);
        throw new IOException(path, new Win32Exception(code));
    }

    private static FileInfoNative Info(SafeFileHandle handle) => GetFileInformationByHandle(handle, out var info)
        ? info : throw new IOException(nameof(Scene.SendTo), new Win32Exception(Marshal.GetLastWin32Error()));

    private static void Rename(SafeFileHandle handle, string target)
    {
        // FILE_RENAME_INFO with ReplaceIfExists=false and RootDirectory=null.
        // The kernel performs one same-volume rename. No copy/delete fallback.
        int lengthOffset = 2 * IntPtr.Size;
        byte[] utf16 = Encoding.Unicode.GetBytes(target);
        byte[] info = new byte[lengthOffset + 4 + utf16.Length + 2];
        BitConverter.TryWriteBytes(info.AsSpan(lengthOffset), utf16.Length);
        utf16.CopyTo(info, lengthOffset + 4);
        if (!SetFileInformationByHandle(handle, 3, info, info.Length))
            throw new IOException(target, new Win32Exception(Marshal.GetLastWin32Error()));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoNative
    {
        public FileAttributes Attributes;
        public uint CreatedLow, CreatedHigh, AccessLow, AccessHigh, WriteLow, WriteHigh,
            Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, nint security,
        FileMode disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoNative info);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, byte[] info, int size);
}
