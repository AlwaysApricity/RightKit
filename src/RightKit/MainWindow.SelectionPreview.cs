using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

namespace RightKit;

public sealed partial class MainWindow
{
    private bool DriveEditor => scene == Scene.Drive && surface == Surface.Classic;
    private string driveRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "";
    private bool FileEditor => FileScene && !ShadowMenu;
    private bool FolderEditor => surface == Surface.Classic && scene is Scene.Folder or Scene.Desktop or Scene.Background;
    private bool SampleEditor => FileEditor || FolderEditor;
    // Viewing registrations for one location should not switch the other
    // locations to a list of handlers when the user changes pages.
    private readonly HashSet<Scene> inventoryScenes = [];
    private bool InventoryOnly => inventoryScenes.Contains(scene);
    private bool PreviewEnabled => DriveEditor && driveRoot != "" || SampleEditor && !InventoryOnly;
    private string PreviewHint => T(DriveEditor ? "DriveScopeHint" : FolderEditor ? "FolderScopeHint" : "FileScopeHint") +
        (surface == Surface.Modern ? "\n" + T("FileModernHint") : "");
    private sealed record SelectionSample(Scope Scope, string[] Paths, NativeNode[] Shell, long At, NativeNode[]? Captured = null);
    // One explicit popup per location, in memory only. Switching to another
    // tab or inspecting a registration must not discard a verified snapshot.
    private readonly Dictionary<Scene, SelectionSample> capturedMenus = [];
    private SelectionSample? selectionSample;
    private SelectionMenu? selectionMenu;
    private Button? captureButton;
    private CancellationTokenSource? capturing;
    private string? previewStatus;

    private void ClearSamples()
    {
        capturedMenus.Clear();
        selectionSample = null;
    }

    private FrameworkElement EditorIcon(MenuEntry row, NativeNode? sampled, NativeNode? native, double size)
    {
        // GetIcon supplies a resource location. Leave the editable registration
        // intact and use this resource for rendering the selected example only.
        if (surface == Surface.Modern && sampled is { Icon.Length: > 0 })
            return ShellIcon.Create(row with { Icon = sampled.Icon }, size);
        if (sampled is { Icon.Length: 0, Checked: false } && row.Icon.Length > 0)
            return ShellIcon.Create(row, size);
        return (sampled ?? native) is { } node ? ShellIcon.Native(node, size) : ShellIcon.Create(row, size);
    }

    private void ShowInventory()
    {
        if (SampleEditor) ToggleInventory();
        else if (DriveEditor) ChooseDrive("");
    }

    private void ToggleInventory()
    {
        if (busy || !SampleEditor) return;
        if (!inventoryScenes.Remove(scene)) inventoryScenes.Add(scene);
        ResetSelection();
        Notice.IsOpen = false;
        navigation.RememberOffset(ReadScope, 0);
        Navigate("Editor");
    }

    private void SampleControls(StackPanel bar)
    {
        bool small = compact || scene == Scene.Extension;
        var toggle = Btn(InventoryOnly ? FolderEditor ? "FolderPreview" : "FilePreview" : "DriveInventory", ToggleInventory,
            InventoryOnly ? "\uE8A5" : "\uE8FD", small: small || surface == Surface.Classic && !InventoryOnly);
        AutomationProperties.SetAutomationId(toggle, FolderEditor ? scene + ".Inventory" : "File.Inventory");
        bar.Children.Add(toggle);
        if (!InventoryOnly && surface == Surface.Classic) CaptureControl(bar, small);
    }

    private void CaptureControl(StackPanel bar, bool small)
    {
        var button = captureButton = Btn("DriveCapture", CaptureSelection, "\uE7B3", small: small);
        button.IsEnabled = false;
        AutomationProperties.SetAutomationId(button, FileEditor ? "File.Capture" : scene + ".Capture");
        ToolTipService.SetToolTip(button, T("DriveCaptureHint"));
        bar.Children.Add(button);
    }

    private void ChooseDrive(string root)
    {
        if (busy || root == driveRoot) return;
        driveRoot = root;
        if (root.Length > 0 && capturedMenus.TryGetValue(Scene.Drive, out var drive) &&
            !StringComparer.OrdinalIgnoreCase.Equals(root, drive.Paths[0])) capturedMenus.Remove(Scene.Drive);
        selectionSample = null;
        ResetSelection();
        Notice.IsOpen = false;
        navigation.RememberOffset(ReadScope, 0);
        Navigate("Editor");
    }

