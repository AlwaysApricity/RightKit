namespace RightKit.Core;

/// <summary>Shares short-lived, unedited Shell snapshots between navigation and search.</summary>
public sealed class MenuInventory
{
    internal const int LifetimeMs = 5000;
    internal const int Capacity = 48;
    internal const int Parallelism = 3;

    private readonly object _gate = new();
    private readonly SemaphoreSlim _workers = new(Parallelism);
    private readonly Dictionary<Scope, Read> _reads = [];
    private readonly Func<Scope, IReadOnlyList<MenuEntry>> _scan;
    private readonly Func<long> _ticks;
    private readonly Action _invalidateModern;
    private int _generation;

    private sealed class Read
    {
        public Task<IReadOnlyList<MenuEntry>> Work = null!;
        public int Waiters;
        public long? CompletedAt;
    }

    public MenuInventory() : this(scope => scope.Surface == Surface.Classic
        ? ClassicMenus.Scan(scope.Scene, scope.Extension)
        : ModernMenus.Scan(scope.Scene, scope.Extension), () => Environment.TickCount64, ModernMenus.Invalidate) { }

    internal MenuInventory(Func<Scope, IReadOnlyList<MenuEntry>> scan, Func<long> ticks, Action invalidateModern)
    {
        _scan = scan;
        _ticks = ticks;
        _invalidateModern = invalidateModern;
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _reads.Clear();
            _generation++;
            _invalidateModern();
        }
    }

    // Array properties of records compare by reference. Identical snapshots
    // must not disturb selection, scroll position or typing on window return.
    public static bool SameEntries(IReadOnlyList<MenuEntry> previous, IReadOnlyList<MenuEntry> current)
    {
        if (previous.Count != current.Count) return false;
        for (var i = 0; i < current.Count; i++)
        {
            var a = previous[i];
            var b = current[i];
            if (!a.Locations.SequenceEqual(b.Locations) ||
                !a.HandlerRegistrations.SequenceEqual(b.HandlerRegistrations) ||
                a != (b with { Locations = a.Locations, HandlerRegistrations = a.HandlerRegistrations }))
                return false;
        }
        return true;
    }

    public async Task<IReadOnlyList<MenuEntry>> ReadAsync(Scope scope, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (scope.Surface is not (Surface.Classic or Surface.Modern)) return [];
        bool typed = scope.Scene is Scene.Extension or Scene.OpenWith ||
            scope.Surface == Surface.Modern && scope.Scene is Scene.Multi or Scene.Mixed;
        scope = scope with { Extension = typed ? ClassicMenus.FileType(scope.Extension) : "" };

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Read read;
            int generation;
            lock (_gate)
            {
                generation = _generation;
                if (!_reads.TryGetValue(scope, out var current) ||
                    current.CompletedAt is long at && _ticks() - at >= LifetimeMs)
                {
                    _reads[scope] = read = new Read { Waiters = 1 };
                    read.Work = Task.Run(() => LoadAsync(scope, read));
                }
                else
                {
                    read = current;
                    read.Waiters++;
                }
            }

            try
            {
                // A canceled search must not cancel a scan still needed by the editor.
                var result = await read.Work.WaitAsync(cancellationToken).ConfigureAwait(false);
                lock (_gate)
                    if (generation == _generation) return result;
                // An apply/undo/refresh superseded the scan. Join the new generation.
            }
            finally
            {
                lock (_gate) read.Waiters--;
            }
        }
    }

    private async Task<IReadOnlyList<MenuEntry>> LoadAsync(Scope scope, Read read)
    {
        await _workers.WaitAsync().ConfigureAwait(false);
        try
        {
            lock (_gate)
            {
                if (_reads.GetValueOrDefault(scope) != read) return [];
                if (read.Waiters == 0)
                {
                    _reads.Remove(scope);
                    return [];
                }
            }

            var result = Array.AsReadOnly(_scan(scope).ToArray());
            lock (_gate)
            {
                if (_reads.GetValueOrDefault(scope) != read) return [];
                read.CompletedAt = _ticks();
                // Evict only completed reads, never another scope's shared work.
                if (_reads.Count > Capacity)
                {
                    var completed = _reads.Where(x => x.Value.CompletedAt.HasValue);
                    if (completed.Count() > Capacity) _reads.Remove(completed.MinBy(x => x.Value.CompletedAt).Key);
                }
            }
            return result;
        }
        finally
        {
            lock (_gate)
                if (read.CompletedAt == null && _reads.GetValueOrDefault(scope) == read) _reads.Remove(scope);
            _workers.Release();
        }
    }
}
