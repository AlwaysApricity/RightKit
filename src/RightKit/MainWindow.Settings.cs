using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RightKit.Core;
using Windows.UI.ViewManagement;
using static Microsoft.UI.Xaml.HorizontalAlignment;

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

        var directSwitch = Toggle("DefaultDirect", prefs.DefaultDirect, SetDefaultDirect);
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
            SettingRow("\uE962", T("DefaultDirect"), T("DefaultDirectHint"), directSwitch),
            SettingRow("\uE896", T("Tray"), trayHint, trayControls)));
        stack.Children.Add(SettingsGroup(T("PreferencesAndBackup"), ManagerThemeRow(), LanguageRow(), PortablePanel()));

        var status = Stack(true);
        status.Children.Add(Icon("\uE73E", 14, Teal));
        status.Children.Add(Text(T(direct == null ? "Keep" : "DirectOn"), 13, true, Teal));
        var badge = new Border
        {
            Background = AccentTint, Padding = new(12, 8, 12, 8), CornerRadius = ControlCorners,
            VerticalAlignment = VerticalAlignment.Center, Child = status
        };
        var installed = tools.Count == 0 ? T("NoTools") :
            string.Join("   ·   ", tools.Select(tool => $"{tool.Name}  {tool.Version}".TrimEnd()));

        // This is an optional verb, not a replacement for the shell's popup.
        var enabled = editor.Current.Layout.Launcher.Length != 0;
        var changed = editor.Current.Layout.Launcher != editor.Applied.Launcher;
        var launcherName = $"{T("ClassicShortcut")}   ·   {T(enabled ? "Enabled" : "Disabled")}";
        if (changed) launcherName += $"   ·   {T("ChangeList")}";
        var registration = Btn(enabled ? "DisableLauncher" : "EnableLauncher",
            () => CommitEdit(() => editor.SetLauncher(enabled ? "" : Environment.ProcessPath!)),
            enabled ? "\uE738" : "\uE710");
        stack.Children.Add(SettingsGroup(T("Compatibility"),
            SettingRow("\uE790", T("Mode"), T(direct == null ? "Coexist" : "Bypass"), badge),
            SettingRow("\uE962", T("Direct"), T("DirectHint"),
                Btn(direct == null ? "StartDirect" : "StopDirect", SwitchDirect, "\uE7E8", direct == null)),
            ProviderRow(),
            SettingRow("\uE770", installed, tools.Count == 0 ? "" : T("Detected"), Btn("Refresh", Detect, "\uE72C")),
            SettingRow("\uE946", launcherName, T("LauncherHint"), registration)));

        Body.Children.Add(OptionsScroll(stack));
        Footer();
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

    private void AppearancePage()
    {
        if (prefs.Provider != MenuProvider.Layout) { NativePage(); return; }
        var style = editor.Current.Layout.Style;
        var dark = style.Theme == 2 || (style.Theme == 0 && Application.Current.RequestedTheme == ApplicationTheme.Dark);
        var grid = new Grid { RowSpacing = 16, ColumnSpacing = 16 };
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(narrow ? 324 : 372) });
        var intro = Row(Text(T("StyleHint"), 14, false, Muted, true),
            Btn("Settings", () => Navigate("Settings"), "\uE713"));
        Grid.SetColumnSpan(intro, 2);
        grid.Children.Add(intro);

        var preview = new Grid { CornerRadius = PanelCorners };
        preview.Children.Add(new Landscape { Night = dark });
        var menu = StyleSample(style, dark, out var menuRows, out var caption, out var fitExample);
        menu.Margin = new(12, 16, 12, 56);
        preview.SizeChanged += (_, _) => fitExample(preview.ActualHeight);
        menu.VerticalAlignment = VerticalAlignment.Center;
        menu.Shadow = new Microsoft.UI.Xaml.Media.ThemeShadow();
        menu.Translation = new(0, 0, 22);
        preview.Children.Add(menu);
        var captionBox = PreviewCaption(Text(caption, 13, false, Brush("F5FEFF")));
        captionBox.Margin = new(20, 16, 20, 16);
        preview.Children.Add(captionBox);
        Grid.SetRow(preview, 1);
        grid.Children.Add(preview);

        var options = Stack(spacing: compact ? 12 : 16);
        var provider = Stack();
        provider.Children.Add(Text(T("MenuProvider"), 16, true));
        provider.Children.Add(ProviderPicker());
        provider.Children.Add(Text(ProviderHint(), 13, false, Muted, true));
        var inherit = new ToggleSwitch { Header = T("InheritNative"), IsOn = editor.Current.Layout.InheritNative,
            OnContent = T("Enabled"), OffContent = T("Disabled") };
        var revision = generation;
        inherit.Toggled += (_, _) =>
        {
            if (revision != generation) return;
            snapshot = null;
            branchPreviews.Clear();
            trail.Clear();
            CommitEdit(() => editor.SetInheritNative(inherit.IsOn));
        };
        provider.Children.Add(inherit);
        provider.Children.Add(Text(T("NativeHint"), 13, false, Muted, true));
        options.Children.Add(provider);
        options.Children.Add(Rule());
        void Field(string title, FrameworkElement control, bool section = false)
        {
            var field = Stack();
            field.Children.Add(Text(title, section ? 16 : 14, section));
            field.Children.Add(control);
            options.Children.Add(field);
        }
        Field(T("MenuLook"), LookOptions(style, dark), true);
        Field(T("Theme"), ThemeButtons(style));
        if (style.ActiveLook == MenuLook.Custom)
        {
            Field(T("Accent"), PaletteButtons(style));
        }
        else options.Children.Add(Text(T("LookHint"), 14, false, Muted, true));

        void Preview()
        {
            var skin = new MenuSkin(style, dark);
            bool contrast = new AccessibilitySettings().HighContrast;
            skin.ApplyFrame(menu, true, contrast);
            if (!contrast && skin.Native)
                menu.Background = Brush(skin.Fill, 235); // Landscape preview has no desktop blur.
            foreach (var row in menuRows)
            {
                row.MinHeight = skin.RowHeight;
                row.CornerRadius = new(skin.RowRadius);
            }
            fitExample(preview.ActualHeight);
        }

        void SliderRow(string key, int max, int value, Action<int> update)
        {
            var unit = key == "Transparency" ? "%" : " px";
            var slider = new Slider { Minimum = 0, Maximum = max, StepFrequency = 1, Value = Math.Clamp(value, 0, max) };
            AutomationProperties.SetName(slider, T(key));
            var current = Text($"{slider.Value}{unit}", 14, true, Teal);
            var block = Stack(spacing: 0);
            block.Children.Add(Row(Text(T(key), 14), current));
            block.Children.Add(slider);
            options.Children.Add(block);
            slider.ValueChanged += (_, args) =>
            {
                update((int)args.NewValue);
                current.Text = $"{args.NewValue}{unit}";
                Preview();
            };
            // The thumb handles pointer events. Observe the routed end of an edit,
            // leaving all intermediate values local to this preview.
            var token = generation;
            void Finish()
            {
                if (generation != token || style == editor.Current.Layout.Style) return;
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (token == generation && style != editor.Current.Layout.Style)
                        CommitEdit(() => editor.SetStyle(style));
                });
            }
            slider.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => Finish()), true);
            slider.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, _) => Finish()), true);
            slider.AddHandler(UIElement.KeyUpEvent, new KeyEventHandler((_, _) => Finish()), true);
        }
        if (style.ActiveLook == MenuLook.Custom)
        {
            SliderRow("Radius", 32, style.Radius, v => style = style with { Radius = v });
            SliderRow("Gap", 24, style.Gap, v => style = style with { Gap = v });
            SliderRow("Transparency", 60, style.Transparency, v => style = style with { Transparency = v });
            options.Children.Add(Rule());
            options.Children.Add(Btn("Reset", () => CommitEdit(() => editor.SetStyle(new())), "\uE72C"));
        }
        Preview();
        var panel = ScrollCard(OptionsScroll(options), narrow ? 16 : 20);
        Grid.SetRow(panel, 1);
        Grid.SetColumn(panel, 1);
        grid.Children.Add(panel);
        Body.Children.Add(grid);
        Footer();
    }

    private Grid LookOptions(Appearance style, bool dark)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        (MenuLook Look, string Key)[] choices = [(MenuLook.Windows11, "LookWindows11"),
            (MenuLook.Classic, "LookClassic"), (MenuLook.Custom, "LookCustom")];
        foreach (var (look, key) in choices)
        {
            bool chosen = look == style.ActiveLook;
            var skin = new MenuSkin(style with { Look = look }, dark);
            var content = Stack();
            var lines = Stack(spacing: look == MenuLook.Classic ? 2 : 4);
            for (int i = 0; i < (look == MenuLook.Classic ? 4 : 3); ++i)
            {
                var line = Stack(true, 4);
                line.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new(1),
                    Background = Brush(skin.Native ? skin.Foreground : Palette[Math.Clamp(style.Color, 0, Palette.Length - 1)], 210) });
                line.Children.Add(new Border { Width = i == 1 ? 20 : 27, Height = 2, Background = Brush(skin.Foreground, 150) });
                lines.Children.Add(new Border { Child = line, Padding = new(4, 1, 4, 1),
                    CornerRadius = new(skin.RowRadius / 2), Background = i == 1 ? skin.Highlight(true) : null });
            }
            content.Children.Add(new Border { Child = lines, Width = 57, Height = 40, Padding = new(5, 4, 5, 4),
                CornerRadius = new(skin.Radius / 2), BorderThickness = new(1), BorderBrush = Brush(skin.Stroke),
                Background = Brush(skin.Fill), HorizontalAlignment = Center });
            var label = Text(T(key), 12, chosen, chosen ? Teal : Ink);
            label.HorizontalAlignment = Center;
            content.Children.Add(label);
            var button = new RightKitButton
            {
                Content = content, HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = chosen ? new(0, 7, 0, 7) : new(1, 8, 1, 8),
                CornerRadius = PanelCorners, BorderThickness = new(chosen ? 2 : 1),
                Background = chosen ? AccentTint : Themed("F6F8F9", "2D2D2D"),
                BorderBrush = chosen ? Teal : Hairline
            };
            AutomationProperties.SetName(button, T(key));
            MenuSkin.ShowFullTitleWhenTrimmed(label);
            OptionFeedback(button, chosen);
            button.Click += (_, _) =>
            {
                if (!chosen) CommitEdit(() => editor.SetStyle(style with { Look = look }));
            };
            Grid.SetColumn(button, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new() { Width = new(look == MenuLook.Classic ? 1.23 : 1, GridUnitType.Star) });
            grid.Children.Add(button);
        }
        return grid;
    }

    private Border ThemeButtons(Appearance style)
    {
        var themes = new Grid { ColumnSpacing = 4 };
        string[] keys = ["FollowTheme", "Light", "Dark"];
        for (int i = 0; i < keys.Length; i++)
        {
            var index = i;
            themes.ColumnDefinitions.Add(new() { Width = new(i == 0 ? 1.65 : 1, GridUnitType.Star) });
            bool selectedTheme = style.Theme == i;
            var label = T(keys[i]);
            var option = Segment(label, selectedTheme, 4);
            option.Click += (_, _) =>
            {
                if (!selectedTheme) CommitEdit(() => editor.SetStyle(style with { Theme = index }));
            };
            Grid.SetColumn(option, i);
            themes.Children.Add(option);
        }
        return SegmentBar(themes);
    }

    private Grid PaletteButtons(Appearance style)
    {
        var colors = new Grid();
        for (int i = 0; i < Palette.Length; i++)
        {
            var index = i;
            bool active = style.Color == i;
            colors.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            var swatch = new Border
            {
                Width = 32, Height = 32, CornerRadius = new(16), Background = Brush(Palette[i]),
                Child = active ? Icon("\uE73E", 15, Brush("FFFFFF")) : null
            };
            var button = new RightKitButton
            {
                HorizontalAlignment = Center, Content = swatch, Padding = new(3), CornerRadius = new(22),
                BorderThickness = new(2), BorderBrush = Brush(Palette[i], active ? (byte)255 : (byte)0),
                Background = CardFill
            };
            Describe(button, $"{T("Accent")} #{Palette[i]}");
            OptionFeedback(button, active);
            button.Click += (_, _) =>
            {
                if (!active) CommitEdit(() => editor.SetStyle(style with { Color = index }));
            };
            Grid.SetColumn(button, i);
            colors.Children.Add(button);
        }
        return colors;
    }

    private Border StyleSample(Appearance style, bool dark, out List<Border> rowsInSample, out string caption,
        out Action<double> fitExample)
    {
        var highContrast = new AccessibilitySettings().HighContrast;
        var skin = new MenuSkin(style, dark);
        var list = Stack(spacing: 0);
        var rowContainers = new List<Border>();
        rowsInSample = rowContainers;
        fitExample = _ => { };
        // Scroll the rows inside the frame, as in the editor and popup, so
        // small windows retain the rounded bottom border and scroll cue.
        var scroll = Scroll(list);
        MenuSkin.ReserveScrollBar(scroll);
        var frame = new Border { Child = scroll, MinWidth = 0, MaxWidth = skin.MaxWidth,
            HorizontalAlignment = Center };
        skin.ApplyFrame(frame, true, highContrast);
        void Add(string label, FrameworkElement symbol, bool group = false, bool focus = false)
        {
            var row = skin.Row(label, symbol, group);
            if (!highContrast)
                foreach (var child in row.Children.OfType<TextBlock>()) child.Foreground = skin.TextBrush();
            var tile = new Border { Child = row, Padding = new(skin.RowInset, 2, skin.RowInset, 2) };
            if (focus && !highContrast) tile.Background = skin.Highlight();
            rowContainers.Add(tile);
            list.Children.Add(tile);
        }
        void Divider() => list.Children.Add(skin.Separator(frame.BorderBrush));

        var scope = RootScope with { Surface = Surface.RightKit };
        var items = editor.Current.Layout.Entries(scope).Where(e => !e.Hidden).ToArray();
        var top = items.Where(e => e.ParentId == "" && (e.Kind != EntryKind.Group ||
            items.Any(child => child.ParentId == e.Id && child.Kind == EntryKind.Custom))).ToArray();
        if (top.Any(e => e.Kind != EntryKind.Separator))
        {
            caption = $"{T("RightKit")}   ·   {T(scene.ToString())}";
            bool divider = false;
            foreach (var item in top)
            {
                if (item.Kind == EntryKind.Separator) { divider = rowContainers.Count != 0; continue; }
                if (divider) Divider();
                divider = false;
                Add(item.Name, ShellIcon.Create(item, skin.IconSize), item.Kind == EntryKind.Group, rowContainers.Count == 0);
            }
        }
        else
        {
            caption = T("SampleMenu");
            Add(T("Open"), Icon("\uE8B7", skin.IconSize, skin.TextBrush()));
            Add(T("OpenTerminal"), Icon("\uE756", skin.IconSize, skin.TextBrush()));
            var terminal = rowContainers[^1];
            Divider();
            Add(T("DevTools"), Icon("\uE8B7", skin.IconSize, Brush("E4A11A")), true, true);
            Add(T("SendTo"), Icon("\uE724", skin.IconSize, skin.TextBrush()), true);
            var sendTo = rowContainers[^1];
            // Compact only illustrative rows. A user's own menu always shows
            // every command at its configured size, with scrolling if needed.
            fitExample = height =>
            {
                if (height <= 0) return;
                var available = height - frame.Margin.Top - frame.Margin.Bottom - 2 * (skin.Padding + 1);
                terminal.Visibility = sendTo.Visibility = Visibility.Visible;
                foreach (var optional in new[] { sendTo, terminal })
                {
                    list.Measure(new Windows.Foundation.Size(skin.MaxWidth, double.PositiveInfinity));
                    if (list.DesiredSize.Height <= available) break;
                    optional.Visibility = Visibility.Collapsed;
                }
            };
        }
        Divider();
        Add(T("CopyAddress"), Icon("\uE8C8", skin.IconSize, skin.TextBrush()));
        Add(T("OpenEditor"), Icon("\uE713", skin.IconSize, skin.TextBrush()));
        list.Measure(new Windows.Foundation.Size(skin.MaxWidth - 2 * (skin.Padding + 1), double.PositiveInfinity));
        frame.MaxWidth = Math.Clamp(list.DesiredSize.Width + 2 * (skin.Padding + 1), skin.MinWidth, skin.MaxWidth);
        frame.HorizontalAlignment = HorizontalAlignment.Stretch;
        return frame;
    }
}
