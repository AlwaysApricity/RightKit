using RightKit.Core;
using System.Runtime.InteropServices;
using Windows.Graphics;

namespace RightKit;

/// <summary>
/// Hosts a Shell menu or reads a selection preview in a disposable STA.
/// Registry inventory stays independent of Shell command activation.
/// </summary>
internal static partial class ClassicShellMenu
{
    private static readonly Guid ShellUiObject = new("3981E225-F559-11D3-8E3A-00C04F6837D5"); // BHID_SFUIObject
    private const uint First = 1, Last = 0x7fff;

    internal static bool Show(Scene scene, string[] paths, PointInt32 point, Func<nint, nint, bool> ready)
        => WithSelection(scene, paths, (context, directory, _, _) => Track(context, directory, point, ready));

    private static bool WithSelection(Scene scene, string[] paths,
        Func<IContextMenu, string?, IShellItemArray?, StartPinCommand?, bool> use, bool keepPin = false)
        => WithItems(scene, paths, (items, folder) =>
        {
            // A fresh Shell host can omit packaged verbs from its first query.
            // Enumerate verbs once on this selection, then acquire the final
            // IContextMenu independently. Any first-pass verb retains its own
            // menu and handler until the Shell session ends.
            IContextMenu? context = null;
            try
            {
                using var pin = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
                    ? PrimeVerbs(items, keepPin && scene == Scene.Folder && paths.Length == 1) : null;
                if (items.BindToHandler(0, ShellUiObject, typeof(IContextMenu).GUID, out context) < 0 || context == null)
                    return false;
                return use(context, folder, items, pin);
            }
            finally
            {
                // IContextMenu2/3 are views of this same RCW, not extra owners.
                if (context != null) Marshal.ReleaseComObject(context);
            }
        });

    // A package-only preview needs the exact same selection without binding
    // or enumerating any legacy context menu handlers.
    private static bool WithItems(Scene scene, string[] paths, Func<IShellItemArray, string?, bool> use)
    {
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA ||
            scene is not (Scene.File or Scene.Folder or Scene.Drive or Scene.Multi or Scene.Mixed) ||
            paths is not { Length: > 0 and <= 512 }) return false;
        if (OleInitialize(0) < 0) return false;
        var pidls = new nint[paths.Length];
        IShellItemArray? items = null;
        try
        {
            // GetUIObjectOf requires one flat selection. Never silently drop
            // missing items, split a selection or guess a background target.
            if (ExplorerTarget.Classify(paths)?.Scene != scene) return false;
            string? folder = Path.GetDirectoryName(paths[0]);
            if (paths.Length > 1 && (folder == null || paths.Any(path =>
                !string.Equals(folder, Path.GetDirectoryName(path), StringComparison.Ordinal)))) return false;
            for (int i = 0; i < paths.Length; i++)
                if (SHParseDisplayName(paths[i], 0, out pidls[i], 0, out _) < 0 || pidls[i] == 0) return false;

            if (SHCreateShellItemArrayFromIDLists((uint)pidls.Length, pidls, out items) < 0 || items == null)
                return false;

            return use(items, folder);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
        finally
        {
            if (items != null) Marshal.ReleaseComObject(items);
            foreach (var pidl in pidls) Marshal.FreeCoTaskMem(pidl);
            OleUninitialize();
        }
    }

    private static StartPinCommand? PrimeVerbs(IShellItemArray items, bool keepPin)
    {
        IContextMenu? probe = null;
        nint scratch = 0;
        try
        {
            if (items.BindToHandler(0, ShellUiObject, typeof(IContextMenu).GUID, out probe) < 0 || probe == null)
                return null;
            scratch = CreatePopupMenu();
            const uint verbsOnly = 0x2; // CMF_VERBSONLY. Do not display or invoke any item.
            if (scratch == 0) return null;
            int hr = probe.QueryContextMenu(scratch, 0, First, Last, verbsOnly);
            if (keepPin && hr >= 0 && StartPinCommand.Find(probe, scratch, (uint)(hr & 0xffff)) is { } pin)
            {
                // Transfer both resources together. The offset belongs to probe alone.
                probe = null;
                scratch = 0;
                return pin;
            }
        }
        catch (COMException) { /* Let the full Shell query run even if an optional handler failed. */ }
        finally
        {
            if (scratch != 0) DestroyMenu(scratch);
            if (probe != null) Marshal.ReleaseComObject(probe);
        }
        return null;
    }