    private async void DriveControls(StackPanel bar)
    {
        int revision = generation;
        var root = driveRoot;
        var choices = new List<string> { root };
        bool ready = false;
        var picker = ToolbarCombo(T("DrivePicker"), [root, T("DriveInventory")], root == "" ? 1 : 0, index =>
        {
            if (ready && generation == revision && index < choices.Count) ChooseDrive(choices[index]);
        });
        picker.IsEnabled = false;
        AutomationProperties.SetAutomationId(picker, "Drive.Picker");
        ToolTipService.SetToolTip(picker, T("DriveScopeHint"));
        bar.Children.Add(picker);
        if (root != "") CaptureControl(bar, compact);
        // Never query volume labels or free space. Even a drive-type check
        // on a disconnected mapping must not hold the WinUI thread.
        try
        {
            var roots = await Task.Run(() => DriveInfo.GetDrives()
                .Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable)
                .Select(d => d.Name).ToArray());
            if (generation != revision || closing) return;
            choices = roots.ToList();
            if (root != "" && !choices.Contains(root)) choices.Add(root);
        }
        catch (Exception) { /* Keep the selected sample and the registration view. */ }
        if (generation != revision || closing) return;
        if (!choices.Contains("")) choices.Add("");
        picker.ItemsSource = choices.Select(path => path == "" ? T("DriveInventory") : path).ToArray();
        picker.SelectedIndex = choices.IndexOf(root);
        ready = true;
        picker.IsEnabled = true;
    }

    // Include shared packaged switches in both the initial read and the
    // activation check (e.g. after another manager hides a WPS extension).
    private async Task<IReadOnlyList<MenuEntry>> ReadEditorInventory(Scope scope, CancellationToken cancel)
    {
        bool includePackages = scope.Surface == Surface.Classic && PreviewEnabled;
        var scanned = await inventory.ReadAsync(scope, cancel);
        if (!includePackages) return scanned;
        try
        {
            var packages = await inventory.ReadAsync(scope with { Surface = Surface.Modern }, cancel)
                .WaitAsync(TimeSpan.FromSeconds(1), cancel);
            return scanned.Concat(packages).ToArray();
        }
        catch (Exception) when (!cancel.IsCancellationRequested) { return scanned; }
    }

    private string SampleName(string[] paths)
    {
        if (scene == Scene.Desktop) return T("Desktop");
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0]));
        if (name.Length == 0) name = paths[0];
        return paths.Length == 1 ? name : string.Format(lang.Culture, T("FileMore"), name, paths.Length);
    }

    private async Task<NativeNode[]?> ReadSampleShell(Scope scope, string[] paths,
        IReadOnlyList<MenuEntry> scanned, CancellationToken cancel)
    {
        var nodes = await NativeSession.PreviewAsync(scope, paths,
            scanned.Any(p => p.Kind == EntryKind.Packaged && !p.Hidden), cancel);
        cancel.ThrowIfCancellationRequested();
        if (nodes == null) return null;
        if (scope.Scene is Scene.Drive or Scene.Folder) nodes = SelectionMenu.WithViewCommands(nodes, scanned);
        if (scope.Scene is Scene.Desktop or Scene.Background)
            nodes = InheritedMenu.WithViewCommands(scope.Scene, nodes, lang);
        if (scope.Scene == Scene.Desktop)
            nodes = SelectionMenu.WithDesktopProvider(nodes, scanned, false);
        return nodes;
    }

    private async Task<MenuEntry[]> SelectionRows(Scope scope, IReadOnlyList<MenuEntry> scanned,
        MenuEntry[] fallback, CancellationToken cancel)
    {
        var example = DriveEditor ? new Example(scope, [driveRoot], true)
            : ExampleFor(scope with { Surface = Surface.RightKit });
        if (capturedMenus.TryGetValue(scope.Scene, out var prior) && prior.Scope == scope &&
            (example is not { Sample: false } || prior.Paths.SequenceEqual(example.Paths, StringComparer.OrdinalIgnoreCase)))
        {
            selectionSample = prior;
            example = new(scope, prior.Paths, false);
        }
        if (example == null)
        {
            selectionSample = null;
            previewStatus = T("FileChoose");
            if (captureButton != null) captureButton.IsEnabled = true;
            return fallback;
        }
        var paths = example.Paths;
        var sample = selectionSample;
        if (sample == null || sample.Scope != scope ||
            !sample.Paths.SequenceEqual(paths, StringComparer.OrdinalIgnoreCase) ||
            sample.Captured == null && Environment.TickCount64 - sample.At > 5000)
        {
            var nodes = await ReadSampleShell(scope, paths, scanned, cancel);
            cancel.ThrowIfCancellationRequested();
            if (nodes == null)
            {
                selectionSample = null;
                previewStatus = DriveEditor ? string.Format(lang.Culture, T("DriveUnavailable"), driveRoot) :
                    T(FolderEditor ? "FolderUnavailable" : "FileUnavailable");
                if (captureButton != null) captureButton.IsEnabled = true;
                return fallback;
            }
            selectionSample = sample = new(scope, paths, nodes, Environment.TickCount64);
        }
        var menu = sample.Captured ?? sample.Shell;
        selectionMenu = SelectionMenu.Project(scope, menu, scanned, editor.Applied.Entries(scope),
            editor.Current.Layout.Entries(scope), editor.Preview);
        selectionMenu.ApplyLeaves(scope, scanned, editor.Current.Layout.ClassicLeaves, editor.Applied.ClassicLeaves,
            sample.Captured == null ? null : sample.Shell);
        string label = DriveEditor ? driveRoot : SampleName(paths);
        var key = sample.Captured != null ? "DriveCaptured" : DriveEditor ? "DriveSample" :
            scene == Scene.Desktop ? "DesktopSample" : example.Sample ? "FileExample" :
            FolderEditor ? "FolderSelection" : "FileSelection";
        previewStatus = string.Format(lang.Culture, T(key), label);
        if (scope.Surface == Surface.Modern)
            previewStatus = string.Format(lang.Culture, T("FileModernStatus"), previewStatus);
        if (captureButton != null) captureButton.IsEnabled = true;
        return [.. selectionMenu.Rows];
    }

    private async void CaptureSelection()
    {
        if (capturing != null) { capturing.Cancel(); return; }
        if (busy || !PreviewEnabled || surface != Surface.Classic ||
            captureButton is not { } button || pageRead == null) return;
        var scope = CurrentScope;
        string[] expected = DriveEditor ? [driveRoot] : scene == Scene.Desktop ?
            [Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)] :
            ExampleFor(scope with { Surface = Surface.RightKit }) is { Sample: false } chosen ? chosen.Paths : [];
        var sample = selectionSample;
        var scanned = displayedInventory ?? [];
        var baseline = sample?.Scope == scope && Environment.TickCount64 - sample.At <= 5000 &&
            sample.Paths.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase)
            ? sample.Shell : null;
        int revision = generation;
        using var pending = CancellationTokenSource.CreateLinkedTokenSource(pageRead.Token);
        capturing = pending;
        var content = button.Content;
        button.Content = Icon("\uE711");
        Describe(button, T("Cancel"));
        var prompt = scene switch
        {
            Scene.Drive => string.Format(lang.Culture, T("DriveWaiting"), driveRoot),
            Scene.Desktop => T("DesktopWaiting"),
            Scene.Background when expected.Length == 0 => T("BackgroundWaiting"),
            Scene.Background => string.Format(lang.Culture, T("BackgroundWaitingExact"), SampleName(expected)),
            Scene.Folder when expected.Length == 0 => T("FolderWaiting"),
            _ => expected.Length == 0 ? T("FileWaiting") :
                string.Format(lang.Culture, T("FileWaitingExact"), SampleName(expected))
        };
        Alert(prompt);
        void Dismiss(InfoBar sender, InfoBarClosedEventArgs args)
        {
            if (capturing == pending && sender.Message == prompt) pending.Cancel();
        }
        Notice.Closed += Dismiss;
        try
        {
            var observed = await classicPopups.CaptureSelectionAsync(scope, expected, baseline,
                (paths, token) => ReadSampleShell(scope, paths, scanned, token), pending.Token);
            if (closing || generation != revision || pending.IsCancellationRequested) return;
            if (observed is not { } result)
            {
                Alert(DriveEditor ? string.Format(lang.Culture, T("DriveTimedOut"), driveRoot) : T("FileTimedOut"), true);
                return;
            }
            if (SampleEditor) SetExample(scene, result.Paths);
            capturedMenus[scope.Scene] = selectionSample = new(scope, result.Paths, result.Shell, Environment.TickCount64, result.Observed);
            ResetSelection();
            navigation.RememberOffset(ReadScope, 0);
            Navigate("Editor");
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested) { }
        catch (Exception ex) { if (!closing && generation == revision) Fail(ex); }
        finally
        {
            Notice.Closed -= Dismiss;
            if (capturing == pending) capturing = null;
            if (!closing && Notice.Message == prompt) Notice.IsOpen = false;
            if (generation == revision && !closing)
            {
                button.Content = content;
                AutomationProperties.SetName(button, T("DriveCapture"));
                ToolTipService.SetToolTip(button, T("DriveCaptureHint"));
            }
        }
    }
}
