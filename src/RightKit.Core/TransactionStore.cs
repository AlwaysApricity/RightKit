using System.Text;
using System.Text.Json;

namespace RightKit.Core;

public sealed record HistoryItem(string Id, string Label, DateTimeOffset Time, bool Undone, int Count);
public sealed record HistoryValue(string Path, string Name, RegistrySnapshot Before,
    RegistrySnapshot After, RegistrySnapshot? Current);

/// <summary>
/// One durable, value-level undo log per batch. The history file is the commit
/// marker. Until it is atomically replaced, recovery reverses attempted writes.
/// </summary>
public sealed class TransactionStore
{
    private sealed record Change(string Path, string Name, RegistrySnapshot Before, RegistrySnapshot After);
    private sealed record Backup(HistoryItem Item, Change[] Changes, string? BeforeLayout,
        string? AfterLayout, string[] CreatedKeys);
    private sealed record Journal(Backup Batch, bool Undo, int Attempted, string[] MissingKeys);

    private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly string _directory;
    private readonly string _history;
    private readonly string _layout;
    private readonly string _pending;
    private readonly ITransactionRegistry _registry;

    public TransactionStore(string directory) : this(directory, new UserMenuRegistry()) { }

    internal TransactionStore(string directory, ITransactionRegistry registry)
    {
        _directory = Path.GetFullPath(directory);
        _history = Path.Combine(_directory, "history");
        _layout = Path.Combine(_directory, "layout.json");
        _pending = Path.Combine(_directory, "pending.json");
        _registry = registry;
    }

    public static RegistryEdit Capture(RegistryEdit edit) => Capture(edit, new UserMenuRegistry());

    internal static RegistryEdit Capture(RegistryEdit edit, ITransactionRegistry registry)
    {
        Target(edit);
        return edit.Expected is not null ? edit : edit with { Expected = registry.Read(edit.Path, edit.Name) };
    }

    public string ReadLayout() => File.Exists(_layout) ? File.ReadAllText(_layout, Utf8) : "";

    public IReadOnlyList<HistoryItem> History() => Backups().Select(b => b.Item).ToArray();

    // A null Current means the value could not be inspected. An absent value
    // has a non-null snapshot with Value == null, just as at draft time.
    public IReadOnlyList<HistoryValue> Describe(string id)
    {
        var batch = Load<Backup>(HistoryPath(id));
        ValidateBatch(batch);
        if (batch.Item.Id != id) throw new InvalidDataException("Mismatched history ID.");
        List<HistoryValue> result = [];
        foreach (var change in batch.Changes)
        {
            RegistrySnapshot? current;
            try { current = _registry.Read(change.Path, change.Name); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                current = null;
            }
            result.Add(new(change.Path, change.Name, change.Before, change.After, current));
        }
        return result;
    }

    // False means the final values already matched. No transaction was committed.
    public bool Apply(string label, string expectedLayout, string newLayout, IReadOnlyList<RegistryEdit> edits,
        Action? verify = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(expectedLayout);
        ArgumentNullException.ThrowIfNull(newLayout);
        ArgumentNullException.ThrowIfNull(edits);
        using var gate = Enter();
        RecoverCore();
        bool layoutChanged = expectedLayout != newLayout;
        if (ReadLayout() != expectedLayout)
            throw Conflict(_layout);

        // Multiple gestures on a single value become one change, retaining
        // the first observed snapshot and the last desired result.
        var plan = new Dictionary<string, RegistryEdit>(IgnoreCase);
        foreach (var edit in edits)
        {
            Target(edit);
            var key = Address(edit.Path, edit.Name);
            plan[key] = plan.TryGetValue(key, out var prior) && prior.Expected is not null
                ? edit with { Expected = prior.Expected } : edit;
        }
        List<Change> changes = [];
        foreach (var edit in plan.Values)
        {
            var before = _registry.Read(edit.Path, edit.Name);
            UserMenuRegistry.Validate(edit.Path, edit.Name, before);
            if (edit.Expected is not null && edit.Expected != before)
                throw Conflict(edit.Path, edit.Name);
            var after = Target(edit);
            if (before != after)
                changes.Add(new(edit.Path, edit.Name, before, after));
        }
        if (!layoutChanged && changes.Count == 0) return false;

        var records = Backups();
        var number = records.Count == 0 ? 1L : checked(long.Parse(records[0].Item.Id[..16]) + 1);
        var id = FormattableString.Invariant($"{number:D16}-{Guid.NewGuid():N}");
        var item = new HistoryItem(id, label, DateTimeOffset.UtcNow, false, changes.Count + (layoutChanged ? 1 : 0));
        var batch = new Backup(item, [.. changes], layoutChanged ? expectedLayout : null,
            layoutChanged ? newLayout : null, Missing(changes));
        Execute(new(batch, false, 0, batch.CreatedKeys), records, verify);
        return true;
    }

