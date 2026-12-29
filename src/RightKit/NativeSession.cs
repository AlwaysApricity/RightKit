using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RightKit.Core;

namespace RightKit;

// Tokens never leave this invocation of QueryContextMenu. In particular,
// there is no persisted command number, executable or command line to replay.
internal sealed record NativeNode(int Token, string Name, string Verb, bool Submenu = false,
    bool Enabled = true, bool Separator = false, bool Checked = false, string Icon = "");

internal sealed class NativeSession : IDisposable
{
    private sealed record Selection(Scene Scene, string[] Paths);
    private readonly Process host;
    private readonly SemaphoreSlim gate = new(1);
    private readonly CancellationTokenSource closed = new();
    private int disposed;
    private bool invoking;
    public NativeNode[] Root { get; private set; } = [];

    private NativeSession(Process process) => host = process;

    // Anonymous pipes are private to a single child. All blocking I/O stays
    // off the dispatcher, including cancellation when an extension hangs.
    public static Task<NativeSession?> OpenAsync(Scene scene, string[] paths, CancellationToken cancel) =>
        Task.Run<NativeSession?>(() =>
        {
            if (cancel.IsCancellationRequested) return null;
            NativeSession? session = null;
            try
            {
                var start = new ProcessStartInfo(Environment.ProcessPath!, "--native-session")
                {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppContext.BaseDirectory,
                    RedirectStandardInput = true, RedirectStandardOutput = true,
                    StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
                };
                session = new NativeSession(Process.Start(start) ?? throw new InvalidOperationException());
                session.Root = session.Read(JsonSerializer.Serialize(new Selection(scene, paths)), cancel);
                if (session.Root.Any(item => !item.Separator) && !cancel.IsCancellationRequested) return session;
            }
            catch (Exception) { /* Unsupported selection or an extension failed to load. */ }
            session?.Dispose();
            return null;
        });

    private void Stop()
    {
        try { if (!host.HasExited) host.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private NativeNode[] Read(string request, CancellationToken cancel)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel, closed.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var guard = deadline.Token.Register(Stop);
        deadline.Token.ThrowIfCancellationRequested();
        host.StandardInput.WriteLine(request);
        var result = host.StandardOutput.ReadLine() ?? throw new EndOfStreamException();
        deadline.Token.ThrowIfCancellationRequested();
        return JsonSerializer.Deserialize<NativeNode[]>(result) ?? throw new InvalidDataException();
    }

    public async Task<NativeNode[]> ExpandAsync(int token, CancellationToken cancel)
    {
        await gate.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(closed.IsCancellationRequested || invoking, this);
            return await Task.Run(() => Read($"expand {token}", cancel), cancel).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    public async Task<bool> InvokeAsync(int token, CancellationToken cancel = default)
    {
        await gate.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            if (closed.IsCancellationRequested || invoking) return false;
            invoking = true;
            // Shell verbs can own modal UI (properties, Open with, etc.).
            // Never terminate an invocation because it outlives its popup.
            return await Task.Run(async () =>
            {
                if (closed.IsCancellationRequested || cancel.IsCancellationRequested) return false;
                host.StandardInput.WriteLine($"invoke {token}");
                // The helper writes just one short status and exits. Detach
                // from a long-running dialog without killing or retrying it.
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                try { await host.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return true; }
                return host.StandardOutput.ReadLine() == "ok";
            }).ConfigureAwait(false);
        }
        catch (Exception) { return false; }
        finally { gate.Release(); }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        _ = closed.CancelAsync();
        _ = Task.Run(async () =>
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                host.StandardInput.Close();
                if (!host.WaitForExit(1500) && !invoking) Stop();
            }
            catch (Exception) { if (!invoking) Stop(); }
            finally { host.Dispose(); gate.Release(); }
        });
    }

    internal static void Run()
    {
        if (!Console.IsInputRedirected || !Console.IsOutputRedirected) return;
        using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        if (input.ReadLine() is not { Length: > 0 } request ||
            JsonSerializer.Deserialize<Selection>(request) is not { Paths.Length: > 0 and <= MenuTarget.MaxSelection } target ||
            target.Paths.Any(string.IsNullOrWhiteSpace)) return;
        if (target.Scene is Scene.Background or Scene.Desktop)
        {
            if (target.Paths.Length != 1 || ExplorerTarget.Classify(target.Paths)?.Scene is not (Scene.Folder or Scene.Drive))
                return;
            if (target.Scene == Scene.Desktop && !string.Equals(Path.TrimEndingDirectorySeparator(target.Paths[0]),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), StringComparison.OrdinalIgnoreCase))
                return;
        }
        else if (ExplorerTarget.Classify(target.Paths)?.Scene != target.Scene) return;

        ClassicShellMenu.Serve(target.Scene, target.Paths, (root, expand, invoke) =>
        {
            output.WriteLine(JsonSerializer.Serialize(root));
            while (input.ReadLine() is { } line)
            {
                var parts = line.Split(' ');
                if (parts.Length != 2 || !int.TryParse(parts[1], out int token)) return false;
                if (parts[0] == "expand") output.WriteLine(JsonSerializer.Serialize(expand(token)));
                else if (parts[0] == "invoke")
                {
                    output.WriteLine(invoke(token) ? "ok" : "failed");
                    return true;
                }
                else return false;
            }
            return true;
        });
    }
}