    private static bool Track(IContextMenu context, string? directory, PointInt32 point, Func<nint, nint, bool> ready)
    {
        bool tracking = false;
        var third = context as IContextMenu3;
        var second = third == null ? context as IContextMenu2 : null;
        SubclassProc forward = (hwnd, message, w, l, _, _) =>
        {
            if (tracking && (message == 0x1f || message == 0x1c && w == 0))
            {
                // WM_CANCELMODE or WM_ACTIVATEAPP(false), including a press
                // outside the menu when Explorer retained the foreground.
                EndMenu();
                return 0;
            }
            const uint init = 0x117, draw = 0x2b, measure = 0x2c, menuChar = 0x120;
            if (message is init or menuChar || message is draw or measure && w == 0)
            {
                try
                {
                    if (third != null && third.HandleMenuMsg2(message, w, l, out var result) == 0)
                        return result;
                    if (second != null && second.HandleMenuMsg(message, w, l) == 0 && message != menuChar)
                        return message == init ? 0 : 1;
                }
                catch (Exception) { /* Do not cross the native window procedure with a managed exception. */ }
            }
            return DefSubclassProc(hwnd, message, w, l);
        };

        // A top-level, invisible tool window gives owner-drawn extensions
        // a real message target without subclassing any Explorer window.
        var owner = CreateWindowExW(0x80, "STATIC", null, 0x80000000, point.X, point.Y,
            0, 0, 0, 0, GetModuleHandleW(null), 0);
        if (owner == 0) return false;
        nint menu = 0;
        try
        {
            if (!SetWindowSubclass(owner, forward, 1, 0)) return false;
            menu = CreatePopupMenu();
            if (menu == 0) return false;
            // CMF_ITEMMENU requests the verbs intended for a selected item.
            // Preserve the Shell's default emphasis, but never invoke a
            // command unless TrackPopupMenuEx returned its explicit ID.
            const uint syncCascade = 0x1000, itemMenu = 0x80;
            int hr = context.QueryContextMenu(menu, 0, First, Last, syncCascade | itemMenu);
            int count = hr & 0xffff; // Highest command offset + 1, not the number of top-level items.
            if (hr < 0 || count == 0 || GetMenuItemCount(menu) <= 0 || !ready(owner, menu)) return false;

            // TrackPopupMenu needs an active top-level owner. A zero-size
            // tool window is not drawn but can still become the focus owner.
            ShowWindow(owner, 5);
            SetForegroundWindow(owner);
            tracking = true;
            const uint rightButton = 2, returnCommand = 0x100;
            uint alignment = PopupPlacement.ForWindow(owner).TrackAlignment;
            uint chosen = TrackPopupMenuEx(menu, returnCommand | rightButton | alignment, point.X, point.Y, owner, 0);
            tracking = false;
            ShowWindow(owner, 0);
            PostMessageW(owner, 0 /* WM_NULL */, 0, 0);
            if (chosen == 0) return true; // Cancelled, including an outside click.
            if (chosen < First || chosen > Last || chosen - First >= count) return false;

            return Invoke(context, owner, directory, chosen, point);
        }
        finally
        {
            if (menu != 0) DestroyMenu(menu);
            RemoveWindowSubclass(owner, forward, 1);
            DestroyWindow(owner);
            GC.KeepAlive(forward);
        }
    }

