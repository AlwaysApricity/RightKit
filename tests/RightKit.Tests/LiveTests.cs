using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using RightKit.Core;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace RightKit.Tests;

/// <summary>
/// Opt-in integration test. The only writable association is a fresh GUID extension
/// reserved by this run. Never notify Explorer, display the menu or invoke a verb.
/// </summary>
internal static class LiveTests
{
    private const string Classes = @"Software\Classes\";
    private const string Associations = Classes + "SystemFileAssociations";

    public static void Run()
    {
        string token = Guid.NewGuid().ToString("N"), ext = ".rk" + token;
        string root = Associations + "\\" + ext;
        Console.WriteLine($"LIVE HKCU\\{root}");
        AssertUnused(ext);
        var tool = Compatibility.Detect().FirstOrDefault(t => t.Name == "StartAllBack");
        Console.WriteLine("StartAllBack installation: " + (tool?.Version ?? "not detected"));
        string before = Snapshot(@"Software\StartIsBack", @"Software\StartAllBack", UserMenuRegistry.Blocked);
        string runner = Path.Combine(AppContext.BaseDirectory, "RightKit.Tests.exe");
        Require(File.Exists(runner), "The Windows test apphost is required.");

        var temp = Directory.CreateTempSubdirectory("RightKit-live-");
        bool ownsRoot = false, ownsParent = false;
        // Allow finally to run even if the operator presses Ctrl+C during a registry edit.
        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancel.Cancel(); };
        Console.CancelKeyPress += handler;
        try
        {
            string file = Path.Combine(temp.FullName, "测试 & item" + ext);
            using (File.Open(file, FileMode.CreateNew, FileAccess.Write)) { }
            ownsParent = Reserve(Associations);
            ownsRoot = Reserve(root);
            Require(ownsRoot, "Extension collision.");
            Marshal.ThrowExceptionForHR(OleInitialize(0));
            try { Exercise(temp.FullName, ext, root, "Fixture" + token, runner, file, cancel.Token); }
            finally { OleUninitialize(); }
        }
        finally
        {
            try
            {
                // REG_CREATED_NEW_KEY is the ownership check. No other association is deleted.
                if (ownsRoot) Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
                if (ownsParent)
                {
                    using var parent = Registry.CurrentUser.OpenSubKey(Associations);
                    if (parent is { SubKeyCount: 0, ValueCount: 0 })
                        Registry.CurrentUser.DeleteSubKey(Associations, throwOnMissingSubKey: false);
                }
            }
            finally
            {
                Console.CancelKeyPress -= handler;
                Require(temp.Parent?.FullName.Equals(Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                    StringComparison.OrdinalIgnoreCase) == true && temp.Name.StartsWith("RightKit-live-", StringComparison.Ordinal),
                    "Refusing to clean up an unexpected path.");
                temp.Delete(recursive: true);
            }
            AssertUnused(ext);
            Require(!Directory.Exists(temp.FullName), "Temporary directory remains.");
            Console.WriteLine("PASS cleanup: temporary directory and extension registrations absent");
            Require(tool == Compatibility.Detect().FirstOrDefault(t => t.Name == "StartAllBack") &&
                before == Snapshot(@"Software\StartIsBack", @"Software\StartAllBack", UserMenuRegistry.Blocked),
                "StartAllBack detection, settings or blocked handlers changed during the test.");
            Console.WriteLine("PASS StartAllBack detection, settings and user block list unchanged");
        }
    }

    private static void Exercise(string directory, string ext, string root, string verb, string runner,
        string file, CancellationToken cancel)
    {
        string shell = root + @"\shell\", source = shell + verb;
        var installer = new TransactionStore(Path.Combine(directory, "fixture"));
        const string original = "RK 测试软件 & 示例", renamed = "RK 中文 & English 工具";
        installer.Apply("fixture", "", "", [
            new(source, "MUIVerb", "RK 测试软件 && 示例") { Expected = new(null) },
            new(source + @"\command", "", $"\"{runner}\" --never-run \"%1\"") { Expected = new(null) }
        ]);
        string initial = Snapshot(root);
        var store = new TransactionStore(Path.Combine(directory, "manager"));
        var editor = new Editor(store);

        MenuEntry Scan() => ClassicMenus.Scan(Scene.Extension, ext).Single(x =>
            x.Source.Equals(@"HKCU\" + source, StringComparison.OrdinalIgnoreCase));

        void Apply()
        {
            cancel.ThrowIfCancellationRequested();
            Require(editor.Current.Writes.Count != 0 && editor.Current.Writes.All(w =>
                w.Path.StartsWith(shell, StringComparison.OrdinalIgnoreCase)), "Unexpected transaction scope.");
            editor.Apply();
            Require(!editor.Dirty, "Draft still pending.");
        }

        void UndoLatest()
        {
            var latest = store.History().First(h => !h.Undone);
            Require(store.Describe(latest.Id).All(w => w.Path.StartsWith(shell, StringComparison.OrdinalIgnoreCase)
                && w.Current == w.After), "History mismatch.");
            store.Undo(latest.Id);
            editor.Reload();
        }

        void Expect(string stage, params string[] expected)
        {
            var actual = QueryShell(root, file).Select(item => item.Text).ToArray();
            string detail = string.Join(" | ", actual);
            Require(actual.SequenceEqual(expected), $"{stage}: Shell showed [{detail}], expected [{string.Join(" | ", expected)}]");
            Console.WriteLine($"PASS Shell {stage}: [{detail}]");
        }

        var row = Scan();
        Require(row.Name == original && !row.Hidden && row.Icon == "" &&
            row.Can(Capability.Rename | Capability.Hide | Capability.Icon),
            "Scanner failed to recognize the static user verb.");
        Expect("initial", original);
        // Measure the same isolated Shell association on every run. This
        // excludes Explorer animation, pointer input and third-party handlers.
        var durations = new double[41];
        for (int i = -3; i < durations.Length; i++)
        {
            cancel.ThrowIfCancellationRequested();
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            var sample = QueryShell(root, file);
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Require(sample.Count == 1 && sample[0].Text == original, "Shell timing fixture changed.");
            if (i >= 0) durations[i] = elapsed;
        }
        Array.Sort(durations);
        Console.WriteLine($"Isolated Shell query n={durations.Length} median={durations[20]:F3} ms p95={durations[38]:F3} ms");
        editor.Update(row, row with { Name = renamed }, "Rename");
        Require(Snapshot(root) == initial, "Preview changed registry.");
        Apply();
        row = Scan();
        Require(row.Name == renamed, "Scanner did not see renamed verb.");
        Expect("rename", row.Name);
        string beforeIcon = Snapshot(root);
        string icon = Path.Combine(Environment.SystemDirectory, "shell32.dll") + ",3";
        editor.Update(row, row with { Icon = icon }, "Icon");
        Require(Snapshot(root) == beforeIcon, "Icon preview changed registry.");
        Apply();
        row = Scan();
        Require(row.Icon == icon, "Scanner did not read back icon resource.");
        Require(QueryShell(root, file).Single(item => item.Text == renamed).HasBitmap,
            "Windows Shell did not return the configured menu bitmap.");
        Console.WriteLine("PASS Shell icon resource and menu bitmap");
        editor.Update(row, row with { Hidden = true }, "Hide");
        Apply();
        Require(Scan().Hidden, "Scanner did not see hidden verb.");
        Expect("hide");
        UndoLatest();
        Require(!Scan().Hidden, "Undo did not restore visibility.");
        Expect("undo hide", row.Name);
        UndoLatest();
        Require(Snapshot(root) == beforeIcon && Scan().Icon == "", "Undo icon left an override.");
        Expect("undo icon", renamed);
        UndoLatest();
        Require(Snapshot(root) == initial, "Original registration was not restored.");
        Require(ClassicMenus.TryCopyCommand(Scan(), out var copy), "Cannot copy test command.");
        var a = copy with { Name = "RK Zeta" };
        var b = copy with { Id = Guid.NewGuid().ToString("N"), OriginId = "", Name = "RK Alpha" };
        var group = copy with { Id = Guid.NewGuid().ToString("N"), OriginId = "", Kind = EntryKind.Group,
            Name = "RK Tools", Program = "", Arguments = "", Icon = "" };
        editor.Add(group);
        var imported = editor.ImportCommands([Scan()], Surface.Classic, true, group.Id).Single();
        Require(imported.ParentId == group.Id && Snapshot(root) == initial, "Import preview mismatch.");
        Apply();
        Require(Scan().Hidden, "Import did not hide original.");
        Expect("import into group", group.Name, "> " + original);
        UndoLatest();
        Require(Snapshot(root) == initial && !Scan().Hidden && store.ReadLayout() == "",
            "Undo import did not restore original source and layout.");
        Expect("undo import", original);
        editor.Add(a);
        editor.Add(b);
        Apply();
        Expect("create", original, a.Name, b.Name);
        editor.Move(b, "", a.Id);
        editor.Undo();
        Require(editor.Current.Layout.Items.First().Id == a.Id, "Undo move failed.");
        editor.Redo();
        Apply();
        Expect("reorder", original, b.Name, a.Name);
        editor.Add(group);
        editor.Move(b, group.Id);
        editor.Move(a, group.Id);
        Apply();
        Expect("group", original, group.Name, "> " + b.Name, "> " + a.Name);
        editor.Remove(a);
        editor.Remove(b);
        editor.Remove(group);
        Apply();
        Expect("remove", original);
        UndoLatest();
        Expect("undo remove", original, group.Name, "> " + b.Name, "> " + a.Name);

        var child = editor.Current.Layout.Items.Single(item => item.Id == b.Id);
        var updated = child with { Name = "RK 编辑 & Build 项目" };
        editor.Update(child, updated, "Rename");
        Apply();
        Expect("rename child", original, group.Name, "> " + updated.Name, "> " + a.Name);
        editor.Move(updated, group.Id, a.Id, below: true);
        Apply();
        Expect("reorder children", original, group.Name, "> " + a.Name, "> " + updated.Name);
        string beforeDelete = Snapshot(root), layoutBeforeDelete = store.ReadLayout();
        editor.Remove(a);
        Apply();
        Expect("remove first child only", original, group.Name, "> " + updated.Name);
        UndoLatest();
        Require(Snapshot(root) == beforeDelete && store.ReadLayout() == layoutBeforeDelete,
            "Undo child removal did not restore the exact nested registrations and layout.");
        Expect("undo child removal", original, group.Name, "> " + a.Name, "> " + updated.Name);

        var other = group with { Id = Guid.NewGuid().ToString("N"), Name = "RK 常用 & 收藏" };
        var third = b with { Id = Guid.NewGuid().ToString("N"), ParentId = other.Id, Name = "RK 打开文件" };
        editor.Add(other);
        editor.Add(third);
        Apply();
        Expect("two groups", original, group.Name, "> " + a.Name, "> " + updated.Name, other.Name, "> " + third.Name);
        editor.Move(other, "", group.Id);
        Apply();
        Expect("reorder groups", original, other.Name, "> " + third.Name, group.Name, "> " + a.Name, "> " + updated.Name);
        UndoLatest();
        Expect("undo group reorder", original, group.Name, "> " + a.Name, "> " + updated.Name, other.Name, "> " + third.Name);
        while (store.History().Any(h => !h.Undone)) UndoLatest();
        Require(store.ReadLayout() == "" && Snapshot(root) == initial && Scan().Name == original,
            "Undo left layout or registry changes.");
        Expect($"rollback of {store.History().Count} batches", original);

        // Run the same search and batch workflow as the manager. Only the two verbs
        // under our reserved extension can enter the draft, even on a busy machine.
        string second = source + "Second";
        const string another = "RK 第二个示例";
        installer.Apply("second fixture", "", "", [
            new(second, "MUIVerb", another) { Expected = new(null) },
            new(second + @"\command", "", $"\"{runner}\" --never-run-2 \"%1\"") { Expected = new(null) }
        ]);
        var inventory = new MenuInventory();
        MenuEntry[] FindTestVerbs(bool hidden)
        {
            inventory.Invalidate();
            var snapshot = MenuSearch.ReadAsync(inventory, ext, cancel).GetAwaiter().GetResult();
            var hits = MenuSearch.Find(snapshot.Entries, verb, Surface.Classic, hidden ? MenuFilter.Hidden : MenuFilter.Visible)
                .SelectMany(m => m.Entries).Where(e => e.Scene == Scene.Extension && e.Extension == ext &&
                    (e.Source == @"HKCU\" + source || e.Source == @"HKCU\" + second)).ToArray();
            Require(hits.Length == 2 && hits.All(Editor.CanBatchVisibility), "Search missed a test command.");
            return hits;
        }
        var baseline = Snapshot(root);
        var captions = QueryShell(root, file).Select(item => item.Text).ToArray();
        Require(captions.Length == 2 && captions.Contains(original) && captions.Contains(another), "Missing fixture.");
        editor.SetVisibility(FindTestVerbs(false), true);
        Require(editor.RequiresReview && editor.Current.Writes.Count == 2 && Snapshot(root) == baseline,
            "Batch preview changed the Shell.");
        Apply();
        Expect("batch hide");
        editor.SetVisibility(FindTestVerbs(true), false);
        Apply();
        Expect("batch reveal", captions);
        UndoLatest();
        Expect("undo batch reveal");
        UndoLatest();
        Require(Snapshot(root) == baseline, "Undo did not restore both original registrations.");
        Expect("undo batch hide", captions);
        installer.Undo(installer.History().First(h => !h.Undone).Id);
        Require(Snapshot(root) == initial, "Second fixture left entries.");
        installer.Undo(installer.History().Single(h => !h.Undone).Id);
        using var key = Registry.CurrentUser.OpenSubKey(root);
        Require(key is { SubKeyCount: 0, ValueCount: 0 }, "Fixture uninstall left entries.");
        Console.WriteLine("PASS source registration restored and fixture uninstalled");
        CheckOtherManager(root, ext);
    }

    private static void CheckOtherManager(string root, string ext)
    {
        // Mirror a local handler in the reserved association only. Never
        // invoke it, edit the real bindings or write to the global block list.
        var zip = ClassicMenus.Scan(Scene.File, "").FirstOrDefault(e =>
            e.Id == ClassicPopupRule.Zip && !e.Hidden && e.Can(Capability.Block) &&
            e.Icon.EndsWith(@"\7-zip.dll", StringComparison.OrdinalIgnoreCase));
        if (zip == null) return;
        string relative = root + @"\shellex\ContextMenuHandlers\7-Zip";
        using var key = Registry.CurrentUser.CreateSubKey(relative);
        key.SetValue("", zip.Clsid);
        var entry = ClassicMenus.Scan(Scene.Extension, ext).Single(e => e.Id == zip.Id);
        var pair = new EditPair(entry, entry with { Hidden = true });
        ClassicMenus.Verify(pair, false);
        key.SetValue("", zip.Clsid[..^1] + "-}");
        var snapshot = ClassicMenus.Scan(Scene.Extension, ext);
        var off = snapshot.Single(e => e.Source == @"HKCU\" + relative);
        Require(off is { Hidden: true, ExternalDisabled: true, Caps: Capability.None, Clsid: "" } &&
            snapshot.Any(e => e.Id == zip.Id && !e.Hidden), "Mixed registration states lost.");
        bool rejected = false;
        try { ClassicMenus.Verify(pair, false); }
        catch (InvalidOperationException) { rejected = true; }
        Require(rejected, "Stale 7-Zip draft would have blocked an externally disabled registration.");
        key.SetValue("", zip.Clsid);
        ClassicMenus.Verify(pair, false);
        Require(!ClassicMenus.Scan(Scene.Extension, ext).Any(e => e.Id == off.Id), "Disabled marker persisted.");
        Console.WriteLine("PASS isolated 7-Zip registration: external disable, reject stale draft, restore");
    }

    private static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }

    private static bool Reserve(string path)
    {
        using var user = Registry.CurrentUser.Handle;
        int result = RegCreateKeyExW(user, path, 0, 0, 0, 0x20019, 0, out var created, out uint disposition);
        using (created)
        {
            if (result != 0) throw new Win32Exception(result);
            return disposition == 1; // REG_CREATED_NEW_KEY
        }
    }

    private static void AssertUnused(string ext)
    {
        foreach (var path in new[] { ext, @"SystemFileAssociations\" + ext })
        {
            using var merged = Registry.ClassesRoot.OpenSubKey(path);
            using var user = Registry.CurrentUser.OpenSubKey(Classes + path);
            using var machine = Registry.LocalMachine.OpenSubKey(Classes + path);
            Require(merged == null && user == null && machine == null, "Extension already in use.");
        }
        using var choice = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + ext);
        Require(choice == null, "Extension already has user settings.");
    }

    // Compare names, value types and unexpanded values without printing personal settings.
    private static string Snapshot(params string[] paths)
    {
        var entries = new List<object>();
        void Visit(string path)
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            if (key == null) return;
            entries.Add(path);
            foreach (string name in key.GetValueNames().Order(StringComparer.Ordinal))
                entries.Add(new { name, kind = key.GetValueKind(name),
                    raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) });
            foreach (string child in key.GetSubKeyNames().Order(StringComparer.Ordinal)) Visit(path + "\\" + child);
        }
        foreach (string path in paths) Visit(path);
        return JsonSerializer.Serialize(entries);
    }

    // SHCreateDefaultContextMenu gets exactly one association, not the global
    // wildcard handlers. Query into an in-memory HMENU with synchronous cascades.
    private static List<(string Text, bool HasBitmap)> QueryShell(string root, string file)
    {
        using var association = Registry.CurrentUser.OpenSubKey(root) ?? throw new InvalidOperationException();
        using var handle = association.Handle;
        nint pidl = 0, parent = 0, menu = 0, pointers = Marshal.AllocHGlobal(2 * IntPtr.Size);
        IContextMenu2? context = null;
        try
        {
            Guid folderIid = new("000214E6-0000-0000-C000-000000000046"), menuIid = typeof(IContextMenu2).GUID;
            Marshal.ThrowExceptionForHR(SHParseDisplayName(file, 0, out pidl, 0, out _));
            Marshal.ThrowExceptionForHR(SHBindToParent(pidl, ref folderIid, out parent, out var child));
            Marshal.WriteIntPtr(pointers, child);
            Marshal.WriteIntPtr(pointers, IntPtr.Size, handle.DangerousGetHandle());
            var parameters = new DefaultContextMenu { Folder = parent, ItemCount = 1, Items = pointers,
                KeyCount = 1, Keys = pointers + IntPtr.Size };
            Marshal.ThrowExceptionForHR(SHCreateDefaultContextMenu(ref parameters, ref menuIid, out context));
            menu = CreatePopupMenu();
            if (menu == 0) throw new Win32Exception();
            Marshal.ThrowExceptionForHR(context.QueryContextMenu(menu, 0, 1, 0x7fff, 0x1000 | 0x2000));
            var result = new List<(string Text, bool HasBitmap)>();
            void Read(nint current, string prefix)
            {
                int count = GetMenuItemCount(current);
                if (count < 0) throw new Win32Exception();
                for (int i = 0; i < count; i++)
                {
                    var text = new StringBuilder(512);
                    GetMenuStringW(current, (uint)i, text, text.Capacity, 0x400);
                    // Win32 uses single '&' for access keys and '&&' for a literal ampersand.
                    string label = string.Join("&", text.ToString().Split('\t')[0].Split("&&")
                        .Select(part => part.Replace("&", "")));
                    if (!label.StartsWith("RK ", StringComparison.Ordinal)) continue;
                    var info = new MenuItemInfo { Size = (uint)Marshal.SizeOf<MenuItemInfo>(), Mask = 0x80 }; // MIIM_BITMAP
                    if (!GetMenuItemInfoW(current, (uint)i, true, ref info)) throw new Win32Exception();
                    result.Add((prefix + label, info.Bitmap != 0 && GetObjectType(info.Bitmap) == 7)); // OBJ_BITMAP
                    nint submenu = GetSubMenu(current, i);
                    if (submenu != 0 && prefix == "")
                    {
                        // WM_INITMENUPOPUP populates lazy cascades, without opening a window.
                        Marshal.ThrowExceptionForHR(context.HandleMenuMsg(0x117, submenu, i));
                        Read(submenu, "> ");
                    }
                }
            }
            Read(menu, "");
            return result;
        }
        finally
        {
            if (menu != 0) DestroyMenu(menu);
            if (context != null) Marshal.FinalReleaseComObject(context);
            if (parent != 0) Marshal.Release(parent);
            Marshal.FreeCoTaskMem(pidl);
            Marshal.FreeHGlobal(pointers);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MenuItemInfo
    {
        public uint Size, Mask, Type, State, Id;
        public nint Submenu, Checked, Unchecked, Data, Text;
        public uint Length;
        public nint Bitmap;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DefaultContextMenu
    {
        public nint Window, Callback, FolderPidl, Folder;
        public uint ItemCount;
        public nint Items, Association;
        public uint KeyCount;
        public nint Keys;
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
        [Obsolete("Never invoke a command in this test.", true)]
        [PreserveSig] int InvokeCommand(nint info);
        [PreserveSig] int GetCommandString(nuint id, uint flags, nint reserved, nint name, uint capacity);
        [PreserveSig] int HandleMenuMsg(uint message, nint wParam, nint lParam);
    }

    [DllImport("advapi32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegCreateKeyExW(SafeRegistryHandle key, string name, uint reserved, nint cls,
        uint options, uint access, nint security, out SafeRegistryHandle result, out uint disposition);
    [DllImport("ole32")] private static extern int OleInitialize(nint reserved);
    [DllImport("ole32")] private static extern void OleUninitialize();
    [DllImport("shell32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string name, nint bind, out nint pidl, uint flags, out uint attrs);
    [DllImport("shell32")] private static extern int SHBindToParent(nint pidl, ref Guid iid, out nint parent, out nint child);
    [DllImport("shell32")] private static extern int SHCreateDefaultContextMenu(ref DefaultContextMenu parameters,
        ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IContextMenu2 context);
    [DllImport("user32", SetLastError = true)] private static extern nint CreatePopupMenu();
    [DllImport("user32")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32", SetLastError = true)] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32")] private static extern nint GetSubMenu(nint menu, int position);
    [DllImport("user32", ExactSpelling = true, SetLastError = true)]
    private static extern bool GetMenuItemInfoW(nint menu, uint item, bool byPosition, ref MenuItemInfo info);
    [DllImport("gdi32")] private static extern uint GetObjectType(nint obj);
    [DllImport("user32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetMenuStringW(nint menu, uint item, StringBuilder text, int capacity, uint flags);
}
