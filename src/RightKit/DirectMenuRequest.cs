namespace RightKit;

/// <summary>Arbitrates a single right click between WinUI and the selection timeout.</summary>
internal sealed class DirectMenuRequest
{
    internal sealed record Presentation(Action Register, Action Activate);
    private int _claimed;
    public bool Completed => Volatile.Read(ref _claimed) != 0;

    public bool Finish(Func<bool> current, Action fallback, Presentation? menu)
    {
        if (Interlocked.Exchange(ref _claimed, 1) != 0 || !current()) return false;
        if (menu == null)
        {
            fallback();
            return false;
        }

        try
        {
            // Publish the window to the input thread BEFORE the final check.
            // An intervening press either invalidates this request or sees
            // the registered popup and queues a dismissal on its UI thread.
            menu.Register();
            if (!current()) return false;
            menu.Activate();
            return true;
        }
        catch
        {
            if (current()) fallback();
            throw;
        }
    }
}
