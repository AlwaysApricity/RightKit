using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace RightKit;

public sealed partial class MainWindow
{
    private string SceneLabel(Scene target, string type) =>
        target is Scene.Extension or Scene.OpenWith && type.Length != 0
            ? $"{T(target.ToString())} {type}" : T(target.ToString());

    // The toolbar always shows the committed scope. Unconfirmed text can
    // never appear next to commands that would still edit the previous type.
    private Button TypeSelector(bool searchOnly)
    {
        var button = Btn("LocateTarget", () => PickTarget(searchOnly));
        var type = searchOnly ? navigation.ShellExtension : extension;
        button.Width = narrow ? 94 : 118;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Content = Row(Text(type, 14, true, Teal), Icon("\uE70D", 12, Muted));
        Describe(button, $"{T("LocateTarget")} · {type}  (Ctrl+O)");
        return button;
    }

    private void TargetDragOver(object sender, DragEventArgs e)
    {
        if (busy || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = T("TargetDrop");
        e.Handled = true;
    }

    private async void TargetDrop(object sender, DragEventArgs e)
    {
        if (busy || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.Handled = true;
        int page = generation;
        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            if (!closing && page == generation && items.Count != 0)
                PickTarget(false, items.Select(item => item.Path).ToArray());
        }
        catch (Exception ex) { Fail(ex); }
        finally { deferral.Complete(); }
    }

    private async void PickTarget(bool searchOnly = false, string[]? dropped = null)
    {
        if (busy || closing) return;
        busy = true;
        int revision = 0;
        try
        {
            // Hidden compound-suffix rules only affect the independent menu.
            // Native location lookup follows Windows' final file extension.
            var layout = prefs.MenuEnabled ? editor.Current.Layout : new RightKit.Core.Layout();
            var panel = Stack();
            var input = new TextBox
            {
                Header = T("TargetInput"), PlaceholderText = ".pdf", MaxLength = 32769,
                Text = dropped?.FirstOrDefault() ?? (searchOnly ? navigation.ShellExtension :
                    scene is Scene.Extension or Scene.OpenWith ? extension : "")
            };
            if (dropped is not { Length: > 1 })
            {
                panel.Children.Add(DialogText(T("TargetHint"), color: Muted));
                panel.Children.Add(input);
                var browse = Stack(true);
                browse.Children.Add(Btn("TargetFile", () => Browse(false), "\uE8A5"));
                if (!searchOnly) browse.Children.Add(Btn("TargetFolder", () => Browse(true), "\uE8B7"));
                panel.Children.Add(browse);
            }
            else panel.Children.Add(DialogText($"{dropped[0]}  (+{dropped.Length - 1})", color: Muted));

            MenuTarget? resolved = null;
            var hint = DialogText("", color: Muted);
            // Reserve the two-line localized hint and one location field so
            // resolving metadata never moves the input under the pointer.
            hint.MinHeight = 40;
            var scope = Combo([], -1, ShowHint);
            scope.Header = T("TargetScope");
            var onlyChoice = DialogText("", true, Teal);
            if (!searchOnly)
            {
                var location = new Grid { MinHeight = 62 };
                location.Children.Add(scope);
                location.Children.Add(onlyChoice);
                panel.Children.Add(location);
            }
            panel.Children.Add(hint);
            var dialog = CreateDialog(T("LocateTarget"), T(searchOnly ? "Reload" : "TargetOpen"), panel,
                defaultButton: ContentDialogButton.Primary);

            void ShowHint(int index)
            {
                if (resolved == null || index < 0 || index >= resolved.Scenes.Length) return;
                hint.Text = searchOnly ? $"{T("FindType")} · {resolved.ShellExtension}" : resolved.Scenes[index] switch
                {
                    Scene.OpenWith => T("OpenWithWarning"),
                    Scene.Extension => T("TargetShared"),
                    _ => ""
                };
            }

            async void Browse(bool folder)
            {
                try
                {
                    var handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
                    string? path;
                    if (folder)
                    {
                        var picker = new FolderPicker();
                        WinRT.Interop.InitializeWithWindow.Initialize(picker, handle);
                        picker.FileTypeFilter.Add("*");
                        path = (await picker.PickSingleFolderAsync())?.Path;
                    }
                    else
                    {
                        var picker = new FileOpenPicker();
                        WinRT.Interop.InitializeWithWindow.Initialize(picker, handle);
                        picker.FileTypeFilter.Add("*");
                        path = (await picker.PickSingleFileAsync())?.Path;
                    }
                    if (path != null) input.Text = path;
                }
                catch (Exception ex) { Fail(ex); }
            }

            async void ValidateTarget()
            {
                int request = ++revision;
                var value = input.Text;
                resolved = null;
                dialog.IsPrimaryButtonEnabled = scope.IsEnabled = false;
                scope.Visibility = Visibility.Visible;
                onlyChoice.Visibility = Visibility.Collapsed;
                scope.ItemsSource = Array.Empty<string>();
                hint.Text = "";
                if (string.IsNullOrWhiteSpace(value) && dropped == null) return;
                try
                {
                    MenuTarget? target;
                    if (dropped is not { Length: > 1 } && ClassicMenus.FileType(value).Length > 0)
                        target = MenuTarget.Resolve(value, layout);
                    else
                    {
                        hint.Text = T("Working");
                        await Task.Delay(120);
                        if (revision != request) return;
                        target = await Task.Run(() => dropped is { Length: > 1 }
                            ? MenuTarget.FromPaths(dropped, layout) : MenuTarget.Resolve(value, layout));
                        if (revision != request) return;
                    }
                    if (target == null || searchOnly && target.Extension.Length == 0)
                    {
                        hint.Text = T(dropped is { Length: > 1 } ? "TargetSelectionInvalid" :
                            target == null ? "TargetInvalid" : "TargetTypeOnly");
                        return;
                    }
                    resolved = target;
                    scope.ItemsSource = target.Scenes.Select(s => SceneLabel(s, navigation.TypeFor(s, target))).ToArray();
                    scope.SelectedIndex = !searchOnly && scene == Scene.OpenWith
                        ? Math.Max(0, Array.IndexOf(target.Scenes, Scene.OpenWith)) : 0;
                    ShowHint(scope.SelectedIndex);
                    scope.IsEnabled = target.Scenes.Length > 1;
                    if (!scope.IsEnabled)
                    {
                        scope.Visibility = Visibility.Collapsed;
                        onlyChoice.Text = $"{T("TargetScope")} · {T(target.Scenes[0].ToString())}";
                        onlyChoice.Visibility = Visibility.Visible;
                    }
                    dialog.IsPrimaryButtonEnabled = true;
                }
                catch (Exception ex)
                {
                    if (request != revision) return;
                    resolved = null;
                    hint.Text = T("Error");
                    App.Log(ex);
                }
            }

            input.TextChanged += (_, _) => ValidateTarget();
            dialog.Opened += (_, _) =>
            {
                if (dropped is not { Length: > 1 }) { input.Focus(FocusState.Programmatic); input.SelectAll(); }
            };
            ValidateTarget();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || resolved == null || scope.SelectedIndex < 0)
                return;
            navigation.SetType(resolved.Extension, resolved.ShellExtension);
            ResetSelection();
            Notice.IsOpen = false;
            if (searchOnly)
            {
                findSelection = null;
                Navigate("FindMenus");
                return;
            }
            navigation.Open(resolved.Scenes[scope.SelectedIndex]);
            var path = input.Text.Trim().Trim('"');
            if (scene == Scene.Drive)
            {
                driveRoot = path.Replace('/', '\\').ToUpperInvariant();
                capturedMenus.Remove(scene);
                selectionSample = null;
            }
            if (FileScene || scene is Scene.Folder or Scene.Background)
            {
                inventoryScenes.Remove(scene);
                selectionSample = null;
            }
            if (FileScene || scene is Scene.Folder or Scene.Background || prefs.MenuEnabled)
                SetExample(scene, dropped is { Length: > 1 } ? dropped :
                    Path.IsPathFullyQualified(path) ? [path.Replace('/', '\\')] : []);
            navigation.RememberOffset(ReadScope, 0);
            Navigate("Editor");
        }
        catch (Exception ex) { Fail(ex); }
        finally { revision++; busy = false; }
    }
}
