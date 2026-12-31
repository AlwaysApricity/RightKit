using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

namespace RightKit;

public sealed partial class MainWindow
{
    // Keep one selection per location in memory. No path, session token or
    // extension icon is written to layout.json, history or portable backups.
    private sealed record Example(Scope Scope, string[] Paths, bool Sample);
    private readonly Dictionary<Scene, Example> examples = [];
    private static Scene ExampleKey(Scene scene) => scene == Scene.Extension ? Scene.File : scene;
    private Example? lastExample;
    private NativeNode[]? snapshot;
    private Dictionary<string, NativeNode> nativeNodes = [];
    private HashSet<(int, int)> nativeLines = [];
    private string? exampleStatus;
    private sealed record BranchPreview(string Name, NativeNode[] Nodes);
    private readonly List<MenuEntry> trail = [];
    private readonly Dictionary<Scope, BranchPreview> branchPreviews = [];
    private bool InBranch => trail.Count != 0 && Scope.Of(trail[0]) == RootScope && editor.Current.Layout.InheritNative;

    private void EnterSubmenu(MenuEntry item)
    {
        if (busy || trail.Count >= 12 || Scope.Of(item) != CurrentScope ||
            !nativeNodes.TryGetValue(item.Id, out var node) || !node.Enabled || !node.Submenu) return;
        trail.Add(item);
        ClearRowSelection();
        navigation.RememberOffset(CurrentScope, 0);
        Navigate("Editor");
    }

    private void LeaveSubmenu()
    {
        if (!InBranch) return;
        var parent = trail[^1];
        trail.RemoveAt(trail.Count - 1);
        filter = "";
        selected = parent.Id;
        opened = parent.ParentId;
        Navigate("Editor");
    }

    private void SetExample(Scene chosen, string[] paths, NativeNode[]? menu = null)
    {
        capturedMenus.Remove(chosen);
        if (chosen is Scene.File or Scene.Extension)
            capturedMenus.Remove(chosen == Scene.File ? Scene.Extension : Scene.File);
        snapshot = null;
        branchPreviews.Clear();
        lastExample = null;
        if (paths.Length == 0) { examples.Remove(ExampleKey(chosen)); return; }
        var scope = new Scope(chosen, Surface.RightKit, chosen == Scene.Extension ? navigation.Extension : "");
        var example = examples[ExampleKey(chosen)] = new(scope, [.. paths], false);
        if (menu == null) return;
        lastExample = example;
        snapshot = menu;
    }

    private Example? ExampleFor(Scope scope)
    {
        if (examples.TryGetValue(ExampleKey(scope.Scene), out var chosen) && (chosen.Scope == scope ||
            chosen.Scope.Scene is Scene.File or Scene.Extension && chosen.Paths.Length == 1 &&
            (scope.Scene == Scene.File || scope.Scene == Scene.Extension &&
                scope.Extension.Equals(Path.GetExtension(chosen.Paths[0]), StringComparison.OrdinalIgnoreCase))))
            return chosen with { Scope = scope };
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
            Scene.File => [FileInApp("README.md")],
            Scene.Drive => [Path.GetPathRoot(folder)!],
            Scene.Multi => [FileInApp("README.md"), FileInApp("RightKit.dll")],
            Scene.Mixed => [FileInApp("README.md"), assets],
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
        var root = scope with { Branch = "" };
        var example = ExampleFor(root);
        if (!layout.InheritNative || example == null)
        {
            if (layout.InheritNative && scope.Scene == Scene.Extension) exampleStatus = "NativeChoose";
            return layout.Entries(scope).ToArray();
        }
        bool reload = snapshot == null || lastExample?.Scope != root || !lastExample.Paths.SequenceEqual(example.Paths);
        if (reload || scope.Branch != "" && !branchPreviews.ContainsKey(scope))
        {
            var parents = trail.ToArray();
            using var session = await NativeSession.OpenAsync(scope.Scene == Scene.Extension ? Scene.File : scope.Scene,
                example.Paths, cancel);
            cancel.ThrowIfCancellationRequested();
            if (session == null)
            {
                exampleStatus = "NativeUnavailable";
                return layout.Entries(scope).ToArray();
            }
            if (reload)
            {
                branchPreviews.Clear();
                lastExample = example;
                snapshot = session.Root;
            }
            // Match each ancestor by ID in the new session. Never replay
            // command offsets from an earlier preview on another selection.
            var current = root;
            var nodes = InheritedMenu.WithViewCommands(root.Scene, session.Root, lang);
            foreach (var parent in parents)
            {
                InheritedMenu.Describe(current, nodes, out var available);
                if (!available.TryGetValue(parent.Id, out var node) || !node.Submenu || !node.Enabled)
                {
                    exampleStatus = "NativeUnavailable";
                    return [];
                }
                try { nodes = await session.ExpandAsync(node.Token, cancel); }
                catch (Exception) when (!cancel.IsCancellationRequested)
                {
                    exampleStatus = "NativeUnavailable";
                    return [];
                }
                cancel.ThrowIfCancellationRequested();
                current = root with { Branch = parent.Id };
                branchPreviews[current] = new(parent.Name, nodes);
            }
        }
        var preview = scope.Branch == "" ? InheritedMenu.WithViewCommands(root.Scene, snapshot!, lang)
            : branchPreviews[scope].Nodes;
        var entries = InheritedMenu.Describe(scope, preview, out nativeNodes);
        nativeLines = InheritedMenu.Boundaries(preview);
        editor.SetNative(scope, entries);
        exampleStatus = preview.Length == 0 ? "NativeEmpty" :
            example.Sample && scope.Scene is not (Scene.Desktop or Scene.Drive) ? "NativeSample" : "NativeSelected";
        return NativeLayout.Merge(layout, scope, entries);
    }

    private void RestoreHere()
    {
        var scope = CurrentScope;
        if (busy || !editor.CanRestoreNative(scope)) return;
        ClearRowSelection();
        showHidden = false;
        navigation.RememberOffset(scope, 0);
        CommitEdit(() => editor.RestoreNative(scope));
    }
}
