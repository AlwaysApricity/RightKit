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
        var buttons = Stack(!compact);
        buttons.Children.Add(Btn("PortableExport", () => TransferLayout(false), "\uE74E"));
        buttons.Children.Add(Btn("PortableImport", () => TransferLayout(true), "\uE8E5"));
        return Card(SettingRow("\uE8B7", T("PortableTitle"), T("PortableHint"), buttons), compact ? 16 : 23);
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
            var dialog = new ContentDialog
            {
                XamlRoot = Root.XamlRoot, Title = T("PortableImport"), Content = PortablePreview(backup),
                PrimaryButtonText = T("Review"), CloseButtonText = T("Cancel"), DefaultButton = ContentDialogButton.Close
            };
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
        var panel = Stack();
        panel.Children.Add(Text(T("PortableWarn"), 14, true, wrap: true));
        var style = backup.Style;
        var look = style.Look switch
        {
            MenuLook.Windows11 => T("LookWindows11"), MenuLook.Classic => T("LookClassic"), _ => T("LookCustom")
        };
        var theme = style.Theme switch { 1 => T("Light"), 2 => T("Dark"), _ => T("FollowTheme") };
        panel.Children.Add(Text($"{look} · {theme} · #{Palette[style.Color]} · {T("Radius")} {style.Radius} px · " +
            $"{T("Gap")} {style.Gap} px · {T("Transparency")} {style.Transparency}%", 14, false, Muted, true));
        if (backup.Items.Count == 0) panel.Children.Add(Text(T("PortableEmpty"), 14, true, wrap: true));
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
            var detail = Text(line.ToString(), wrap: true);
            detail.TextTrimming = TextTrimming.None;
            detail.IsTextSelectionEnabled = true;
            panel.Children.Add(Rule());
            panel.Children.Add(detail);
        }
        var scroll = Scroll(panel);
        scroll.MaxHeight = 420;
        return scroll;
    }
}
