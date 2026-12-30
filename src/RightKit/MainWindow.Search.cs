using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

namespace RightKit;

// Only text goes in the virtualized list. No icon extraction or Shell lookups while typing.
public sealed record MenuResultRow(MenuMatch Match, string Title, string Subtitle, string State)
{
    public string Description => $"{Title} · {Subtitle} · {State}";
}

public sealed partial class MainWindow
{
    private string findQuery = "";
    private int findSurface;
    private MenuFilter findFilter;
    private string? findSelection;

    private async void FindMenus()
    {
        var token = BeginRead();
        var page = new Grid { RowSpacing = 12 };
        page.RowDefinitions.Add(new() { Height = GridLength.Auto });
        page.RowDefinitions.Add(new() { Height = GridLength.Auto });
        page.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        var query = new TextBox { Text = findQuery, PlaceholderText = T("FindHint"), MaxLength = 180 };
        Describe(query, T("FindHint"));
        query.Loaded += (_, _) => { if (!token.IsCancellationRequested) { query.Focus(FocusState.Programmatic); query.SelectAll(); } };
        MenuEntry[]? entries = null;
        HashSet<string> hiddenGroups = [];
        var status = Text(T("Working"), 13, false, Muted, true);
        MenuMatch[] candidates = [];
        var batch = Btn("FindBatch", () => ReviewVisibility(candidates), "\uE762");
        batch.IsEnabled = false;
        var summary = Row(status, batch);
        Grid.SetRow(summary, 1);
        page.Children.Add(summary);
        var list = new ListView
        {
            ItemTemplate = (DataTemplate)Root.Resources["SearchResult"],
            SelectionMode = ListViewSelectionMode.Single,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(list, T("FindMenus"));
        var details = new Grid();
        var options = Stack(true, 8);
        var surfaces = EditorSurfaces;
        // Index zero is "all". The third surface can disappear in Settings.
        if (findSurface > surfaces.Length) { findSurface = 0; findSelection = null; }
        var source = ToolbarCombo(T("AllSurfaces"), [T("AllSurfaces"), .. surfaces.Select(s => T(s.ToString()))],
            findSurface, index => { findSurface = index; ShowResults(); });
        options.Children.Add(source);
        var state = ToolbarCombo(T("AllStates"), [T("AllStates"), T("Visible"), T("Hidden"), T("CanEdit"), T("ViewOnly"), T("DisabledElsewhere")],
            (int)findFilter, index => { findFilter = (MenuFilter)index; ShowResults(); });
        options.Children.Add(state);
        options.Children.Add(Btn("Refresh", Refresh, "\uE72C", small: true));
        page.Children.Add(Row(query, options));

        var fileControls = Stack(true, 8);
        fileControls.HorizontalAlignment = HorizontalAlignment.Right;
        fileControls.Children.Add(Text(T("FindType"), 13, false, Muted));
        fileControls.Children.Add(TypeSelector(true));
        PageTitle.Children.Add(fileControls);

        var content = HistoryColumns(Card(list, 8), Card(details, compact ? 16 : 20), .46);
        Grid.SetRow(content, 2);
        page.Children.Add(content);
        var progress = new ProgressRing { IsActive = true, Width = 36, Height = 36 };
        Grid.SetRow(progress, 2);
        page.Children.Add(progress);
        Body.Children.Add(page);
        Footer();

        void ShowResults()
        {
            if (entries == null || token.IsCancellationRequested) return;
            var results = MenuSearch.Find(entries, findQuery, findSurface == 0 ? null : surfaces[findSurface - 1],
                findFilter, lang, PopupTitle);
            candidates = results.Where(hit => hit.Entries.Any(Editor.CanBatchVisibility)).ToArray();
            batch.IsEnabled = candidates.Length > 0;
            var view = results.Select(hit => SearchRow(hit, hiddenGroups)).ToArray();
            status.Text = string.Format(lang.Culture, T("FindCount"), view.Length, results.Sum(r => r.Entries.Count));
            var index = Array.FindIndex(view, row => row.Match.Identity == findSelection);
            details.Children.Clear();
            list.ItemsSource = view;
            if (view.Length == 0)
            {
                var empty = Stack(spacing: 12);
                empty.Children.Add(Text(T("FindEmpty"), 15, false, Muted, true));
                if (findQuery.Length != 0 || findSurface != 0 || findFilter != MenuFilter.All)
                    empty.Children.Add(Btn("ClearFilter", () =>
                    {
                        findQuery = "";
                        findSurface = 0;
                        findFilter = MenuFilter.All;
                        findSelection = null;
                        Navigate("FindMenus");
                    }, "\uE894"));
                details.Children.Add(empty);
                return;
            }
            list.SelectedIndex = Math.Max(0, index);
            list.ScrollIntoView(list.SelectedItem);
        }
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not MenuResultRow row || token.IsCancellationRequested) return;
            findSelection = row.Match.Identity;
            details.Children.Clear();
            details.Children.Add(SearchDetails(row.Match, hiddenGroups));
        };
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(125);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => ShowResults();
        query.Unloaded += (_, _) => timer.Stop();
        query.TextChanged += (_, _) =>
        {
            if (token.IsCancellationRequested) return;
            findQuery = query.Text;
            findSelection = null;
            batch.IsEnabled = false;
            timer.Stop();
            timer.Start();
        };
        try
        {
            var snapshot = await MenuSearch.ReadAsync(inventory, navigation.ShellExtension, token);
            if (token.IsCancellationRequested) return;
            if (snapshot.Unavailable.Count == 0) displayedInventory = snapshot.Entries;
            entries = [.. MenuSearch.LayoutEntries(editor.Current.Layout, prefs.MenuEnabled),
                .. snapshot.Entries.Select(PreviewEntry)];
            hiddenGroups = MenuSearch.HiddenGroups(entries);
            if (snapshot.Unavailable.Count > 0)
                Alert(string.Format(lang.Culture, T("FindPartial"), lang.JoinList(snapshot.Unavailable.Select(s =>
                    T(s.Surface.ToString()) + " / " + T(s.Scene.ToString())))), true);
            ShowResults();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested) { status.Text = T("Error"); Fail(error); }
        }
        finally
        {
            if (!token.IsCancellationRequested) { progress.IsActive = false; page.Children.Remove(progress); }
        }
    }

    private string SceneLabel(MenuEntry entry) => SceneLabel(entry.Scene, entry.Extension);

    private MenuResultRow SearchRow(MenuMatch match, HashSet<string> hiddenGroups)
    {
        var entry = match.Entries[0];
        var labels = string.Join(" / ", match.Entries.Select(e => e.Surface).Distinct().Select(s => T(s.ToString())));
        var where = match.Entries.Count <= 2 ? lang.JoinList(match.Entries.Select(SceneLabel).Distinct())
            : string.Format(lang.Culture, T("FindPlaces"), match.Entries.Count);
        var state = entry.ExternalDisabled ? T("DisabledElsewhere")
            : entry.Kind == EntryKind.External && entry.Caps == Capability.None ? T("External")
            : entry.Hidden || hiddenGroups.Contains(entry.ParentId) ? T("Hidden")
            : !entry.IsCustom && entry.Caps == Capability.None ? T("ViewOnly") : "";
        return new(match, PopupTitle(entry), $"{labels}  ·  {where}", state);
    }

    private async void ReviewVisibility(MenuMatch[] matches)
    {
        if (busy || matches.Length == 0) return;
        busy = true;
        try
        {
            var draft = editor.Current;
            var candidates = matches.Select(m => (Entry: m.Entries.First(Editor.CanBatchVisibility), Match: m)).ToArray();
            var panel = Stack(spacing: 6);
            var options = Stack(spacing: 8);
            var scroll = Scroll(options);
            var choices = new List<(CheckBox Box, MenuEntry Entry)>();
            bool hide = candidates.Any(c => !c.Entry.Hidden);
            bool canSwitch = hide && candidates.Any(c => c.Entry.Hidden);
            var dialog = CreateDialog(T(canSwitch ? "FindBatch" : hide ? "BatchHide" : "BatchReveal"), T("Review"), panel,
                defaultButton: ContentDialogButton.Close, choices: scroll);
            var selection = SelectionBar(dialog, choices, out var sync);
            void ShowChoices()
            {
                choices.Clear();
                options.Children.Clear();
                if (scroll.IsLoaded) scroll.ChangeView(null, 0, null, true);
                foreach (var (entry, match) in candidates.Where(c => c.Entry.Hidden != hide))
                {
                    var info = Stack(spacing: 4);
                    var locations = match.DescribeLocations(lang);
                    info.Children.Add(DialogText(PopupTitle(entry), true));
                    info.Children.Add(DialogText(locations, color: Teal));
                    info.Children.Add(DialogText(entry.Source, color: Muted));
                    var box = new CheckBox
                    {
                        Content = info, HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch
                    };
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, $"{entry.Name} · {locations} · {entry.Source}");
                    box.Checked += (_, _) => sync();
                    box.Unchecked += (_, _) => sync();
                    options.Children.Add(box);
                    choices.Add((box, entry));
                }
                sync();
            }
            panel.Children.Add(DialogText(T("BatchHint"), color: Muted));
            if (!string.IsNullOrWhiteSpace(findQuery))
            {
                var query = Text($"{T("SearchShort")}  ·  {findQuery.Trim()}", 14, true);
                ToolTipService.SetToolTip(query, query.Text);
                panel.Children.Add(query);
            }
            if (canSwitch)
            {
                var mode = Combo([T("BatchHide"), T("BatchReveal")], 0, i => { hide = i == 0; ShowChoices(); });
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(mode, T("FindBatch"));
                panel.Children.Add(mode);
            }
            panel.Children.Add(selection);
            ShowChoices();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || !ReferenceEquals(editor.Current, draft)) return;
            var selectedRows = choices.Where(c => c.Box.IsChecked == true).Select(c => c.Entry).ToArray();
            editor.SetVisibility(selectedRows, hide);
            Navigate("Review");
        }
        catch (Exception ex) { Fail(ex); }
        finally { busy = false; }
    }

    private FrameworkElement SearchDetails(MenuMatch match, HashSet<string> hiddenGroups)
    {
        var panel = Stack(spacing: 12);
        var first = match.Entries[0];
        panel.Children.Add(Text(PopupTitle(first), 18, true, Ink, true));
        if (first.ExternalDisabled) panel.Children.Add(HistoryNote(T("ExternalDisabled"), false));
        if (first.Can(Capability.Block))
            panel.Children.Add(HistoryNote(T(VSCodeMenu.IsCommand(first) && first.Can(Capability.Rename)
                ? "VSCodeShared" : "Shared"), true));
        if (first.Kind == EntryKind.OpenWith && first.Can(Capability.Hide))
            panel.Children.Add(HistoryNote(T("OpenWithWarning"), true));
        if (match.AffectedEntries.Count > 1 || first.Locations.Length > 1)
        {
            panel.Children.Add(Text(T("Locations"), 13, false, Muted));
            panel.Children.Add(Text(match.DescribeLocations(lang), 14, true, Ink, true));
        }
        panel.Children.Add(Text(T("FindOpen"), 13, false, Muted, true));
        foreach (var entry in match.Entries)
        {
            var caption = $"{T(entry.Surface.ToString())}  /  {SceneLabel(entry)}";
            if (entry.Name != first.Name) caption += "  ·  " + entry.Name;
            var button = Btn("OpenEditor", () => Locate(entry));
            var label = Stack(spacing: 2);
            label.Children.Add(Text(caption, 14, true, Teal, true));
            bool externalOnly = entry.Kind == EntryKind.External && entry.Caps == Capability.None;
            var status = entry.ExternalDisabled ? T("DisabledElsewhere") : externalOnly ? T("External") :
                !entry.IsCustom && entry.Caps == Capability.None ? T("ViewOnly") : T("CanEdit");
            bool hidden = entry.Hidden || hiddenGroups.Contains(entry.ParentId);
            var description = externalOnly ? status :
                $"{T(entry.Kind.ToString())}  ·  {T(hidden ? "Hidden" : "Visible")}  ·  {status}";
            label.Children.Add(Text(description, 12, false, Muted, true));
            button.Content = Row(label, Icon("\uE76C", 12, Teal));
            button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            Describe(button, $"{T("OpenEditor")} · {caption} · {status}");
            panel.Children.Add(button);
        }
        if (Coodesker.IsEntry(first))
        {
            panel.Children.Add(HistoryNote(T("CoodeskerHelp"), false));
            return Scroll(panel);
        }
        panel.Children.Add(Rule());
        void Field(string title, Func<MenuEntry, string> select)
        {
            var text = string.Join("\n", match.Entries.Select(select).Where(v => v.Length > 0).Distinct());
            if (text.Length == 0) return;
            var value = Text(text, 14, false, Ink, true);
            value.IsTextSelectionEnabled = true;
            panel.Children.Add(Text(title, 13, false, Muted));
            panel.Children.Add(value);
        }
        Field(T("Program"), e => e.Command.Length != 0 ? e.Command : e.Program);
        Field(T("Arguments"), e => e.Arguments);
        Field(T("Source"), e => e.Source);
        Field(T("CLSID"), e => e.Clsid);
        return Scroll(panel);
    }
}
