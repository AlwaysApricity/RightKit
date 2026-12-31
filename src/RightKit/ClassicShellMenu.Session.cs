using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using RightKit.Core;

namespace RightKit;

internal static partial class ClassicShellMenu
{
    // The extension, its menus and the corresponding command offsets all
    // belong to one disposable STA. The IPC peer receives only opaque tokens.
    internal static bool Serve(Scene scene, string[] paths,
        Func<NativeNode[], Func<int, NativeNode[]>, Func<int, bool>, bool> serve,
        ModernMenus.Candidate[]? commands = null, Func<bool>? ready = null, bool previewOnly = false)
    {
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) return false;
        var owner = CreateWindowExW(0x80, "STATIC", null, 0x80000000, 0, 0,
            0, 0, 0, 0, GetModuleHandleW(null), 0);
        if (owner == 0) return false;
        bool Read(IContextMenu context, string? directory, IShellItemArray? items, StartPinCommand? pin)
        {
            var menu = CreatePopupMenu();
            if (menu == 0) return false;
            try
            {
                const uint syncCascade = 0x1000, itemMenu = 0x80;
                uint flags = syncCascade | (scene is Scene.Background or Scene.Desktop ? 0 : itemMenu);
                // Explorer supports in-place rename. Request this verb only
                // for the read-only projection, never for a callable session.
                if (previewOnly) flags |= 0x10; // CMF_CANRENAME
                int hr = context.QueryContextMenu(menu, 0, First, Last, flags);
                if (hr < 0 || (hr & 0xffff) == 0) return false;
                using var session = new ShellSession(context, owner, directory, (uint)(hr & 0xffff), items, ready, previewOnly);
                var nodes = session.Read(menu, null);
                if (!previewOnly && items != null && nodes.Length > 0 && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                    nodes = session.Supplement(nodes, scene, paths, commands);
                if (pin != null && nodes.Length > 0 && !ReferenceEquals(pin.Context, context))
                    nodes = session.SupplementStartPin(nodes, pin);
                return nodes.Any(n => !n.Separator) && serve(nodes, session.Expand, session.Run);
            }
            finally { DestroyMenu(menu); }
        }
        try
        {
            return scene is Scene.Desktop or Scene.Background
                ? WithBackground(scene, paths, owner, (context, path, _) => Read(context, path, null, null))
                : WithSelection(scene, paths, Read, keepPin: true);
        }
        finally { DestroyWindow(owner); }
    }

