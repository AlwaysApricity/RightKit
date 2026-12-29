using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Presentation = RightKit.DirectMenuRequest.Presentation;

namespace RightKit;

/// <summary>
/// Opt-in for the life of the editor. The low-level callback lives in this
/// process. No Explorer add-in, DLL injection, startup entry or keyboard hook.
/// Only short right clicks in Explorer's file view are candidates.
/// </summary>
internal sealed class DirectMenuSession : IDisposable
{
    private const uint Move = 0x200, Down = 0x204, Up = 0x205;
    private readonly Func<ExplorerTarget, PointInt32, Func<Presentation?, bool>, bool> _dispatch;
    private readonly Action<Popup> _dismiss;
    internal sealed record Popup(nint Handle);
    private Popup? _popup;
    internal void SetPopup(Popup? popup) => Interlocked.Exchange(ref _popup, popup);
    internal sealed record ShellPopup(nint Handle, uint ProcessId)
    {
        public bool Owns(nint window) => window != 0 &&
            GetWindowThreadProcessId(window, out var target) != 0 && target == ProcessId;
        public void CancelUnlessInside(nint hit)
        {
            if (Owns(hit)) return;
            // Do not send cancellation to a recycled handle or an Explorer menu.
            if (Owns(Handle))
                PostMessageW(Handle, 0x1f /* WM_CANCELMODE */, 0, 0);
        }
    }

    private ShellPopup? _shellPopup;
    internal void SetShellPopup(ShellPopup popup)
    {
        if (_stopping || Provider != MenuProvider.Classic) return;
        Interlocked.Exchange(ref _shellPopup, popup)?.CancelUnlessInside(0);
        if (_stopping || Provider != MenuProvider.Classic) ClearShellPopup(popup);
    }
    internal void ClearShellPopup(ShellPopup popup) => Interlocked.CompareExchange(ref _shellPopup, null, popup);

    private readonly EventWaitHandle _lease;
    private readonly MouseProc _callback;
    private readonly Thread _thread;
    private readonly TaskCompletionSource<int> _startup = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile uint _threadId;
    private volatile bool _stopping;
    private volatile MenuProvider _provider;
    internal MenuProvider Provider
    {
        get => _provider;
        set
        {
            if (_provider == value) return;
            _provider = value;
            Invalidate();
            _lastShown = null;
        }
    }
    private void Invalidate()
    {
        Interlocked.Increment(ref _sequence);
        Interlocked.Exchange(ref _shellPopup, null)?.CancelUnlessInside(0);
    }
    private Click? _press;
    private NativePress? _nativePress;
    private ExplorerMenuObservation? _lastOriginal;
    private int _expanding;
    private volatile ExplorerMenuObservation.Measurement? _lastShown;
    internal ExplorerMenuObservation.Measurement? LastShown => _lastShown;
    internal event Action? MenuObserved;

    private void Publish(ExplorerMenuObservation.Popup popup)
    {
        var value = popup.Measure();
        if (_lastShown == value) return;
        _lastShown = value;
        MenuObserved?.Invoke();
    }

