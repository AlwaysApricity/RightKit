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

    private void AppearancePage()
    {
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
        options.Children.Add(Text(T("Style"), 21, true));
        options.Children.Add(Text(T("Theme"), 14, false, Muted));
        options.Children.Add(ThemeButtons(style));
        options.Children.Add(Text(T("Accent"), 14, false, Muted));
        options.Children.Add(PaletteButtons(style));

        void Preview()
        {
            menu.CornerRadius = new(Math.Clamp(style.Radius, 0, 32));
            if (!new AccessibilitySettings().HighContrast)
                menu.Background.Opacity = 1 - Math.Clamp(style.Transparency, 0, 60) / 100d;
            foreach (var row in menuRows)
            {
                row.MinHeight = 34 + Math.Clamp(style.Gap, 0, 24);
                row.CornerRadius = new(Math.Clamp(style.Radius / 2.0, 0, 8));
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
        SliderRow("Radius", 32, style.Radius, v => style = style with { Radius = v });
        SliderRow("Gap", 24, style.Gap, v => style = style with { Gap = v });
        SliderRow("Transparency", 60, style.Transparency, v => style = style with { Transparency = v });
        Preview();
        options.Children.Add(Rule());
        options.Children.Add(Btn("Reset", () => CommitEdit(() => editor.SetStyle(new())), "\uE72C"));
        var panel = Card(Scroll(options), narrow ? 16 : 22);
        Grid.SetRow(panel, 1);
        Grid.SetColumn(panel, 1);
        grid.Children.Add(panel);
        Body.Children.Add(grid);
        Footer();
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
        var accent = Palette[Math.Clamp(style.Color, 0, Palette.Length - 1)];
        var foreground = dark ? "F4F7FB" : Ink;
        var list = Stack(spacing: 0);
        var rowContainers = new List<Border>();
        rowsInSample = rowContainers;
        var frame = new Border
        {
            Background = Brush(dark ? "172437" : "FBFDFE"),
            BorderBrush = Brush(dark ? "8092A7" : "C1CDD2"), BorderThickness = new(1), Padding = new(7),
            MaxWidth = 342, Child = list, RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light
        };
        if (highContrast)
        {
            var ui = new UISettings();
            frame.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(ui.GetColorValue(UIColorType.Background));
            frame.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(ui.GetColorValue(UIColorType.Foreground));
        }
        void Add(string label, FrameworkElement symbol, bool group = false, bool focus = false)
        {
            var row = new Grid { ColumnSpacing = 11 };
            row.ColumnDefinitions.Add(new() { Width = new(22) });
            row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new() { Width = new(16) });
            var text = Text(label, 15, focus, foreground);
            Grid.SetColumn(text, 1);
            row.Children.Add(symbol);
            row.Children.Add(text);
            if (group)
            {
                var chevron = Icon("\uE76C", 13, foreground);
                Grid.SetColumn(chevron, 2);
                row.Children.Add(chevron);
            }
            var tile = new Border { Child = row, Padding = new(10, 4, 10, 4) };
            if (focus && !highContrast) tile.Background = Brush(accent, dark ? (byte)110 : (byte)41);
            rowContainers.Add(tile);
            list.Children.Add(tile);
        }
        void Divider() => list.Children.Add(new Border
        {
            Background = frame.BorderBrush, Height = 1, Margin = new(9, 6, 9, 6)
        });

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
                Add(item.Name, ShellIcon.Create(item), item.Kind == EntryKind.Group, rowContainers.Count == 0);
            }
        }
        else
        {
            caption = T("SampleMenu");
            Add(T("Open"), Icon("\uE8B7", 17, foreground));
            Add(T("OpenTerminal"), Icon("\uE756", 17, foreground));
            Divider();
            Add(T("DevTools"), Icon("\uE8B7", 18, "E4A11A"), true, true);
            Add(T("CopyAddress"), Icon("\uE71B", 17, foreground));
            Add(T("SendTo"), Icon("\uE724", 17, foreground), true);
        }
        Divider();
        Add(T("OpenEditor"), Icon("\uE713", 17, foreground));
        return frame;
    }
}
