using RightKit.Core;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RightKit.Tests;

internal static class EditorTests
{
    public static void Run()
    {
        Languages();
        DirectMenuLifetime();
        SelectionArguments();
        var directory = Directory.CreateTempSubdirectory("RightKit-editor-");
        try
        {
            var store = new TransactionStore(directory.FullName, new NoRegistry());
            ApplyFeedback(new TransactionStore(Path.Combine(directory.FullName, "confirm"), new NoRegistry()));
            MenuLooks(new TransactionStore(Path.Combine(directory.FullName, "looks"), new NoRegistry()));
            LocalizedEditing(store);
            LayoutRoundTrip(store);
            BlockPreview(store);
            CopyAndHide(store);
        }
        finally { directory.Delete(recursive: true); }
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("Editor test: " + description);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    private static void ApplyFeedback(TransactionStore store)
    {
        var editor = new Editor(store);
        Check(!editor.CanQuickApply && !editor.Apply(), "disabled with no changes");
        var row = Entry("Preview");
        editor.Add(row);
        editor.Undo();
        Check(!editor.CanRedoWithoutMenu && editor.CanRedo, "keep disabled menu redo private");
        editor.Redo();
        editor.Remove(row);
        Check(editor.CanQuickApply && !editor.Apply() && !editor.Dirty &&
            store.ReadLayout() == "" && store.History().Count == 0, "cancelled edits produce no success receipt");

        for (int i = 0; i < 24; i++) editor.SetStyle(new(Width: 321 + i));
        Check(editor.CanQuickApply && editor.Current.Steps.Count == 24 && store.ReadLayout() == "",
            "twenty-four pending gestures are still a preview");
        Check(editor.Apply() && !editor.Dirty && !editor.CanQuickApply && !editor.CanRedo &&
            new Editor(store).Applied.Style.Width == 344 && store.History().Count == 1,
            "one confirmation saves the complete draft");
        Check(!editor.Apply() && store.History().Count == 1, "repeated confirmation is a no-op");

        editor.SetStyle(new(Width: 370));
        var draft = editor.Current;
        var other = new Editor(store);
        other.SetStyle(new(Width: 420));
        other.Apply();
        Throws<InvalidOperationException>(() => editor.Apply());
        Check(ReferenceEquals(draft, editor.Current) && editor.CanQuickApply && store.History().Count == 2 &&
            new Editor(store).Applied.Style.Width == 420, "a failed confirmation leaves the pending draft intact");
    }

    private static void DirectMenuLifetime()
    {
        var current = true;
        int shown = 0, native = 0;
        void Fallback() => Interlocked.Increment(ref native);
        void Show() => Interlocked.Increment(ref shown);
        var menu = new DirectMenuRequest.Presentation(() => { }, Show);
        var request = new DirectMenuRequest();
        Check(!request.Finish(() => current, Fallback, menu with { Register = () => current = false }),
            "outside press during popup registration cancels activation");
        Check(!request.Finish(() => true, Fallback, null) && shown == 0 && native == 0,
            "cancelled popup does not reopen an Explorer menu at timeout");

        request = new();
        Throws<InvalidOperationException>(() => request.Finish(() => true, Fallback,
            menu with { Activate = () => throw new InvalidOperationException() }));
        Check(!request.Finish(() => true, Fallback, null) && native == 1 && shown == 0,
            "activation failure replays the original click once");
        request = new();
        request.Finish(() => true, Fallback, null);
        Check(!request.Finish(() => true, Fallback, menu) && native == 2 && shown == 0,
            "late WinUI dispatch cannot cover the restored system menu");

        for (int i = 0; i < 100; i++)
        {
            request = new();
            shown = native = 0;
            Parallel.Invoke(() => request.Finish(() => true, Fallback, menu),
                () => request.Finish(() => true, Fallback, null));
            Check(shown + native == 1, "exactly one menu wins the race with the deadline");
        }
    }

    private static void Languages()
    {
        var english = new Language("en");
        Check(english.Code == "en" && english.Strings.Count > 0, "English resource set");
        var locales = new (string Tag, string Label, string Region)[]
        {
            ("zh-Hans", "简体中文", "zh-CN"), ("zh-Hant", "繁體中文", "zh-TW"), ("en", "English", "en-US"),
            ("ja", "日本語", "ja-JP"), ("vi", "Tiếng Việt", "vi-VN"), ("ko", "한국어", "ko-KR")
        };
        Check(Language.Tags.SequenceEqual(locales.Select(l => l.Tag)), "settings locale order");
        var original = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var (tag, label, region) in locales)
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(region);
                var system = new Language("");
                Check(system.Preference == "" && system.Code == tag && system.Culture.Name == region, "follow " + region);
                Check(Language.NativeName(tag) == label, tag + " picker label");
                Check(new Language(region.ToUpperInvariant().Replace('-', '_')).Preference == tag, "normalize " + region);
                Check(new Language("ja").Code == "ja", "explicit language overrides " + region);
            }
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
            Check(new Language("").Code == "en", "unsupported system locale");
        }
        finally { CultureInfo.CurrentUICulture = original; }
        var required = RequiredKeys();
        Check(Language.Resolve("en-US") == "en" && Language.Resolve("de-DE") == "en", "fallback");
        Check(Language.Resolve("zh-CN") == "zh-Hans" && Language.Resolve("zh-Hans-HK") == "zh-Hans", "simplified");
        foreach (var region in new[] { "zh-Hant", "zh-TW", "zh-HK", "zh-MO" })
            Check(Language.Resolve(region) == "zh-Hant", "traditional " + region);
        Check(english.Count(1) != english.Count(2).Replace("2", "1"), "singular vs plural");
        foreach (string tag in Language.Tags)
        {
            var language = new Language(tag);
            Check(language.Code == tag, tag + " explicit preference");
            var separator = tag is "en" or "vi" or "ko" ? ", " : "、";
            Check(language.JoinList(["A", "B"]) == $"A{separator}B", tag + " location list punctuation");
            // Check the dictionary itself: the indexer intentionally falls back to English or the key.
            var missing = required.Except(language.Strings.Keys).Order(StringComparer.Ordinal).ToList();
            Check(missing.Count == 0, tag + " missing keys: " + string.Join(", ", missing));
            Check(english.Strings.Keys.ToHashSet().SetEquals(language.Strings.Keys), tag + " keys");
            var looks = Enum.GetNames<MenuLook>();
            Check(language["LookWindows11"] == "Windows 11" &&
                looks.Select(look => language.Strings["Look" + look]).Distinct().Count() == looks.Length,
                tag + " distinct menu styles");
            Check(new[] { language["FollowTheme"], language["Light"], language["Dark"] }.Distinct().Count() == 3,
                tag + " distinct app theme choices");
            foreach (var (key, value) in language.Strings)
            {
                Check(!string.IsNullOrWhiteSpace(value), tag + " empty " + key);
                Check(Tokens(value).SequenceEqual(Tokens(english[key])), tag + " token mismatch in " + key);
                if (value.Contains("{0}"))
                    _ = string.Format(language.Culture, value, 1, 2, 3, 4);
            }
            foreach (var (key, token) in new[] { ("Pending", "{0}"), ("OnePending", "{0}"),
                ("PathHint", "{path}"), ("PathsHint", "{paths}") })
                Check(Tokens(language[key]).SequenceEqual([token]), tag + " expected " + token + " in " + key);
            foreach (int count in new[] { 0, 1, 2, 24, 100 })
            {
                Check(language.Count(count).Contains(count.ToString()), tag + " numeric substitution");
                Check(language.AppliedCount(count).Contains(count.ToString()) &&
                    language.AppliedCount(count) != language.Count(count), tag + " distinguish applied and pending");
            }
        }

        static IEnumerable<string> Tokens(string text) =>
            Regex.Matches(text, @"\{[^{}]+\}").Select(m => m.Value).Order(StringComparer.Ordinal);
    }

    private static HashSet<string> RequiredKeys()
    {
        // Dynamic menu captions, history action IDs (including older backups) and display states.
        var keys = new HashSet<string>(StringComparer.Ordinal)
        {
            "Add", "Move", "Remove", "Edit", "Rename", "Import", "CopyClassic", "CopyAndHide", "DeleteEntry",
            "Hide", "Reveal", "Block", "Unblock", "Appearance", "EnableLauncher", "DisableLauncher",
            "Hidden", "Visible", "Enabled", "Disabled", "BeforeValue", "AfterValue", "CurrentValue", "NotPresent",
            "AppTheme", "AppThemeHint", "FollowTheme", "Light", "Dark",
            "Pending", "OnePending", "PathHint", "PathsHint",
            "ConfirmApply", "ReviewApply", "AppliedCount", "OneApplied", "ApplyFailed",
            "LayoutApplied", "LayoutInactive", "NothingChanged",
            "LeafEdit", "LeafReset", "LeafHint", "LeafShredHint", "LeafConflict", "LeafInactive", "LeafManage",
            "LeafName", "LeafBaiduUpload", "LeafBaiduOrganize", "LeafHuorongScan", "LeafHuorongUnlock", "LeafHuorongShred",
            "MenuEnabled", "MenuEnabledHint", "MenuDraftHint", "InterfaceSettings",
            "External", "CoodeskerGuide", "CoodeskerGuideButton", "CoodeskerHelp", "CoodeskerVisibility",
            "CoodeskerSaved", "CoodeskerNote", "CoodeskerUnavailable",
            "NoMatches", "ClearFilter", "HiddenMatches", "BatchHint", "BatchSelected",
            "NameRequired", "ProgramRequired", "HiddenParent",
            "AppSearch", "AppNone", "AppMultiHint", "FindHint", "LocateTarget", "TargetInput", "TargetHint",
            "TargetFile", "TargetFolder", "TargetInvalid", "TargetTypeOnly", "TargetScope", "TargetOpen",
            "TargetShared", "TargetDrop", "TargetSelectionInvalid",
            "Native", "NativeLoading", "NativeFallback", "NativeEmpty", "NativeFailed", "OriginalMenu",
            "InheritNative", "RestoreNative", "RestoreNativeHint", "NativeHint", "NativeSubmenu", "NativeSample",
            "NativeSelected", "NativeUnavailable", "NativeChoose", "NativeOverrides", "NativeOrder", "ViewRefresh",
            "EditSubmenu", "ParentMenu", "ResetSubmenu", "ResetSubmenuHint", "OpenFolderTab", "OpenFolderWindow",
            "MenuLook", "LookHint"
        };
        keys.UnionWith(Enum.GetNames<MenuLook>().Select(look => "Look" + look));
        keys.UnionWith(Enum.GetNames<Scene>());
        keys.UnionWith(Enum.GetNames<Surface>());
        keys.UnionWith(Enum.GetNames<EntryKind>());
        foreach (string provider in Enum.GetNames<MenuProvider>())
        {
            keys.Add($"Provider{provider}");
            keys.Add($"Provider{provider}Hint");
        }
        keys.UnionWith(["NativeObservedClassic", "NativeObservedModern", "NativeUnconfirmed", "NativeDimensions"]);

        // Published test binaries can run without the checkout. Only inspect the two
        // source trees beside the project files, excluding build output.
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo != null && !(File.Exists(Path.Combine(repo.FullName, "src/RightKit/RightKit.csproj")) &&
            File.Exists(Path.Combine(repo.FullName, "src/RightKit.Core/RightKit.Core.csproj"))))
            repo = repo.Parent;
        if (repo == null) return keys;

        foreach (var project in new[] { "RightKit", "RightKit.Core" })
        foreach (var file in Sources(new DirectoryInfo(Path.Combine(repo.FullName, "src", project))))
        {
            string text = Regex.Replace(File.ReadAllText(file), @"(?m)^[ \t]*//[^\r\n]*", "");
            // Extract only the first argument. In particular Btn's click callback and
            // Info's value may contain user-facing names that aren't resource keys.
            const string lookup = @"\b(?:(?:T|Btn|Label|Link|Info|SliderRow|State)\s*\(|(?:_?lang(?:uage)?|this)\s*\[)";
            const string first = @"(?<expr>(?:[^(),;\]]|\([^()]*\))*)";
            Collect(lookup + first);
            if (project == "RightKit")
            {
                Collect(@"\b(?:heading|hint|key)\s*=(?!=)(?<expr>[^;]+);");
                Collect(@"\beditor\.Update\([^;]+,\s*(?<expr>""\w+"")\s*\)");
            }
            else if (Path.GetFileName(file) == "Editor.cs")
            {
                Collect(@"\bnew\s*(?:Change\s*)?\(" + first);
                Collect(@"\bstring\s+action\s*=(?<expr>[^;]+);");
            }

            void Collect(string pattern)
            {
                foreach (Match reference in Regex.Matches(text, pattern))
                foreach (Match literal in Regex.Matches(reference.Groups["expr"].Value, @"(?:^|[?:])\s*""([^""]+)"""))
                    keys.Add(literal.Groups[1].Value);
            }
        }
        return keys;

        static IEnumerable<string> Sources(DirectoryInfo directory)
        {
            foreach (var file in directory.EnumerateFiles("*.cs")) yield return file.FullName;
            foreach (var child in directory.EnumerateDirectories())
            {
                if (child.Name is "bin" or "obj" || child.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                foreach (var file in Sources(child)) yield return file;
            }
        }
    }

    private static void LocalizedEditing(TransactionStore store)
    {
        var editor = new Editor(store);
        var group = Entry("开发工具", EntryKind.Group);
        var app = Entry("使用编辑器打开") with { Icon = @"C:\图标\编程工具.ico" };
        var desktop = Entry(app.Name) with { Scene = Scene.Desktop };
        var markdown = Entry(app.Name) with { Scene = Scene.Extension, Extension = ".md" };
        var text = Entry(app.Name) with { Scene = Scene.Extension, Extension = ".txt" };
        foreach (var row in new[] { app, desktop, markdown, text, group }) editor.Add(row);
        var renamed = app with { Name = "使用繁體編輯器開啟" };
        editor.Update(app, renamed, "Rename");
        editor.Move(renamed, group.Id);
        Throws<InvalidOperationException>(() => editor.Move(desktop, group.Id));
        editor.Remove(markdown);
        Check(editor.Current.Layout.Entries(Scope.Of(markdown)).Count() == 0 &&
            editor.Current.Layout.Entries(Scope.Of(text)).Single() == text &&
            editor.Current.Layout.Entries(Scope.Of(desktop)).Single() == desktop, "delete one file type only");

        // Re-render the same unsaved names, captions and review steps in each locale.
        string before = JsonSerializer.Serialize(editor.Current);
        var captions = new HashSet<string>();
        foreach (string tag in Language.Tags.Append("zh-Hans"))
        {
            var language = new Language(tag);
            var draft = editor.Current;
            var child = draft.Layout.Entries(Scope.Of(group)).Single(i => i.ParentId == group.Id);
            captions.Add(language[child.Scene.ToString()]);
            var steps = draft.Steps.Select(s => $"{language[s.Action]} · {s.Name}").ToList();
            Check(child == (renamed with { ParentId = group.Id }) &&
                steps.Contains($"{language["Rename"]} · {renamed.Name}") &&
                steps.Contains($"{language["Remove"]} · {markdown.Name}"), tag + " preserve user text");
            Check(JsonSerializer.Serialize(editor.Current) == before && editor.Dirty &&
                draft.Writes.Count == 0 && store.ReadLayout() == "", tag + " draft stays private");
        }
        Check(captions.Count == Language.Tags.Length, "localized folder captions");
        editor.Undo();
        Check(editor.Current.Layout.Entries(Scope.Of(markdown)).Single() == markdown, "undo after locale changes");
        editor.Redo();
        Check(JsonSerializer.Serialize(editor.Current) == before, "redo after locale changes");
        editor.Discard();
    }

    private static MenuEntry Entry(string name, EntryKind kind = EntryKind.Custom) => new()
    {
        Id = Guid.NewGuid().ToString("N"), Name = name, Scene = Scene.Folder, Surface = Surface.RightKit,
        Kind = kind, Caps = Capability.Move | Capability.Hide | Capability.Rename | Capability.Edit,
        Program = Environment.ProcessPath!, Arguments = "{path}"
    };

    private static void SelectionArguments()
    {
        var item = Entry("test");
        string[] selection = [@"C:\工作 目录\A & B.md", @"C:\项目 (1)\数据"];
        // Inspect ProcessStartInfo only. Never call Process.Start.
        var info = Launcher.Prepare(item with { Arguments = "--flag \"two words\" {paths}" }, selection);
        Check(!info.UseShellExecute && info.ArgumentList.SequenceEqual(["--flag", "two words", .. selection]),
            "all paths retained as distinct arguments");
        var exe = Environment.ProcessPath!;
        var folder = AppContext.BaseDirectory;
        Check(Launcher.Classify([exe]) == Scene.File, "drop file");
        Check(Launcher.Classify([folder]) == Scene.Folder, "drop folder");
        Check(Launcher.Classify([exe, exe]) == Scene.Multi, "drop files");
        Check(Launcher.Classify([exe, folder]) == Scene.Mixed, "drop mixed");
        Check(Launcher.Classify([exe, @"\\host\app.exe"]) == null, "reject incomplete selections");
        Check(Launcher.Prepare(item with { Arguments = "--cd={path}" }, [selection[0]])
            .ArgumentList.Single() == "--cd=" + selection[0], "Git directory parameter");
        Throws<ArgumentException>(() => Launcher.Prepare(item, selection));
        Throws<ArgumentException>(() => Launcher.Prepare(item, []));
        Throws<ArgumentException>(() => Launcher.Prepare(item with { Arguments = "partial={path}" }, [selection[0]]));
        Throws<InvalidOperationException>(() => Launcher.Prepare(item with { Hidden = true }, [selection[0]]));
        Throws<InvalidOperationException>(() => Launcher.Prepare(item with { Program = @"\\host\app.exe" }, selection));
    }

    private static void MenuLooks(TransactionStore store)
    {
        const string legacy = """
            {"Version":1,"Style":{"Theme":2,"Color":3,"Radius":21,"Gap":10,"Transparency":37},"Items":[]}
            """;
        var custom = new Appearance(2, 3, 21, 10, 37);
        var modern = custom with { Look = MenuLook.Windows11 };
        var classic = custom with { Look = MenuLook.Classic };
        var tuned = custom with
        {
            Width = 431, FontSize = 20, IconSize = 27, ShowIcons = false,
            RowRadius = 14, Padding = 17, Bold = true, ShowDividers = false,
            AccentHex = "015c7D", TintHex = "A0B5CF", Glass = true, BorderWidth = 3, MaxHeight = 678, RowSpacing = 9
        };
        Check(Layout.Parse(legacy).Style == custom && new Appearance().ActiveLook == MenuLook.Custom,
            "existing layouts retain their custom appearance");
        Check(custom is { Width: 342, FontSize: 15, IconSize: 18, ShowIcons: true, RowRadius: -1,
            Padding: 7, Bold: false, ShowDividers: true, AccentHex: "", TintHex: "", Glass: false,
            BorderWidth: 1, MaxHeight: 0, RowSpacing: 0 },
            "legacy geometry and colors");
        Check((int)MenuLook.Custom == 0 && (int)MenuLook.Windows11 == 1 && (int)MenuLook.Classic == 2,
            "existing numeric presets keep their IDs");
        foreach (var look in Enum.GetValues<MenuLook>())
        {
            var style = tuned with { Look = look };
            var serialized = JsonSerializer.SerializeToElement(style);
            Check(!serialized.TryGetProperty("ActiveLook", out _) &&
                serialized.GetProperty("Look").GetInt32() == (int)style.Look &&
                serialized.Deserialize<Appearance>() == style && style.ActiveLook == style.Look,
                "only the chosen preset and user parameters are persisted");
        }
        var future = Layout.Parse("""{"Style":{"Look":99,"Radius":17}}""");
        Check(future.Style.ActiveLook == MenuLook.Custom && future.Style.Radius == 17 &&
            (int)Layout.Parse(JsonSerializer.Serialize(future)).Style.Look == 99,
            "unknown numeric look is preserved but renders as custom");
        var unsafeStyle = Layout.Parse("""
            {"Style":{"Look":99,"Theme":-1,"Color":6,"Radius":-3,"Gap":44,"Transparency":100,
            "Width":-2147483648,"FontSize":11,"IconSize":29,"RowRadius":-3,"Padding":88,
            "AccentHex":"#abcde","TintHex":null,"BorderWidth":-5,"MaxHeight":-1,"RowSpacing":17}}
            """).Style;
        Check(unsafeStyle is { Theme: 0, Color: 5, Radius: 0, Gap: 24, Transparency: 60,
            Width: 240, FontSize: 12, IconSize: 28, RowRadius: -1, Padding: 18, AccentHex: "",
            TintHex: "", BorderWidth: 0, MaxHeight: 0, RowSpacing: 16 } &&
            (int)unsafeStyle.Look == 99, "guard local appearance");
        Check(new Appearance(MaxHeight: 159, Gap: 15, RowSpacing: -1).Sanitized() is
            { MaxHeight: 160, Gap: 15, RowSpacing: 0 }, "automatic height and independent row spacing");
        var repaired = Layout.Parse("""
            {"Style":{"Look":4,"Width":"wide","TintHex":true,"Glass":{},"FontSize":19,"Padding":2147483648},
             "Items":[{"Id":"group","Name":"Tools","Kind":7,"Surface":2}]}
            """);
        Check(repaired.Style == new Appearance(Look: MenuLook.Minimal, FontSize: 19) &&
            repaired.Items.Single().Name == "Tools", "bad local field types cannot disable saved menus");
        Throws<JsonException>(() => Layout.Parse("""{"Style":{"Glass":{}},"Items":"invalid"}"""));
        foreach (var invalid in new[] { "-1", "2147483648", "null", "true", "\"unknown\"", """{"id":7}""" })
        {
            var layout = Layout.Parse("{\"Style\":{\"Look\":" + invalid + ",\"Gap\":14}}");
            Check(layout.Style is { ActiveLook: MenuLook.Custom, Gap: 14 }, "invalid look: " + invalid);
        }

        store.Apply("legacy", "", legacy, []);
        var editor = new Editor(store);
        editor.SetStyle(modern);
        editor.SetStyle(editor.Current.Layout.Style with { Look = MenuLook.Classic });
        Check(editor.Current.Layout.Style == classic && editor.Applied.Style == custom &&
            editor.Current.Writes.Count == 0 && store.ReadLayout() == legacy, "preset preview is private");
        editor.Undo();
        Check(editor.Current.Layout.Style == modern, "undo preset");
        editor.Redo();
        Check(editor.Current.Layout.Style == classic, "redo preset");
        editor.Apply();
        var reopened = new Editor(store);
        Check(reopened.Applied.Style == classic && !reopened.Dirty, "preset survives restart");
        reopened.SetStyle(reopened.Current.Layout.Style with { Look = MenuLook.Custom });
        Check(reopened.Current.Layout.Style == custom, "switching back restores every custom parameter");
        reopened.Discard();
        Check(reopened.Current.Layout.Style == classic, "discard restores the applied preset");
        store.Undo(store.History().Single(item => item.Label != "legacy").Id);
        reopened.Reload();
        Check(store.ReadLayout() == legacy && reopened.Applied.Style == custom,
            "history restores the exact pre-preset layout");
        var glass = tuned with { Look = MenuLook.LiquidGlass };
        reopened.SetStyle(glass);
        reopened.SetStyle(glass with { Width = int.MaxValue, FontSize = 23, IconSize = 2, RowRadius = 40,
            Padding = 0, BorderWidth = 4, AccentHex = "１２３４５６", MaxHeight = 1201 });
        Check(reopened.Current.Layout.Style is { Width: 520, FontSize: 22, IconSize: 14, RowRadius: 20,
            Padding: 4, BorderWidth: 3, AccentHex: "", MaxHeight: 1200, RowSpacing: 9 }, "guard edited appearance");
        reopened.Undo();
        Check(reopened.Current.Layout.Style == glass, "undo restores all glass options");
        reopened.SetStyle(glass with { Look = MenuLook.Minimal });
        reopened.SetStyle(glass with { Look = MenuLook.Aurora });
        reopened.Apply();
        reopened.Reload();
        Check(reopened.Applied.Style == (tuned with { Look = MenuLook.Aurora }), "extended style survives restart");
        reopened.SetStyle(reopened.Applied.Style with { Look = MenuLook.Custom });
        Check(reopened.Current.Layout.Style == tuned, "switching presets preserves custom options");
        store.Undo(store.History().First().Id);
        reopened.Reload();
        Check(store.ReadLayout() == legacy && reopened.Applied.Style == custom, "undo extended style from history");
    }

    private static void LayoutRoundTrip(TransactionStore store)
    {
        var editor = new Editor(store);
        var group = Entry("开发工具", EntryKind.Group);
        var first = Entry("編輯器");
        var second = Entry("Second");
        var other = Entry("Desktop") with { Scene = Scene.Desktop };
        foreach (var row in new[] { group, first, second, other }) editor.Add(row);
        editor.Move(first, group.Id);
        editor.Move(second, group.Id, first.Id);
        IEnumerable<string> Order() => editor.Current.Layout.Entries(Scope.Of(group))
            .Where(r => r.ParentId == group.Id).Select(r => r.Id);
        Check(Order().SequenceEqual([second.Id, first.Id]), "drop before item");
        editor.Undo();
        Check(editor.CanRedo && Order().SequenceEqual([first.Id]), "undo");
        editor.Redo();
        editor.Move(second, group.Id, first.Id, below: true);
        Check(Order().SequenceEqual([first.Id, second.Id]), "drop after item");
        Throws<InvalidOperationException>(() => editor.Move(first, other.Id));
        Throws<InvalidOperationException>(() => editor.Add(first));
        editor.Remove(group);
        Check(!editor.Current.Layout.Items.Any(x => x.ParentId == group.Id), "ungroup children");
        editor.Undo();
        var style = new Appearance(2, 1, 16, 8, 12);
        editor.SetStyle(style);
        Check(!editor.CanRedo && editor.Dirty && editor.Current.Writes.Count == 0, "private draft");
        Check(store.ReadLayout().Length == 0 && store.History().Count == 0, "no early writes");
        editor.Apply();
        var restored = new Editor(store);
        var saved = restored.Applied;
        Check(saved.Style == style && saved.Entries(Scope.Of(other)).Single().Id == other.Id, "restart");
        Check(saved.Items.Single(r => r.Id == first.Id) is { Name: "編輯器", Arguments: "{path}" },
            "verbatim user data");
        Check(!restored.Dirty && store.History().Count == 1, "one batch");
        restored.Update(group, group with { Name = "temporary" }, "Rename");
        restored.Discard();
        Check(restored.Current.Layout.Items.Single(i => i.Id == group.Id).Name == group.Name, "discard");
        store.Undo(store.History().Single().Id);
        restored.Reload();
        Check(restored.Applied.Items.Count == 0 && store.History().Single().Undone, "restore original layout");
        Throws<InvalidDataException>(() => Layout.Parse("""{"Version":999}"""));
    }

    private static void BlockPreview(TransactionStore store)
    {
        // Use a fresh ID only for a read-only block-state check. The draft is discarded.
        var editor = new Editor(store);
        var original = Entry("A", EntryKind.Handler) with
        {
            Surface = Surface.Classic, Clsid = Guid.NewGuid().ToString("D"), Caps = Capability.Block
        };
        var second = original with { Id = "other", Name = "B", Scene = Scene.File, Surface = Surface.Modern };
        editor.Update(original, original with { Hidden = true }, "Block");
        Check(editor.Preview(second) is { Name: "B", Hidden: true }, "shared block preview");
        var locked = second with { Kind = EntryKind.Packaged, Caps = Capability.None, Name = "Read only" };
        Check(editor.Preview(locked) == locked with { Hidden = true }, "read-only extension previews only shared visibility");
        var unrelated = locked with { Kind = EntryKind.Static };
        Check(editor.Preview(unrelated) == unrelated, "a static command does not inherit the extension block");
        Check(editor.Current.Writes.Count == 1 && !editor.CanQuickApply, "one CLSID switch requires review");
        Throws<InvalidOperationException>(() => editor.Apply());
        Check(editor.Dirty && !ModernMenus.IsBlocked(original.Clsid), "missing registration keeps the draft without writing Blocked");
        editor.SetStyle(new(Width: 299));
        Check(!editor.CanQuickApply, "appearance edits cannot bypass the registry review");
        editor.Undo();
        editor.Undo();
        Check(!editor.Preview(second).Hidden && !editor.Preview(locked).Hidden && !editor.Dirty, "undo shared block");
        editor.Discard();
        var verb = Entry("Repo", EntryKind.Static) with
        {
            Surface = Surface.Classic, Scene = Scene.File, Id = @"classic:*\shell\RightKitFixture",
            Source = @"HKCU\Software\Classes\*\shell\RightKitFixture", Caps = Capability.Rename
        };
        editor.Update(verb, verb with { Name = "Renamed" }, "Edit");
        var byType = verb with { Extension = ".md", Scene = Scene.Extension };
        Check(editor.Preview(byType) is { Extension: ".md", Scene: Scene.Extension, Name: "Renamed" },
            "cross-scene overlay preserves the selected file type");
        editor.Discard();
    }

    private static void CopyAndHide(TransactionStore store)
    {
        var editor = new Editor(store);
        var group = Entry("开发工具", EntryKind.Group) with { Surface = Surface.Classic };
        var source = Entry("Fixture", EntryKind.Static) with
        {
            Surface = Surface.Classic, Id = @"classic:Directory\shell\RightKitFixture",
            Source = @"HKCU\Software\Classes\Directory\shell\RightKitFixture",
            Locations = [nameof(Scene.Folder)], Command = $"\"{Environment.ProcessPath}\" \"%1\""
        };
        Check(ClassicMenus.TryCopyCommand(source, out var copy), "portable single-item verb");
        copy = copy with { ParentId = group.Id };
        Throws<InvalidOperationException>(() => editor.CopyAndHide(source, copy));
        editor.Add(group);
        Throws<InvalidOperationException>(() => editor.CopyAndHide(source with
        {
            Locations = [nameof(Scene.Folder), nameof(Scene.Drive)]
        }, copy));
        Check(!editor.Preview(source).Hidden && editor.Current.Writes.Count == 0, "reject shared verb atomically");
        editor.CopyAndHide(source, copy);
        Check(editor.Preview(source).Hidden && editor.Current.Layout.Items.Contains(copy), "move into group");
        Check(editor.Current.Writes.Count(i => i.Name == "LegacyDisable") == 1 &&
              editor.Current.Writes.Any(i => i.Path.EndsWith(@"\command")), "joint write plan");
        editor.Undo();
        Check(!editor.Preview(source).Hidden && editor.Current.Layout.Items.Single() == group &&
              editor.Current.Writes.Count == 0, "one undo removes the copy and restores the original");
        editor.Redo();
        Check(editor.Preview(source).Hidden && editor.Current.Layout.Items.Contains(copy), "one redo");
        editor.Discard();
        Check(!editor.Dirty && editor.Current.Writes.Count == 0, "discard joint plan");
    }

    private sealed class NoRegistry : ITransactionRegistry
    {
        public RegistrySnapshot Read(string path, string name) => throw new InvalidOperationException("Unexpected registry read.");
        public bool KeyExists(string path) => throw new InvalidOperationException("Unexpected registry lookup.");
        public void Write(string path, string name, RegistrySnapshot value) => throw new InvalidOperationException("Unexpected registry write.");
        public void PruneEmptyKey(string path) => throw new InvalidOperationException("Unexpected registry cleanup.");
    }
}