    private async Task ObserveOriginal(NativePress click, bool expand)
    {
        var start = Environment.TickCount64;
        bool Current() => !_stopping && click.Id == Interlocked.Read(ref _sequence) &&
            GetAncestor(click.View, 2) == click.Root;
        // Yield before setting up the observer. A pass-through gesture never
        // needs to allocate a presentation request or run a window search.
        await Task.Delay(32).ConfigureAwait(false);
        if (!Current()) return;
        var transition = new NativeMenuTransition(expand, start);
        try
        {
            uint pid = click.ProcessId;
            ExplorerMenuObservation.Popup settled = default;
            var input = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
            if (expand && !GetLastInputInfo(ref input)) transition.Cancel();

            while (Current() && Environment.TickCount64 - start < 1600)
            {
                var popup = ExplorerMenuObservation.Inspect(click.Root, pid, click.Point);
                if (!Current()) return;
                long now = Environment.TickCount64;
                bool stable = transition.IsStable(popup, now);
                if (popup.Kind != ExplorerMenuKind.Unknown)
                {
                    // Never learn an expanded classic menu as the original.
                    if (!transition.Invoked && (stable || popup.Kind == ExplorerMenuKind.Modern))
                        Volatile.Write(ref _lastOriginal, new(click.Root, click.View, pid, popup.Kind, now));

                    bool classic = popup.Kind == ExplorerMenuKind.Classic;
                    if (classic || !transition.CanProbe(now))
                    {
                        if (stable)
                        {
                            if (classic || !transition.Invoked) Publish(popup);
                            if (classic) return;
                            settled = popup;
                        }
                    }
                    else if (Interlocked.CompareExchange(ref _expanding, 1, 0) == 0)
                    {
                        // Invoke can block until menu dismissal. Observe the shell
                        // independently and only report what is actually displayed.
                        _ = Task.Run(() =>
                        {
                            bool Safe()
                            {
                                if (!transition.CanProbe(Environment.TickCount64) || !Current() ||
                                    Provider != MenuProvider.ExplorerClassic ||
                                    ExplorerMenuObservation.Inspect(click.Root, pid, click.Point) != popup) return false;
                                var latest = new LastInput { Size = input.Size };
                                if (GetForegroundWindow() != click.Root || Modified() ||
                                    !GetLastInputInfo(ref latest) || latest.Time != input.Time ||
                                    !GetCursorPos(out var cursor) ||
                                    Math.Abs(cursor.X - click.Point.X) >= GetSystemMetrics(68) ||
                                    Math.Abs(cursor.Y - click.Point.Y) >= GetSystemMetrics(69))
                                {
                                    transition.Cancel();
                                    return false;
                                }
                                return Current();
                            }
                            try
                            {
                                if (Safe()) ExplorerTarget.TryExpandClassic(popup.Window, pid, Safe, transition);
                            }
                            catch (COMException) { /* The popup may still be materializing. */ }
                            catch (Exception) { transition.Cancel(); }
                            finally { Volatile.Write(ref _expanding, 0); }
                        });
                    }
                }
                else if (settled != default && !transition.Invoked) return;
                await Task.Delay(now - start < 300 ? 32 : 70).ConfigureAwait(false);
            }
            if (Current()) Publish(settled);
        }
        catch (Exception)
        {
            if (!_stopping && click.Id == Interlocked.Read(ref _sequence)) Publish(default);
        }
        finally { transition.Cancel(); }
    }

    private Click? _pending;
    private int _resolving;
    private long _sequence;

    private readonly record struct NativePress(nint View, nint Root, PointInt32 Point, long Id, uint ProcessId);

    private sealed record Click(nint View, nint Root, PointInt32 Point, long Id, uint ProcessId)
    {
        public DirectMenuRequest Request { get; } = new();
    }

