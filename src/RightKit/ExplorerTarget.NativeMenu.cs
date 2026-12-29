using System.Diagnostics;

namespace RightKit;

internal sealed partial record ExplorerTarget
{
    // Called on a worker MTA after Explorer received the original mouse pair.
    // Never search the desktop, match localized labels or send synthetic keys.
    internal static bool TryExpandClassic(nint popup, uint pid, Func<bool> stillCurrent, NativeMenuTransition transition)
    {
        using var process = Process.GetProcessById(checked((int)pid));
        if (!string.Equals(process.MainModule?.FileName,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            StringComparison.OrdinalIgnoreCase) || !stillCurrent()) return false;

        const int processId = 30002, type = 30003, enabled = 30010, id = 30011, offscreen = 30022;
        var ui = (IUIAutomation)new AutomationClient();
        IAutomationTreeWalker? walker = null;
        IAutomationElement? current = null, command = null;
        IAutomationInvoke? invoke = null;
        try
        {
            current = ui.ElementFromHandle(popup);
            walker = ui.ControlViewWalker();
            // Windows 11 exposes the OverflowPopup window through one or
            // two panes in the command bridge. Only inspect this chain.
            for (int depth = 0; depth < 4 && current != null; depth++)
            {
                if (current.Property(processId, 1) is not int owner || owner != pid) return false;
                if (current.Property(id, 1) is "OverflowPopup" && current.Property(type, 1) is 50032)
                {
                    command = walker.LastChild(current);
                    break;
                }
                var parent = current;
                current = walker.FirstChild(parent);
                Release(parent);
            }
            if (command == null || !ExplorerMenuObservation.IsExpandCommand(pid,
                command.Property(processId, 1), command.Property(type, 1), command.Property(id, 1),
                command.Property(enabled, 1), command.Property(offscreen, 1))) return false;
            invoke = command.GetCurrentPatternAs(10000 /* UIA_InvokePatternId */, typeof(IAutomationInvoke).GUID);
            if (invoke == null || command.Property(id, 1) is not "expandtoclassic" || !stillCurrent()) return false;
            return transition.TryInvoke(Environment.TickCount64, invoke.Invoke);
        }
        finally
        {
            Release(invoke);
            Release(command);
            Release(current);
            Release(walker);
            Release(ui);
        }
    }
}
