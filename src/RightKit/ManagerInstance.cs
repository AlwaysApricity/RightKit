using System.ComponentModel;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

namespace RightKit;

/// <summary>One manager per interactive session. Standalone menu invocations
/// never acquire this event or redirect their selection to another process.</summary>
internal sealed class ManagerInstance : IDisposable
{
    private readonly EventWaitHandle _open;
    private readonly MemoryMappedFile? _owner;
    private RegisteredWaitHandle? _listener;

    private ManagerInstance(EventWaitHandle open, string name)
    {
        _open = open;
        // A tray-only instance has no visible MainWindowHandle. Publish its
        // PID for this session only, with the same lifetime as the wake event.
        try
        {
            _owner = MemoryMappedFile.CreateNew(name + ".owner", sizeof(int));
            using var view = _owner.CreateViewAccessor();
            view.Write(0, Environment.ProcessId);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _owner?.Dispose();
            _owner = null;
        }
    }

    public static ManagerInstance? Acquire(bool signIn, string name = @"Local\RightKit.Manager.v1")
    {
        var open = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var first);
        if (first) return new(open, name);
        using (open)
        {
            if (!signIn)
            {
                GrantForeground(name);
                open.Set();
            }
        }
        return null;
    }

    private static void GrantForeground(string name)
    {
        // A manual second launch can transfer its foreground permission to
        // the manager before waking it. Never grant permission to all apps.
        try
        {
            using var map = MemoryMappedFile.OpenExisting(name + ".owner", MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, sizeof(int), MemoryMappedFileAccess.Read);
            int pid = view.ReadInt32(0);
            if (pid <= 0 || pid == Environment.ProcessId || Environment.ProcessPath is not { } path) return;
            using var owner = Process.GetProcessById(pid);
            using var current = Process.GetCurrentProcess();
            if (owner.SessionId == current.SessionId &&
                string.Equals(owner.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase))
                AllowSetForegroundWindow((uint)pid);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or Win32Exception)
        {
            // Older managers only have the event. They should still reopen.
        }
    }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint processId);

    public void Listen(Action show) =>
        _listener = ThreadPool.RegisterWaitForSingleObject(_open, (_, _) => show(), null, Timeout.Infinite, false);

    public void Dispose()
    {
        _listener?.Unregister(null);
        _listener = null;
        _owner?.Dispose();
        _open.Dispose();
    }
}
