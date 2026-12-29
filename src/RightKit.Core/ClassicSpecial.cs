using Microsoft.Win32;

namespace RightKit.Core;

public static partial class ClassicMenus
{
    private const string FileExts = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\";
    private const string Inactive = "RightKit.Disabled.";
    private static readonly string[] CreationValues = ["NullFile", "Data", "Command", "FileName", "Directory"];
    private static readonly string[] NewKeys = ["ShellNew", "-ShellNew", "ShellNew.DisabledByUser"];

    private static IReadOnlyList<MenuEntry> ReadNew(string? onlyExtension = null)
    {
        var rows = new List<MenuEntry>();
        IEnumerable<string> extensions = onlyExtension != null ? [onlyExtension] :
            Registry.ClassesRoot.GetSubKeyNames().Where(k => k == "Folder" || k.StartsWith('.'));
        foreach (string ext in extensions)
        {
            try
            {
                using var extension = Registry.ClassesRoot.OpenSubKey(ext);
                if (extension == null) continue;
                string prog = Read(extension);
                string[] bases = ValidSegment(prog) ? [ext, ext + "\\" + prog] : [ext];
                foreach (var root in bases)
                {
                    using var child = root == ext ? null : extension.OpenSubKey(prog);
                    if (root != ext && child == null) continue;
                    var parent = child ?? extension;
                    var keys = parent.GetSubKeyNames();
                    foreach (var suffix in NewKeys)
                    {
                        if (!keys.Contains(suffix, IgnoreCase)) continue;
                        string relative = root + "\\" + suffix;
                        using var key = parent.OpenSubKey(suffix);
                        if (key == null) continue;
                        var names = key.GetValueNames();
                        if (NewTemplateState(suffix, names, keys) is not { } state) continue;
                        string label = Resolve(Read(key, "ItemName"), "");
                        if (label.Length == 0 && ValidSegment(prog))
                            label = Resolve(Text(Registry.ClassesRoot, prog, "FriendlyTypeName"), Text(Registry.ClassesRoot, prog));
                        if (label.Length == 0) label = ext;
                        string source = SourceOf(relative);
                        var signature = state.CanToggle && UserTemplate(relative, source)
                            ? TemplateSignature(key, names, prog, state.Hidden) : null;
                        rows.Add(new MenuEntry
                        {
                            Scene = Scene.New, Kind = EntryKind.New, Id = "new:" + relative, Source = source,
                            Name = label == ext ? label : $"{MenuLabel(label)} ({ext})", Extension = ext,
                            Icon = Read(key, "IconPath"),
                            Command = Read(key, state.Hidden && !state.External ? Inactive + "Command" : "Command"),
                            Hidden = state.Hidden, ExternalDisabled = state.External, NewTemplateSignature = signature,
                            Caps = signature != null ? Capability.Hide : Capability.None, Locations = [nameof(Scene.New)]
                        });
                    }
                }
            }
            catch (Exception e) when (ReadError(e)) { /* file types may be transient */ }
        }
        return rows;
    }

