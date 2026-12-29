using RightKit.Core;
using System.Runtime.InteropServices;
using System.Text;

namespace RightKit.ClassicProbe;

internal static class Program
{
    private const uint InitMenuPopup = 0x0117, ByPosition = 0x0400;
    private sealed class ProbeFailure(string message) : Exception(message) { }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Any(arg => arg is not ("code" or "terminal" or "chatgpt" or "git" or "trae" or "idea" or "huorong")))
                throw new ProbeFailure("Unknown requirement. See tests/ClassicProbe/README.md.");
            string? root = Path.GetPathRoot(Path.GetTempPath());
            Check(root is { Length: 3 } && char.IsAsciiLetter(root[0]) &&
                new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable,
                "A local temporary directory is required.");
            var sample = Directory.CreateTempSubdirectory("RK样本");
            bool found;
            try { found = Inspect(sample, args); }
            finally { sample.Delete(recursive: false); }
            if (!found)
            {
                Console.WriteLine("SKIP 7-Zip submenu unavailable for folders in the classic Shell menu.");
                return 77;
            }
            Console.WriteLine("PASS 7-Zip offers both .7z and .zip for the Unicode sample folder. Menu declined and released.");
            return 0;
        }
        catch (ProbeFailure e)
        {
            Console.Error.WriteLine("FAIL " + e.Message);
        }
        catch (Exception e)
        {
            // Shell errors can contain personal paths or third-party command names.
            Console.Error.WriteLine($"FAIL ClassicProbe ({e.GetType().Name}, 0x{e.HResult:X8}).");
        }
        return 1;
    }

    private static bool Inspect(DirectoryInfo sample, string[] required)
    {
        nint ownerHandle = 0, menuHandle = 0;
        bool found = false, inspected = false;
        bool shown = ClassicShellMenu.Show(Scene.Folder, [sample.FullName], new(0, 0), (owner, menu) =>
        {
            Check(ownerHandle == 0, "Unexpected second approval request.");
            Check(owner != 0 && GetWindowThreadProcessId(owner, out var pid) == GetCurrentThreadId() &&
                pid == Environment.ProcessId && !IsWindowVisible(owner), "Expected our own hidden STA window.");
            ownerHandle = owner;
            menuHandle = menu;
            int count = GetMenuItemCount(menu);
            Check(count is > 0 and <= ushort.MaxValue, "Missing or invalid root menu.");
            // Check only explicitly requested apps. Do not dump third-party captions or file names.
            var captions = Enumerable.Range(0, count).Select(i => Caption(menu, i)).ToArray();
            bool Has(params string[] tokens) => captions.Any(label =>
                tokens.Any(token => label.Contains(token, StringComparison.OrdinalIgnoreCase)));
            bool Present(string app) => app switch
            {
                "code" => Has(" Code ", "with Code", "Visual Studio Code", "VS Code"),
                "terminal" => Has("终端", "終端", "Terminal"),
                "chatgpt" => Has("ChatGPT"),
                "git" => Has("Git GUI", "Git Bash"),
                "trae" => Has("TRAE"),
                "idea" => Has("IntelliJ IDEA"),
                "huorong" => Has("火绒", "火絨", "Huorong"),
                _ => false
            };
            var absent = required.Where(app => !Present(app)).ToArray();
            Check(absent.Length == 0, $"Missing required commands: {string.Join(", ", absent)}");
            if (required.Length > 0) Console.WriteLine($"PASS command inventory: {string.Join(", ", required)}");

            for (int index = 0; index < count; index++)
            {
                if (!Caption(menu, index).StartsWith("7-Zip", StringComparison.OrdinalIgnoreCase)) continue;
                nint child = GetSubMenu(menu, index);
                if (child == 0) continue;
                found = true;
                // Only our hidden window receives this notification. The low word
                // is the parent's item index, the high word is zero (not a system menu).
                SendMessageW(owner, InitMenuPopup, child, index);
                int commands = GetMenuItemCount(child);
                Check(commands > 0, "7-Zip submenu remained empty after initialization.");
                bool sevenZip = false, zip = false;
                for (int i = 0; i < commands; i++)
                {
                    var text = Caption(child, i);
                    sevenZip |= text.Contains(sample.Name + ".7z", StringComparison.OrdinalIgnoreCase);
                    zip |= text.Contains(sample.Name + ".zip", StringComparison.OrdinalIgnoreCase);
                }
                Check(sevenZip, "Expected an archive named after the sample folder with a .7z extension.");
                Check(zip, "Expected an archive named after the sample folder with a .zip extension.");
                break;
            }
            Check(!IsWindowVisible(owner), "The menu owner became visible before approval.");
            inspected = true;
            return false; // Never enter TrackPopupMenuEx or authorize a command.
        });
        Check(inspected && !shown, "The classic menu did not reach and honor the approval gate.");
        Check(!IsWindow(ownerHandle) && !IsMenu(menuHandle), "The declined window or menu was not released.");
        Check(!sample.EnumerateFileSystemInfos().Any(), "The sample folder is no longer empty.");
        return found;
    }

    private static string Caption(nint menu, int index)
    {
        var text = new StringBuilder(1024);
        GetMenuStringW(menu, (uint)index, text, text.Capacity, ByPosition);
        return text.ToString().Split('\t')[0].Replace("&", "").Trim();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new ProbeFailure(message);
    }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsMenu(nint menu);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll")] private static extern nint GetSubMenu(nint menu, int position);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageW(nint hwnd, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetMenuStringW(nint menu, uint index, StringBuilder text, int capacity, uint flags);
}
