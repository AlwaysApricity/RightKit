using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

namespace RightKit;

public sealed partial class MainWindow
{
    // Keep only the current example in memory. No path, session token or
    // extension icon is written to layout.json, history or portable backups.
    private sealed record Example(Scope Scope, string[] Paths, bool Sample);
    private Example? explicitExample;
    private Example? lastExample;
    private NativeNode[]? snapshot;
    private Dictionary<string, NativeNode> nativeNodes = [];
    private HashSet<(int, int)> nativeLines = [];
    private string? exampleStatus;

    private void SetExample(Scene chosen, string[] paths, NativeNode[]? menu = null)
    {
        snapshot = null;
        lastExample = explicitExample = null;
        if (paths.Length == 0) return;
        var scope = new Scope(chosen, Surface.RightKit, chosen == Scene.Extension ? navigation.Extension : "");
        explicitExample = new(scope, [.. paths], false);
        if (menu == null) return;
        lastExample = explicitExample;
        snapshot = menu;
    }

    private Example? ExampleFor(Scope scope)
    {
        if (explicitExample?.Scope == scope) return explicitExample;
        var folder = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        string FileInApp(string name) => Path.Combine(folder, name);
        // Use only our own files for illustrative previews, never an
        // arbitrary document from the user's desktop or recent items.
        var assets = FileInApp("Assets");
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string[] paths = scope.Scene switch
        {
            Scene.Desktop => [desktop],
            Scene.Background => [folder],
            Scene.Folder => [assets],
            Scene.File => [FileInApp("RightKit.dll")],
            Scene.Drive => [Path.GetPathRoot(folder)!],
            Scene.Multi => [FileInApp("RightKit.dll"), FileInApp("RightKit.Core.dll")],
            Scene.Mixed => [assets, FileInApp("RightKit.dll")],
            Scene.Extension => scope.Extension switch
            {
                ".md" => [FileInApp("README.md")],
                ".dll" => [FileInApp("RightKit.dll")],
                ".exe" => [Environment.ProcessPath!],
                ".json" => [FileInApp("RightKit.deps.json")],
                ".png" => [Path.Combine(assets, "RightKit.png")],
                ".ico" => [Path.Combine(assets, "RightKit.ico")],
                _ => []
            },
            _ => []
        };
        return paths.Length == 0 || paths.Any(string.IsNullOrEmpty) ? null : new(scope, paths, true);
    }

    private async Task<MenuEntry[]> InheritedRows(Scope scope, CancellationToken cancel)
    {
        var layout = editor.Current.Layout;
        editor.SetNative(scope, []);
        var example = ExampleFor(scope);
        if (!layout.InheritNative || example == null)
        {
            if (layout.InheritNative && scope.Scene == Scene.Extension) exampleStatus = "NativeChoose";
            return layout.Entries(scope).ToArray();
        }
        if (snapshot == null || lastExample?.Scope != scope || !lastExample.Paths.SequenceEqual(example.Paths))
        {
            using var session = await NativeSession.OpenAsync(scope.Scene == Scene.Extension ? Scene.File : scope.Scene,
                example.Paths, cancel);
            cancel.ThrowIfCancellationRequested();
            if (session == null)
            {
                exampleStatus = "NativeUnavailable";
                return layout.Entries(scope).ToArray();
            }
            lastExample = example;
            snapshot = session.Root;
        }
        var preview = InheritedMenu.WithViewCommands(scope.Scene, snapshot, lang);
        var entries = InheritedMenu.Describe(scope, preview, out nativeNodes);
        nativeLines = InheritedMenu.Boundaries(preview);
        editor.SetNative(scope, entries);
        exampleStatus = example.Sample && scope.Scene is not (Scene.Desktop or Scene.Drive) ? "NativeSample" : "NativeSelected";
        return NativeLayout.Merge(layout, scope, entries);
    }

    private void RestoreHere()
    {
        var scope = CurrentScope;
        if (busy || !editor.CanRestoreNative(scope)) return;
        ResetSelection();
        showHidden = false;
        navigation.RememberOffset(scope, 0);
        CommitEdit(() => editor.RestoreNative(scope));
    }
}