    public DirectMenuSession(Func<ExplorerTarget, PointInt32, Func<Presentation?, bool>, bool> dispatch, Action<Popup> dismiss)
    {
        _dispatch = dispatch;
        _dismiss = dismiss;
        _lease = new(false, EventResetMode.ManualReset, @"Local\RightKit.DirectMenu.v1", out bool first);
        if (!first)
        {
            _lease.Dispose();
            throw new InvalidOperationException("Direct menu session already in use");
        }
        _callback = OnMouse;
        _thread = new Thread(Run) { IsBackground = true, Name = "RightKit menu input" };
        _thread.Start();
        if (!_startup.Task.Wait(1500) || _startup.Task.Result != 0)
        {
            Dispose();
            throw new Win32Exception(_startup.Task.IsCompleted ? _startup.Task.Result : 1460);
        }
    }

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        PeekMessageW(out _, 0, 0, 0, 0);
        var registration = SetWindowsHookExW(14 /* WH_MOUSE_LL */, _callback, GetModuleHandleW(null), 0);
        _startup.TrySetResult(registration == 0 ? Marshal.GetLastWin32Error() : 0);
        if (registration == 0) return;
        try
        {
            while (!_stopping && GetMessageW(out var msg, 0, 0, 0) > 0) DispatchMessageW(ref msg);
        }
        finally { UnhookWindowsHookEx(registration); }
    }

    private nint OnMouse(int code, nuint message, nint data)
    {
        if (code == 0 && !_stopping && (message is Down or Up or 0x201 or 0x207 ||
            message == Move && (_press != null || _nativePress != null)))
        {
            try
            {
                bool pressed = message is Down or 0x201 or 0x207;
                if (pressed) Interlocked.Increment(ref _sequence);
                var native = pressed ? Volatile.Read(ref _shellPopup) : null;
                var popup = pressed ? Volatile.Read(ref _popup) : null;
                if (message is Down or Up or Move || native != null || popup != null)
                {
                    var point = Marshal.PtrToStructure<PointInt32>(data);
                    // Outside clicks must still invalidate pending activation.
                    // Only hit-test them if a visible popup needs dismissal.
                    nint hit = 0;
                    if (native != null || popup != null)
                    {
                        hit = WindowFromPoint(point);
                        native?.CancelUnlessInside(hit);
                        if (popup != null && GetAncestor(hit, 2) != popup.Handle) _dismiss(popup);
                    }
                    if (message is Down or Up or Move && Handle((uint)message, point, hit)) return 1;
                }
            }
            catch { _nativePress = null; _press = null; } // Always pass through on a failed hit test.
        }
        return CallNextHookEx(0, code, message, data);
    }

    private static bool Modified() => GetAsyncKeyState(0x10) < 0 || GetAsyncKeyState(0x11) < 0 ||
        GetAsyncKeyState(0x12) < 0 || GetAsyncKeyState(1) < 0 ||
        GetAsyncKeyState(0x5b) < 0 || GetAsyncKeyState(0x5c) < 0; // Preserve shell hotkeys with either Windows key.

    private bool Handle(uint message, PointInt32 point, nint hit)
    {
        if (message == Down)
        {
            _nativePress = null;
            _press = null;
            var sequence = Interlocked.Read(ref _sequence);
            // Explorer mode passes through the complete original gesture. Do not
            // reconstruct the selection, menus, handlers or modifier state.
            if (Modified() || Volatile.Read(ref _resolving) != 0) return false;
            var view = hit != 0 ? hit : WindowFromPoint(point);
            var root = GetAncestor(view, 2);
            if (!FileView(view, root, out var pid)) return false;
            var provider = Provider;
            if (provider is MenuProvider.Explorer or MenuProvider.ExplorerClassic || provider == MenuProvider.Classic &&
                Volatile.Read(ref _lastOriginal)?.MatchesClassic(root, view, pid, Environment.TickCount64) == true)
            {
                // Preserve the complete menu supplied by Explorer/StartAllBack,
                // including actions that require an actual Explorer view.
                _nativePress = new(view, root, point, sequence, pid);
                return false;
            }
            // Explorer can enter a modal menu loop on the press alone (also
            // with StartAllBack). Never deliver half of an owned click.
            _press = new(view, root, point, sequence, pid);
            return true;
        }
        if (_nativePress is { } original)
        {
            bool dragged = Math.Abs(original.Point.X - point.X) >= GetSystemMetrics(68) ||
                Math.Abs(original.Point.Y - point.Y) >= GetSystemMetrics(69);
            if (!dragged && message == Move) return false;
            _nativePress = null;
            if (!dragged && !Modified())
                _ = ObserveOriginal(original, Provider == MenuProvider.ExplorerClassic);
            return false;
        }
        if (_press is not { } start) return false;
        if (Math.Abs(start.Point.X - point.X) >= GetSystemMetrics(68) ||
            Math.Abs(start.Point.Y - point.Y) >= GetSystemMetrics(69))
        {
            // Give Explorer back the press as soon as a drag begins. The
            // remaining moves and release go through the normal input route.
            _press = null;
            if (message == Move) PostButton(start, Down);
            else
            {
                // A quick drag can cross the threshold on the release alone.
                if (PostButton(start, Down)) PostButton(start with { Point = point }, Up);
                return true;
            }
            return false;
        }
        if (message == Move) return false;
        _press = null;
        if (WindowFromPoint(point) != start.View || GetAncestor(start.View, 2) != start.Root) return true;
        if (Modified() || Interlocked.CompareExchange(ref _resolving, 1, 0) != 0)
        {
            Complete(start, null);
            return true;
        }

        // Do not block input on COM, UIA, disk or the WinUI thread.
        var click = start;
        Volatile.Write(ref _pending, click);
        try
        {
            var resolver = new Thread(() => Resolve(click)) { IsBackground = true, Name = "RightKit shell selection" };
            resolver.SetApartmentState(ApartmentState.STA);
            resolver.Start();
            _ = Deadline(click);
            return true;
        }
        catch
        {
            Volatile.Write(ref _resolving, 0);
            Complete(click, null);
            return true;
        }
    }

    // Reuse one small Unicode buffer for the view and its ancestors. Never
    // retain a window-class result across input events (HWNDs are recycled).
    [ThreadStatic] private static char[]? _className;

    private static bool FileView(nint view, nint root, out uint pid)
    {
        pid = 0;
        if (view == 0 || root == 0 || ClassOf(root) is not ("CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW"))
            return false;
        GetWindowThreadProcessId(root, out pid);
        GetWindowThreadProcessId(GetShellWindow(), out uint shell);
        if (shell == 0 || pid == 0) return false;
        // Explorer may be configured to run folders in separate processes.
        // Verify the image outside the hook, on the resolution thread.
        for (int i = 0; i < 12 && view != 0 && view != root; i++, view = GetAncestor(view, 1))
        {
            var name = ClassOf(view);
            if (name is "SHELLDLL_DefView") return true;
            if (i == 0 && name is not ("SysListView32" or "DirectUIHWND")) return false;
        }
        return false;
    }

    private static ReadOnlySpan<char> ClassOf(nint hwnd)
    {
        var name = _className ??= new char[32];
        return name.AsSpan(0, GetClassNameW(hwnd, name, name.Length));
    }

    private async Task Deadline(Click click)
    {
        await Task.Delay(Provider == MenuProvider.Classic ? 2200 : 650).ConfigureAwait(false);
        Complete(click, null);
    }

    private void Resolve(Click click)
    {
        try
        {
            var target = ExplorerTarget.Resolve(click.Root, click.Point.X, click.Point.Y);
            if (target == null || _stopping || click.Request.Completed ||
                !_dispatch(target, click.Point, show => Complete(click, show)))
                Complete(click, null);
        }
        catch { Complete(click, null); }
        finally { Volatile.Write(ref _resolving, 0); }
    }

    private bool Complete(Click click, Presentation? menu)
    {
        bool Current() => !_stopping && GetAncestor(click.View, 2) == click.Root && WindowFromPoint(click.Point) == click.View &&
            click.Id == Interlocked.Read(ref _sequence);
        void Restore()
        {
            if (PostButton(click, Down) && PostButton(click, Up) && Provider == MenuProvider.Classic && !Modified())
                _ = ObserveOriginal(new(click.View, click.Root, click.Point, click.Id, click.ProcessId), false);
        }
        try
        {
            if (menu != null && !_stopping && !click.Request.Completed && Current())
                PostMessageW(click.View, 0x2A3 /* WM_MOUSELEAVE */, 0, 0);
            return click.Request.Finish(Current, Restore, _stopping ? null : menu);
        }
        finally
        {
            Interlocked.CompareExchange(ref _pending, null, click);
        }
    }

    // Invoked only by the explicit "Original menu" action, after the
    // independent popup is gone. Never forward to a new window at that point.
    internal Action OriginalMenu(PointInt32 point)
    {
        var view = WindowFromPoint(point);
        var root = GetAncestor(view, 2);
        GetWindowThreadProcessId(view, out uint process);
        var click = new Click(view, root, point, 0, process);
        return () =>
        {
            if (_stopping || process == 0 || WindowFromPoint(point) != view ||
                GetWindowThreadProcessId(view, out uint current) == 0 || current != process ||
                GetAncestor(view, 2) != root || !FileView(view, root, out _)) return;
            if (PostButton(click, Down)) PostButton(click, Up);
        };
    }

    private static bool PostButton(Click click, uint message)
    {
        var point = click.Point;
        return GetAncestor(click.View, 2) == click.Root && ScreenToClient(click.View, ref point) &&
            PostMessageW(click.View, message, message == Down ? 2u : 0u, (nint)((point.Y << 16) | (point.X & 0xffff)));
    }

    public void Dispose()
    {
        if (_stopping) return;
        _stopping = true;
        Invalidate();
        if (_threadId != 0) PostThreadMessageW(_threadId, 0x12, 0, 0);
        _thread.Join(300);
        if (Volatile.Read(ref _pending) is { } click) Complete(click, null);
        _lease.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Code;
        public nuint W;
        public nint L;
        public uint Timestamp;
        public PointInt32 Point;
        public uint Private;
    }

    private delegate nint MouseProc(int code, nuint message, nint info);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? module);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookExW(int id, MouseProc callback, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nuint message, nint info);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out Message message, nint hwnd, uint min, uint max, uint flags);
    [DllImport("user32.dll")] private static extern int GetMessageW(out Message message, nint hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern nint DispatchMessageW(ref Message message);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread, uint message, nuint w, nint l);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, uint message, nuint w, nint l);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(nint window, ref PointInt32 point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flag);
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out PointInt32 point);
    [StructLayout(LayoutKind.Sequential)] private struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput input);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(PointInt32 point);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint window, [Out] char[] name, int max);
}
