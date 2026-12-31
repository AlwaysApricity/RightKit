using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
using RightKit.Core;

namespace RightKit.Tests;

// Disposable USER objects only. No popup is displayed and no handler is loaded.
internal static class NativePopupEditorTests
{
    internal static void Run()
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (bool reverse in new[] { false, true })
        foreach (bool grouped in new[] { false, true })
            Rotation(reverse, grouped);
        GuardAndLifetime();
        LiveGroups();
        MoveIsolatedSubmenu();
        MoveCommands();
        ProbeOrders();
        MoveAcrossDividers();
        CommandGuards();
        CommandLifetime();
        LeafEdits();
        LeafGuards();
        LeafLifetime();
        LeafOrders();
    }

    // Repeatable local HMENU work only. Explorer, providers, COM selection
    // and display latency are deliberately outside the measurement.
    internal static void MeasureOrderCost()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        Console.WriteLine("In-process HMENU, 32 items, 1000 warm samples, no Explorer or input");
        var menu = CreatePopupMenu();
        try
        {
            for (int i = 0; i < 32; i++)
                Check(AppendMenuW(menu, 0, 100 + i, i switch
                {
                    3 => "通过 Code 打开", 6 => "通过 TRAE 打开", _ => $"Command {i} (&A)"
                }), "benchmark menu");
            var rule = new ClassicOrder(Scene.File, "", @"classic:*\shell\Trae", "通过 TRAE 打开",
                "packaged:{1C6DF0C0-192A-4451-BE36-6A59A86A692E}", "通过 Code 打开", false);
            void Measure(string name, ClassicOrder[] orders, bool move = false)
            {
                var us = new double[1000];
                for (int i = -100; i < us.Length; ++i)
                {
                    long start = Stopwatch.GetTimestamp();
                    var probe = NativePopupEditor.ProbeOrders(menu, orders);
                    Check(move == (probe != null), "unexpected selection request");
                    if (probe != null)
                    {
                        using var change = NativePopupEditor.MoveCommand(menu, 6, 3, rule.Source, rule.Anchor,
                            false, probe: probe);
                        Check(change != null && GetMenuItemID(menu, 3) == 106, "benchmark move");
                    }
                    if (i >= 0) us[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    Check(GetMenuItemID(menu, 6) == 106, "benchmark restore");
                }
                Array.Sort(us);
                Console.WriteLine($"{name} p50={us[499]:F2} us p95={us[949]:F2} us p99={us[989]:F2} us");
            }
            Measure("Disabled", []);
            Measure("Missing", [rule with { Anchor = "Absent" }]);
            Measure("Already placed", [rule with { Anchor = "Command 7" }]);
            Measure("Move and restore", [rule], true);
        }
        finally { DestroyMenu(menu); }
    }

    private static void ProbeOrders()
    {
        nint menu = CreatePopupMenu();
        try
        {
            var rule = new ClassicOrder(Scene.File, "", @"classic:*\shell\Trae", "TRAE",
                "packaged:{1C6DF0C0-192A-4451-BE36-6A59A86A692E}", "Code", false);
            Check(AppendMenuW(menu, 0, 1, "&Code") && AppendMenuW(menu, 0, 2, "Other") &&
                AppendMenuW(menu, 0, 3, "TRAE"), "probe setup");
            NativePopupEditor.OrderProbe? Probe(params ClassicOrder[] rules) =>
                NativePopupEditor.ProbeOrders(menu, rules);
            var single = Probe(rule);
            var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["trae"] = "上传到百度网盘" };
            Check(NativePopupEditor.ProbeOrders(menu, [rule], aliases) == null, "alias cannot be the source");
            aliases.Clear();
            aliases.Add("Code", "整理网盘快捷入口");
            Check(NativePopupEditor.ProbeOrders(menu, [rule], aliases) == null, "alias cannot be the anchor");
            aliases.Clear();
            aliases.Add("Other", "使用火绒安全解锁占用");
            Check(NativePopupEditor.ProbeOrders(menu, [rule], aliases)?.Captions[1] == "Other",
                "preserve an unrelated alias in the raw popup snapshot");
            Check(single?.SelectionLimit == 1 && Probe(rule, rule with { Scene = Scene.Mixed, Source = "Absent" })?.SelectionLimit == 1,
                "a single-file rule never enumerates a multi-selection");
            Check(Probe(rule, rule with { Scene = Scene.Multi })?.SelectionLimit == MenuTarget.MaxSelection &&
                Probe(rule with { Scene = Scene.Mixed })?.SelectionLimit == MenuTarget.MaxSelection,
                "matching multi rules can inspect multiple files");
            Check(Probe() == null && Probe(rule with { Anchor = "Absent" }) == null &&
                Probe(rule with { Anchor = "Other", After = true }) == null, "skip empty, missing and adjacent rules");
            using (var move = NativePopupEditor.MoveCommand(menu, 2, 0, "TRAE", "&Code", false, probe: single))
                Check(move != null && Probe(rule) == null, "an applied order needs no second selection lookup");
            using (var temporary = NativePopupEditor.MoveCommand(menu, 1, 0, "Other", "&Code", false))
                Check(temporary != null && NativePopupEditor.MoveCommand(menu, 2, 0, "TRAE", "&Code", false,
                    probe: single) == null, "stale menu rejected after async selection query");
            Check(AppendMenuW(menu, 0, 4, "Code") && Probe(rule) == null, "ambiguous target skips selection lookup");
            var state = new Item { Size = Marshal.SizeOf<Item>(), Mask = 1, State = 0x80 };
            Check(SetMenuItemInfoW(menu, 0, true, ref state) && Probe(rule with { Anchor = "Other" }) == null,
                "no selection lookup once hovering");
        }
        finally { DestroyMenu(menu); }
    }

    private static void LeafOrders()
    {
        const string upload = "上传到百度网盘", organize = "整理网盘快捷入口";
        const string scan = "使用火绒安全进行杀毒", unlock = "使用火绒安全解锁占用", shred = "使用火绒安全粉碎文件";
        const string code = "packaged:{1C6DF0C0-192A-4451-BE36-6A59A86A692E}";
        const string trae = @"classic:*\shell\Trae";
        ClassicOrder[] rules =
        [
            new(Scene.File, "", "leaf:baidu.upload", upload, code, "Code", false),
            new(Scene.File, "", "leaf:baidu.organize", organize, "leaf:huorong.scan", scan, true),
            new(Scene.File, "", "leaf:huorong.unlock", unlock, "leaf:baidu.upload", upload, true),
            new(Scene.File, "", "leaf:huorong.shred", shred, "system:properties", "Properties", true),
            new(Scene.File, "", "leaf:huorong.scan", scan, "system:open", "Open", false),
            new(Scene.File, "", trae, "TRAE", "leaf:baidu.organize", organize, true)
        ];
        Check(ClassicOrder.ValidSet(rules), "mixed rules with shared handlers");
        nint menu = CreatePopupMenu();
        var edits = new Stack<IDisposable>();
        try
        {
            string[] initial = ["&Open", "Code", "TRAE", scan, "使用火絨安全解鎖佔用", shred, "",
                upload, organize, "", "Properties"];
            for (int i = 0; i < initial.Length; i++)
                Check(AppendMenuW(menu, initial[i] == "" ? 0x800 : 0, 100 + i, initial[i]), "leaf order setup");
            var mark = new Item { Size = Marshal.SizeOf<Item>(), Mask = 1, State = 0x1000 };
            Check(SetMenuItemInfoW(menu, 0, true, ref mark), "mark default command");
            var aliases = new Dictionary<string, string> { ["Back & Up"] = upload };
            using var rename = NativePopupEditor.EditLeaf(menu, upload, "Back & Up", false);
            var probe = NativePopupEditor.ProbeOrders(menu, rules, aliases);
            Check(rename != null && probe != null && probe.Labels[7] == upload && probe.Labels[4] == unlock,
                "bind aliases and Traditional Chinese to the original command");
            string[] Read() => Enumerable.Range(0, GetMenuItemCount(menu)).Select(i => Caption(menu, i)).ToArray();
            foreach (var rule in rules)
            {
                Check(rule.Locate(probe!.Labels, out int from, out int anchor, out int to) && from != to,
                    "endpoints present before " + rule.Source);
                var move = NativePopupEditor.MoveCommand(menu, from, anchor, probe.Captions[from],
                    probe.Captions[anchor], rule.After, rule.AnchorSubmenu, probe);
                Check(move != null && Read().SequenceEqual(probe.Captions), "advance snapshot after " + rule.Source);
                edits.Push(move!);
            }
            Check(Read().SequenceEqual([scan, "&Open", "Back && Up", initial[4], "Code", organize,
                "TRAE", "", "Properties", shred]) && GetMenuItemID(menu, 2) == 107 &&
                GetMenuItemID(menu, 3) == 104 && (GetMenuState(menu, 1, 0x400) & 0x1000) != 0,
                "mixed moves keep IDs, default command and remaining separator");
            while (edits.TryPop(out var edit)) edit.Dispose();
            rename!.Dispose();
            Check(Read().SequenceEqual(initial), "undo all moves and the alias");
            var stale = NativePopupEditor.ProbeOrders(menu, rules);
            var changed = new Item { Size = Marshal.SizeOf<Item>(), Mask = 2, Id = 501 };
            Check(stale != null && SetMenuItemInfoW(menu, 7, true, ref changed) &&
                NativePopupEditor.MoveCommand(menu, 7, 1, upload, "Code", false, probe: stale) == null,
                "unchanged text with a replacement command ID fails closed");
            Check(AppendMenuW(menu, 0, 502, "上傳到百度網盤") &&
                NativePopupEditor.ProbeOrders(menu, [rules[0]]) == null,
                "ambiguous translations skip even the selection query");
        }
        finally
        {
            while (edits.TryPop(out var edit)) edit.Dispose();
            DestroyMenu(menu);
        }
    }

    private static void LeafEdits()
    {
        const string upload = "上传到百度网盘", shortcut = "整理网盘快捷入口";
        const string scan = "使用火绒安全进行杀毒", unlock = "使用火绒安全解锁占用", shred = "使用火绒安全粉碎文件";
        nint menu = CreatePopupMenu(), logo = CreateBitmap(16, 16, 1, 32, 0);
        try
        {
            string[] original = [scan, unlock, shred, "", "Open", "", upload + "(&U)\tCtrl+U", shortcut, "", "Copy"];
            for (int i = 0; i < original.Length; i++)
                Check(AppendMenuW(menu, original[i] == "" ? 0x800 : 0, 10 + i, original[i]), "leaf setup");
            var data = new Item { Size = Marshal.SizeOf<Item>(), Mask = 0xa0, Data = 0x1234, Bitmap = logo };
            Check(logo != 0 && SetMenuItemInfoW(menu, 6, true, ref data), "leaf metadata");
            Check(NativePopupEditor.PreviewInfo(menu, 6) is { Image: true, Separator: false } &&
                NativePopupEditor.PreviewInfo(menu, 7) is { Image: false } &&
                NativePopupEditor.PreviewInfo(menu, 8) is { Separator: true } &&
                NativePopupEditor.PreviewInfo(menu, original.Length) == null, "read-only preview flags");
            string[] Read() => Enumerable.Range(0, GetMenuItemCount(menu)).Select(i => Caption(menu, i)).ToArray();
            void Verify(int i)
            {
                var info = new Item { Size = Marshal.SizeOf<Item>(), Mask = 0xa0 };
                Check(GetMenuItemID(menu, i) == 16 && GetMenuItemInfoW(menu, i, true, ref info) &&
                    info.Data == data.Data && info.Bitmap == logo, "leaf ID, provider data and image preserved");
            }
            IDisposable? Hide(string label) => NativePopupEditor.EditLeaf(menu, label, "", true);
            using (var rename = NativePopupEditor.EditLeaf(menu, upload, "A & B", false))
            {
                Check(rename != null && Caption(menu, 6) == "A && B\tCtrl+U", "rename only the verified caption");
                Verify(6);
                using var one = Hide(shortcut);
                using var move = NativePopupEditor.MoveCommand(menu, 6, 4, "A && B\tCtrl+U", "Open", false);
                Check(one != null && move != null && Caption(menu, 4) == "A && B\tCtrl+U", "active orders coexist");
            }
            Check(Read().SequenceEqual(original), "restore order before undoing hide and rename");
            using (var one = Hide(upload))
            {
                Check(one != null && Caption(menu, 6) == shortcut && GetMenuItemID(menu, 6) == 17,
                    "hide upload without touching the second Baidu command");
                using var two = Hide(shortcut);
                Check(two != null && Read().SequenceEqual([scan, unlock, shred, "", "Open", "", "Copy"]),
                    "hide both Baidu leaves and keep exactly one divider");
                using var three = Hide(unlock);
                using var four = Hide(scan);
                using var five = Hide(shred);
                Check(three != null && four != null && five != null && Read().SequenceEqual(["Open", "", "Copy"]),
                    "hide three adjacent leaves without a leading separator");
                using var last = Hide("Copy");
                Check(last != null && Read().SequenceEqual(["Open"]) && Hide("Open") == null,
                    "no trailing separator or empty popup");
            }
            Check(Read().SequenceEqual(original), "restore all leaves and dividers in reverse order");
            Verify(6);
            var cleared = new Item { Size = Marshal.SizeOf<Item>(), Mask = 0x80 };
            using (var move = NativePopupEditor.MoveCommand(menu, 6, 4, original[6], "Open", false))
            {
                using var changed = Hide(shortcut);
                Check(move != null && changed != null && SetMenuItemInfoW(menu, 4, true, ref cleared),
                    "simulate a missing external bitmap on the moved row");
            }
            Check(Read().SequenceEqual(original), "an earlier ordering rule can still restore after a leaf edit");
            Verify(6);
            var change = Hide(shortcut);
            Check(change != null && SetMenuItemInfoW(menu, 6, true, ref cleared), "simulate a later bitmap fallback");
            change!.Dispose();
            change.Dispose();
            Check(Read().SequenceEqual(original), "restore after bitmap fallback exactly once");
        }
        finally { DestroyMenu(menu); DeleteObject(logo); }
    }

    private static void LeafGuards()
    {
        nint menu = CreatePopupMenu(), child = CreatePopupMenu();
        try
        {
            Check(AppendMenuW(menu, 0, 1, "A") && AppendMenuW(menu, 0, 2, "&B") &&
                AppendMenuW(menu, 16, child, "Group") && AppendMenuW(menu, 3, 3, "Disabled") &&
                AppendMenuW(menu, 8, 4, "Checked") && AppendMenuW(menu, 0, 0, "Invalid"), "leaf guard setup");
            Check(NativePopupEditor.PreviewInfo(menu, 2) is { Submenu: true, Separator: false } &&
                (NativePopupEditor.PreviewInfo(menu, 3)?.State & 3) == 3 &&
                (NativePopupEditor.PreviewInfo(menu, 4)?.State & 8) == 8, "popup state flags");
            bool Reject(string label, string? alias = null) =>
                NativePopupEditor.EditLeaf(menu, label, alias ?? "", alias == null) == null;
            Check(Reject("Group") && Reject("Disabled") && Reject("Checked") && Reject("Invalid") &&
                Reject("Absent") && Reject("A", "b") && Reject("A", "") && Reject("A", "x\ty"), "unsafe leaf edits");
            var style = new Style { Size = Marshal.SizeOf<Style>(), Mask = 0x10, Flags = 0x08000000 };
            Check(SetMenuInfo(menu, ref style) && Reject("A") && Reject("A", "Test"), "no positional dispatch");
            style.Flags = 0;
            Check(SetMenuInfo(menu, ref style) && AppendMenuW(menu, 0, 5, "b\tCtrl+B") && Reject("B") &&
                AppendMenuW(menu, 0, 1, "Other") && Reject("A"), "duplicate label or ID");
            Check(AppendMenuW(menu, 0, 6, "New"), "independent leaf");
            using (var valid = NativePopupEditor.EditLeaf(menu, "New", "Changed", false))
                Check(valid != null, "eligible leaf before hover");
            var state = new Item { Size = Marshal.SizeOf<Item>(), Mask = 1, State = 0x80 };
            Check(SetMenuItemInfoW(menu, 2, true, ref state) &&
                Reject("New") && Reject("New", "Changed"), "no edits while a peer is highlighted");
        }
        finally { DestroyMenu(menu); }
    }

    private static void LeafLifetime()
    {
        nint menu = CreatePopupMenu();
        try
        {
            Check(AppendMenuW(menu, 0, 6, "New") && AppendMenuW(menu, 0, 7, "Peer"), "independent pair");
            var hidden = NativePopupEditor.EditLeaf(menu, "New", "", true);
            var replacement = new Item { Size = Marshal.SizeOf<Item>(), Mask = 2, Id = 42 };
            Check(hidden != null && SetMenuItemInfoW(menu, 0, true, ref replacement), "owner replacement");
            hidden!.Dispose();
            Check(GetMenuItemCount(menu) == 1 && GetMenuItemID(menu, 0) == 42, "do not touch repopulated popup");
            using var closing = NativePopupEditor.EditLeaf(menu, "Peer", "Changed", false);
            Check(closing != null && DestroyMenu(menu), "owner closes before restoration");
            menu = 0;
        }
        finally { if (menu != 0) DestroyMenu(menu); }
    }

    private static void MoveCommands()
    {
        const string code = "通过 &Code 打开\tCtrl+K", trae = "通过 TRAE 打开";
        nint menu = CreatePopupMenu(), zip = CreatePopupMenu();
        nint logo = CreateBitmap(16, 16, 1, 32, 0), other = CreateBitmap(16, 16, 1, 32, 0);
        try
        {
            Check(logo != 0 && other != 0 && AppendMenuW(menu, 0, 101, code) &&
                AppendMenuW(menu, 16, zip, "7-Zip") && AppendMenuW(zip, 0, 103, "Extract") &&
                AppendMenuW(menu, 0, 102, trae), "command setup");
            var first = new Item { Size = Marshal.SizeOf<Item>(), Mask = 0xa0, Data = 0x1234, Bitmap = logo };
            var second = first with { Data = 0x5678, Bitmap = other };
            Check(SetMenuItemInfoW(menu, 0, true, ref first) && SetMenuItemInfoW(menu, 2, true, ref second),
                "command metadata setup");
            void Verify(int a, int b)
            {
                var info = new Item { Size = Marshal.SizeOf<Item>(), Mask = 0xa0 /* MIIM_DATA | MIIM_BITMAP */ };
                Check(Caption(menu, a) == code && GetMenuItemID(menu, a) == 101 &&
                    GetMenuItemInfoW(menu, a, true, ref info) && info.Data == first.Data && info.Bitmap == logo &&
                    Caption(menu, b) == trae && GetMenuItemID(menu, b) == 102 &&
                    GetMenuItemInfoW(menu, b, true, ref info) && info.Data == second.Data && info.Bitmap == other,
                    "captions, IDs, bitmaps and provider data travel together");
            }
            using (var move = NativePopupEditor.MoveCommand(menu, 0, 2, code, trae, true))
            {
                Check(move != null && GetSubMenu(menu, 0) == zip && GetMenuItemID(zip, 0) == 103, "submenu preserved");
                Verify(2, 1);
            }
            Verify(0, 2);
            using (var group = NativePopupEditor.Apply(menu, 1, 1, "Zip", "Tools", transient: true))
            using (var move = NativePopupEditor.MoveCommand(menu, 2, 0, trae, code, false))
            {
                Check(group != null && move != null && GetSubMenu(GetSubMenu(menu, 2), 0) == zip,
                    "move across an active group");
                Verify(1, 0);
            }
            Check(GetSubMenu(menu, 1) == zip, "group and command restore in reverse order");
            Verify(0, 2);
        }
        finally { DestroyMenu(menu); DeleteObject(logo); DeleteObject(other); }
    }

    private static void MoveAcrossDividers()
    {
        nint menu = CreatePopupMenu();
        try
        {
            string[] original = ["Open", "Code", "", "Other", "", "TRAE", "Properties"];
            for (int i = 0; i < original.Length; i++)
                Check(AppendMenuW(menu, original[i] == "" ? 0x800 : 0, i + 1, original[i]), "add row");
            string[] Read() => Enumerable.Range(0, GetMenuItemCount(menu)).Select(i => Caption(menu, i)).ToArray();
            using (var move = NativePopupEditor.MoveCommand(menu, 5, 1, "TRAE", "Code", true))
                Check(move != null && Read().SequenceEqual(["Open", "Code", "TRAE", "", "Other", "", "Properties"]),
                    "insert after an anchor followed by a divider");
            using (var move = NativePopupEditor.MoveCommand(menu, 1, 5, "Code", "TRAE", false))
                Check(move != null && Read().SequenceEqual(["Open", "", "Other", "", "Code", "TRAE", "Properties"]),
                    "insert before an anchor preceded by a divider");
            using (var move = NativePopupEditor.MoveCommand(menu, 3, 1, "Other", "Code", false))
                Check(move != null && Read().SequenceEqual(["Open", "Other", "Code", "", "TRAE", "Properties"]),
                    "remove an emptied section without separating the pair");
            Check(Read().SequenceEqual(original), "restore all dividers after each move");
        }
        finally { DestroyMenu(menu); }
    }

    private static void CommandGuards()
    {
        nint menu = CreatePopupMenu(), child = CreatePopupMenu();
        try
        {
            Check(AppendMenuW(menu, 0, 1, "Open") && AppendMenuW(menu, 0, 2, "Edit") &&
                AppendMenuW(menu, 0x800, 0, "") && AppendMenuW(menu, 16, child, "Group") &&
                AppendMenuW(menu, 3, 3, "Disabled") && AppendMenuW(menu, 8, 4, "Checked") &&
                AppendMenuW(menu, 0, 0, "No ID"), "command guard setup");
            bool Reject(int from, int to, string caption, string anchor) =>
                NativePopupEditor.MoveCommand(menu, from, to, caption, anchor, from < to) == null;
            Check(Reject(-1, 1, "Open", "Edit") && Reject(0, 7, "Open", "Edit") &&
                Reject(0, 0, "Open", "Open") && Reject(0, 1, "Stale", "Edit") &&
                Reject(0, 1, "Open", "Stale") && Reject(0, 2, "Open", "") && Reject(2, 0, "", "Open") &&
                Reject(3, 1, "Group", "Edit") && Reject(4, 1, "Disabled", "Edit") &&
                Reject(5, 1, "Checked", "Edit") && Reject(6, 1, "No ID", "Edit"), "unsafe command moves");
            var style = new Style { Size = Marshal.SizeOf<Style>(), Mask = 0x10, Flags = 0x08000000 };
            Check(SetMenuInfo(menu, ref style) && Reject(0, 1, "Open", "Edit"), "positional dispatch");
            style.Flags = 0;
            Check(SetMenuInfo(menu, ref style), "restore ID dispatch");
            var image = new Item { Size = Marshal.SizeOf<Item>(), Mask = 0x80, Bitmap = -1 /* HBMMENU_CALLBACK */ };
            Check(SetMenuItemInfoW(menu, 0, true, ref image) && Reject(0, 1, "Open", "Edit"), "callback bitmap");
            image.Bitmap = 0;
            Check(SetMenuItemInfoW(menu, 0, true, ref image), "clear callback bitmap");
            using (var valid = NativePopupEditor.MoveCommand(menu, 0, 1, "Open", "Edit", true))
                Check(valid != null, "ordinary ID dispatch");
            Check(Reject(0, 3, "Open", "Group"), "a submenu may not impersonate a command");
            using (var valid = NativePopupEditor.MoveCommand(menu, 0, 3, "Open", "Group", false, true))
                Check(valid != null && GetSubMenu(menu, 3) == child && GetMenuItemID(menu, 2) == 1, "submenu anchor");
            Check(AppendMenuW(menu, 0, 7, "&Open\tCtrl+O") &&
                Reject(0, 1, "Open", "Edit") && Reject(1, 0, "Edit", "Open"), "duplicate localized captions");
            Check(AppendMenuW(menu, 0, 2, "Different") && Reject(1, 3, "Edit", "Group"),
                "duplicate command ID");
            Check(GetMenuItemCount(menu) == 9 && GetMenuItemID(menu, 0) == 1 && GetMenuItemID(menu, 1) == 2 &&
                GetSubMenu(menu, 3) == child, "rejected moves do not change the owner menu");
            Check(AppendMenuW(menu, 0, 8, "First") && AppendMenuW(menu, 0, 9, "Second"), "unique commands");
            var state = new Item { Size = Marshal.SizeOf<Item>(), Mask = 1, State = 0x80 /* MFS_HILITE */ };
            Check(SetMenuItemInfoW(menu, 3, true, ref state) && Reject(9, 10, "First", "Second"),
                "never move under a highlighted row");
        }
        finally { DestroyMenu(menu); }
    }

    private static void CommandLifetime()
    {
        nint menu = CreatePopupMenu();
        try
        {
            Check(AppendMenuW(menu, 0, 101, "A") && AppendMenuW(menu, 0x800, 0, "") &&
                AppendMenuW(menu, 0, 102, "B") && AppendMenuW(menu, 0, 103, "C"), "command lifecycle setup");
            using (var move = NativePopupEditor.MoveCommand(menu, 0, 3, "A", "C", true))
                Check(move != null && Caption(menu, 0) == "B" && Caption(menu, 1) == "C" &&
                    GetMenuItemCount(menu) == 3 && GetMenuItemID(menu, 2) == 101,
                    "move an isolated command beside its anchor");
            Check(Caption(menu, 0) == "A" && (GetMenuState(menu, 1, 0x400) & 0x800) != 0, "restore divider");
            var changed = NativePopupEditor.MoveCommand(menu, 3, 2, "C", "B", false);
            var replacement = new Item { Size = Marshal.SizeOf<Item>(), Mask = 2, Id = 104 };
            Check(changed != null && SetMenuItemInfoW(menu, 3, true, ref replacement), "owner replaces the anchor");
            changed!.Dispose();
            changed.Dispose();
            Check(GetMenuItemID(menu, 2) == 103 && GetMenuItemID(menu, 3) == 104,
                "never undo into a same-sized replacement menu");
            using var closing = NativePopupEditor.MoveCommand(menu, 2, 3, "C", "B", true);
            Check(closing != null && DestroyMenu(menu), "owner closes menu before undo");
            menu = 0;
        }
        finally { if (menu != 0) DestroyMenu(menu); }
    }

    private static void MoveIsolatedSubmenu()
    {
        nint menu = CreatePopupMenu(), cloud = CreatePopupMenu();
        try
        {
            Check(AppendMenuW(menu, 0, 17, "Rename") && AppendMenuW(menu, 0x800, 0, "") &&
                AppendMenuW(menu, 16, cloud, "Cloud") && AppendMenuW(menu, 0x800, 0, "") &&
                AppendMenuW(menu, 0, 18, "Upload") && AppendMenuW(menu, 0x800, 0, "") &&
                AppendMenuW(menu, 0, 19, "Properties"), "isolated submenu setup");
            using (var change = NativePopupEditor.Apply(menu, 2, 6, "Drive", "", transient: true))
            {
                Check(change != null && Caption(menu, 2) == "Upload" && Caption(menu, 4) == "Properties" &&
                    GetSubMenu(menu, 6) == cloud && (GetMenuState(menu, 5, 0x400) & 0x800) != 0,
                    "no adjacent dividers when the last command already has a divider");
            }
            Check(GetSubMenu(menu, 2) == cloud && Caption(menu, 4) == "Upload" &&
                Caption(menu, 6) == "Properties", "restore isolated provider");
        }
        finally { DestroyMenu(menu); }
    }

    private static void LiveGroups()
    {
        nint menu = CreatePopupMenu(), desk = CreatePopupMenu(), zip = CreatePopupMenu();
        try
        {
            Check(AppendMenuW(menu, 16, desk, "Desktop") && AppendMenuW(menu, 0x800, 0, "") &&
                AppendMenuW(menu, 0, 201, "A") && AppendMenuW(menu, 0, 202, "B") &&
                AppendMenuW(menu, 16, zip, "Zip"), "transient setup");
            using (var one = NativePopupEditor.Apply(menu, 0, 3, "Assistant", "Tools", transient: true))
            {
                Check(one != null && Caption(menu, 0) == "A" && Caption(menu, 1) == "B" &&
                    (GetMenuState(menu, 2, 0x400) & 0x800) != 0 &&
                    GetSubMenu(GetSubMenu(menu, 3), 0) == desk, "carry leading separator");
                using var two = NativePopupEditor.Apply(menu, 4, 0, "Archives", "", transient: true);
                Check(two != null && GetSubMenu(menu, 0) == zip && Caption(menu, 4) == "Tools",
                    "multiple providers in one popup");
            }
            Check(GetSubMenu(menu, 0) == desk && GetSubMenu(menu, 4) == zip &&
                GetMenuItemID(menu, 2) == 201 && GetMenuItemID(menu, 3) == 202, "reverse restoration");
        }
        finally { DestroyMenu(menu); }
    }

    private static void Rotation(bool reverse, bool grouped)
    {
        nint menu = CreatePopupMenu(), source = CreatePopupMenu(), other = CreatePopupMenu();
        int from = reverse ? 5 : 0;
        int to = 5 - from;
        try
        {
            Check(AppendMenuW(source, 0, 110, "Child") && AppendMenuW(other, 0, 120, "Other"), "children");
            Check(AppendMenuW(menu, 16, reverse ? other : source, reverse ? "Peer" : "Provider\tCtrl+K") &&
                AppendMenuW(menu, 0x800, 0, "") && AppendMenuW(menu, 8, 112, "Checked") &&
                AppendMenuW(menu, 3, 113, "Disabled") && AppendMenuW(menu, 0x100, 114, null) &&
                AppendMenuW(menu, 16, reverse ? source : other, reverse ? "Provider\tCtrl+K" : "Peer"), "root");

            var edit = NativePopupEditor.Apply(menu, from, to, "A & B", grouped ? "Tools" : "",
                "Provider\tCtrl+K", source);
            Check(edit != null && GetMenuItemCount(menu) == 6, "bounded rotation");
            var parent = grouped ? GetSubMenu(menu, to) : menu;
            int pos = grouped ? 0 : to;
            Check(!grouped || Caption(menu, to) == "Tools" && GetMenuItemCount(parent) == 1, "group");
            Check(Caption(parent, pos) == "A && B\tCtrl+K" && GetSubMenu(parent, pos) == source &&
                GetMenuItemID(source, 0) == 110, "provider handle and command IDs");
            Check(GetSubMenu(menu, reverse ? 2 : 3) == other &&
                GetMenuItemID(menu, reverse ? 3 : 0) == 112 &&
                GetMenuItemID(menu, reverse ? 5 : 2) == 113, "peers");
            Check((GetMenuState(menu, 1, 0x400) & 0x800) != 0 &&
                (GetMenuState(menu, 4, 0x400) & 0x100) != 0 &&
                (GetMenuState(menu, 112, 0) & 8) != 0 && (GetMenuState(menu, 113, 0) & 3) != 0,
                "preserve separator, owner draw, checked and disabled state");
            edit!.Dispose();
            edit.Dispose();
            Check(GetMenuItemCount(menu) == 6 && GetSubMenu(menu, from) == source &&
                Caption(menu, from) == "Provider\tCtrl+K" && GetSubMenu(menu, to) == other &&
                GetMenuItemID(menu, 2) == 112 && GetMenuItemID(menu, 3) == 113 &&
                (!grouped || !IsMenu(parent)) && IsMenu(source) && IsMenu(other), "restore exact handles");
        }
        finally { DestroyMenu(menu); }
    }

    private static void GuardAndLifetime()
    {
        nint menu = CreatePopupMenu(), child = CreatePopupMenu();
        try
        {
            Check(AppendMenuW(menu, 16, child, "Root") && AppendMenuW(menu, 0, 100, "Other") &&
                AppendMenuW(menu, 0x800, 0, ""), "setup");
            Check(NativePopupEditor.Apply(menu, 0, 1, "ABC", "", "Stale", child) == null &&
                NativePopupEditor.Apply(menu, 0, 1, "ABC", "", "Root", menu) == null &&
                NativePopupEditor.Apply(menu, 0, 1, "\r", "") == null &&
                NativePopupEditor.Apply(menu, 1, 0, "ABC", "") == null &&
                NativePopupEditor.Apply(menu, 0, 2, "ABC", "") == null &&
                NativePopupEditor.Apply(menu, 0, 3, "ABC", "") == null &&
                NativePopupEditor.Apply(menu, 0, -1, "ABC", "") == null, "reject stale or invalid edits");
            using (var label = NativePopupEditor.Apply(menu, 0, 0, "新名称", ""))
                Check(label != null && Caption(menu, 0) == "新名称" && GetSubMenu(menu, 0) == child, "rename");
            Check(Caption(menu, 0) == "Root", "rename rolled back");
            var reused = NativePopupEditor.Apply(menu, 0, 0, "Child", "Tools");
            nint priorGroup = GetSubMenu(menu, 0);
            Check(reused != null && AppendMenuW(menu, 0, 101, "Added by owner"), "owner extended popup");
            reused!.Dispose();
            Check(GetMenuItemCount(menu) == 4 && GetMenuItemID(menu, 3) == 101 && !IsMenu(priorGroup) &&
                GetSubMenu(menu, 0) == child && Caption(menu, 0) == "Root", "unwrap without replacing owner additions");
            using var group = NativePopupEditor.Apply(menu, 0, 0, "", "Tools");
            nint wrapper = GetSubMenu(menu, 0);
            Check(group != null && GetSubMenu(wrapper, 0) == child, "wrap only");
            DestroyMenu(menu);
            menu = 0;
            group!.Dispose();
            Check(!IsMenu(wrapper) && !IsMenu(child), "owner can destroy the tree first");
        }
        finally { if (menu != 0) DestroyMenu(menu); }
    }

    private static string Caption(nint menu, int index)
    {
        var label = new StringBuilder(128);
        GetMenuStringW(menu, index, label, label.Capacity, 0x400);
        return label.ToString();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Native popup: " + message);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public int Size, Mask, Type, State, Id;
        public nint Submenu, Checked, Unchecked, Data, Text;
        public int Length;
        public nint Bitmap;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Style
    {
        public int Size, Mask, Flags, MaxHeight;
        public nint Background;
        public int HelpId;
        public nint Data;
    }
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetMenuItemInfoW(nint menu, int index, bool byPosition, ref Item item);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool SetMenuItemInfoW(nint menu, int index, bool byPosition, ref Item item);
    [DllImport("user32.dll")] private static extern bool SetMenuInfo(nint menu, ref Style style);
    [DllImport("gdi32.dll")] private static extern nint CreateBitmap(int width, int height, uint planes, uint bits, nint pixels);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint bitmap);

    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] private static extern bool IsMenu(nint menu);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll")] private static extern int GetMenuItemID(nint menu, int index);
    [DllImport("user32.dll")] private static extern int GetMenuState(nint menu, int id, int flags);
    [DllImport("user32.dll")] private static extern nint GetSubMenu(nint menu, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool AppendMenuW(nint menu, int flags, nint id, string? caption);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetMenuStringW(nint menu, int index, StringBuilder buffer, int max, int flags);
}
