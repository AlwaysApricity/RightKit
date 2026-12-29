using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RightKit.Core;
using Windows.UI.ViewManagement;
using static Microsoft.UI.Xaml.HorizontalAlignment;

namespace RightKit;

public sealed partial class MainWindow
{
    private static readonly MenuLook[] Looks = [MenuLook.Windows11, MenuLook.Classic, MenuLook.LiquidGlass,
        MenuLook.Minimal, MenuLook.Aurora, MenuLook.Custom];

    private string LookLabel(MenuLook look) => T($"Look{look}");

    private string StyleSummary(Appearance style)
    {
        var theme = style.Theme switch { 1 => T("Light"), 2 => T("Dark"), _ => T("FollowTheme") };
        var title = $"{LookLabel(style.ActiveLook)}  ·  {theme}";
        if (style.ActiveLook != MenuLook.Custom) return title;
        var s = style.Sanitized();
        string State(bool value) => T(value ? "Enabled" : "Disabled");
        var radius = s.RowRadius < 0 ? T("AutoRadius") : $"{s.RowRadius} px";
        var color = s.AccentHex == "" ? Palette[s.Color] : s.AccentHex;
        var tint = s.TintHex == "" ? "" : $"  ·  {T("MenuTint")} #{s.TintHex}";
        var icons = s.ShowIcons ? $"{s.IconSize} px" : T("Disabled");
        var height = s.MaxHeight == 0 ? T("AutoHeight") : $"{s.MaxHeight} px";
        return string.Join(Environment.NewLine, title,
            $"{T("Accent")} #{color}{tint}  ·  {T("GlassEffect")} {State(s.Glass)}  ·  {T("Transparency")} {s.Transparency}%",
            $"{T("MenuWidth")} {s.Width} px  ·  {T("MenuMaxHeight")} {height}  ·  {T("MenuRowSpacing")} {s.RowSpacing} px",
            $"{T("Radius")} {s.Radius} px  ·  {T("MenuRowRadius")} {radius}",
            $"{T("Gap")} {s.Gap} px  ·  {T("MenuPadding")} {s.Padding} px  ·  {T("MenuBorder")} {s.BorderWidth} px",
            $"{T("MenuFontSize")} {s.FontSize} px  ·  {T("MenuBold")} {State(s.Bold)}  ·  {T("MenuIcons")} {icons}  ·  {T("MenuDividers")} {State(s.ShowDividers)}");
    }

