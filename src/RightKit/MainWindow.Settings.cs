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
    private void Settings()
    {
        var stack = Stack(spacing: 12);
        var resident = Stack(spacing: compact ? 5 : 9);
        stack.Children.Add(Text(T("Resident"), 19, true));
        ToggleSwitch Toggle(string label, bool on, Action<bool> handler)
        {
            var control = new ToggleSwitch
            {
                IsOn = on, OnContent = T("Enabled"), OffContent = T("Disabled"),
                MinWidth = 119
            };
            AutomationProperties.SetName(control, T(label));
            control.Toggled += (_, _) =>
            {
                Notice.IsOpen = false;
                Attempt(() => handler(control.IsOn));
                Navigate("Settings");
            };
            return control;
        }

        resident.Children.Add(SettingRow("\uE962", T("DefaultDirect"), T("DefaultDirectHint"),
            Toggle("DefaultDirect", prefs.DefaultDirect, SetDefaultDirect)));
        resident.Children.Add(Rule());
        var state = LoginStatus.Conflict;
        bool readable = Attempt(() => state = login.Status);
        var loginHint = !readable ? T("LoginError") : state switch
        {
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
        loginSwitch.IsEnabled = readable && state is not (LoginStatus.Conflict or LoginStatus.Disabled);
        loginControls.Children.Add(loginSwitch);
        resident.Children.Add(SettingRow("\uE7E8", T("Login"), loginHint, loginControls));
        resident.Children.Add(Rule());
        var trayControls = Stack(true, 12);
        if (prefs.MinimizeToTray)
            trayControls.Children.Add(Btn("TrayExit", () => ExitManager(), "\uE7E8"));
        trayControls.Children.Add(Toggle("Tray", prefs.MinimizeToTray, SetTrayMode));
        var trayHint = T("TrayHint");
        if (prefs.MinimizeToTray)
            trayHint += "\n" + T(tray?.HasShellIcon == true ? "TrayReady" : "TrayRestore");
        resident.Children.Add(SettingRow("\uE896", T("Tray"), trayHint, trayControls));
        stack.Children.Add(Card(resident, compact ? 15 : 20));
        stack.Children.Add(PortablePanel());

        var title = Text(T("Compatibility"), 19, true);
        title.Margin = new(0, 7, 0, 0);
        stack.Children.Add(title);

        var details = Stack(spacing: compact ? 6 : 10);
        var status = Stack(true, 9);
        status.Children.Add(Icon("\uE73E", 15, Teal));
        status.Children.Add(Text(T(direct == null ? "Keep" : "DirectOn"), 14, true, Teal));
        details.Children.Add(SettingRow("\uE790", T("Mode"), T(direct == null ? "Coexist" : "Bypass"), new Border
        {
            Background = Brush("E1F3EF"), Padding = new(13, 9, 13, 9), CornerRadius = new(7),
            VerticalAlignment = VerticalAlignment.Center, Child = status
        }));
        details.Children.Add(Rule());
        details.Children.Add(SettingRow("\uE962", T("Direct"), T("DirectHint"),
            Btn(direct == null ? "StartDirect" : "StopDirect", SwitchDirect, "\uE7E8", direct == null)));
        details.Children.Add(Rule());
        details.Children.Add(SettingRow("\uE8FD", T("MenuProvider"), ProviderHint(), ProviderPicker()));
        if (ExplorerSource && direct != null) details.Children.Add(ObservationLabel());
        details.Children.Add(Rule());
        var installed = tools.Count == 0 ? T("NoTools") :
            string.Join("   ·   ", tools.Select(tool => $"{tool.Name}  {tool.Version}".TrimEnd()));
        details.Children.Add(SettingRow("\uE770", installed, tools.Count == 0 ? "" : T("Detected"),
            Btn("Refresh", Detect, "\uE72C")));

        // This is an optional verb, not a replacement for the shell's popup.
        var enabled = editor.Current.Layout.Launcher.Length != 0;
        var changed = editor.Current.Layout.Launcher != editor.Applied.Launcher;
        var launcherName = $"{T("ClassicShortcut")}   ·   {T(enabled ? "Enabled" : "Disabled")}";
        if (changed) launcherName += $"   ·   {T("ChangeList")}";
        var registration = Btn(enabled ? "DisableLauncher" : "EnableLauncher",
            () => CommitEdit(() => editor.SetLauncher(enabled ? "" : Environment.ProcessPath!)),
            enabled ? "\uE738" : "\uE710");
        details.Children.Add(new Border
        {
            Background = Brush("EBF5F4"), CornerRadius = new(8), Padding = new(15),
            Child = SettingRow("\uE946", launcherName, T("LauncherHint"), registration)
        });
        stack.Children.Add(Card(details, compact ? 16 : 23));

        var language = Text(T("Language"), 19, true);
        language.Margin = new(0, compact ? 2 : 16, 0, 0);
        stack.Children.Add(language);
        var choices = Combo([T("Follow"), "简体中文", "繁體中文", "English"],
            Array.IndexOf(Language.Tags, prefs.Language) + 1, index =>
            {
                var chosen = index == 0 ? "" : Language.Tags[index - 1];
                if (chosen == prefs.Language) return;
                var previous = prefs.Language;
                prefs.Language = chosen;
                if (!Attempt(prefs.Save)) prefs.Language = previous;
                lang = new(prefs.Language);
                UpdateTray();
                Navigate("Settings");
            });
        choices.Width = narrow ? 208 : 259;
        AutomationProperties.SetName(choices, T("Language"));
        stack.Children.Add(Card(SettingRow("\uE774", T("Language"), T("LanguageHint"), choices), compact ? 16 : 23));
        Body.Children.Add(Scroll(stack));
        Footer();
    }

    private static Grid SettingRow(string glyph, string title, string hint, FrameworkElement control)
    {
        var description = Stack(spacing: 6);
        description.Children.Add(Text(title, 16, true, wrap: true));
        if (hint.Length != 0) description.Children.Add(Text(hint, 14, false, Muted, true));
        var left = new Grid { ColumnSpacing = 14, VerticalAlignment = VerticalAlignment.Center };
        left.ColumnDefinitions.Add(new() { Width = new(28) });
        left.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        left.Children.Add(Icon(glyph, 21, Teal));
        Grid.SetColumn(description, 1);
        left.Children.Add(description);
        control.VerticalAlignment = VerticalAlignment.Center;
        return Row(left, control);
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
            caption += "   ·   " + string.Format(T("NativeDimensions"), measure.Width,
                measure.Height, measure.Dpi, Math.Round(measure.Dpi * 100d / 96));
        observationLabel.Text = caption;
        observationLabel.Foreground = Brush(needsManualExpand || followsClassic ? "945400" : Teal);
        if (observationAdvice != null)
            observationAdvice.Text = T(needsManualExpand ? "NativeManualExpand" :
                followsClassic ? "NativeFollowsClassic" : "NativeTestHint");
    }

    private void NativePage()
    {
        var options = Stack(spacing: 12);
        options.Children.Add(Text(T("MenuProvider"), 16, true));
        options.Children.Add(ProviderPicker());
        options.Children.Add(Text(ProviderHint(), 14, false, Muted, true));
        options.Children.Add(Rule());
        options.Children.Add(SettingRow("\uE962", T("Direct"), T("DirectHint"),
            Btn(direct == null ? "StartDirect" : "StopDirect", SwitchDirect, "\uE7E8", direct == null)));
        var stack = Stack(spacing: 16);
        stack.Children.Add(Card(options));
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
        Body.Children.Add(Scroll(stack));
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
        combo.HorizontalAlignment = HorizontalAlignment.Stretch;
        combo.MinWidth = narrow ? 190 : 220;
        AutomationProperties.SetName(combo, T("MenuProvider"));
        return combo;
    }

    private void AppearancePage()
    {
        if (prefs.Provider != MenuProvider.Layout) { NativePage(); return; }
        var style = editor.Current.Layout.Style;
        var dark = style.Theme == 2 || (style.Theme == 0 && Application.Current.RequestedTheme == ApplicationTheme.Dark);
        var grid = new Grid { RowSpacing = 15, ColumnSpacing = 18 };
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(narrow ? 322 : 372) });
        var intro = Row(Text(T("StyleHint"), 15, false, Muted, true),
            Btn("Settings", () => Navigate("Settings"), "\uE713"));
        Grid.SetColumnSpan(intro, 2);
        grid.Children.Add(intro);

        var preview = new Grid { CornerRadius = new(13) };
        preview.Children.Add(new Landscape { Night = dark });
        var menu = StyleSample(style, dark, out var menuRows, out var caption);
        var sample = Scroll(menu);
        sample.Margin = new(12, 15, 12, 56);
        menu.VerticalAlignment = VerticalAlignment.Center;
        menu.Shadow = new Microsoft.UI.Xaml.Media.ThemeShadow();
        menu.Translation = new(0, 0, 22);
        sample.VerticalContentAlignment = VerticalAlignment.Center;
        preview.Children.Add(sample);
        preview.Children.Add(new Border
        {
            Background = Brush("173846", 202), CornerRadius = new(7), Padding = new(13, 7, 13, 7),
            Margin = new(17), HorizontalAlignment = Left, VerticalAlignment = VerticalAlignment.Bottom,
            Child = Text(caption, 13, false, "FFFFFF")
        });
        Grid.SetRow(preview, 1);
        grid.Children.Add(preview);

        var options = Stack(spacing: compact ? 11 : 17);
        options.Children.Add(Text(T("MenuProvider"), 16, true));
        options.Children.Add(ProviderPicker());
        options.Children.Add(Text(ProviderHint(), 13, false, Muted, true));
        options.Children.Add(Rule());
        options.Children.Add(Text(T("MenuLook"), 18, true));
        options.Children.Add(LookOptions(style, dark));
        options.Children.Add(Text(T("Theme"), 14, false, Muted));
        options.Children.Add(ThemeButtons(style));
        if (style.ActiveLook == MenuLook.Custom)
        {
            options.Children.Add(Text(T("Accent"), 14, false, Muted));
            options.Children.Add(PaletteButtons(style));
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
        }

        void SliderRow(string key, int max, int value, Action<int> update)
        {
            var unit = key == "Transparency" ? "%" : " px";
            var slider = new Slider { Minimum = 0, Maximum = max, StepFrequency = 1, Value = Math.Clamp(value, 0, max) };
            AutomationProperties.SetName(slider, T(key));
            var current = Text($"{slider.Value}{unit}", 15, true, Teal);
            var block = Stack(spacing: 1);
            block.Children.Add(Row(Text(T(key), 15), current));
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
        var panel = Card(Scroll(options), narrow ? 16 : 22);
        Grid.SetRow(panel, 1);
        Grid.SetColumn(panel, 1);
        grid.Children.Add(panel);
        Body.Children.Add(grid);
        Footer();
    }

    private Grid LookOptions(Appearance style, bool dark)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        (MenuLook Look, string Key)[] choices = [(MenuLook.Windows11, "LookWindows11"),
            (MenuLook.Classic, "LookClassic"), (MenuLook.Custom, "LookCustom")];
        foreach (var (look, key) in choices)
        {
            bool chosen = look == style.ActiveLook;
            var skin = new MenuSkin(style with { Look = look }, dark);
            var content = Stack(spacing: 6);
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
            var button = new Button
            {
                Content = content, HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new(1, 8, 1, 7), CornerRadius = new(8), BorderThickness = new(chosen ? 2 : 1),
                Background = Brush(chosen ? "EBF8F7" : "F6F8F9"), BorderBrush = Brush(chosen ? Teal : "D4DFE3")
            };
            Describe(button, T(key));
            if (chosen) AutomationProperties.SetItemStatus(button, T("Enabled"));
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

    private Grid ThemeButtons(Appearance style)
    {
        var themes = new Grid { Background = Brush("E7EDEE"), CornerRadius = new(8), Padding = new(3) };
        string[] keys = ["FollowTheme", "Light", "Dark"];
        for (int i = 0; i < keys.Length; i++)
        {
            var index = i;
            themes.ColumnDefinitions.Add(new() { Width = new(i == 0 ? 1.65 : 1, GridUnitType.Star) });
            bool selectedTheme = style.Theme == i;
            var label = T(keys[i]);
            var option = new Button
            {
                Content = Text(label, 14, selectedTheme, selectedTheme ? Teal : Ink),
                HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new(4, 6, 4, 6), CornerRadius = new(6),
                BorderThickness = new(0), Background = Brush("FFFFFF", selectedTheme ? (byte)255 : (byte)0)
            };
            Describe(option, label);
            option.Click += (_, _) =>
            {
                if (!selectedTheme) CommitEdit(() => editor.SetStyle(style with { Theme = index }));
            };
            Grid.SetColumn(option, i);
            themes.Children.Add(option);
        }
        return themes;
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
                Child = active ? Icon("\uE73E", 15, "FFFFFF") : null
            };
            var button = new Button
            {
                HorizontalAlignment = Center, Content = swatch, Padding = new(3), CornerRadius = new(22),
                BorderThickness = new(2), BorderBrush = Brush(Palette[i], active ? (byte)255 : (byte)0),
                Background = Brush("FFFFFF")
            };
            Describe(button, $"{T("Accent")} #{Palette[i]}");
            button.Click += (_, _) =>
            {
                if (!active) CommitEdit(() => editor.SetStyle(style with { Color = index }));
            };
            Grid.SetColumn(button, i);
            colors.Children.Add(button);
        }
        return colors;
    }

    private Border StyleSample(Appearance style, bool dark, out List<Border> rowsInSample, out string caption)
    {
        var highContrast = new AccessibilitySettings().HighContrast;
        var skin = new MenuSkin(style, dark);
        var list = Stack(spacing: 0);
        var rowContainers = new List<Border>();
        rowsInSample = rowContainers;
        var frame = new Border { Child = list, MinWidth = 0, MaxWidth = skin.MaxWidth,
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

        var scope = CurrentScope with { Surface = Surface.RightKit };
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
            Add(T("Open"), Icon("\uE8B7", skin.IconSize, skin.Foreground));
            Add(T("OpenTerminal"), Icon("\uE756", skin.IconSize, skin.Foreground));
            Divider();
            Add(T("DevTools"), Icon("\uE8B7", skin.IconSize, "E4A11A"), true, true);
            Add(T("SendTo"), Icon("\uE724", skin.IconSize, skin.Foreground), true);
        }
        Divider();
        Add(T("CopyAddress"), Icon("\uE8C8", skin.IconSize, skin.Foreground));
        Add(T("OpenEditor"), Icon("\uE713", skin.IconSize, skin.Foreground));
        list.Measure(new Windows.Foundation.Size(skin.MaxWidth - 2 * (skin.Padding + 1), double.PositiveInfinity));
        frame.MaxWidth = Math.Clamp(list.DesiredSize.Width + 2 * (skin.Padding + 1), skin.MinWidth, skin.MaxWidth);
        frame.HorizontalAlignment = HorizontalAlignment.Stretch;
        return frame;
    }
}