    private static bool Invoke(IContextMenu context, nint owner, string? directory, uint chosen, PointInt32? point)
    {
        // MAKEINTRESOURCE(offset) for both ANSI and Unicode. Zero is
        // a valid offset only when the user explicitly picked ID 1.
        nint offset = checked((int)(chosen - First));
        const uint unicode = 0x4000, noAsync = 0x100, pointInvoke = 0x20000000;
        var invocation = new InvokeInfo
        {
            Size = (uint)Marshal.SizeOf<InvokeInfo>(), Mask = unicode | noAsync | (point.HasValue ? pointInvoke : 0u),
            Owner = owner, Verb = offset, VerbW = offset, Show = 1, Directory = directory,
            DirectoryW = directory, X = point?.X ?? 0, Y = point?.Y ?? 0
        };
        uint before = GetClipboardSequenceNumber();
        if (context.InvokeCommand(ref invocation) < 0) return false;
        return FlushOwnClipboard(before);
    }

    private static bool FlushOwnClipboard(uint before)
    {
        // Cut/Copy may only put a delayed IDataObject on the clipboard.
        // Materialize it while its STA, menu handler and selection are still
        // alive. Never flush an unchanged clipboard or a different owner.
        uint after = GetClipboardSequenceNumber();
        if (after != before && after != 0)
        {
            nint window = GetClipboardOwner();
            if (window != 0 && GetWindowThreadProcessId(window, out var pid) == GetCurrentThreadId() &&
                pid == Environment.ProcessId && GetClipboardSequenceNumber() == after)
                return OleFlushClipboard() >= 0;
        }
        return true;
    }

    // CMINVOKECOMMANDINFOEX, including the ANSI members required by old handlers.
    [StructLayout(LayoutKind.Sequential)]
    private struct InvokeInfo
    {
        public uint Size, Mask;
        public nint Owner, Verb, Parameters;
        [MarshalAs(UnmanagedType.LPStr)] public string? Directory;
        public int Show;
        public uint HotKey;
        public nint Icon, Title, VerbW, ParametersW;
        [MarshalAs(UnmanagedType.LPWStr)] public string? DirectoryW;
        public nint TitleW;
        public int X, Y;
    }

    [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        [PreserveSig] int BindToHandler(nint bindContext, in Guid handler, in Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IContextMenu? context);
    }

    // Flatten the inherited slots explicitly for the built-in COM marshaller.
    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand([In] ref InvokeInfo info);
        [PreserveSig] int GetCommandString(nuint id, uint flags, nint reserved, nint name, uint capacity);
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand([In] ref InvokeInfo info);
        [PreserveSig] int GetCommandString(nuint id, uint flags, nint reserved, nint name, uint capacity);
        [PreserveSig] int HandleMenuMsg(uint message, nuint w, nint l);
    }

    [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand([In] ref InvokeInfo info);
        [PreserveSig] int GetCommandString(nuint id, uint flags, nint reserved, nint name, uint capacity);
        [PreserveSig] int HandleMenuMsg(uint message, nuint w, nint l);
        [PreserveSig] int HandleMenuMsg2(uint message, nuint w, nint l, out nint result);
    }

    private delegate nint SubclassProc(nint hwnd, uint message, nuint w, nint l, nuint id, nuint data);
    [DllImport("ole32.dll")] private static extern int OleInitialize(nint reserved);
    [DllImport("ole32.dll")] private static extern void OleUninitialize();
    [DllImport("ole32.dll")] private static extern int OleFlushClipboard();
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string name, nint bind, out nint pidl, uint flags, out uint attrs);
    [DllImport("shell32.dll")] private static extern int SHCreateShellItemArrayFromIDLists(uint count,
        [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] nint[] pidls,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemArray? items);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string? title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint message, nuint w, nint l);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll")] private static extern bool EndMenu();
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint owner, nint parameters);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint hwnd, uint message, nuint w, nint l);
}
