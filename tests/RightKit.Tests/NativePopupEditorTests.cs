using System.Runtime.InteropServices;
using System.Text;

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
