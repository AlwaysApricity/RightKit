using Microsoft.Win32;
using RightKit.Core;

namespace RightKit.Tests;

internal static class LoginTests
{
    public static void Run()
    {
        PreferencesRoundTrip();
        ManagerRouting();
        TrayCallbacks();
        NativeObservation();
        // All paths, including StartupApproved, are relative to an isolated
        // registry subtree. The test never registers an actual startup entry.
        string path = @"Software\RightKit.LoginTests." + Guid.NewGuid().ToString("N");
        using (var prior = Registry.CurrentUser.OpenSubKey(path))
            Check(prior == null, "unexpected fixture collision");
        var root = Registry.CurrentUser.CreateSubKey(path);
        try { using (root) Exercise(root); }
        finally { Registry.CurrentUser.DeleteSubKeyTree(path); }
        using var remaining = Registry.CurrentUser.OpenSubKey(path);
        Check(remaining == null, "temporary registry subtree removed");
    }

    private static void NativeObservation()
    {
        var classic = new ExplorerMenuObservation(8, 12, 21, ExplorerMenuKind.Classic, 100);
        Check(classic.MatchesClassic(8, 12, 21, 60099), "reuse the same Explorer view only");
        Check(!classic.MatchesClassic(8, 12, 21, 60100) && !classic.MatchesClassic(8, 12, 21, 99),
            "discard stale observations");
        Check(!classic.MatchesClassic(9, 12, 21, 200) && !classic.MatchesClassic(8, 13, 21, 200) &&
            !classic.MatchesClassic(8, 12, 22, 200), "do not share across windows, tabs or processes");
        Check(!(classic with { Kind = ExplorerMenuKind.Modern }).MatchesClassic(8, 12, 21, 200),
            "modern observation cannot substitute for classic");
        var classify = ExplorerMenuObservation.Classify;
        var expand = ExplorerMenuObservation.IsExpandCommand;
        Check(expand(21, 21, 50011, "expandtoclassic", true, false), "Show more options in this Explorer");
        Check(!expand(21, 22, 50011, "expandtoclassic", true, false) &&
            !expand(21, 21, 50011, "delete", true, false) && !expand(21, 21, 50011, "显示更多选项", true, false) &&
            !expand(21, 21, 50000, "expandtoclassic", true, false) &&
            !expand(21, 21, 50011, "expandtoclassic", false, false) &&
            !expand(21, 21, 50011, "expandtoclassic", true, true) &&
            !expand(21, 21, 50011, "expandtoclassic", true, null),
            "do not invoke unrelated, disabled, ambiguous or hidden commands");
        Check(classify("#32768", true, true, true, true) == ExplorerMenuKind.Classic, "classic tracking");
        Check(classify("Microsoft.UI.Content.PopupWindowSiteBridge", true, true, false, true) ==
            ExplorerMenuKind.Modern, "modern popup");
        Check(classify("#32768", true, true, false, true) == ExplorerMenuKind.Unknown &&
            classify("Xaml_WindowedPopupClass", false, true, false, true) == ExplorerMenuKind.Unknown &&
            classify("Xaml_WindowedPopupClass", true, false, false, true) == ExplorerMenuKind.Unknown &&
            classify("Xaml_WindowedPopupClass", true, true, false, false) == ExplorerMenuKind.Unknown &&
            classify("NotAMenu", true, true, true, true) == ExplorerMenuKind.Unknown, "reject unrelated popups");
    }

    private static void TrayCallbacks()
    {
        var input = new TrayInput(doubleClickTime: 500);
        const uint id = TrayInput.IconId;
        static nint Pack(uint message) => (nint)((id << 16) | message);
        Check(input.Read(true, 0, Pack(0x202), 10) == TrayInput.Command.Open, "left click opens manager");
        Check(input.Read(true, 0, Pack(0x400), 20) == TrayInput.Command.Ignore, "deduplicate selection");
        Check(input.Read(true, 0, Pack(0x203), 160) == TrayInput.Command.Ignore &&
            input.Read(true, 0, Pack(0x202), 175) == TrayInput.Command.Ignore, "double-click opens only once");
        Check(input.Read(true, 0, Pack(0x401), 200) == TrayInput.Command.Open, "keyboard selection");
        Check(input.Read(true, 0, Pack(0x7b), 205) == TrayInput.Command.Menu, "right click opens menu");
        Check(input.Read(true, id, 0x202, 400) == TrayInput.Command.Ignore, "reject wrong icon id");
        Check(input.Read(false, id, 0x202, 500) == TrayInput.Command.Open, "legacy activation");
        Check(input.Read(false, id, 0x205, 510) == TrayInput.Command.Menu, "legacy context menu");
        Check(input.Read(false, id + 1, 0x205, 520) == TrayInput.Command.Ignore, "another icon");
        Check(input.Read(false, id, 0x202, 530) == TrayInput.Command.Open &&
            input.Read(false, id, 0x202, 950) == TrayInput.Command.Ignore, "legacy double-click");
        Check(input.Read(true, 0, Pack(0x400), 1040) == TrayInput.Command.Open &&
            input.Read(true, 0, Pack(0x202), 1050) == TrayInput.Command.Ignore, "selection before release");
        Check(input.Read(true, 0, Pack(0x205), 1100) == TrayInput.Command.Ignore &&
            input.Read(true, 0, Pack(0x7b), 1101) == TrayInput.Command.Menu, "single context menu on v4");
    }

