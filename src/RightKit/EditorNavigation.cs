using RightKit.Core;

namespace RightKit;

/// <summary>Session-only editor state. Browsing never changes the installed menu provider.</summary>
internal sealed class EditorNavigation
{
    private Scene lastFile = Scene.File;
    private Surface preferred = Surface.Classic;
    private readonly Dictionary<(Scene, Surface), (string Extension, string Branch, double Offset)> offsets = [];

    public Scene Current { get; private set; } = Scene.Folder;
    public string ShellExtension { get; private set; } = ".md";
    private string layoutExtension = ".md";
    public string Extension => Current == Scene.Extension && preferred == Surface.RightKit
        ? layoutExtension : ShellExtension;

    public void SetType(string type, string? shellType = null)
    {
        if (type.Length == 0) return;
        layoutExtension = type;
        ShellExtension = shellType ?? type;
    }

    public string TypeFor(Scene target, MenuTarget file) =>
        target == Scene.Extension && preferred == Surface.RightKit ? file.Extension : file.ShellExtension;
    public bool FileScene => Current is Scene.File or Scene.Extension or Scene.Multi or Scene.Mixed;
    public bool Submenu => Current is Scene.New or Scene.SendTo or Scene.OpenWith;
    public Scene SidebarScene => FileScene ? Scene.File : Current;
    public Surface Source => Submenu || preferred == Surface.Modern && !ModernMenus.Supports(Current)
        ? Surface.Classic : preferred;

    public void LeaveIndependentMenu()
    {
        // Submenu pages mask the preferred surface until the user returns.
        if (preferred == Surface.RightKit) preferred = Surface.Classic;
    }

    public bool SelectSidebar(Scene target)
    {
        if (target == SidebarScene) return false;
        Open(target == Scene.File ? lastFile : target);
        return true;
    }

    // An explicit jump (for example a search result) specifies a real scene,
    // whereas the Files sidebar button represents four different scenes.
    public void Open(Scene target, Surface? source = null)
    {
        Current = target;
        if (FileScene) lastFile = target;
        if (source.HasValue && !Submenu) preferred = source.Value;
    }

    // Keep at most one position per scene and surface. A different extension
    // has different rows, even when it uses the same Open with sidebar entry.
    public void RememberOffset(Scope scope, double offset) =>
        offsets[(scope.Scene, scope.Surface)] = (scope.Extension, scope.Branch, offset);

    public double Offset(Scope scope) =>
        offsets.TryGetValue((scope.Scene, scope.Surface), out var saved) &&
        saved.Branch == scope.Branch && StringComparer.OrdinalIgnoreCase.Equals(saved.Extension, scope.Extension)
            ? saved.Offset : 0;
}

// The preview, inspector and keyboard commands must agree on what is still on
// screen. Search is flat, so it must never retain an invisible drop destination.
internal sealed class EditorView
{
    public List<MenuEntry> Visible { get; } = [];
    public int HiddenMatches { get; }
    public MenuEntry? Selection { get; }
    public MenuEntry? Group { get; }
    public HashSet<string> HiddenGroups { get; }

    public EditorView(IReadOnlyList<MenuEntry> rows, string filter, bool showHidden, string? selected, string? opened,
        Func<MenuEntry, string>? title = null)
    {
        var matches = MenuSearch.Match(filter);
        HiddenGroups = MenuSearch.HiddenGroups(rows);
        foreach (var row in rows)
        {
            if (!matches(row) && (title == null || !ClassicPopupRule.Supports(row) ||
                !matches(row with { Name = title(row) }))) continue;
            if (!showHidden && (row.Hidden || HiddenGroups.Contains(row.ParentId)))
            {
                HiddenMatches++;
                continue;
            }
            Visible.Add(row);
        }
        Selection = Visible.FirstOrDefault(row => row.Id == selected);
        if (filter.Length != 0) return;
        // Follow the selection through clearing search, moving and undoing a
        // move. A stale open group would hide a top-level row on narrow windows.
        if (Selection != null && Selection.Id != opened) opened = Selection.ParentId;
        Group = Visible.FirstOrDefault(row => row.Id == opened && row.Kind == EntryKind.Group);
        if (Selection is { ParentId.Length: > 0 } && Group == null) Selection = null;
    }
}
