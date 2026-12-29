using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RightKit.Core;
using Windows.Graphics;

namespace RightKit;

/// <summary>
/// Classic Shell extensions load only in a disposable STA process, never while
/// scanning or in the tray manager. Paths are sent down a private pipe. A late
/// child cannot show a menu once Explorer has won the original click.
/// </summary>
internal static class ClassicHost
{
    private sealed record Selection(Scene Scene, string[] Paths, int X, int Y);

    internal static async Task Request(DirectMenuSession session, ExplorerTarget target, PointInt32 point,
        Func<DirectMenuRequest.Presentation?, bool> claim)
    {
        if (target.Scene is not (Scene.File or Scene.Folder or Scene.Drive or Scene.Multi or Scene.Mixed))
        {
            claim(null);
            return;
        }
        await Task.Run(async () =>
        {
            try
            {
                var start = new ProcessStartInfo(Environment.ProcessPath!, "--classic-host")
                {
                    WorkingDirectory = AppContext.BaseDirectory,
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true,
                    StandardInputEncoding = new UTF8Encoding(false),
                    StandardOutputEncoding = Encoding.UTF8
                };
                using var child = Process.Start(start) ?? throw new InvalidOperationException();
                using var input = child.StandardInput;
                using var output = child.StandardOutput;
                // Redirected anonymous pipe reads can block even after token
                // cancellation. Enforce a separate watchdog before approval.
                using var deadline = new CancellationTokenSource(2400);
                using var guard = deadline.Token.Register(() =>
                {
                    try { if (!child.HasExited) child.Kill(); }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                });
                var request = new Selection(target.Scene, target.Paths, point.X, point.Y);
                await input.WriteLineAsync(JsonSerializer.Serialize(request));
                await input.FlushAsync();
                string? response = await output.ReadLineAsync();
                guard.Dispose(); // wait for a racing timeout before attempting to grant presentation
                if (deadline.IsCancellationRequested || !nint.TryParse(response, out nint hwnd) ||
                    hwnd == 0 || child.HasExited) { claim(null); return; }
                var popup = new DirectMenuSession.ShellPopup(hwnd, (uint)child.Id);
                if (!popup.Owns(hwnd)) { claim(null); return; }
                try
                {
                    if (claim(new(() => session.SetShellPopup(popup), () =>
                    {
                        input.WriteLine("show");
                        input.Flush();
                    }))) await child.WaitForExitAsync();
                }
                finally { session.ClearShellPopup(popup); }
            }
            catch (Exception) { claim(null); }
        });
    }

    internal static void Run()
    {
        if (!Console.IsInputRedirected || !Console.IsOutputRedirected) return;
        using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        if (input.ReadLine() is not { Length: > 0 } json ||
            JsonSerializer.Deserialize<Selection>(json) is not { Paths.Length: > 0 and <= 512 } request ||
            request.Paths.Any(string.IsNullOrWhiteSpace) ||
            ExplorerTarget.Classify(request.Paths)?.Scene != request.Scene) return;

        ClassicShellMenu.Show(request.Scene, request.Paths, new PointInt32(request.X, request.Y), (hwnd, _) =>
        {
            output.WriteLine(hwnd.ToString());
            return input.ReadLine() == "show";
        });
    }
}