    private static bool WithBackground(Scene scene, string[] paths, nint owner,
        Func<IContextMenu, string?, IShellItemArray?, bool> use)
    {
        if (paths.Length != 1 || ExplorerTarget.Classify(paths)?.Scene is not (Scene.Folder or Scene.Drive)) return false;
        string path = paths[0];
        if (scene == Scene.Desktop && !string.Equals(Path.TrimEndingDirectorySeparator(path),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), StringComparison.OrdinalIgnoreCase))
            return false;
        if (OleInitialize(0) < 0) return false;
        IShellFolder? folder = null;
        IContextMenu? context = null;
        nint pidl = 0;
        try
        {
            if (scene == Scene.Desktop)
            {
                if (SHGetDesktopFolder(out folder) < 0) return false;
            }
            else if (SHParseDisplayName(path, 0, out pidl, 0, out _) < 0 || pidl == 0 ||
                SHBindToObject(0, pidl, 0, typeof(IShellFolder).GUID, out folder) < 0) return false;
            // A background menu belongs to the folder view itself. Passing a
            // folder as a selected item instead would expose Delete on it.
            if (folder == null || folder.CreateViewObject(owner, typeof(IContextMenu).GUID, out context) < 0 ||
                context == null) return false;
            return use(context, path, null);
        }
        finally
        {
            if (context != null) Marshal.ReleaseComObject(context);
            if (folder != null) Marshal.ReleaseComObject(folder);
            Marshal.FreeCoTaskMem(pidl);
            OleUninitialize();
        }
    }

    private sealed record Slot(nint Menu, int Index, uint Id, nint Submenu, string Caption, Slot? Parent);

    private sealed partial class ShellSession(IContextMenu context, nint owner, string? directory, uint count,
        IShellItemArray? items, Func<bool>? ready, bool previewOnly) : IDisposable
    {
        private readonly Dictionary<int, Slot> entries = [];
        private readonly Dictionary<int, NativeNode[]> expanded = [];
        private int serial;
        private bool invoked;

        private bool InRange(uint id) => id >= First && id <= Last && id - First < count;

        internal NativeNode[] Read(nint menu, Slot? parent)
        {
            int length = GetMenuItemCount(menu);
            if (length is <= 0 or > 1024 || serial + length > 4096) return [];
            var nodes = new List<NativeNode>(length);
            for (int i = 0; i < length; i++)
            {
                if (!ReadInfo(menu, i, out var item)) return [];
                if ((item.Type & 0x800) != 0) // MFT_SEPARATOR
                {
                    if (nodes.Count != 0 && !nodes[^1].Separator)
                        nodes.Add(new(++serial, "", "", Separator: true, Enabled: false));
                    continue;
                }
                string caption = Caption(menu, i);
                string name = Clean(caption);
                if (name.Length == 0) continue;
                bool submenu = item.Submenu != 0;
                bool enabled = (item.State & 3) == 0 && (submenu || InRange(item.Id));
                int token = ++serial;
                string verb = InRange(item.Id) ? Verb(context, item.Id) : "";
                if (enabled) entries.Add(token, new(menu, i, item.Id, item.Submenu, caption, parent));
                bool isChecked = (item.State & 8) != 0;
                var checkImage = isChecked ? item.Checked : item.Unchecked;
                nodes.Add(new(token, name, verb, submenu, enabled, Checked: isChecked,
                    Icon: MenuIcon(previewOnly && checkImage != 0 ? checkImage : item.Bitmap),
                    Default: (item.State & 0x1000) != 0,
                    MenuText: !previewOnly || caption == name ? "" : caption,
                    IconVisible: previewOnly && checkImage != 0 ? true : null));
            }
            if (nodes.Count != 0 && nodes[^1].Separator) nodes.RemoveAt(nodes.Count - 1);
            return [.. nodes];
        }

        internal static string Verb(IContextMenu source, uint id)
        {
            const int capacity = 512;
            var buffer = Marshal.AllocHGlobal(capacity * 2);
            try
            {
                Marshal.Copy(new byte[capacity * 2], 0, buffer, capacity * 2);
                const uint verbW = 4;
                if (source.GetCommandString(id - First, verbW, 0, buffer, capacity) != 0) return "";
                string verb = Marshal.PtrToStringUni(buffer, capacity)?.Split('\0', 2)[0].Trim() ?? "";
                return verb.Length < capacity - 1 && !verb.Any(char.IsControl) ? verb : "";
            }
            catch (COMException) { return ""; }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        // Never interpret the token itself as an ordinal. A revoked, disabled
        // or replaced menu entry no longer authorizes its old command ID.
        private bool Current(Slot entry)
        {
            if (invoked) return false;
            for (Slot? slot = entry; slot != null; slot = slot.Parent)
                if (!ReadInfo(slot.Menu, slot.Index, out var info) || info.Id != slot.Id ||
                    info.Submenu != slot.Submenu || (info.State & 3) != 0 || (info.Type & 0x800) != 0 ||
                    Caption(slot.Menu, slot.Index) != slot.Caption) return false;
            return true;
        }

        internal NativeNode[] Expand(int token)
        {
            if (modern.TryGetValue(token, out var command)) return ExpandModern(token, command);
            if (!entries.TryGetValue(token, out var slot) || slot.Submenu == 0 || !Current(slot)) return [];
            if (expanded.TryGetValue(token, out var previous)) return previous;
            int depth = 0;
            for (Slot? parent = slot; parent != null; parent = parent.Parent)
                if (++depth > 12 || parent.Menu == slot.Submenu) return [];
            const uint initPopup = 0x117;
            // WM_INITMENUPOPUP takes the original index, even if the user
            // put this submenu into a group or reordered the top level.
            if (context is IContextMenu3 third)
                third.HandleMenuMsg2(initPopup, (nuint)slot.Submenu, slot.Index, out _);
            else if (context is IContextMenu2 second)
                second.HandleMenuMsg(initPopup, (nuint)slot.Submenu, slot.Index);
            if (!Current(slot)) return [];
            return expanded[token] = Read(slot.Submenu, slot);
        }

        private bool BeginInvoke()
        {
            if (invoked || ready?.Invoke() == false) return false;
            invoked = true;
            return true;
        }

        internal bool Run(int token)
        {
            if (modern.TryGetValue(token, out var command)) return RunModern(command, owner);
            if (!entries.TryGetValue(token, out var slot) || slot.Submenu != 0 || !Current(slot)) return false;
            var source = context;
            if (startPin is { } pin && ReferenceEquals(slot, pin.Entry))
            {
                if (Verb(pin.Context, slot.Id) != pin.Verb) return false;
                source = pin.Context;
            }
            else if (!InRange(slot.Id)) return false;
            if (!BeginInvoke() || !Invoke(source, owner, directory, slot.Id, null)) return false;
            KeepDialogAlive(owner);
            return true;
        }
    }

    // Even with CMIC_MASK_NOASYNC the Shell can create a property sheet on
    // a separate thread and return immediately. Pump this disposable STA
    // while the local dialog exists, without waiting on external programs.
    private static void KeepDialogAlive(nint owner)
    {
        var pid = Environment.ProcessId;
        bool visible = false;
        bool FindDialog(nint window, nint data)
        {
            if (window == owner || !IsWindowVisible(window) ||
                GetWindowThreadProcessId(window, out uint process) == 0 || process != pid) return true;
            visible = true;
            return false;
        }
        var until = Environment.TickCount64 + 1000;
        do
        {
            MsgWaitForMultipleObjectsEx(0, 0, 100, 0x04ff, 4);
            while (PeekMessageW(out var message, 0, 0, 0, 1))
            {
                if (message.Id == 0x12) return;
                TranslateMessage(ref message);
                DispatchMessageW(ref message);
            }
            visible = false;
            EnumWindows(FindDialog, 0);
        }
        while (visible || Environment.TickCount64 < until);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ShellMessage
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    private delegate bool WindowVisitor(nint window, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visitor, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out ShellMessage message, nint window,
        uint min, uint max, uint flags);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref ShellMessage message);
    [DllImport("user32.dll")] private static extern nint DispatchMessageW(ref ShellMessage message);
    [DllImport("user32.dll")] private static extern uint MsgWaitForMultipleObjectsEx(uint count, nint handles,
        uint timeout, uint mask, uint flags);

    private static string Caption(nint menu, int index)
    {
        var text = new StringBuilder(2048);
        GetMenuStringW(menu, (uint)index, text, text.Capacity, 0x400);
        return text.ToString();
    }

    private static string Clean(string caption)
    {
        string label = caption.Split('\t')[0];
        label = Regex.Replace(label, @"\s*[\(（]&[a-zA-Z0-9][\)）]", "");
        return string.Join("&", label.Split("&&").Select(s => s.Replace("&", ""))).Trim();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ItemInfo
    {
        public uint Size, Mask, Type, State, Id;
        public nint Submenu, Checked, Unchecked, Data, Text;
        public uint Length;
        public nint Bitmap;
    }

    private static bool ReadInfo(nint menu, int index, out ItemInfo info)
    {
        info = new() { Size = (uint)Marshal.SizeOf<ItemInfo>(), Mask = 0x18f }; // FTYPE, BITMAP, CHECKMARKS, STATE, ID, SUBMENU
        return GetMenuItemInfoW(menu, (uint)index, true, ref info);
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        void ParseDisplayName();
        void EnumObjects();
        void BindToObject();
        void BindToStorage();
        void CompareIDs();
        [PreserveSig] int CreateViewObject(nint owner, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IContextMenu? menu);
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetDesktopFolder([MarshalAs(UnmanagedType.Interface)] out IShellFolder? folder);
    [DllImport("shell32.dll")]
    private static extern int SHBindToObject(nint parent, nint pidl, nint bind, in Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellFolder? folder);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetMenuStringW(nint menu, uint index, StringBuilder text, int capacity, uint flags);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool GetMenuItemInfoW(nint menu, uint index, bool byPosition, ref ItemInfo info);
}
