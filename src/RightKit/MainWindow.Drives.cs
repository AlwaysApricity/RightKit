using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

namespace RightKit;

public sealed partial class MainWindow
{
    private bool DriveEditor => scene == Scene.Drive && surface == Surface.Classic;
    private string driveRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "";
    private sealed record DriveSample(string Root, NativeNode[] Shell, long At, NativeNode[]? Captured = null);
    private DriveSample? driveSample;
    private DriveMenu? driveMenu;
    private Button? captureButton;
    private CancellationTokenSource? capturing;
    private string? driveStatus;

    private void ChooseDrive(string root)
    {
        if (busy || root == driveRoot) return;
        driveRoot = root;
        driveSample = null;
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
        if (root != "")
        {
            var button = captureButton = Btn("DriveCapture", CaptureDrive, "\uE7B3", small: compact);
            button.IsEnabled = false;
            AutomationProperties.SetAutomationId(button, "Drive.Capture");
            ToolTipService.SetToolTip(button, T("DriveCaptureHint"));
            bar.Children.Add(button);
        }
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
        bool includePackages = scope is { Scene: Scene.Drive, Surface: Surface.Classic } && driveRoot != "";
        var scanned = await inventory.ReadAsync(scope, cancel);
        if (!includePackages) return scanned;
        try
        {
            var packages = await inventory.ReadAsync(scope with { Surface = Surface.Modern }, cancel)
                .WaitAsync(TimeSpan.FromSeconds(1), cancel);
            return [.. scanned, .. packages];
        }
        catch (Exception) when (!cancel.IsCancellationRequested) { return scanned; }
    }

    private async Task<MenuEntry[]> DriveRows(Scope scope, IReadOnlyList<MenuEntry> scanned,
        MenuEntry[] fallback, CancellationToken cancel)
    {
        var root = driveRoot;
        var sample = driveSample;
        if (sample == null || sample.Root != root ||
            sample.Captured == null && Environment.TickCount64 - sample.At > 5000)
        {
            var nodes = await NativeSession.PreviewDriveAsync(root, scanned.Any(p => p.Surface == Surface.Modern && !p.Hidden), cancel);
            cancel.ThrowIfCancellationRequested();
            if (nodes.Length == 0)
            {
                driveStatus = string.Format(lang.Culture, T("DriveUnavailable"), root);
                return fallback;
            }
            driveSample = sample = new(root, DriveMenu.WithViewCommands(nodes, scanned), Environment.TickCount64);
        }
        var menu = sample.Captured ?? sample.Shell;
        driveMenu = DriveMenu.Project(menu, scanned, editor.Applied.Entries(scope),
            editor.Current.Layout.Entries(scope), PreviewEntry);
        nativeLines = InheritedMenu.Boundaries(menu);
        driveStatus = string.Format(lang.Culture, T(sample.Captured == null ? "DriveSample" : "DriveCaptured"), root);
        if (captureButton != null) captureButton.IsEnabled = true;
        return [.. driveMenu.Rows];
    }

    private async void CaptureDrive()
    {
        if (capturing != null) { capturing.Cancel(); return; }
        if (busy || !DriveEditor || driveSample is not { } sample || sample.Root != driveRoot ||
            captureButton is not { } button || pageRead == null) return;
        int revision = generation;
        using var pending = CancellationTokenSource.CreateLinkedTokenSource(pageRead.Token);
        capturing = pending;
        var content = button.Content;
        button.Content = Icon("\uE711");
        Describe(button, T("Cancel"));
        var prompt = string.Format(lang.Culture, T("DriveWaiting"), sample.Root);
        Alert(prompt);
        void Dismiss(InfoBar sender, InfoBarClosedEventArgs args)
        {
            if (capturing == pending && sender.Message == prompt) pending.Cancel();
        }
        Notice.Closed += Dismiss;
        try
        {
            var observed = await classicPopups.CaptureDriveAsync(sample.Root, sample.Shell, pending.Token);
            if (closing || generation != revision || pending.IsCancellationRequested) return;
            if (observed == null)
            {
                Alert(string.Format(lang.Culture, T("DriveTimedOut"), sample.Root), true);
                return;
            }
            driveSample = sample with { Captured = observed };
            ResetSelection();
            navigation.RememberOffset(ReadScope, 0);
            Navigate("Editor");
        }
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
