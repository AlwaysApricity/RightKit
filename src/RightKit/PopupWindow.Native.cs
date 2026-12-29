using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;
using Layout = RightKit.Core.Layout;

namespace RightKit;

internal sealed partial class PopupWindow
{
    // One isolated Shell selection per popup. No token survives a second
    // right-click, including when the same file is selected again.
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Action? _original;
    private readonly ExplorerTarget? _viewTarget;
    private NativeSession? _session;
    private InheritedMenu? _inherited;
    private string? _nativeStatus;
    private bool _shellCopy;

    private sealed class NativePage(int token, string title)
    {
        public int Token { get; } = token;
        public string Title { get; } = title;
        public NativeNode[]? Children { get; set; }
    }

    private readonly Stack<NativePage> _pages = new();

    private async Task LoadNative(Layout layout, Action<Scene, string[], NativeNode[]>? remember)
    {
        try
        {
            var session = await NativeSession.OpenAsync(_scene, _paths, _lifetime.Token);
            if (_closing || _launching)
            {
                session?.Dispose();
                return;
            }
            _session = session;
            _nativeStatus = session == null ? "NativeFallback" : null;
            if (session != null)
            {
                var root = _viewTarget == null ? session.Root :
                    InheritedMenu.WithViewCommands(_scene, session.Root, _language);
                _inherited = InheritedMenu.Compose(layout, _scene, _paths, root);
                // A hidden or renamed native verb must not reappear as a
                // duplicate at the bottom of the menu.
                _shellCopy = session.Root.Any(n => !n.Submenu &&
                    (string.Equals(n.Verb, "copyaspath", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(n.Name, _language["CopyAddress"], StringComparison.OrdinalIgnoreCase)));
                remember?.Invoke(_scene, _paths, session.Root);
            }
            ShowGroup(null);
        }
        catch (Exception)
        {
            if (!_closing) Fallback("NativeFallback");
        }
    }

    private void Fallback(string status)
    {
        _session?.Dispose();
        _session = null;
        _inherited = null;
        _shellCopy = false;
        _pages.Clear();
        _nativeStatus = status;
        ShowGroup(null);
    }

    private void Notice(string key) => _list.Children.Add(new TextBlock
    {
        Text = _language[key], FontSize = _skin.FontSize, TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(_skin.RowInset, 8, _skin.RowInset, 8)
    });

    private void ShowOriginal()
    {
        if (_original == null) return;
        _launching = true;
        AppWindow.Hide();
        Dismiss();
        _original();
    }

    private void AddNative(NativeNode node, MenuEntry? item = null)
    {
        string label = item?.Name ?? node.Name;
        AddAction(label, ShellIcon.Native(node, _skin.IconSize), item, () =>
        {
            if (node.Submenu) Expand(node.Token, label);
            else InvokeLeaf(node.Token);
        }, node);
    }

    private async void Expand(int token, string label)
    {
        if (_session == null || _closing || _launching) return;
        var page = new NativePage(token, label);
        _pages.Push(page);
        ShowPage(page);
        try
        {
            page.Children = await _session.ExpandAsync(token, _lifetime.Token);
        }
        catch (Exception)
        {
            // A failed pipe invalidates every token on the navigation stack.
            if (!_closing && !_launching && _session != null) Fallback("NativeFailed");
            return;
        }
        // Back can be pressed while a third-party extension is still
        // populating its submenu. Never replace a newer visit with that result.
        if (!_closing && !_launching && _pages.TryPeek(out var top) && top == page) ShowPage(page);
    }

    private void ShowPage(NativePage page, int? restoreToken = null)
    {
        _list.Children.Clear();
        _actions.Clear();
        AddAction(page.Title, Glyph("\uE72B"), null, BackFromNative);
        Separator();
        bool hasCommands = false, line = false;
        foreach (var child in page.Children ?? [])
        {
            if (child.Separator) { line = hasCommands; continue; }
            if (line) Separator();
            line = false;
            AddNative(child);
            hasCommands = true;
        }
        if (!hasCommands)
        {
            Notice(page.Children == null ? "NativeLoading" : "NativeEmpty");
            if (page.Children != null)
            {
                if (_original != null) AddAction(_language["OriginalMenu"], Glyph("\uE712"), null, ShowOriginal);
                if (_edit != null) Notice("BypassShort");
            }
        }
        FinishPage(_actions.Count > 1 ? 1 : 0, restoreToken);
    }

    private void BackFromNative()
    {
        if (!_pages.TryPop(out var current)) return;
        if (_pages.TryPeek(out var parent)) ShowPage(parent, current.Token);
        else ShowGroup(_group, restoreToken: current.Token);
    }

    private async void InvokeLeaf(int token)
    {
        if (_session == null || _launching || _closing) return;
        _launching = true;
        // Shell can open a modal dialog. Detach the session before hiding
        // so closing the popup cannot kill an already running command.
        using var session = _session;
        _session = null;
        AppWindow.Hide();
        bool success;
        try
        {
            success = token == InheritedMenu.ViewToken
                ? _viewTarget != null && await _viewTarget.RunViewCommandAsync()
                : await session.InvokeAsync(token, _lifetime.Token);
        }
        catch (Exception) { success = false; }
        if (_closing) return;
        if (success) { Dismiss(); return; }

        _launching = false;
        Fallback("NativeFailed");
        AppWindow.Show();
    }
}