    private static void PreferencesRoundTrip()
    {
        var temp = Directory.CreateTempSubdirectory("RightKit-preferences-");
        try
        {
            var file = Path.Combine(temp.FullName, "preferences.json");
            var errors = new List<Exception>();
            Preferences Read() => Preferences.Load(temp.FullName, errors.Add);
            var prefs = Read();
            Check(!prefs.MenuEnabled && !prefs.DefaultDirect && !prefs.MinimizeToTray, "first launch preserves system behavior");
            File.WriteAllText(file, """{"DefaultDirect":true,"MinimizeToTray":true}""");
            Check(Read() is { MenuEnabled: true, DefaultDirect: true, MinimizeToTray: true },
                "upgrade keeps an explicit default takeover");
            File.WriteAllText(file, """{"MenuEnabled":false,"DefaultDirect":true,"MinimizeToTray":true}""");
            Check(Read() is { MenuEnabled: false, DefaultDirect: false, MinimizeToTray: true },
                "master switch takes priority over stale direct state");
            File.WriteAllText(file, """{"MenuEnabled":true,"DefaultDirect":false}""");
            Check(Read() is { MenuEnabled: true, DefaultDirect: false }, "showing the editor does not take over right-clicks");
            File.WriteAllText(file, """{"Language":"zh-Hant","Instant":true}""");
            prefs = Read();
            Check(!prefs.DefaultDirect && !prefs.MinimizeToTray && prefs.Instant && prefs.Language == "zh-Hant",
                "upgrade respects old settings");
            Check(prefs.Provider == MenuProvider.Layout, "upgrade keeps independent layout");
            Check(prefs.AppTheme == ManagerTheme.Light, "upgrade keeps existing light manager");
            Check(prefs.InspectorWidth == 0, "old profiles follow the responsive inspector width");
            foreach (int width in new[] { 260, 442, 640, 0, 259, 641, -1 })
            {
                prefs.InspectorWidth = width;
                prefs.Save();
                prefs = Read();
                Check(prefs.InspectorWidth == (width is >= 260 and <= 640 ? width : 0),
                    "inspector width round trip " + width);
            }
            Check((int)MenuProvider.Explorer == 1 && (int)MenuProvider.Classic == 2 &&
                (int)MenuProvider.ExplorerClassic == 3, "new source cannot reinterpret a saved provider");
            prefs.MenuEnabled = prefs.MinimizeToTray = prefs.DefaultDirect = true;
            foreach (var theme in Enum.GetValues<ManagerTheme>())
            {
                prefs.AppTheme = theme;
                prefs.Save();
                var saved = Read();
                Check(saved.AppTheme == theme && saved.DefaultDirect && saved.MinimizeToTray &&
                    saved.Instant && saved.Language == "zh-Hant" && saved.Provider == MenuProvider.Layout,
                    "manager theme saved independently " + theme);
            }
            prefs.AppTheme = ManagerTheme.Dark;
            foreach (var provider in Enum.GetValues<MenuProvider>())
            {
                prefs.Provider = provider;
                prefs.Save();
                Check(Read().Provider == provider, "remember right-click provider");
            }
            File.WriteAllText(file, """{"DefaultDirect":true,"Provider":99,"AppTheme":77}""");
            Check(Read() is { DefaultDirect: true, Provider: MenuProvider.Explorer, AppTheme: ManagerTheme.Light },
                "unsupported provider and theme use safe defaults");
            prefs.Save();
            var loaded = Read();
            Check(loaded.DefaultDirect && loaded.MinimizeToTray && loaded.Instant && loaded.Language == "zh-Hant",
                "background settings persist independently of language");
            loaded.MinimizeToTray = false;
            loaded.Save();
            Check(Read() is { DefaultDirect: true, MinimizeToTray: false } && errors.Count == 0,
                "changing tray preference does not disable the default menu");
            foreach (var tag in Language.Tags.Append(""))
            {
                loaded.Language = tag;
                loaded.Save();
                var restored = Read();
                Check(restored.Language == tag && restored.AppTheme == ManagerTheme.Dark &&
                    restored.DefaultDirect && !restored.MinimizeToTray && restored.Instant,
                    "language preference round trip " + tag);
            }
            File.WriteAllText(file, "{");
            Check(Read() is { DefaultDirect: false, MinimizeToTray: false } && errors.Count == 1,
                "malformed settings recover with system menu and visible manager");
        }
        finally { temp.Delete(true); }
    }