    private void AppearancePage()
    {
        if (prefs.Provider != MenuProvider.Layout) { NativePage(); return; }
        int revision = generation;
        var style = editor.Current.Layout.Style.Sanitized();
        bool dark = style.Theme == 2 || (style.Theme == 0 && Application.Current.RequestedTheme == ApplicationTheme.Dark);
        var grid = new Grid { RowSpacing = 16, ColumnSpacing = 16 };
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(narrow ? 332 : compact ? 364 : 394) });

        var links = Stack(true);
        var tryLook = Btn("TryLook", () => PopupWindow.TryLook(style, lang), "\uE768");
        ToolTipService.SetToolTip(tryLook, T("TryLookHint"));
        AutomationProperties.SetHelpText(tryLook, T("TryLookHint"));
        links.Children.Add(tryLook);
        links.Children.Add(Btn("Settings", () => Navigate("Settings"), "\uE713", small: true));
        var intro = Row(Text(T("StyleHint"), 14, false, Muted, true), links);
        Grid.SetColumnSpan(intro, 2);
        grid.Children.Add(intro);

        var preview = new Grid { CornerRadius = PanelCorners };
        preview.Children.Add(new Landscape { Night = dark });
        var sample = new Border { Margin = new(12, 16, 12, 56), VerticalAlignment = VerticalAlignment.Center,
            Translation = new(0, 0, 22), Shadow = new ThemeShadow() };
        preview.Children.Add(sample);
        var captionText = Text("", 13, false, Brush("F5FEFF"));
        var captionBox = PreviewCaption(captionText);
        captionBox.Margin = new(16);
        preview.Children.Add(captionBox);
        Grid.SetRow(preview, 1);
        grid.Children.Add(preview);
        Action<double>? fit = null;
        preview.SizeChanged += (_, _) => fit?.Invoke(preview.ActualHeight);
        void Preview(Appearance value)
        {
            if (generation != revision) return;
            var frame = StyleSample(value, dark, out var caption, out fit);
            sample.Child = frame;
            sample.MaxWidth = frame.MaxWidth;
            sample.CornerRadius = frame.CornerRadius;
            captionText.Text = caption;
            fit(preview.ActualHeight);
        }
        Preview(style);

        var options = Stack(spacing: compact ? 12 : 16);
        void Heading(string key)
        {
            var heading = Text(T(key), 16, true, wrap: true);
            AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            options.Children.Add(heading);
        }
        void Section(string key)
        {
            options.Children.Add(Rule());
            Heading(key);
        }
        void Change(Appearance value)
        {
            if (revision == generation && value != editor.Current.Layout.Style)
                CommitEdit(() => editor.SetStyle(value));
        }
        Heading("MenuLook");
        options.Children.Add(LookOptions(style, dark, look => Change(style with { Look = look })));
        options.Children.Add(ThemeButtons(style, theme => Change(style with { Theme = theme })));
        if (style.ActiveLook != MenuLook.Custom)
        {
            options.Children.Add(Text(T(style.ActiveLook is MenuLook.LiquidGlass or MenuLook.Aurora
                ? "GlassHint" : "LookHint"), 13, false, Muted, true));
            var customize = Btn("CustomizeLook", () => CustomizePreset(style), "\uE790", true);
            customize.HorizontalAlignment = HorizontalAlignment.Stretch;
            customize.Content = new TextBlock { Text = T("CustomizeLook"), TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center, FontSize = 14 };
            ToolTipService.SetToolTip(customize, T("CustomizeHint"));
            options.Children.Add(customize);
        }
        else
        {
            void Switch(string key, bool value, Action<bool> update)
            {
                var toggle = new ToggleSwitch { IsOn = value, MinWidth = 0, OnContent = "", OffContent = "" };
                AutomationProperties.SetName(toggle, T(key));
                AutomationProperties.SetAutomationId(toggle, "Appearance." + key);
                toggle.Toggled += (_, _) => update(toggle.IsOn);
                options.Children.Add(Row(Text(T(key), wrap: true), toggle));
            }
            // While dragging, only repaint the sample. Finish one undo step on
            // release without rebuilding the sliders or moving keyboard focus.
            bool queued = false;
            void SliderRow(string key, int min, int max, int value, Action<int> update)
            {
                string Format(int v) => v == -1 ? T("AutoRadius") :
                    key == "MenuMaxHeight" && v == min ? T("AutoHeight") :
                    v.ToString(lang.Culture) + (key == "Transparency" ? "%" : " px");
                var slider = new Slider { Minimum = min, Maximum = max, StepFrequency = 1, Value = value,
                    IsThumbToolTipEnabled = key is not ("MenuMaxHeight" or "MenuRowRadius") };
                AutomationProperties.SetName(slider, T(key));
                AutomationProperties.SetAutomationId(slider, "Appearance." + key);
                var current = Text(Format(value), 14, true, Teal);
                var block = Stack(spacing: 0);
                block.Children.Add(Row(Text(T(key), wrap: true), current));
                block.Children.Add(slider);
                options.Children.Add(block);
                slider.ValueChanged += (_, args) =>
                {
                    if (generation != revision) return;
                    update((int)args.NewValue);
                    current.Text = Format((int)args.NewValue);
                    if (queued) return;
                    queued = true;
                    DispatcherQueue.TryEnqueue(() => { queued = false; Preview(style); });
                };
                void Finish()
                {
                    if (generation != revision || style == editor.Current.Layout.Style) return;
                    Notice.IsOpen = false;
                    if (!Attempt(() => editor.SetStyle(style))) { Navigate(screen); return; }
                    if (prefs.Instant && !editor.RequiresReview) ApplyChanges();
                    Footer();
                }
                slider.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => Finish()), true);
                slider.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, _) => Finish()), true);
                slider.AddHandler(UIElement.KeyUpEvent, new KeyEventHandler((_, _) => Finish()), true);
                slider.LostFocus += (_, _) => Finish();
            }

            Section("StyleGeometry");
            SliderRow("MenuWidth", 240, 520, style.Width, v => style = style with { Width = v });
            // One stop below the smallest fixed height selects automatic sizing.
            const int auto = 159;
            SliderRow("MenuMaxHeight", auto, 1200, style.MaxHeight == 0 ? auto : style.MaxHeight,
                v => style = style with { MaxHeight = v == auto ? 0 : v });
            SliderRow("MenuRowSpacing", 0, 16, style.RowSpacing, v => style = style with { RowSpacing = v });
            SliderRow("Gap", 0, 24, style.Gap, v => style = style with { Gap = v });
            SliderRow("MenuPadding", 4, 18, style.Padding, v => style = style with { Padding = v });
            SliderRow("Radius", 0, 32, style.Radius, v => style = style with { Radius = v });
            SliderRow("MenuRowRadius", -1, 20, style.RowRadius, v => style = style with { RowRadius = v });
            SliderRow("MenuBorder", 0, 3, style.BorderWidth, v => style = style with { BorderWidth = v });

            Section("StyleColors");
            var skin = new MenuSkin(style, dark);
            options.Children.Add(ColorRow("Accent", skin.Accent, () => PickStyleColor(style, false, dark, Preview)));
            options.Children.Add(PaletteButtons(style, index => Change(style with { Color = index, AccentHex = "" })));
            options.Children.Add(ColorRow("MenuTint", style.TintHex == "" ? skin.Fill : style.TintHex,
                () => PickStyleColor(style, true, dark, Preview),
                style.TintHex == "" ? null : () => Change(style with { TintHex = "" })));
            Switch("GlassEffect", style.Glass, value => Change(style with { Glass = value }));
            if (style.Glass) options.Children.Add(Text(T("GlassHint"), 13, false, Muted, true));
            SliderRow("Transparency", 0, 60, style.Transparency, v => style = style with { Transparency = v });

            Section("StyleContent");
            SliderRow("MenuFontSize", 12, 22, style.FontSize, v => style = style with { FontSize = v });
            Switch("MenuBold", style.Bold, value => Change(style with { Bold = value }));
            Switch("MenuIcons", style.ShowIcons, value => Change(style with { ShowIcons = value }));
            if (style.ShowIcons) SliderRow("MenuIconSize", 14, 28, style.IconSize, v => style = style with { IconSize = v });
            Switch("MenuDividers", style.ShowDividers, value => Change(style with { ShowDividers = value }));
            options.Children.Add(Btn("Reset", () => Change(new()), "\uE72C"));
        }

        Section("StyleSource");
        options.Children.Add(ProviderPicker());
        options.Children.Add(Text(ProviderHint(), 13, false, Muted, true));
        var inherit = new ToggleSwitch { Header = T("InheritNative"), IsOn = editor.Current.Layout.InheritNative,
            OnContent = T("Enabled"), OffContent = T("Disabled") };
        inherit.Toggled += (_, _) =>
        {
            if (revision != generation) return;
            snapshot = null;
            branchPreviews.Clear();
            trail.Clear();
            CommitEdit(() => editor.SetInheritNative(inherit.IsOn));
        };
        options.Children.Add(inherit);
        options.Children.Add(Text(T("NativeHint"), 13, false, Muted, true));
        var panel = ScrollCard(OptionsScroll(options), narrow ? 16 : 20);
        Grid.SetRow(panel, 1);
        Grid.SetColumn(panel, 1);
        grid.Children.Add(panel);
        Body.Children.Add(grid);
        Footer();
    }

    private async void CustomizePreset(Appearance style)
    {
        if (busy) return;
        var custom = MenuSkin.Customize(style);
        // Switching tiles never touches the custom values. Replacing an
        // existing design is a distinct action, including in instant mode.
        var previous = style with { Look = MenuLook.Custom };
        if (previous != new Appearance(Theme: style.Theme) && previous != custom)
        {
            busy = true;
            try
            {
                var dialog = CreateDialog(T("CustomizeLook"), T("Apply"), DialogText(T("CustomizeHint")));
                if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            }
            catch (Exception ex) { Fail(ex); return; }
            finally { busy = false; }
        }
        CommitEdit(() => editor.SetStyle(custom));
    }

    private Grid LookOptions(Appearance style, bool dark, Action<MenuLook> choose)
    {
        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        for (int i = 0; i < 2; i++) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        foreach (var look in Looks)
        {
            bool chosen = look == style.ActiveLook;
            var skin = new MenuSkin(style with { Look = look }, dark);
            var content = new Grid { RowSpacing = 6 };
            content.RowDefinitions.Add(new() { Height = new(46) });
            content.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var lines = Stack(spacing: look == MenuLook.Classic ? 2 : 4);
            bool dense = look is MenuLook.Classic or MenuLook.Minimal;
            for (int i = 0; i < (dense ? 4 : 3); i++)
            {
                var line = Stack(true, 4);
                if (skin.ShowIcons)
                    line.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new(2),
                        Background = Brush(skin.Native ? skin.Foreground : skin.Accent, 211) });
                line.Children.Add(new Border { Width = i == 1 ? 21 : i == 2 ? 27 : 31, Height = 2,
                    CornerRadius = new(1), Background = Brush(skin.Foreground, 164) });
                lines.Children.Add(new Border { Child = line, Height = dense ? 7 : 8, Padding = new(4, 0, 4, 0),
                    CornerRadius = new(Math.Min(4, skin.RowRadius / 2)), Background = i == 1 ? skin.Highlight(true) : null });
            }
            var tile = new Border { Child = lines, Width = dense ? 56 : 61, Height = 44, Padding = new(5, 4, 5, 4),
                CornerRadius = new(Math.Min(14, skin.Radius * .55)), BorderThickness = new(1),
                BorderBrush = Brush(skin.Stroke), Background = Brush(skin.Fill), HorizontalAlignment = Center };
            if (skin.Glass)
            {
                var tint = MenuSkin.Customize(style with { Look = look }).TintHex;
                var sheen = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(.96, 1) };
                sheen.GradientStops.Add(new() { Offset = 0, Color = Rgb(tint == "" ? "83CAE9" : tint, 210) });
                sheen.GradientStops.Add(new() { Offset = .52, Color = Rgb(skin.Fill) });
                sheen.GradientStops.Add(new() { Offset = 1, Color = Rgb(skin.Accent, 178) });
                tile.Background = sheen;
            }
            content.Children.Add(tile);
            var label = Text(LookLabel(look), 12, chosen, chosen ? Teal : Ink, true);
            label.HorizontalAlignment = Center;
            label.TextAlignment = TextAlignment.Center;
            Grid.SetRow(label, 1);
            content.Children.Add(label);
            var button = new RightKitButton
            {
                Content = content, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new(2, 8, 2, 8), CornerRadius = PanelCorners, BorderThickness = new(2),
                Background = chosen ? AccentTint : Themed("F4F7F9", "2D2D2D"),
                BorderBrush = chosen ? Teal : Brush("000000", 0)
            };
            AutomationProperties.SetName(button, LookLabel(look));
            AutomationProperties.SetAutomationId(button, "Appearance.Look." + look);
            OptionFeedback(button, chosen);
            button.Click += (_, _) => { if (!chosen) choose(look); };
            Grid.SetColumn(button, grid.Children.Count % 3);
            Grid.SetRow(button, grid.Children.Count / 3);
            grid.Children.Add(button);
        }
        return grid;
    }

    private Border ThemeButtons(Appearance style, Action<int> choose)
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
                if (!selectedTheme) choose(index);
            };
            Grid.SetColumn(option, i);
            themes.Children.Add(option);
        }
        AutomationProperties.SetName(themes, T("Theme"));
        return SegmentBar(themes);
    }

    private Grid ColorRow(string key, string hex, Action click, Action? reset = null)
    {
        var content = Stack(true, 8);
        content.Children.Add(new Border { Width = 18, Height = 18, Background = Brush(hex),
            BorderBrush = Hairline, BorderThickness = new(1), CornerRadius = ControlCorners });
        content.Children.Add(Text("#" + hex.ToUpperInvariant(), 13));
        var button = new RightKitButton { Content = content, CornerRadius = ControlCorners, Padding = new(10, 5, 10, 5) };
        Describe(button, $"{T("PickColor")} · {T(key)} #{hex}");
        AutomationProperties.SetAutomationId(button, "Appearance." + key);
        button.Click += (_, _) => Attempt(click);
        var actions = Stack(true, 4);
        if (reset != null) actions.Children.Add(Btn("DefaultTint", reset, "\uE72C", small: true));
        actions.Children.Add(button);
        return Row(Text(T(key), wrap: true), actions);
    }

    private Grid PaletteButtons(Appearance style, Action<int> choose)
    {
        var colors = new Grid();
        for (int i = 0; i < Palette.Length; i++)
        {
            var index = i;
            bool active = style.AccentHex == "" && style.Color == i;
            colors.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            var swatch = new Border
            {
                Width = 28, Height = 28, CornerRadius = new(14), Background = Brush(Palette[i]),
                Child = active ? Icon("\uE73E", 15, Brush("FFFFFF")) : null
            };
            var button = new RightKitButton
            {
                HorizontalAlignment = Center, Content = swatch, Padding = new(3), CornerRadius = new(20),
                BorderThickness = new(2), BorderBrush = Brush(Palette[i], active ? (byte)255 : (byte)0),
                Background = CardFill
            };
            Describe(button, $"{T("Accent")} #{Palette[i]}");
            OptionFeedback(button, active);
            button.Click += (_, _) => { if (!active) choose(index); };
            Grid.SetColumn(button, i);
            colors.Children.Add(button);
        }
        return colors;
    }

    private async void PickStyleColor(Appearance style, bool tint, bool dark, Action<Appearance> preview)
    {
        if (busy) return;
        busy = true;
        try
        {
            var skin = new MenuSkin(style, dark);
            string original = tint ? style.TintHex == "" ? skin.Fill : style.TintHex : skin.Accent;
            var picker = new ColorPicker
            {
                Color = Rgb(original), IsAlphaEnabled = false, IsHexInputVisible = true,
                IsMoreButtonVisible = false, IsColorChannelTextInputVisible = true, HorizontalAlignment = Center
            };
            var name = T(tint ? "MenuTint" : "Accent");
            AutomationProperties.SetName(picker, name);
            Appearance Selected()
            {
                var color = picker.Color;
                var hex = $"{color.R:X2}{color.G:X2}{color.B:X2}";
                if (hex.Equals(original, StringComparison.OrdinalIgnoreCase)) return style;
                return tint ? style with { TintHex = hex } : style with { AccentHex = hex };
            }
            picker.ColorChanged += (_, _) => preview(Selected());
            var dialog = CreateDialog(name, T("Save"), picker);
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && Selected() != style)
                CommitEdit(() => editor.SetStyle(Selected()));
        }
        catch (Exception error) { Fail(error); }
        finally { busy = false; preview(style); }
    }

    private Border StyleSample(Appearance style, bool dark, out string caption,
        out Action<double> fitExample)
    {
        bool highContrast = new AccessibilitySettings().HighContrast;
        var skin = new MenuSkin(style, dark);
        var list = Stack(spacing: skin.RowSpacing);
        var rowContainers = new List<Border>();
        fitExample = _ => { };
        // Scroll the rows inside the frame, as in the editor and popup, so
        // small windows retain the rounded bottom border and scroll cue.
        var scroll = Scroll(list);
        MenuSkin.ReserveScrollBar(scroll);
        var frame = new Border { Child = scroll, MinWidth = 0, MaxWidth = skin.MaxWidth, MaxHeight = skin.MaxHeight,
            HorizontalAlignment = Center };
        skin.ApplyFrame(frame, true, highContrast, preview: true);
        void Add(string label, FrameworkElement symbol, bool group = false, bool focus = false)
        {
            var row = skin.Row(label, symbol, group);
            if (!highContrast)
                foreach (var child in row.Children.OfType<Control>()) child.Foreground = skin.TextBrush();
            foreach (var child in row.Children.OfType<TextBlock>())
                if (!highContrast) child.Foreground = skin.TextBrush();
            var tile = new Border { Child = row, MinHeight = skin.RowHeight, CornerRadius = new(skin.RowRadius),
                Padding = new(skin.RowInset, 2, skin.RowInset, 2) };
            if (focus && !highContrast) tile.Background = skin.Highlight();
            rowContainers.Add(tile);
            list.Children.Add(tile);
        }
        void Divider()
        {
            if (skin.ShowDividers) list.Children.Add(skin.Separator(frame.BorderBrush));
        }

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
                var available = height - 72 - 2 * (skin.Padding + skin.BorderWidth);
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
        skin.FitEndRows(list);
        list.Measure(new Windows.Foundation.Size(skin.MaxWidth - 2 * (skin.Padding + skin.BorderWidth), double.PositiveInfinity));
        frame.MaxWidth = Math.Clamp(list.DesiredSize.Width + 2 * (skin.Padding + skin.BorderWidth), skin.MinWidth, skin.MaxWidth);
        frame.HorizontalAlignment = HorizontalAlignment.Stretch;
        return frame;
    }
}
