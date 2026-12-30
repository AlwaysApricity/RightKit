using Microsoft.Win32;
using RightKit.Core;
using System.Runtime.InteropServices;

namespace RightKit;

internal static partial class ClassicShellMenu
{
    // Read only the declared, verified package commands for this selection.
    // No IContextMenu, command table, invocation or submenu callbacks are
    // created here. The caller bounds the entire disposable process.
    internal static NativeNode[]? PreviewModern(Scene scene, string[] paths, ModernMenus.Candidate[] commands)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || commands is not { Length: <= 128 }) return null;
        if (scene == Scene.Extension) scene = Scene.File;
        var nodes = new List<NativeNode>();
        bool read = WithItems(scene, paths, (items, _) =>
        {
            bool resolved = commands.Length == 0;
            foreach (var command in ModernMenus.Confirm(commands, scene, paths))
                resolved |= ShellSession.PreviewPackage(items, command, nodes);
            return resolved;
        });
        return read ? [.. nodes] : null;
    }

    // Keep the very same selection, command objects and token allocator as
    // the classic menu. No projection of an empty background as a selection.
    private sealed partial class ShellSession
    {
        private const string Compress = "Windows.CompressTo";
        private static readonly string[] Formats = [Compress + ".Zip", Compress + ".7Z", Compress + ".Tar",
            Compress + ".Wizard"];
        private const string Store = @"Software\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell\";
        private const uint HasChildren = 1, IsSeparator = 8, Before = 32, After = 64;
        private sealed record Command(IExplorerCommand Handler, string ClassId, string Verb, bool Submenu,
            Command? Parent, ModernMenus.Candidate? Package);
        private readonly Dictionary<int, Command> modern = [];

        public void Dispose()
        {
            foreach (var command in modern.Values.Reverse()) Release(command.Handler);
            modern.Clear();
        }

        private static void Release(object? value)
        {
            if (value == null) return;
            try { Marshal.ReleaseComObject(value); }
            catch (InvalidComObjectException) { }
        }

        private static string Key(string value) =>
            Guid.TryParse(value, out var guid) ? guid.ToString("B") : value;

        // Some builds expose an alternate handler CLSID for the ZIP row.
        // Match registered canonical identities only, never a position or
        // translated caption. Activation always uses the enumerated object.
        private static Dictionary<Guid, string> FormatAliases()
        {
            var aliases = new Dictionary<Guid, string>();
            foreach (var format in Formats)
            {
                try
                {
                    using var key = Registry.LocalMachine.OpenSubKey(Store + format);
                    if (key == null) continue;
                    foreach (var name in key.GetValueNames())
                        if ((name == "CanonicalName" || name == "ExplorerCommandHandler" ||
                            name.StartsWith("ExplorerCommandHandler_", StringComparison.OrdinalIgnoreCase)) &&
                            Guid.TryParse(key.GetValue(name) as string, out var id))
                            aliases.TryAdd(id, format);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { }
            }
            return aliases;
        }

        internal NativeNode[] Supplement(NativeNode[] classic, Scene scene, string[] paths,
            ModernMenus.Candidate[]? candidates)
        {
            var verbs = classic.Select(n => Key(n.Verb)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var names = classic.Select(n => n.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var additions = new List<NativeNode>();
            // Bound repeated work even for a large catalog. The parent process
            // has an independent hard deadline for a stalled out-of-process RPC.
            long deadline = Environment.TickCount64 + 500;
            if (scene is Scene.File or Scene.Multi or Scene.Folder or Scene.Mixed)
                AddSystem(additions, Compress, Compress, null, verbs, names);
            if (scene is Scene.File or Scene.Multi)
                AddSystem(additions, "Windows.ModernShare", "share", null, verbs, names);
            if (scene == Scene.File)
                AddSystem(additions, "Windows.PinToHomeFile", "pintohomefile", null, verbs, names);
            try
            {
                if (candidates is { Length: > 0 and <= 128 } && Environment.TickCount64 < deadline)
                {
                    var missing = candidates.Where(c => c != null && !verbs.Contains(c.Clsid));
                    foreach (var candidate in ModernMenus.Confirm(missing, scene, paths))
                    {
                        if (Environment.TickCount64 >= deadline) break;
                        Activate(additions, candidate.Clsid, candidate.Clsid, null, candidate, "", names);
                    }
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* Keep the classic snapshot. */ }
            Trim(additions);
            if (additions.Count == 0) return classic;
            // Preserve existing classic boundaries. Put additions before the
            // final block of file operations, never inside a Shell submenu.
            int index = Array.FindIndex(classic, n => n.Verb.Equals("cut", StringComparison.OrdinalIgnoreCase));
            if (index < 0) index = classic.Length;
            if (index > 0 && !classic[index - 1].Separator) additions.Insert(0, Divider());
            if (index < classic.Length) additions.Add(Divider());
            return [.. classic.AsSpan(0, index), .. additions, .. classic.AsSpan(index)];
        }

        private NativeNode Divider() => new(++serial, "", "", Enabled: false, Separator: true);

        private static void Trim(List<NativeNode> nodes)
        {
            if (nodes.Count > 0 && nodes[^1].Separator) nodes.RemoveAt(nodes.Count - 1);
        }

        // Only the constant command names below can reach CommandStore. Never
        // launch a command line, follow a DelegateExecute or change a setting.
        private void AddSystem(List<NativeNode> nodes, string name, string verb, Command? parent,
            HashSet<string>? verbs = null, HashSet<string>? names = null)
        {
            if (verbs?.Contains(verb) == true || verbs?.Contains(name) == true) return;
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(Store + name);
                if (key?.GetValue("ExplorerCommandHandler") is not string raw ||
                    !Guid.TryParse(raw, out var id) || id == Guid.Empty) return;
                var clsid = id.ToString("B").ToUpperInvariant();
                if (verbs?.Contains(clsid) == true || !ModernMenus.Enabled(clsid)) return;
                using var user = Registry.CurrentUser.OpenSubKey(@"Software\Classes\CLSID\" + clsid);
                if (user != null) return;
                using var server = Registry.LocalMachine.OpenSubKey($@"Software\Classes\CLSID\{clsid}\InprocServer32");
                if (server?.GetValue("") is not string file ||
                    !string.Equals(Path.GetDirectoryName(file), Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase))
                    return;
                string label = key.GetValue("MUIVerb") as string ?? "";
                if (name == Compress + ".Zip" && label == "")
                {
                    using var zip = Registry.LocalMachine.OpenSubKey(Store + "Windows.Zip");
                    label = zip?.GetValue("MUIVerb") as string ?? "";
                }
                Activate(nodes, clsid, verb, parent, null, ClassicMenus.Resolve(label, ""), names);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
        }

        private void Activate(List<NativeNode> nodes, string clsid, string verb, Command? parent,
            ModernMenus.Candidate? package, string fallback, HashSet<string>? names)
        {
            IExplorerCommand? handler = null;
            try
            {
                if (CreateCommand(clsid, package != null, out handler) && handler != null &&
                    AddCommand(nodes, handler, clsid, verb, parent, package, fallback, names))
                    handler = null; // ownership transferred to the session
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            finally { Release(handler); }
        }

        private static bool CreateCommand(string clsid, bool packaged, out IExplorerCommand? handler)
        {
            handler = null;
            if (packaged)
            {
                using var user = Registry.CurrentUser.OpenSubKey(@"Software\Classes\CLSID\" + clsid);
                using var legacy = Registry.ClassesRoot.OpenSubKey($@"CLSID\{clsid}\LocalServer32");
                if (user != null || legacy != null) return false;
            }
            // Windows hosts packaged shell extensions in their registered
            // local server/surrogate. Never LoadLibrary a manifest path.
            const uint inProc = 1, localServer = 4, noDownload = 0x400, disableAAA = 0x8000;
            uint contextFlags = (packaged ? localServer : inProc) | noDownload | disableAAA;
            return CoCreateInstance(Guid.Parse(clsid), 0, contextFlags, typeof(IExplorerCommand).GUID, out handler) == 0;
        }

        private static bool TryState(IExplorerCommand handler, IShellItemArray selection, out uint state)
        {
            const int pending = unchecked((int)0x8000000A);
            int hr = handler.GetState(selection, false, out state);
            if (hr == pending) hr = handler.GetState(selection, true, out state);
            return hr == 0;
        }

        private bool Active(IExplorerCommand handler, out uint state) =>
            TryState(handler, items!, out state) && (state & 3) == 0; // neither ECS_DISABLED nor ECS_HIDDEN

        private static string Title(IExplorerCommand handler, IShellItemArray selection, string fallback)
        {
            string label = handler.GetTitle(selection, out var text) == 0 && !string.IsNullOrWhiteSpace(text)
                ? text : fallback;
            string name = Clean(label.StartsWith('@') ? ClassicMenus.Resolve(label, fallback) : label);
            return name.Length is > 0 and <= 2048 && !name.Any(char.IsControl) ? name : "";
        }

        internal static bool PreviewPackage(IShellItemArray selection, ModernMenus.Candidate package, List<NativeNode> nodes)
        {
            IExplorerCommand? handler = null;
            try
            {
                if (!CreateCommand(package.Clsid, true, out handler) || handler == null ||
                    handler.GetFlags(out uint flags) != 0) return false;
                if ((flags & IsSeparator) != 0) return true;
                if (!TryState(handler, selection, out uint state)) return false;
                if ((state & 2) != 0) return true; // ECS_HIDDEN is a successful result.
                string name = Title(handler, selection, "");
                if (name == "") return false;
                nodes.Add(new(nodes.Count + 1, name, package.Clsid, (flags & HasChildren) != 0,
                    Enabled: (state & 1) == 0, Checked: (state & 8) != 0, Icon: PreviewIcon(handler, selection)));
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
            finally { Release(handler); }
        }

        private static string PreviewIcon(IExplorerCommand handler, IShellItemArray selection)
        {
            try
            {
                if (handler.GetIcon(selection, out var icon) != 0 || icon is not { Length: > 0 and <= 2048 } ||
                    icon.Any(char.IsControl)) return "";
                // An optional resource spec, never a launch target. ShellIcon
                // rechecks type, local disk and reparse points before reading.
                string path = icon.Trim().TrimStart('@', '"');
                if (path.Length > 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
                    path[2] == '\\' && !path.AsSpan(3).Contains(':')) return icon;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            return "";
        }

        private bool AddCommand(List<NativeNode> nodes, IExplorerCommand handler, string clsid, string verb,
            Command? parent, ModernMenus.Candidate? package, string fallback, HashSet<string>? names,
            Dictionary<Guid, string>? formats = null)
        {
            if (serial >= 4092 || handler.GetFlags(out uint flags) != 0) return false;
            if ((flags & IsSeparator) != 0)
            {
                if (nodes.Count != 0 && !nodes[^1].Separator) nodes.Add(Divider());
                return false;
            }
            if (!Active(handler, out var state)) return false;
            string name = Title(handler, items!, fallback);
            if (name == "" || names?.Contains(name) == true) return false;
            // A command without a canonical GUID falls back to the existing
            // label-based layout identity. Never save a COM ordinal or token.
            if (verb == "" && handler.GetCanonicalName(out var guid) == 0 && guid != Guid.Empty)
            {
                verb = guid.ToString("B").ToUpperInvariant();
                if (formats != null && formats.TryGetValue(guid, out var stable))
                {
                    if (!ModernMenus.Enabled(verb)) return false;
                    clsid = verb;
                    verb = stable;
                }
            }
            bool submenu = (flags & HasChildren) != 0 || verb == Compress;
            if ((flags & Before) != 0 && nodes.Count != 0 && !nodes[^1].Separator) nodes.Add(Divider());
            var token = ++serial;
            modern.Add(token, new(handler, clsid, verb, submenu, parent, package));
            nodes.Add(new(token, name, verb, submenu, Checked: (state & 8) != 0));
            names?.Add(name);
            if ((flags & After) != 0) nodes.Add(Divider());
            return true;
        }

        private bool Current(Command command)
        {
            if (invoked || items == null || !ModernMenus.Enabled(command.ClassId, command.Package?.PackageFullName))
                return false;
            int depth = 0;
            for (Command? entry = command; entry != null; entry = entry.Parent)
            {
                if (++depth > 12 || (entry.ClassId != command.ClassId && !ModernMenus.Enabled(entry.ClassId)) ||
                    !Active(entry.Handler, out _) ||
                    entry.Handler.GetFlags(out var flags) != 0 || (flags & IsSeparator) != 0 ||
                    entry.Submenu != ((flags & HasChildren) != 0 || entry.Verb == Compress)) return false;
            }
            return true;
        }

        private NativeNode[] ExpandModern(int token, Command command)
        {
            if (!command.Submenu) return [];
            IEnumExplorerCommand? iterator = null;
            var children = new List<NativeNode>();
            bool allowFallback = false;
            try
            {
                if (!Current(command)) return [];
                if (expanded.TryGetValue(token, out var cached)) return cached;
                allowFallback = command.Verb == Compress;
                if (command.Handler.EnumSubCommands(out iterator) == 0 && iterator != null)
                {
                    var formats = allowFallback ? FormatAliases() : null;
                    long deadline = Environment.TickCount64 + 1000;
                    for (int n = 0; n < 256 && serial < 4092 && Environment.TickCount64 < deadline; n++)
                    {
                        IExplorerCommand? child = null;
                        try
                        {
                            if (iterator.Next(1, out child, out var fetched) != 0 || fetched != 1 || child == null) break;
                            // Explicitly hidden/disabled children must not
                            // reappear through a CommandStore fallback.
                            allowFallback = false;
                            try
                            {
                                if (AddCommand(children, child, command.ClassId, "", command, command.Package, "",
                                    null, formats)) child = null;
                            }
                            catch (Exception ex) when (ex is not OutOfMemoryException) { /* Try the next child. */ }
                        }
                        finally { Release(child); }
                    }
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* Preserve any valid rows. */ }
            finally { Release(iterator); }
            if (allowFallback)
                foreach (var format in Formats) AddSystem(children, format, format, command);
            Trim(children);
            return expanded[token] = children.ToArray();
        }

        private bool RunModern(Command command, nint hwnd)
        {
            try
            {
                if (command.Submenu || !Current(command) || !BeginInvoke()) return false;
                uint before = GetClipboardSequenceNumber();
                if (command.Handler.Invoke(items!, 0) != 0 || !FlushOwnClipboard(before)) return false;
                KeepDialogAlive(hwnd);
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
        }
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IExplorerCommand? command);

    [ComImport, Guid("A08CE4D0-FA25-44AB-B57C-C7B1C323E0B9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IExplorerCommand
    {
        [PreserveSig] int GetTitle(IShellItemArray items, [MarshalAs(UnmanagedType.LPWStr)] out string? title);
        [PreserveSig] int GetIcon(IShellItemArray items, [MarshalAs(UnmanagedType.LPWStr)] out string? icon);
        void GetToolTip();
        [PreserveSig] int GetCanonicalName(out Guid guid);
        [PreserveSig] int GetState(IShellItemArray items, [MarshalAs(UnmanagedType.Bool)] bool slow, out uint state);
        [PreserveSig] int Invoke(IShellItemArray items, nint context);
        [PreserveSig] int GetFlags(out uint flags);
        [PreserveSig] int EnumSubCommands([MarshalAs(UnmanagedType.Interface)] out IEnumExplorerCommand? iterator);
    }

    [ComImport, Guid("A88826F8-186F-4987-AADE-EA0CEF8FBFE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumExplorerCommand
    {
        [PreserveSig] int Next(uint count, [MarshalAs(UnmanagedType.Interface)] out IExplorerCommand? command,
            out uint fetched);
    }
}