    private static void ManagerRouting()
    {
        string name = @"Local\RightKit.Tests." + Guid.NewGuid().ToString("N");
        using var raised = new AutoResetEvent(false);
        using (var instance = ManagerInstance.Acquire(true, name)!)
        {
            using (var map = System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(name + ".owner"))
            using (var view = map.CreateViewAccessor())
                Check(view.ReadInt32(0) == Environment.ProcessId, "publish the hidden manager PID at login");
            Check(ManagerInstance.Acquire(true, name) == null, "no second manager at login");
            instance.Listen(() => raised.Set());
            Check(!raised.WaitOne(80), "duplicate login command cannot open the manager");
            Check(ManagerInstance.Acquire(false, name) == null && raised.WaitOne(2000), "manual launch restores manager");
            Check(ManagerInstance.Acquire(false, name) == null && raised.WaitOne(2000), "repeated manual launch");
        }
        Throws<FileNotFoundException>(() => System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(name + ".owner").Dispose());
        using (var previous = new EventWaitHandle(false, EventResetMode.AutoReset, name))
            Check(ManagerInstance.Acquire(false, name) == null && previous.WaitOne(1000),
                "wake an older manager even without published ownership");
        using var fresh = ManagerInstance.Acquire(false, name);
        Check(fresh != null, "clean shutdown releases manager");
    }

    private static void Exercise(RegistryKey root)
    {
        const string app = @"D:\工具 文件夹\RightKit.exe";
        const string name = "RightKit";
        var startup = new LoginStartup(app, root);
        Check(startup.Status == LoginStatus.Off, "missing key");
        startup.SetEnabled(false);
        Check(root.SubKeyCount == 0, "disabling absent entry creates no keys");
        startup.SetEnabled(true);
        startup.SetEnabled(true);
        using var run = root.OpenSubKey(LoginStartup.Run, writable: true)!;
        object? Value() => run.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        string expected = $"\"{app}\" --startup";
        Check(run.ValueCount == 1 && run.GetValueKind(name) == RegistryValueKind.String &&
            Equals(Value(), expected) && startup.Status == LoginStatus.Enabled, "quoted Unicode path");
        Check(new LoginStartup(app.ToLowerInvariant(), root).Status == LoginStatus.Enabled, "path case");
        run.SetValue("Unrelated", "untouched");

        var moved = new LoginStartup(@"D:\RightKit 新版\RightKit.exe", root);
        Check(moved.Status == LoginStatus.Moved && Equals(Value(), expected), "move detection is read-only");
        moved.SetEnabled(true);
        Check(moved.Status == LoginStatus.Enabled && startup.Status == LoginStatus.Moved, "repair moved entry");
        startup.SetEnabled(false);
        startup.SetEnabled(false);
        Check(Value() == null && Equals(run.GetValue("Unrelated"), "untouched"), "only our entry removed");

        foreach (var other in new[] { "", "RightKit.exe --startup", "\"C:\\Other.exe\" --startup",
                     $"\"{app}\" --startup --extra", $"\"C:\\Other.exe\" \"{app}\" --startup" })
        {
            run.SetValue(name, other);
            Check(startup.Status == LoginStatus.Conflict, "foreign command");
            Throws<InvalidOperationException>(() => startup.SetEnabled(true));
            Throws<InvalidOperationException>(() => startup.SetEnabled(false));
            Check(Equals(Value(), other), "foreign command retained");
        }
        run.SetValue(name, expected, RegistryValueKind.ExpandString);
        Check(startup.Status == LoginStatus.Conflict, "expandable value");
        run.SetValue(name, 9, RegistryValueKind.DWord);
        Throws<InvalidOperationException>(() => startup.SetEnabled(false));
        Check(Equals(Value(), 9), "foreign type retained");
        run.DeleteValue(name);
        var longPath = new LoginStartup(@"C:\" + new string('a', 240) + @"\RightKit.exe", root);
        Throws<PathTooLongException>(() => longPath.SetEnabled(true));
        Check(Value() == null, "oversized command refused");

        using var approval = root.CreateSubKey(LoginStartup.Approved);
        startup.SetEnabled(true);
        approval.SetValue(name, new byte[] { 3, 0, 0, 0 });
        Check(startup.Status == LoginStatus.Disabled && Equals(Value(), expected), "external disable is observed");
        approval.SetValue(name, new byte[] { 2, 0, 0, 0 });
        Check(startup.Status == LoginStatus.Enabled && Equals(Value(), expected), "external enable is observed");
        startup.SetEnabled(false);
        foreach (byte state in new byte[] { 2, 3, 6, 7, 8, 9 })
        {
            byte[] original = new byte[12];
            original[0] = state;
            approval.SetValue(name, original);
            startup.SetEnabled(true);
            startup.SetEnabled(true);
            Check(startup.Status == (state is 3 or 7 or 9 ? LoginStatus.Disabled : LoginStatus.Enabled),
                "respect Windows startup preference");
            startup.SetEnabled(false);
            Check(startup.Status == LoginStatus.Off && approval.GetValue(name) is byte[] after &&
                original.SequenceEqual(after), "Windows startup preference preserved");
        }
    }

    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception("Login test: " + description);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
}
