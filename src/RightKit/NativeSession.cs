using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RightKit.Core;

namespace RightKit;

internal sealed class NativeSession : IDisposable
{
    private sealed record Selection(Scene Scene, string[] Paths, ModernMenus.Candidate[]? Commands = null,
        Surface? Preview = null, bool ExpectPackaged = false);
    private static int discovering;
    private readonly Process host;
    private readonly SemaphoreSlim gate = new(1);
    private readonly CancellationTokenSource closed = new();
    private int disposed;
    private bool invoking;
    public NativeNode[] Root { get; private set; } = [];

    private NativeSession(Process process) => host = process;

    // PackageManager queries cannot be cancelled. Allow at most one outstanding
    // discovery, even if it stalls and the user repeatedly opens new menus.
    private static async Task<ModernMenus.Candidate[]> CandidatesAsync(Scene scene, string[] paths,
        CancellationToken cancel)
    {
        if (Interlocked.Exchange(ref discovering, 1) != 0) return [];
        var scan = Task.Run(() =>
        {
            try { return ModernMenus.Candidates(scene, paths); }
            catch (Exception) { return Array.Empty<ModernMenus.Candidate>(); }
            finally { Volatile.Write(ref discovering, 0); }
        });
        try { return await scan.WaitAsync(TimeSpan.FromMilliseconds(350), cancel).ConfigureAwait(false); }
        catch (TimeoutException) { return []; } // The classic menu remains available.
    }

    // Anonymous pipes are private to a single child. All blocking I/O stays
    // off the dispatcher, including cancellation when an extension hangs.
    internal static async Task<NativeNode[]?> PreviewAsync(Scope scope, string[] paths, bool expectPackaged, CancellationToken cancel)
    {
        var scene = scope.Scene == Scene.Extension ? Scene.File : scope.Scene;
        using var session = await OpenAsync(scene, paths, cancel, scope.Surface, expectPackaged).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        return session?.Root;
    }

    public static Task<NativeSession?> OpenAsync(Scene scene, string[] paths, CancellationToken cancel) =>
        OpenAsync(scene, paths, cancel, preview: null, expectPackaged: false);

    private static Task<NativeSession?> OpenAsync(Scene scene, string[] paths, CancellationToken cancel,
        Surface? preview, bool expectPackaged) =>
        Task.Run<NativeSession?>(async () =>
        {
            if (cancel.IsCancellationRequested) return null;
            NativeSession? session = null;
            try
            {
                var commands = preview != null ? null : await CandidatesAsync(scene, paths, cancel).ConfigureAwait(false);
                cancel.ThrowIfCancellationRequested();
                var request = JsonSerializer.Serialize(new Selection(scene, paths, commands, preview, expectPackaged));
                var start = new ProcessStartInfo(Environment.ProcessPath!, "--native-session")
                {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppContext.BaseDirectory,
                    RedirectStandardInput = true, RedirectStandardOutput = true,
                    StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
                };
                session = new NativeSession(Process.Start(start) ?? throw new InvalidOperationException());
                session.Root = session.Read(request, cancel);
                if (!cancel.IsCancellationRequested && (preview == Surface.Modern || session.Root.Any(item => !item.Separator)))
                    return session;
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

    private NativeNode[] Read(string request, CancellationToken cancel) =>
        JsonSerializer.Deserialize<NativeNode[]>(Exchange(request, cancel)) ?? throw new InvalidDataException();

    private string Exchange(string request, CancellationToken cancel)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel, closed.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var guard = deadline.Token.Register(Stop);
        deadline.Token.ThrowIfCancellationRequested();
        host.StandardInput.WriteLine(request);
        var result = host.StandardOutput.ReadLine() ?? throw new EndOfStreamException();
        deadline.Token.ThrowIfCancellationRequested();
        return result;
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
            return await Task.Run(async () =>
            {
                // State checks still have the short, cancellable RPC deadline.
                // The helper cannot invoke until the kill guard has been removed.
                if (Exchange($"invoke {token}", cancel) != "ready") return false;
                if (closed.IsCancellationRequested || cancel.IsCancellationRequested) return false;
                invoking = true;
                host.StandardInput.WriteLine("commit");
                // Only a committed Shell command may own long-running modal UI.
                // Detach without killing it or retrying the operation.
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

        // A preview has no command channel. Exit immediately after sending
        // the first level, even if more data was written to the pipe.
        if (target.Preview != null)
        {
            bool folderView = target.Scene is Scene.Folder or Scene.Desktop or Scene.Background;
            if (folderView && target.Preview != Surface.Classic ||
                !folderView && target.Scene is not (Scene.Drive or Scene.File or Scene.Multi or Scene.Mixed) ||
                MenuTarget.FromPaths(target.Paths, new Layout()) == null) return;
            if (target.Preview == Surface.Modern)
            {
                var candidates = ModernMenus.Candidates(target.Scene, target.Paths);
                var visible = ClassicShellMenu.PreviewModern(target.Scene, target.Paths, candidates);
                output.WriteLine(JsonSerializer.Serialize(visible));
                return;
            }
            if (target.Preview != Surface.Classic) return;
            NativeNode[] snapshot = [];
            void ReadSelection() => ClassicShellMenu.Serve(target.Scene, target.Paths, (root, _, _) =>
            {
                snapshot = root;
                return true;
            }, ready: () => false, previewOnly: true);
            ReadSelection();
            // On a cold host the first full query may initialise packaged
            // verbs without including them. Retry once in this STA,
            // under the same deadline. Never append unrelated modern verbs.
            if (target.ExpectPackaged && snapshot.Length != 0 && !snapshot.Any(n => Guid.TryParse(n.Verb, out _)))
                ReadSelection();
            output.WriteLine(JsonSerializer.Serialize(snapshot));
            return;
        }

        bool Ready()
        {
            output.WriteLine("ready");
            return input.ReadLine() == "commit";
        }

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
        }, target.Commands, Ready);
    }
}
