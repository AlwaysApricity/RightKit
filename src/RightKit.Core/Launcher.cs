using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace RightKit.Core;

/// <summary>An opt-in verb. It never redirects the system's default right click.</summary>
public static class Launcher
{
    private static readonly (string Type, string Mode, string Argument)[] Verbs =
    [
        ("Directory", "Folder", "%1"), ("Directory\\Background", "Background", @"%V\."),
        ("*", "File", "%1"), ("Drive", "Drive", "%1.")
    ];

    public static IEnumerable<RegistryEdit> Plan(string previous, string program)
    {
        if (program.Length != 0 && (!Path.IsPathFullyQualified(program) || !File.Exists(program)
            || !string.Equals(Path.GetFileName(program), "RightKit.exe", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException(nameof(program));
        foreach (var verb in Verbs)
        {
            var key = $@"Software\Classes\{verb.Type}\shell\RightKit.Open";
            using var existing = Registry.CurrentUser.OpenSubKey(key);
            if (existing != null)
            {
                using var command = existing.OpenSubKey("command");
                if (previous.Length == 0 || command?.GetValue("") as string != Line(previous, verb.Mode, verb.Argument))
                    throw new InvalidOperationException("RightKit.Open");
            }
            bool remove = program.Length == 0;
            yield return new(key, "", remove ? null : "RightKit");
            yield return new(key, "Icon", remove ? null : $"\"{program}\",0");
            yield return new(key, "MultiSelectModel", remove ? null : "Single");
            yield return new(key + @"\command", "", remove ? null : Line(program, verb.Mode, verb.Argument));
        }
    }

    private static string Line(string program, string mode, string parameter) =>
        $"\"{program}\" --menu {mode} \"{parameter}\"";

    // Files dropped on RightKit.exe can be handled without a shell extension.
    // No command is launched until the user chooses a row in the popup.
    public static Scene? Classify(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return null;
        var directories = 0;
        foreach (var path in paths)
        {
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return null;
            if (Directory.Exists(path)) directories++;
            else if (!File.Exists(path)) return null;
        }
        if (paths.Count > 1) return directories == 0 ? Scene.Multi : directories == paths.Count ? null : Scene.Mixed;
        if (directories == 0) return Scene.File;
        return Path.GetPathRoot(paths[0]) == paths[0] ? Scene.Drive : Scene.Folder;
    }

    public static bool SafeProgram(string program) => Path.IsPathFullyQualified(program)
        && !program.StartsWith(@"\\", StringComparison.Ordinal)
        && program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && File.Exists(program);

    public static ProcessStartInfo Prepare(MenuEntry command, IReadOnlyList<string> paths)
    {
        if (command.Kind != EntryKind.Custom || command.Hidden || !SafeProgram(command.Program))
            throw new InvalidOperationException(nameof(command.Program));
        var info = new ProcessStartInfo(command.Program) { UseShellExecute = false };
        if (!string.IsNullOrWhiteSpace(command.WorkingDirectory)) info.WorkingDirectory = command.WorkingDirectory;
        IntPtr vector = CommandLineToArgvW("app " + command.Arguments, out int count);
        if (vector == IntPtr.Zero) throw new ArgumentException(nameof(command.Arguments));
        try
        {
            for (int i = 1; i < count; ++i)
            {
                var arg = Marshal.PtrToStringUni(Marshal.ReadIntPtr(vector, i * IntPtr.Size))!;
                if (arg is "{path}" or "{paths}")
                {
                    if (paths.Count == 0 || arg == "{path}" && paths.Count != 1)
                        throw new ArgumentException(nameof(paths));
                    foreach (var path in paths) info.ArgumentList.Add(path);
                }
                else if (arg == "--cd={path}" && paths.Count == 1) info.ArgumentList.Add("--cd=" + paths[0]);
                else if (arg.Contains("{path}") || arg.Contains("{paths}"))
                    throw new ArgumentException(nameof(command.Arguments));
                else info.ArgumentList.Add(arg);
            }
        }
        finally { LocalFree(vector); }
        if (paths.Count > 1 && !command.Arguments.Contains("{paths}"))
            throw new ArgumentException(nameof(paths));
        return info;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CommandLineToArgvW(string line, out int count);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
