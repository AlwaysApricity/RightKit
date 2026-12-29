using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;
using Windows.Storage.Pickers;

namespace RightKit;

public sealed partial class MainWindow
{
    private FrameworkElement PortablePanel()
    {
        // Two icon buttons have 50 DIPs each for padding, glyph, border and gap.
        var buttonWidth = LabelWidth(T("PortableExport")) + LabelWidth(T("PortableImport")) + 2 * 50 + 8;
        var buttons = Stack(!narrow || buttonWidth <= SettingsPickerWidth);
        buttons.Children.Add(Btn("PortableExport", () => TransferLayout(false), "\uE74E"));
        buttons.Children.Add(Btn("PortableImport", () => TransferLayout(true), "\uE8E5"));
        if (buttons.Orientation == Orientation.Vertical)
        {
            buttons.Width = SettingsPickerWidth;
            foreach (Button button in buttons.Children) button.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        return SettingRow("\uE8B7", T("PortableTitle"), T("PortableHint"), buttons);
    }

    private async void TransferLayout(bool import)
    {
        if (busy) return;
        Notice.IsOpen = false;
        busy = true;
        try
        {
            var draft = editor.Current;
            var handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
            if (!import)
            {
                var bytes = await Task.Run(() => PortableLayout.Export(draft.Layout));
                var save = new FileSavePicker { SuggestedFileName = "RightKit-menu" };
                WinRT.Interop.InitializeWithWindow.Initialize(save, handle);
                save.FileTypeChoices.Add("JSON", new List<string> { ".json" });
                var output = await save.PickSaveFileAsync();
                if (output == null) return;
                var path = Path.GetFullPath(output.Path);
                if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWith(App.DataPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await File.WriteAllBytesAsync(temp, bytes);
                    File.Move(temp, path, overwrite: true);
                }
                finally { File.Delete(temp); }
                Alert(T("PortableSaved"));
                return;
            }

            var open = new FileOpenPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(open, handle);
            open.FileTypeFilter.Add(".json");
            var file = await open.PickSingleFileAsync();
            if (file == null) return;
            var backup = await Task.Run(() => PortableLayout.Read(file.Path));
            if (!ReferenceEquals(editor.Current, draft) || closing) return;
            var dialog = CreateDialog(T("PortableImport"), T("Review"), PortablePreview(backup),
                defaultButton: ContentDialogButton.Close);
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || !ReferenceEquals(editor.Current, draft)) return;
            editor.ImportPortable(backup);
            ResetSelection();
            Navigate("Review");
        }
        catch (Exception) { Alert(T("PortableInvalid"), true); }
        finally { busy = false; }
    }

    // Render plain text only. Icons and executable metadata are not loaded for preview.
    private FrameworkElement PortablePreview(PortableLayout backup)
    {
        var panel = Stack(spacing: 12);
        panel.Children.Add(DialogText(T("PortableWarn")));
        var style = backup.Style;
        var look = style.Look switch
        {
            MenuLook.Windows11 => T("LookWindows11"), MenuLook.Classic => T("LookClassic"), _ => T("LookCustom")
        };
        var theme = style.Theme switch { 1 => T("Light"), 2 => T("Dark"), _ => T("FollowTheme") };
        panel.Children.Add(DialogText($"{look} · {theme} · #{Palette[style.Color]} · {T("Radius")} {style.Radius} px · " +
            $"{T("Gap")} {style.Gap} px · {T("Transparency")} {style.Transparency}%", color: Muted));
        panel.Children.Add(DialogText($"{T("InheritNative")} · {T(backup.InheritNative ? "Enabled" : "Disabled")}"));
        panel.Children.Add(DialogText($"{T("NativeOverrides")} · {backup.NativeRules.Count}   {T("NativeOrder")} · {backup.NativeOrder.Count}"));
        if (backup.Items.Count == 0 && backup.NativeRules.Count == 0 && backup.NativeOrder.Count == 0)
            panel.Children.Add(DialogText(T("PortableEmpty"), true));
        foreach (var rule in backup.NativeRules)
            panel.Children.Add(DialogText($"{SceneLabel(rule.Scope.Scene, rule.Scope.Extension)} · {rule.Name}" +
                (rule.Hidden ? $" ({T("Hidden")})" : "")));
        var groups = backup.Items.Where(x => x.Kind == EntryKind.Group).ToDictionary(x => x.Id, x => x.Name);
        foreach (var item in backup.Items)
        {
            var line = new StringBuilder(T(item.Scene.ToString()) + " " + item.Extension);
            if (item.ParentId.Length > 0) line.Append(" / " + groups[item.ParentId]);
            line.Append($" · {T(item.Kind.ToString())} · {item.Name}");
            if (item.Hidden) line.Append($" ({T("Hidden")})");
            if (item.Program.Length > 0) line.Append($"\n{T("Program")}  {item.Program}");
            if (item.Arguments.Length > 0) line.Append($"\n{T("Arguments")}  {item.Arguments}");
            if (item.WorkingDirectory.Length > 0) line.Append($"\n{T("PortableFolder")}  {item.WorkingDirectory}");
            if (item.Icon.Length > 0) line.Append($"\n{T("Icon")}  {item.Icon}");
            var detail = DialogText(line.ToString());
            detail.IsTextSelectionEnabled = true;
            panel.Children.Add(Rule());
            panel.Children.Add(detail);
        }
        return panel;
    }
}