    private static bool UserTemplate(string relative, string source)
    {
        var segments = relative.Split('\\');
        return segments.Length is 2 or 3 && segments.All(ValidSegment) && segments[^1] == "ShellNew"
            && segments[0].StartsWith('.') && NormalizeExtension(segments[0]).Length > 0
            && IgnoreCase.Equals(source, @"HKCU\" + Classes + relative)
            && !Registry.LocalMachine.OpenSubKeyExists(Classes + relative);
    }

    private static IReadOnlyList<MenuEntry> ReadSendTo()
    {
        try { return SendToTargets.ForUser().Scan(); }
        catch (Exception e) when (ReadError(e) || e is InvalidOperationException) { return []; }
    }

    private static IReadOnlyList<MenuEntry> ReadOpenWith(string ext)
    {
        string current = DefaultProgram(ext);
        string primary = current == "" ? "" : Text(Registry.ClassesRoot, current + @"\shell\open\command");
        var candidates = new HashSet<string>(IgnoreCase);
        var classes = new HashSet<string>(IgnoreCase);
        if (current.Length != 0) classes.Add(current);
        foreach (var (hive, root) in new[] { (Registry.CurrentUser, FileExts + ext), (Registry.ClassesRoot, ext) })
        {
            try
            {
                using var list = hive.OpenSubKey(root + @"\OpenWithList");
                if (list != null)
                {
                    foreach (string name in list.GetSubKeyNames()) candidates.Add(name);
                    foreach (string name in list.GetValueNames())
                        if (name.Length == 1) candidates.Add(Read(list, name));
                }
                using var ids = hive.OpenSubKey(root + @"\OpenWithProgids");
                if (ids != null)
                    foreach (string id in ids.GetValueNames().Where(ValidSegment)) classes.Add(id);
            }
            catch (Exception e) when (ReadError(e)) { /* retain candidates from the other hive */ }
        }

        foreach (var app in Keys(Registry.ClassesRoot, "Applications").Where(ApplicationName))
        {
            try
            {
                using var types = Registry.ClassesRoot.OpenSubKey($@"Applications\{app}\SupportedTypes");
                if (types?.GetValueNames().Contains(ext, IgnoreCase) == true) candidates.Add(app);
            }
            catch (Exception e) when (ReadError(e)) { }
        }

        var rows = new List<MenuEntry>();
        var commands = new HashSet<string>(IgnoreCase);
        foreach (var name in candidates.Where(ApplicationName))
        {
            string path = @"Applications\" + name;
            try
            {
                using var app = Registry.ClassesRoot.OpenSubKey(path);
                var command = Text(Registry.ClassesRoot, path + @"\shell\open\command");
                if (command.Length > 0) commands.Add(command);
                bool hidden = app?.GetValue("NoOpenWith") != null;
                using var user = Registry.CurrentUser.OpenSubKey(Classes + path);
                using var machine = Registry.LocalMachine.OpenSubKey(Classes + path);
                // NoOpenWith is application-wide. It must never be used to set a default association.
                bool editable = app != null && command.Length > 0 && !IsTool(command) && !IsSystemExecutable(command)
                    && (current.Length == 0 || primary.Length > 0 && !primary.Contains(name, StringComparison.OrdinalIgnoreCase))
                    && machine?.GetValue("NoOpenWith") == null && StringOrMissing(user, "NoOpenWith");
                rows.Add(new MenuEntry
                {
                    Id = "openwith:" + name, Name = Resolve(Read(app, "FriendlyAppName"), name),
                    Scene = Scene.OpenWith, Kind = EntryKind.OpenWith, Extension = ext, Hidden = hidden,
                    Command = command, Icon = Text(Registry.ClassesRoot, path + @"\DefaultIcon"),
                    Source = app == null ? @"HKCU\" + FileExts + ext + @"\OpenWithList" : SourceOf(path),
                    Caps = editable ? Capability.Hide : Capability.None, Locations = [nameof(Scene.OpenWith)]
                });
            }
            catch (Exception e) when (ReadError(e)) { }
        }
        foreach (string id in classes)
        {
            string cmd = Text(Registry.ClassesRoot, id + @"\shell\open\command");
            if (cmd.Length > 0 && !commands.Add(cmd)) continue;
            rows.Add(new MenuEntry
            {
                Id = "progid:" + id, Scene = Scene.OpenWith, Kind = EntryKind.OpenWith, Extension = ext,
                Name = Resolve(Text(Registry.ClassesRoot, id + @"\Application", "ApplicationName"), id),
                Source = SourceOf(id), Command = cmd, Icon = Text(Registry.ClassesRoot, id + @"\DefaultIcon"),
                Locations = [nameof(Scene.OpenWith)]
            });
        }
        return rows;
    }

    private static bool ApplicationName(string name) => ValidSegment(name) &&
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<RegistryEdit> PlanSpecial(MenuEntry original, MenuEntry updated)
    {
        if (original.Name != updated.Name || original.Icon != updated.Icon)
            throw new InvalidOperationException(nameof(Capability));
        if (original.Hidden == updated.Hidden) return [];

        if (original.Kind == EntryKind.SendTo)
            return [SendToTargets.ForUser().Plan(original, updated.Hidden)];

        if (original.Kind == EntryKind.OpenWith && original.Id.StartsWith("openwith:", StringComparison.Ordinal))
        {
            string app = original.Id["openwith:".Length..];
            string relative = @"Applications\" + app;
            if (!ApplicationName(app) || !SourceMatches(original.Source, relative))
                throw new ArgumentException(nameof(original));
            return [new(Classes + relative, "NoOpenWith", updated.Hidden ? "" : null)];
        }
        if (original.Kind != EntryKind.New || !original.Id.StartsWith("new:", StringComparison.Ordinal))
            throw new ArgumentException(nameof(original));

        string source = original.Id["new:".Length..];
        VerifyNew(new(original, updated), false);
        string path = Classes + source;
        using var key = Registry.CurrentUser.OpenSubKey(path) ?? throw new InvalidOperationException(nameof(original));
        var edits = new List<RegistryEdit>();
        foreach (string name in CreationValues)
        {
            string from = updated.Hidden ? name : Inactive + name;
            string to = updated.Hidden ? Inactive + name : name;
            if (key.GetValue(to) != null) throw new InvalidOperationException(nameof(updated.Hidden));
            object? value = key.GetValue(from, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value == null) continue;
            if (value is not string raw) throw new InvalidOperationException(nameof(RegistryValueKind));
            bool expand = key.GetValueKind(from) == RegistryValueKind.ExpandString;
            edits.Add(new(path, to, raw, expand) { Expected = new(null) });
            edits.Add(new(path, from, null) { Expected = new(raw, expand) });
        }
        if (edits.Count == 0) throw new InvalidOperationException(nameof(original.Hidden));
        return edits;
    }
}
