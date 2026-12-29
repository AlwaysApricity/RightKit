using RightKit.Core;
using Windows.Graphics;

namespace RightKit;

public sealed partial class MainWindow
{
    private DirectMenuSession? direct;
    private PopupWindow? activePopup;
    private DirectMenuSession.Popup? registration;

    private void SwitchDirect()
    {
        if (!prefs.MenuEnabled) return;
        Notice.IsOpen = false;
        if (direct != null) StopDirect();
        else if (!StartDirect())
        {
            ShowManager();
            return;
        }
        UpdateTray();
        RefreshSessionStatus();
    }

    private bool StartDirect()
    {
        if (!prefs.MenuEnabled) return false;
        if (direct != null) return true;
        var queue = DispatcherQueue;
        try
        {
            direct = new DirectMenuSession((target, point, ready) =>
                queue.TryEnqueue(() => OpenDirect(target, point, ready)), popup =>
                queue.TryEnqueue(() =>
                {
                    // HWND values can be recycled while a dismissal is queued.
                    if (ReferenceEquals(popup, registration)) activePopup?.Dismiss();
                })) { Provider = prefs.Provider };
            var started = direct;
            direct.MenuObserved += () => queue.TryEnqueue(() =>
            {
                if (!closing && direct == started) RefreshNativeStatus();
            });
            return true;
        }
        catch (Exception error)
        {
            App.Log(error);
            Alert(T("DirectError"), true);
            return false;
        }
    }

    private void StopDirect()
    {
        direct?.Dispose();
        direct = null;
        activePopup?.Dismiss();
        activePopup = null;
        registration = null;
    }

    private void OpenDirect(ExplorerTarget target, PointInt32 point, Func<DirectMenuRequest.Presentation?, bool> ready)
    {
        if (!prefs.MenuEnabled || busy || direct is not { } session) { ready(null); return; }
        if (prefs.Provider is MenuProvider.Explorer or MenuProvider.ExplorerClassic) { ready(null); return; }
        if (prefs.Provider == MenuProvider.Classic)
        {
            _ = ClassicHost.Request(session, target, point, ready);
            return;
        }
        PopupWindow? pending = null;
        NativeNode[]? captured = null;
        try
        {
            void EditTarget()
            {
                if (!prefs.MenuEnabled || direct != session) return;
                var branch = pending?.BranchTrail ?? [];
                var ext = branch.Length > 0 ? branch[0].Item.Extension : pending?.VisibleExtension ?? "";
                if (ext.Length > 0)
                    navigation.SetType(ext, ClassicMenus.FileType(Path.GetExtension(target.Paths[0])));
                navigation.Open(ext.Length > 0 ? Scene.Extension : target.Scene, Surface.RightKit);
                SetExample(scene, target.Paths, captured);
                ResetSelection();
                foreach (var (item, children) in branch)
                {
                    if (Scope.Of(item) != CurrentScope || !editor.Current.Layout.InheritNative) break;
                    trail.Add(item);
                    branchPreviews[CurrentScope] = new(item.Name, children);
                }
                screen = "Editor";
                ShowManager();
                if (Root.IsLoaded) Navigate("Editor");
            }
            pending = new PopupWindow(editor.Applied, lang, target.Scene, target.Paths, point, EditTarget,
                (_, _, menu) => captured = menu, session.OriginalMenu(point), target);
            var popup = new DirectMenuSession.Popup(WinRT.Interop.WindowNative.GetWindowHandle(pending));
            pending.Closed += (window, _) =>
            {
                if (ReferenceEquals(window, activePopup))
                {
                    activePopup = null;
                    registration = null;
                    session.SetPopup(null);
                }
            };
            void Register()
            {
                activePopup?.Dismiss();
                activePopup = pending;
                registration = popup;
                session.SetPopup(popup);
            }
            if (!ready(new(Register, pending.ShowDirect))) pending.Dismiss();
        }
        catch (Exception error)
        {
            ready(null);
            pending?.Dismiss();
            App.Log(error);
        }
    }
}