    public void Undo(string id)
    {
        using var gate = Enter();
        RecoverCore();
        var records = Backups();
        var original = records.FirstOrDefault(b => b.Item.Id == id)
            ?? throw new InvalidOperationException("Unknown history item.");
        if (original.Item.Undone) return;
        var addresses = original.Changes.Select(v => Address(v.Path, v.Name)).ToHashSet(IgnoreCase);
        foreach (var newer in records.TakeWhile(b => b != original).Where(b => !b.Item.Undone))
        {
            if (original.AfterLayout != null && newer.AfterLayout != null)
                throw Conflict(_layout);
            foreach (var value in newer.Changes)
                if (addresses.Contains(Address(value.Path, value.Name)))
                    throw Conflict(value.Path, value.Name);
        }
        var journal = new Journal(original, true, 0, []);
        Execute(journal with { MissingKeys = Missing(Steps(journal)) }, records);
    }

    public void Recover()
    {
        using var gate = Enter();
        RecoverCore();
    }

    private static string Address(string path, string name) => path + '\0' + name;
    private static InvalidOperationException Conflict(string path, string? name = null)
        => new(name is null ? path : $@"HKCU\{path}\{name}");

    private static RegistrySnapshot Target(RegistryEdit edit)
    {
        // Only a recorded inverse operation may restore the default by
        // deleting this value. Forward edits always carry inventory evidence.
        if (edit.Path == Coodesker.ConfigPath &&
            (edit.Value == null || !Coodesker.ValidVisibility(edit.Expected)))
            throw new ArgumentException("Invalid Coodesker visibility edit.");
        var result = edit.Value is null ? new RegistrySnapshot(null)
            : new RegistrySnapshot(edit.Value, edit.Expand, edit.DWord);
        UserMenuRegistry.Validate(edit.Path, edit.Name, result);
        return result;
    }

    private static Change[] Steps(Journal journal) => journal.Undo
        ? journal.Batch.Changes.Reverse().Select(v => new Change(v.Path, v.Name, v.After, v.Before)).ToArray()
        : journal.Batch.Changes;

    private static IEnumerable<string> Prefixes(string path)
    {
        if (path == Coodesker.ConfigPath) yield break;
        yield return path;
        if (IgnoreCase.Equals(path, UserMenuRegistry.Blocked)) yield break;
        for (var i = path.LastIndexOf('\\'); i >= UserMenuRegistry.Classes.Length; i = path.LastIndexOf('\\', i - 1))
            yield return path[..i];
    }

    private string[] Missing(IEnumerable<Change> changes) => changes
        .Where(c => c.After.Value != null).SelectMany(c => Prefixes(c.Path))
        .Distinct(IgnoreCase).Where(p => !_registry.KeyExists(p)).ToArray();

    private void Prune(IEnumerable<Change> changes, IEnumerable<string> created)
    {
        // Restrict cleanup to paths reached by actual deletions. A key created
        // by another application before the batch must survive even if empty.
        var owned = created.ToHashSet(IgnoreCase);
        foreach (var key in changes.Where(c => c.After.Value == null).SelectMany(c => Prefixes(c.Path))
                     .Where(owned.Contains).Distinct(IgnoreCase).OrderByDescending(p => p.Length))
            _registry.PruneEmptyKey(key);
    }

    private void Check(Change change)
    {
        if ((change.Path == Coodesker.ConfigPath && !_registry.KeyExists(change.Path)) ||
            _registry.Read(change.Path, change.Name) != change.Before)
            throw Conflict(change.Path, change.Name);
    }

