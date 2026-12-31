using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

namespace RightKit;

public sealed partial class MainWindow
{
    private LoginStatus? displayedLogin;

    private LoginStatus? ReadLoginStatus()
    {
        try { return login.Status; }
        catch (Exception error) { App.Log(error); return null; }
    }

    private void Settings()
    {
        var stack = Stack(spacing: 24);
        ToggleSwitch Toggle(string label, bool on, Action<bool> handler)
        {
            var control = new ToggleSwitch
            {
                IsOn = on, OnContent = T("Enabled"), OffContent = T("Disabled"),
                MinWidth = 120, VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(control, T(label));
            AutomationProperties.SetAutomationId(control, "Settings." + label);
            control.Toggled += (_, _) =>
            {
                Notice.IsOpen = false;
                Attempt(() => handler(control.IsOn));
                Navigate("Settings");
            };
            return control;
        }

        var menuSwitch = Toggle("MenuEnabled", prefs.MenuEnabled, SetMenuEnabled);
        var menu = new List<FrameworkElement>
        {
            SettingRow("\uE8FD", T("MenuEnabled"), T("MenuEnabledHint"), menuSwitch)
        };
        if (prefs.MenuEnabled)
        {
            menu.Add(ProviderRow());
            menu.Add(SettingRow("\uE962", T("DefaultDirect"), T("DefaultDirectHint"),
                Toggle("DefaultDirect", prefs.DefaultDirect, SetDefaultDirect)));
            menu.Add(SettingRow("\uE7E8", T("Direct"), T("DirectHint"),
                Btn(direct == null ? "StartDirect" : "StopDirect", SwitchDirect, "\uE7E8", direct == null)));
        }
        stack.Children.Add(SettingsGroup(T("Mode"), [.. menu]));
        var state = ReadLoginStatus();
        displayedLogin = state;
        var loginHint = state switch
        {
            null => T("LoginError"),
            LoginStatus.Moved => T("LoginMoved"),
            LoginStatus.Disabled => T("LoginDisabled"),
            LoginStatus.Conflict => T("LoginConflict"),
            _ => T("LoginHint")
        };
        var loginControls = Stack(true, 12);
        if (state == LoginStatus.Enabled)
            loginControls.Children.Add(Btn("RestartInTray", () => ExitManager(true), "\uE72C"));
        if (state is LoginStatus.Moved or LoginStatus.Disabled)
            loginControls.Children.Add(Btn("LoginRemove", () => { SetLogin(false); Navigate("Settings"); }));
        var loginSwitch = Toggle("Login", state == LoginStatus.Enabled, SetLogin);
        loginSwitch.IsEnabled = state is LoginStatus.Off or LoginStatus.Enabled or LoginStatus.Moved;
        loginControls.Children.Add(loginSwitch);
        var trayControls = Stack(true, 12);
        if (prefs.MinimizeToTray)
            trayControls.Children.Add(Btn("TrayExit", () => ExitManager(), "\uE7E8"));
        trayControls.Children.Add(Toggle("Tray", prefs.MinimizeToTray, SetTrayMode));
        var trayHint = T("TrayHint");
        if (prefs.MinimizeToTray)
            trayHint += "\n" + T(tray?.HasShellIcon == true ? "TrayReady" : "TrayRestore");
        stack.Children.Add(SettingsGroup(T("Resident"),
            SettingRow("\uE7E8", T("Login"), loginHint, loginControls),
            SettingRow("\uE896", T("Tray"), trayHint, trayControls)));
        stack.Children.Add(prefs.MenuEnabled
            ? SettingsGroup(T("PreferencesAndBackup"), ManagerThemeRow(), LanguageRow(), PortablePanel())
            : SettingsGroup(T("InterfaceSettings"), ManagerThemeRow(), LanguageRow()));

        var status = Stack(true);
        status.Children.Add(Icon("\uE73E", 14, Teal));
        status.Children.Add(Text(T(direct == null ? "Keep" : "DirectOn"), 13, true, Teal));
        var badge = new Border
        {
            Background = AccentTint, Padding = new(12, 8, 12, 8), CornerRadius = ControlCorners,
            VerticalAlignment = VerticalAlignment.Center, Child = status
        };
        var installed = tools.Count == 0 ? T("NoTools") :
            string.Join("   ·   ", tools.Select(tool =>
                $"{(tool.Name == "Coodesker" ? Coodesker.ProductName(lang) : tool.Name)}  {tool.Version}".TrimEnd()));

        var compatibility = new List<FrameworkElement>
        {
            SettingRow("\uE790", T("Mode"), T(direct == null ? "Coexist" : "Bypass"), badge),
            SettingRow("\uE770", installed, tools.Count == 0 ? "" : T("Detected"), Btn("Refresh", Detect, "\uE72C"))
        };
        if (huorong != null)
        {
            var inspect = Btn("DisabledElsewhere", () =>
            {
                InvalidateMenuViews();
                findSurface = 0;
                findQuery = "";
                findSelection = null;
                findFilter = MenuFilter.ExternalDisabled;
                Navigate("FindMenus");
            }, "\uE721");
            compatibility.Add(SettingRow("\uEA18", $"{T("HuorongManager")}  {huorong.Version}".TrimEnd(),
                T("HuorongHint"), inspect));
        }
        // A pre-existing classic shortcut is a separate, user-installed
        // registration. Keep its removal action available without adding one.
        var enabled = editor.Current.Layout.Launcher.Length != 0;
        if (prefs.MenuEnabled || enabled)
        {
            var changed = editor.Current.Layout.Launcher != editor.Applied.Launcher;
            var launcherName = $"{T("ClassicShortcut")}   ·   {T(enabled ? "Enabled" : "Disabled")}";
            if (changed) launcherName += $"   ·   {T("ChangeList")}";
            var registration = Btn(enabled ? "DisableLauncher" : "EnableLauncher",
                () => CommitEdit(() => editor.SetLauncher(enabled ? "" : Environment.ProcessPath!)),
                enabled ? "\uE738" : "\uE710");
            compatibility.Add(SettingRow("\uE946", launcherName, T("LauncherHint"), registration));
        }
        stack.Children.Add(SettingsGroup(T("Compatibility"), [.. compatibility]));

        Body.Children.Add(OptionsScroll(stack));
        Footer();
    }

    private void SetMenuEnabled(bool enable)
    {
        if (enable == prefs.MenuEnabled) return;
        if (!enable && editor.Dirty) { Alert(T("MenuDraftHint"), true); return; }
        bool previousDefault = prefs.DefaultDirect;
        prefs.MenuEnabled = enable;
        if (!enable) prefs.DefaultDirect = false;
        if (!Attempt(prefs.Save))
        {
            prefs.MenuEnabled = !enable;
            prefs.DefaultDirect = previousDefault;
            return;
        }
        if (!enable)
        {
            StopDirect();
            navigation.LeaveIndependentMenu();
            ClearSamples();
            examples.Clear();
            SetExample(scene, []);
            ResetSelection();
            if (reviewReturn == "Appearance") reviewReturn = "Settings";
        }
        UpdateTray();
    }

    private Grid LanguageRow()
    {
        var choices = Combo([T("Follow"), .. Language.Tags.Select(Language.NativeName)],
            Array.IndexOf(Language.Tags, lang.Preference) + 1, index =>
            {
                var chosen = index == 0 ? "" : Language.Tags[index - 1];
                if (chosen == prefs.Language) return;
                Notice.IsOpen = false;
                var previous = prefs.Language;
                prefs.Language = chosen;
                if (!Attempt(prefs.Save)) prefs.Language = previous;
                lang = new(prefs.Language);
                Root.Language = lang.Culture.Name;
                UpdateTray();
                Navigate("Settings");
            });
        choices.Width = SettingsPickerWidth;
        AutomationProperties.SetAutomationId(choices, "Settings.Language");
        AutomationProperties.SetName(choices, T("Language"));
        return SettingRow("\uE774", T("Language"), T("LanguageHint"), choices);
    }

    private const double SettingsPickerWidth = 264;

    private Grid ManagerThemeRow()
    {
        ManagerTheme[] themes = [ManagerTheme.System, ManagerTheme.Light, ManagerTheme.Dark];
        var picker = Combo([T("FollowTheme"), T("Light"), T("Dark")], Array.IndexOf(themes, prefs.AppTheme), index =>
        {
            if (themes[index] == prefs.AppTheme) return;
            Notice.IsOpen = false;
            var previous = prefs.AppTheme;
            prefs.AppTheme = themes[index];
            if (!Attempt(prefs.Save))
            {
                prefs.AppTheme = previous;
                Navigate("Settings");
                return;
            }
            ApplyManagerTheme();
        });
        picker.Width = SettingsPickerWidth;
        AutomationProperties.SetAutomationId(picker, "Settings.AppTheme");
        AutomationProperties.SetName(picker, T("AppTheme"));
        return SettingRow("\uE790", T("AppTheme"), T("AppThemeHint"), picker);
    }

    private Grid ProviderRow()
    {
        var picker = ProviderPicker();
        picker.Width = SettingsPickerWidth;
        return SettingRow("\uE8FD", T("MenuProvider"), ProviderHint(), picker,
            screen == "Settings" && ExplorerSource && direct != null ? ObservationLabel() : null);
    }

    private StackPanel SettingsGroup(string heading, params FrameworkElement[] rows)
    {
        var group = Stack();
        var label = Text(heading, 16, true, wrap: true);
        AutomationProperties.SetHeadingLevel(label, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        group.Children.Add(label);
        var body = Stack(spacing: 0);
        foreach (var row in rows)
        {
            if (body.Children.Count != 0)
                body.Children.Add(new Border { Height = 1, Background = Hairline, Margin = new(56, 0, 20, 0) });
            body.Children.Add(row);
        }
        group.Children.Add(Card(body, 0));
        return group;
    }

    private Grid SettingRow(string glyph, string title, string hint, FrameworkElement control,
        FrameworkElement? extra = null)
    {
        var description = Stack(spacing: 4);
        description.Children.Add(Text(title, 14, true, wrap: true));
        if (hint.Length != 0) description.Children.Add(Text(hint, 13, false, Muted, true));
        if (extra != null) description.Children.Add(extra);
        var left = new Grid { ColumnSpacing = 16, VerticalAlignment = VerticalAlignment.Center };
        left.ColumnDefinitions.Add(new() { Width = new(20) });
        left.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        left.Children.Add(Icon(glyph, 20, Teal));
        Grid.SetColumn(description, 1);
        left.Children.Add(description);
        control.VerticalAlignment = VerticalAlignment.Center;
        var row = Row(left, control);
        row.Padding = new(20, 12, 20, 12);
        row.MinHeight = 72;
        row.ColumnSpacing = 24;
        return row;
    }

    private ScrollViewer? optionsViewer;
    private double optionsOffset;

    private ScrollViewer OptionsScroll(UIElement content)
    {
        var view = Scroll(content);
        optionsViewer = view;
        if (optionsOffset > 0)
        {
            double offset = optionsOffset;
            view.Loaded += (_, _) =>
            {
                if (view == optionsViewer) view.ChangeView(null, Math.Min(offset, view.ScrollableHeight), null, true);
            };
        }
        return view;
    }

    private bool ExplorerSource => prefs.Provider is MenuProvider.Explorer or MenuProvider.ExplorerClassic;
    private TextBlock? observationLabel;
    private TextBlock? observationAdvice;

    private TextBlock ObservationLabel()
    {
        observationLabel = Text("", 15, true, Teal, true);
        AutomationProperties.SetLiveSetting(observationLabel, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        RefreshNativeStatus();
        return observationLabel;
    }

    // Updating the label in place preserves keyboard focus and scroll position.
    private void RefreshNativeStatus()
    {
        if (observationLabel == null) return;
        var measure = direct?.LastShown;
        var shown = measure?.Kind ?? ExplorerMenuKind.Unknown;
        var caption = T(direct == null ? "ProviderOff" : shown switch
        {
            ExplorerMenuKind.Classic => "NativeObservedClassic",
            ExplorerMenuKind.Modern => "NativeObservedModern",
            _ => "NativeUnconfirmed"
        });
        bool needsManualExpand = prefs.Provider == MenuProvider.ExplorerClassic && shown == ExplorerMenuKind.Modern;
        bool followsClassic = prefs.Provider == MenuProvider.Explorer && shown == ExplorerMenuKind.Classic;
        if (measure != null)
            caption += "   ·   " + string.Format(lang.Culture, T("NativeDimensions"), measure.Width,
                measure.Height, measure.Dpi, Math.Round(measure.Dpi * 100d / 96));
        observationLabel.Text = caption;
        observationLabel.Foreground = needsManualExpand || followsClassic ? Themed("945400", "FFD798") : Teal;
        if (observationAdvice != null)
            observationAdvice.Text = T(needsManualExpand ? "NativeManualExpand" :
                followsClassic ? "NativeFollowsClassic" : "NativeTestHint");
    }

    private void NativePage()
    {
        var stack = Stack(spacing: 16);
        stack.Children.Add(SettingsGroup(T("Compatibility"), ProviderRow(),
            SettingRow("\uE962", T("Direct"), T("DirectHint"),
                Btn(direct == null ? "StartDirect" : "StopDirect", SwitchDirect, "\uE7E8", direct == null))));
        if (ExplorerSource)
        {
            var test = Stack(spacing: 9);
            observationAdvice = Text("", 14, false, Muted, true);
            test.Children.Add(ObservationLabel());
            test.Children.Add(observationAdvice);
            stack.Children.Add(Card(test));
            if (tools.Any(t => t.Name == "StartAllBack"))
            {
                var sab = Stack(spacing: 8);
                sab.Children.Add(Text("StartAllBack", 16, true));
                sab.Children.Add(Text(T("SabHelp"), 14, false, Muted, true));
                var cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "StartAllBack", "StartAllBackCfg.exe");
                if (Path.IsPathFullyQualified(cfg) && File.Exists(cfg))
                    sab.Children.Add(Btn("SabOpen", () =>
                    {
                        using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(cfg)
                            { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(cfg)! });
                    }, "\uE8A7"));
                stack.Children.Add(Card(sab));
            }
        }
        stack.Children.Add(Text(T("NativeStyleHint"), 14, false, Muted, true));
        Body.Children.Add(OptionsScroll(stack));
        Footer();
    }

    private string ProviderHint()
    {
        var key = prefs.Provider switch
        {
            MenuProvider.Explorer => "ProviderExplorerHint",
            MenuProvider.ExplorerClassic => "ProviderExplorerClassicHint",
            MenuProvider.Classic => "ProviderClassicHint",
            _ => "ProviderLayoutHint"
        };
        return direct == null ? T("ProviderOff") + " " + T(key) : T(key);
    }

    private ComboBox ProviderPicker()
    {
        MenuProvider[] providers = [MenuProvider.Layout, MenuProvider.Explorer, MenuProvider.ExplorerClassic, MenuProvider.Classic];
        var combo = Combo(providers.Select(p => T($"Provider{p}")).ToArray(),
            Array.IndexOf(providers, prefs.Provider), index =>
            {
                var previous = prefs.Provider;
                if (providers[index] == previous) return;
                prefs.Provider = providers[index];
                if (!Attempt(prefs.Save)) prefs.Provider = previous;
                if (direct != null)
                {
                    activePopup?.Dismiss();
                    direct.Provider = prefs.Provider;
                    UpdateTray();
                }
                Navigate(screen);
            });
        AutomationProperties.SetName(combo, T("MenuProvider"));
        return combo;
    }
}
