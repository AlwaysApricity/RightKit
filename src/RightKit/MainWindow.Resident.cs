using Microsoft.UI.Dispatching;
using RightKit.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RightKit;

public sealed partial class MainWindow
{
    private readonly LoginStartup login = new(Environment.ProcessPath!);
    private TrayIcon? tray;
    private bool hidden, restoreRequested;

    internal async void BeginSession(bool signIn)
    {
        // The hidden manager still owns the applied layout, the input session
        // and the tray. Do not wait for XAML Loaded to enable the menu.
        bool started = !prefs.MenuEnabled || !prefs.DefaultDirect || StartDirect();
        if (signIn && started)
        {
            // Explorer may still be creating its notification area at logon.
            for (int i = 0; i < 6 && !closing && !restoreRequested; i++)
            {
                if (EnsureTray()) { hidden = true; return; }
                await Task.Delay(250 * (i + 1));
            }
            if (closing || restoreRequested) return;
            Alert(T("TrayError"), true);
        }
        else if (prefs.MinimizeToTray)
        {
            bool ready = EnsureTray();
            if (!ready && started) Alert(T("TrayError"), true);
        }
        ShowManager();
    }

    internal void ShowManager()
    {
        if (closing) return;
        restoreRequested = true;
        hidden = false;
        // Hide and minimize are independent HWND states. The presenter can
        // lag WM_SIZE, and restoring an already maximized window unsnaps it.
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (IsIconic(hwnd)) ShowWindow(hwnd, 9 /* SW_RESTORE */);
        if (!AppWindow.IsVisible) AppWindow.Show();
        Activate();
        // WinUI activation alone can leave a visible window behind another
        // app. Make a single foreground request, respecting Windows focus
        // restrictions without changing the window's always-on-top state.
        if (GetForegroundWindow() != hwnd) SetForegroundWindow(hwnd);
        RefreshSessionStatus();
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);

    private void RefreshSessionStatus()
    {
        // Review and History provide their own action bars. Restoring a draft
        // must not replace its Apply/Cancel buttons with the editor footer.
        if (!Root.IsLoaded || busy || !AppWindow.IsVisible) return;
        if (screen is "Settings" or "Appearance") Navigate(screen);
        else if (screen is "Editor" or "FindMenus") Footer();
    }

    private bool EnsureTray()
    {
        try
        {
            if (tray == null)
            {
                var queue = DispatcherQueue;
                void Post(Action action, DispatcherQueuePriority priority = DispatcherQueuePriority.Normal) =>
                    queue.TryEnqueue(priority, () =>
                    {
                        if (!closing) Attempt(action);
                    });
                tray = new TrayIcon(WinRT.Interop.WindowNative.GetWindowHandle(this),
                    () => Post(ShowManager, DispatcherQueuePriority.High), () => Post(SwitchDirect),
                    () => Post(() => ExitManager()), () => Post(TrayUnavailable),
                    () => Post(Minimized));
                UpdateTray();
            }
            return tray.Ensure();
        }
        catch (Exception error)
        {
            App.Log(error);
            return false;
        }
    }

    private void UpdateTray() => tray?.Update(
        "RightKit · " + T(direct == null ? "TraySystem" : prefs.Provider switch
        {
            MenuProvider.Explorer => "ProviderExplorer",
            MenuProvider.ExplorerClassic => "ProviderExplorerClassic",
            MenuProvider.Classic => "ProviderClassic",
            _ => "TrayDirect"
        }),
        T("TrayOpen"), prefs.MenuEnabled ? T(direct == null ? "StartDirect" : "StopDirect") : "", T("TrayExit"));

    private void TrayUnavailable()
    {
        ShowManager();
        Alert(T("TrayError"), true);
    }

    private void Minimized()
    {
        // A tray click can have already restored the HWND by the time the
        // queued WM_SIZE callback is dispatched.
        if (hidden || !prefs.MinimizeToTray || !IsIconic(WinRT.Interop.WindowNative.GetWindowHandle(this))) return;
        // A pending confirmation keeps the editor busy and makes direct
        // requests fall back to Explorer. Keep that prompt accessible.
        if (busy) { ShowManager(); return; }
        if (EnsureTray()) HideManager();
        else TrayUnavailable();
    }

    private void HideManager()
    {
        activePopup?.Dismiss();
        hidden = true;
        AppWindow.Hide();
    }

    private async void ExitManager(bool restart = false)
    {
        if (closing) return;
        if (busy || editor.Dirty)
        {
            ShowManager();
            if (busy || !await ResolveDraft()) return;
        }
        if (restart)
        {
            if (!Attempt(() =>
            {
                if (login.Status != LoginStatus.Enabled || !File.Exists(Environment.ProcessPath))
                    throw new InvalidOperationException();
            })) return;
            // Closed releases both per-session handles before the new process
            // uses the very same command as the Windows Run registration.
            Closed += (_, _) =>
            {
                try
                {
                    using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--startup")
                    {
                        UseShellExecute = false,
                        WorkingDirectory = AppContext.BaseDirectory
                    });
                }
                catch (Exception e) { App.Log(e); }
            };
        }
        closing = true;
        Close();
    }

    private void SetDefaultDirect(bool enable)
    {
        var wasActive = direct != null;
        if (enable && !StartDirect()) return;
        var previous = prefs.DefaultDirect;
        prefs.DefaultDirect = enable;
        if (!Attempt(prefs.Save))
        {
            prefs.DefaultDirect = previous;
            if (!wasActive) StopDirect();
            return;
        }
        if (!enable) StopDirect();
        UpdateTray();
    }

    private void SetTrayMode(bool enable)
    {
        if (enable && !EnsureTray()) { Alert(T("TrayError"), true); return; }
        var previous = prefs.MinimizeToTray;
        prefs.MinimizeToTray = enable;
        if (!Attempt(prefs.Save)) prefs.MinimizeToTray = previous;
        if (!prefs.MinimizeToTray && !hidden)
        {
            tray?.Dispose();
            tray = null;
        }
    }

    private void SetLogin(bool enable)
    {
        try { login.SetEnabled(enable); }
        catch (Exception e)
        {
            App.Log(e);
            Alert(T("LoginError"), true);
        }
    }
}