    private void Execute(Journal journal, List<Backup> history, Action? verify = null)
    {
        var steps = Steps(journal);
        var batch = journal.Batch;
        var oldLayout = journal.Undo ? batch.AfterLayout : batch.BeforeLayout;
        var newLayout = journal.Undo ? batch.BeforeLayout : batch.AfterLayout;
        if (oldLayout != null && ReadLayout() != oldLayout) throw Conflict(_layout);
        foreach (var step in steps) Check(step);
        var committed = batch with { Item = batch.Item with { Undone = journal.Undo } };
        var target = HistoryPath(committed.Item.Id);

        // No writes are allowed until a complete backup has been flushed.
        Save(_pending, journal);
        try
        {
            for (int i = 0; i < steps.Length; ++i)
            {
                var step = steps[i];
                Check(step);
                var next = journal with { Attempted = i + 1 };
                Save(_pending, next);
                journal = next;
                _registry.WriteChecked(step.Path, step.Name, step.Before, step.After);
                if (_registry.Read(step.Path, step.Name) != step.After)
                    throw Conflict(step.Path, step.Name);
            }
            Prune(steps, history.Where(b => !b.Item.Undone).SelectMany(b => b.CreatedKeys));
            if (newLayout != null)
            {
                if (ReadLayout() != oldLayout) throw Conflict(_layout);
                var next = journal with { Attempted = steps.Length + 1 };
                Save(_pending, next);
                journal = next;
                WriteLayout(newLayout);
                if (ReadLayout() != newLayout) throw Conflict(_layout);
            }
            // A valid HKCU write can still be masked in the merged shell view.
            // Verify the visible registration while rollback is still possible.
            verify?.Invoke();
            Save(target, committed);
        }
        catch
        {
            RollBack(journal);
            throw;
        }
        // The durable commit marker already exists. A stale journal can
        // safely be discarded on the next startup if deletion is interrupted.
        try { File.Delete(_pending); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void RecoverCore()
    {
        if (!File.Exists(_pending)) return;
        var journal = Load<Journal>(_pending);
        ValidateBatch(journal.Batch);
        if (journal.Attempted < 0 || journal.Attempted > journal.Batch.Changes.Length
                + (journal.Batch.AfterLayout == null ? 0 : 1))
            throw new InvalidDataException("Invalid recovery progress.");
        var target = HistoryPath(journal.Batch.Item.Id);
        if (File.Exists(target) && Load<Backup>(target).Item.Undone == journal.Undo)
            File.Delete(_pending);
        else
            RollBack(journal);
    }

    private void RollBack(Journal journal)
    {
        var steps = Steps(journal);
        var batch = journal.Batch;
        List<Exception> errors = [];
        if (journal.Attempted > steps.Length)
        {
            try
            {
                var before = journal.Undo ? batch.AfterLayout : batch.BeforeLayout;
                var after = journal.Undo ? batch.BeforeLayout : batch.AfterLayout;
                string current = ReadLayout();
                if (current == after) WriteLayout(before!);
                else if (current != before) throw Conflict(_layout);
            }
            catch (Exception ex) { errors.Add(ex); }
        }
        var attempted = steps.Take(journal.Attempted).Reverse().ToArray();
        foreach (var step in attempted)
        {
            try
            {
                var current = _registry.Read(step.Path, step.Name);
                if (current == step.Before) continue;
                if (current != step.After) throw Conflict(step.Path, step.Name);
                _registry.WriteChecked(step.Path, step.Name, step.After, step.Before);
                Check(step);
            }
            catch (Exception ex) { errors.Add(ex); }
        }
        try
        {
            Prune(attempted.Select(s => s with { After = s.Before }), journal.MissingKeys);
        }
        catch (Exception ex) { errors.Add(ex); }
        if (errors.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors.Select(e => e.Message)),
                new AggregateException(errors));
        File.Delete(_pending);
    }

    private FileStream Enter()
    {
        Directory.CreateDirectory(_history);
        return new FileStream(Path.Combine(_directory, "store.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }

    private string HistoryPath(string id)
    {
        if (id.Length != 49 || id[16] != '-' || !id[..16].All(char.IsAsciiDigit)
            || !Guid.TryParseExact(id[17..], "N", out _))
            throw new InvalidDataException("Invalid history ID.");
        return Path.Combine(_history, id + ".json");
    }

    private void ValidateBatch(Backup batch)
    {
        HistoryPath(batch.Item.Id);
        if ((batch.BeforeLayout is null) != (batch.AfterLayout is null))
            throw new InvalidDataException("Incomplete layout backup.");
        foreach (var step in batch.Changes)
        {
            UserMenuRegistry.Validate(step.Path, step.Name, step.Before);
            UserMenuRegistry.Validate(step.Path, step.Name, step.After);
            if (step.Path == Coodesker.ConfigPath && step.After.Value == null)
                throw new InvalidDataException("Invalid Coodesker visibility backup.");
        }
    }

    private List<Backup> Backups()
    {
        List<Backup> result = [];
        if (!Directory.Exists(_history)) return result;
        foreach (var file in Directory.EnumerateFiles(_history, "*.json").OrderDescending(StringComparer.Ordinal))
        {
            var batch = Load<Backup>(file);
            ValidateBatch(batch);
            if (!IgnoreCase.Equals(file, HistoryPath(batch.Item.Id)))
                throw new InvalidDataException("Mismatched history ID.");
            result.Add(batch);
        }
        return result;
    }

    private static T Load<T>(string file) where T : class
        => JsonSerializer.Deserialize<T>(File.ReadAllBytes(file)) ?? throw new InvalidDataException(file);

    private void WriteLayout(string content)
    {
        if (content.Length == 0) File.Delete(_layout);
        else WriteAtomic(_layout, Utf8.GetBytes(content));
    }

    private static void Save<T>(string file, T data)
        => WriteAtomic(file, JsonSerializer.SerializeToUtf8Bytes(data));

    private static void WriteAtomic(string file, byte[] data)
    {
        string temp = file + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(data);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, file, overwrite: true);
    }
}
