using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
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
        if (direct != null) StopDirect();
        else
        {
            var queue = DispatcherQueue;
            try
            {
                direct = new DirectMenuSession((target, point, ready) =>
                    queue.TryEnqueue(() => OpenDirect(target, point, ready)), popup =>
                    queue.TryEnqueue(() =>
                    {
                        // HWND values can be recycled while a dismissal is queued.
                        if (ReferenceEquals(popup, registration)) activePopup?.Dismiss();
                    }));
            }
            catch (Exception error)
            {
                App.Log(error);
                Alert(T("DirectError"), true);
                return;
            }
        }
        Notice.IsOpen = false;
        Navigate(screen);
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
        if (busy || direct is not { } session) { ready(null); return; }
        PopupWindow? pending = null;
        try
        {
            void EditTarget()
            {
                scene = target.Scene;
                surface = Surface.RightKit;
                ResetSelection();
                Navigate("Editor");
                if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p)
                    p.Restore();
                Activate();
            }
            pending = new PopupWindow(editor.Applied, lang, target.Scene, target.Paths, point, EditTarget);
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
            if (!ready(new(Register, pending.Activate))) pending.Dismiss();
        }
        catch (Exception error)
        {
            ready(null);
            pending?.Dismiss();
            App.Log(error);
        }
    }
}
