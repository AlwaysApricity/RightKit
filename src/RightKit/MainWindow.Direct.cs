using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using RightKit.Core;
using Windows.Graphics;

namespace RightKit;

public sealed partial class MainWindow
{
    private DirectMenuSession? direct;
    private PopupWindow? activePopup;

    private void SwitchDirect()
    {
        if (direct != null) StopDirect();
        else
        {
            var queue = DispatcherQueue;
            try
            {
                direct = new DirectMenuSession((target, point, ready) =>
                    queue.TryEnqueue(() => OpenDirect(target, point, ready)), handle =>
                    queue.TryEnqueue(() =>
                    {
                        if (activePopup is { } menu && WinRT.Interop.WindowNative.GetWindowHandle(menu) == handle)
                            menu.Dismiss();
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
    }

    private void OpenDirect(ExplorerTarget target, PointInt32 point, Func<bool, bool> ready)
    {
        if (busy || direct == null) { ready(false); return; }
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
            if (!ready(true)) { pending.Dismiss(); return; }
            activePopup?.Dismiss();
            activePopup = pending;
            direct.SetPopup(WinRT.Interop.WindowNative.GetWindowHandle(pending));
            pending.Closed += (window, _) =>
            {
                if (ReferenceEquals(window, activePopup))
                {
                    activePopup = null;
                    direct?.SetPopup(0);
                }
            };
            pending.Activate();
        }
        catch (Exception error)
        {
            ready(false);
            pending?.Dismiss();
            App.Log(error);
        }
    }
}
