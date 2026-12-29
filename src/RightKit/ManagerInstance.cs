namespace RightKit;

/// <summary>One manager per interactive session. Standalone menu invocations
/// never acquire this event or redirect their selection to another process.</summary>
internal sealed class ManagerInstance : IDisposable
{
    private readonly EventWaitHandle _open;
    private RegisteredWaitHandle? _listener;

    private ManagerInstance(EventWaitHandle open) => _open = open;

    public static ManagerInstance? Acquire(bool signIn, string name = @"Local\RightKit.Manager.v1")
    {
        var open = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var first);
        if (first) return new(open);
        using (open)
        {
            if (!signIn) open.Set();
        }
        return null;
    }

    public void Listen(Action show) =>
        _listener = ThreadPool.RegisterWaitForSingleObject(_open, (_, _) => show(), null, Timeout.Infinite, false);

    public void Dispose()
    {
        _listener?.Unregister(null);
        _listener = null;
        _open.Dispose();
    }
}
