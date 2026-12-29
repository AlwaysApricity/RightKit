using RightKit.Core;

namespace RightKit.Tests;

public static class SendToTests
{
    public static void Run()
    {
        using var fixture = new Fixture();
        foreach (var extension in new[] { ".LNK", ".DeskLink", ".ZFSendToTarget" })
            RoundTrip(fixture, extension);
        Restrictions(fixture);
        Conflict(fixture);
        Interruption(fixture);
    }

    private static void RoundTrip(Fixture f, string extension)
    {
        string leaf = "测试 target" + extension, path = f.Add(leaf);
        if (extension != ".LNK") File.WriteAllBytes(path, []);
        byte[] expected = File.ReadAllBytes(path);
        string target = f.Add("original" + extension + ".txt");
        var edit = f.Plan(leaf, true);
        Check(File.Exists(path) && File.Exists(target));
        Check(edit.Path == SendToTargets.EditPath && SendToTargets.IsHidden(edit.Value));
        f.Store.Apply("hide", "", "", [edit]);
        var item = f.Store.History()[0];
        Check(!File.Exists(path) && File.ReadAllText(target) == "opaque fixture");
        var hidden = f.Row(leaf);
        Check(hidden.Hidden && hidden.Can(Capability.Hide));
        Check(File.ReadAllBytes(hidden.Source).SequenceEqual(expected));
        var details = f.Store.Describe(item.Id).Single();
        Check(details.Current == details.After && details.Current != details.Before);
        f.Store.Apply("show", "", "", [f.Plan(leaf, false)]);
        Check(File.ReadAllBytes(path).SequenceEqual(expected));
        f.Store.Undo(f.Store.History()[0].Id);
        Check(!File.Exists(path));
        f.Store.Undo(item.Id);
        Check(File.ReadAllBytes(path).SequenceEqual(expected) && !File.Exists(hidden.Source));
    }

    private static void Restrictions(Fixture f)
    {
        f.Add("link.url");
        Directory.CreateDirectory(Path.Combine(f.DirectoryPath, "directory.lnk"));
        Check(!f.Row("link.url").Can(Capability.Hide));
        Check(!f.Row("directory.lnk").Can(Capability.Hide));
        string locked = f.Add("in-use.lnk");
        var edit = f.Plan("in-use.lnk", true);
        using (File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Check(!f.Row("in-use.lnk").Can(Capability.Hide));
            Throws<IOException>(() => f.Store.Apply("locked", "", "", [edit]));
        }
        Check(File.ReadAllText(locked) == "opaque fixture");
        string hidden = f.Add("hidden.lnk");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        Check(!f.Row("hidden.lnk").Can(Capability.Hide));
        Throws<InvalidOperationException>(() => new SendToTargets(@"\\invalid\share\SendTo"));
        foreach (var unsafeName in new[] { @"..\other.lnk", "x.url", "bad:stream.lnk", "CON.lnk", @"C:\x.lnk" })
            Throws<ArgumentException>(() => f.Targets.Write(unsafeName, new("hidden:" + new string('A', 64))));
        var target = f.Add("symlink-target.txt");
        try { File.CreateSymbolicLink(Path.Combine(f.DirectoryPath, "redirect.lnk"), target); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Non-developer Windows accounts may not have symlink privileges.
            return;
        }
        Check(!f.Row("redirect.lnk").Can(Capability.Hide));
        Check(File.ReadAllText(target) == "opaque fixture");
    }

    private static void Conflict(Fixture f)
    {
        const string leaf = "replace.lnk";
        string source = f.Add(leaf);
        var old = f.Plan(leaf, true);
        // A replacement with identical bytes must still fail the identity check.
        File.Move(source, source + ".old");
        f.Add(leaf);
        Throws<InvalidOperationException>(() => f.Store.Apply("stale", "", "", [old]));
        Check(File.Exists(source));
        f.Store.Apply("hide", "", "", [f.Plan(leaf, true)]);
        string backup = f.Row(leaf).Source;
        string id = f.Store.History()[0].Id;
        File.AppendAllText(backup, " changed");
        Throws<InvalidOperationException>(() => f.Store.Undo(id));
        Check(!File.Exists(source) && File.ReadAllText(backup).EndsWith(" changed"));
        Check(!f.Row(leaf).Can(Capability.Hide));
    }

    private static void Interruption(Fixture f)
    {
        const string leaf = "interrupted.lnk";
        string source = f.Add(leaf);
        var edit = f.Plan(leaf, true);
        Throws<InvalidOperationException>(() => f.Store.Apply("failed", "", "", [edit], () =>
        {
            Check(!File.Exists(source));
            File.WriteAllText(source, "external creation");
            throw new IOException("Injected interruption");
        }));
        Check(File.ReadAllText(source) == "external creation");
        Check(!f.Row(leaf).Can(Capability.Hide));
        var reopened = f.OpenStore();
        Throws<InvalidOperationException>(reopened.Recover);
        File.Move(source, source + ".external");
        reopened.Recover();
        reopened.Recover();
        Check(File.ReadAllText(source) == "opaque fixture");
        Check(File.ReadAllText(source + ".external") == "external creation");
        Check(!reopened.History().Any(i => i.Label == "failed"));
    }

    private static void Check(bool ok)
    {
        if (!ok) throw new Exception("SendTo invariant failed.");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("RightKit-SendTo-");
        public string DirectoryPath { get; }
        public SendToTargets Targets { get; }
        public TransactionStore Store { get; }

        public Fixture()
        {
            DirectoryPath = _root.CreateSubdirectory("SendTo").FullName;
            Targets = new(DirectoryPath);
            Store = OpenStore();
        }

        public TransactionStore OpenStore() => new(Path.Combine(_root.FullName, "store"), new UserMenuRegistry(Targets));
        public string Add(string name)
        {
            string path = Path.Combine(DirectoryPath, name);
            File.WriteAllText(path, "opaque fixture");
            return path;
        }
        public MenuEntry Row(string leaf) => Targets.Scan().Single(item => item.Id.EndsWith(":" + leaf, StringComparison.Ordinal));
        public RegistryEdit Plan(string leaf, bool hide) => Targets.Plan(Row(leaf), hide);
        public void Dispose() => _root.Delete(recursive: true);
    }
}
