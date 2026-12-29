namespace RightKit;

/// <summary>One physical gesture can request at most one Explorer expansion.</summary>
internal sealed class NativeMenuTransition(bool expand, long releasedAt)
{
    private int _invoked;
    private int _cancelled;
    private ExplorerMenuObservation.Popup _last;
    private long _since;
    internal bool Invoked => Volatile.Read(ref _invoked) != 0;
    internal void Cancel() => Volatile.Write(ref _cancelled, 1);
    internal bool CanProbe(long now) => expand && !Invoked && Volatile.Read(ref _cancelled) == 0 &&
        now - releasedAt is >= 0 and < 650;

    // Explorer can display an initial, taller flyout while packaged actions
    // load, then replace it without changing the window handle. This delays
    // measurement only. Never hold up input or expansion for layout settling.
    internal bool IsStable(ExplorerMenuObservation.Popup popup, long now)
    {
        if (_last != popup)
        {
            _last = popup;
            _since = now;
            return false;
        }
        return popup.Kind switch
        {
            ExplorerMenuKind.Classic => now - _since >= 64,
            ExplorerMenuKind.Modern => now - releasedAt >= 600 && now - _since >= 240,
            _ => false
        };
    }

    internal bool TryInvoke(long now, Action invoke)
    {
        // Even an exception from Invoke can mean Explorer has already
        // processed it. Retry discovery only, never the actual command.
        if (!CanProbe(now) || Interlocked.CompareExchange(ref _invoked, 1, 0) != 0 ||
            Volatile.Read(ref _cancelled) != 0) return false;
        invoke();
        return true;
    }
}
