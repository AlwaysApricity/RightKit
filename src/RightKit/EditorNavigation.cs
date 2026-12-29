using RightKit.Core;

namespace RightKit;

/// <summary>Session-only editor state. Browsing never changes the installed menu provider.</summary>
internal sealed class EditorNavigation
{
    private Scene lastFile = Scene.File;
    private Surface preferred = Surface.Classic;
    private readonly Dictionary<(Scene, Surface), (string Extension, double Offset)> offsets = [];

    public Scene Current { get; private set; } = Scene.Folder;
    public bool FileScene => Current is Scene.File or Scene.Extension or Scene.Multi or Scene.Mixed;
    public bool Submenu => Current is Scene.New or Scene.SendTo or Scene.OpenWith;
    public Scene SidebarScene => FileScene ? Scene.File : Current;
    public Surface Source => Submenu || preferred == Surface.Modern && !ModernMenus.Supports(Current)
        ? Surface.Classic : preferred;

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
        offsets[(scope.Scene, scope.Surface)] = (scope.Extension, offset);

    public double Offset(Scope scope) =>
        offsets.TryGetValue((scope.Scene, scope.Surface), out var saved) &&
        StringComparer.OrdinalIgnoreCase.Equals(saved.Extension, scope.Extension) ? saved.Offset : 0;
}
