using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RightKit.Core;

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

    // A group reuses its parent's bindings. A Shell submenu owns a new
    // set of bindings, composed from the unfiltered response for that visit.
    private sealed class PageStep(MenuEntry item, double offset)
    {
        public MenuEntry Item { get; } = item;
        public double Offset { get; } = offset;
        public InheritedMenu? Menu { get; set; }
        public NativeNode[]? Snapshot { get; set; }
    }

    private readonly Stack<PageStep> _pages = new();
    internal (MenuEntry Item, NativeNode[] Snapshot)[] BranchTrail => _pages.Reverse()
        .Where(page => page.Snapshot != null)
        .Select(page => (page.Item, page.Snapshot!)).ToArray();

    private async Task LoadNative(Action<Scene, string[], NativeNode[]>? remember)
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
                    InheritedMenu.WithViewCommands(_scene, session.Root, _language, _viewTarget.HasTabStrip);
                _inherited = InheritedMenu.Compose(_layout, _scene, _paths, root);
                // A hidden or renamed native verb must not reappear as a
                // duplicate at the bottom of the menu.
                _shellCopy = session.Root.Any(n => !n.Submenu &&
                    (string.Equals(n.Verb, "copyaspath", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(n.Name, _language["CopyAddress"], StringComparison.OrdinalIgnoreCase)));
                remember?.Invoke(_scene, _paths, session.Root);
            }
            RenderPage();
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
        RenderPage();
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

    private void AddNative(NativeNode node, MenuEntry item)
    {
        AddAction(item.Name, ShellIcon.Native(node, _skin.IconSize), item, () =>
        {
            if (node.Submenu) Expand(node.Token, item);
            else InvokeLeaf(node.Token);
        }, node);
    }

    private async void Expand(int token, MenuEntry item)
    {
        if (_session is not { } session || _inherited == null || _closing || _launching) return;
        var scope = _inherited.Scope with { Branch = item.Id };
        var page = new PageStep(item, _scroll.VerticalOffset);
        _pages.Push(page);
        RenderPage();
        try
        {
            var snapshot = await session.ExpandAsync(token, _lifetime.Token);
            // Back can be pressed while a third-party extension is still
            // populating its submenu. Never replace a newer visit with that result.
            if (_closing || _launching || !_pages.TryPeek(out var top) || top != page) return;
            page.Menu = InheritedMenu.ComposeBranch(_layout, scope, snapshot, _paths);
            page.Snapshot = snapshot;
            RenderPage();
        }
        catch (Exception)
        {
            // A failed pipe invalidates every token on the navigation stack.
            if (!_closing && !_launching && _session != null) Fallback("NativeFailed");
        }
    }

    private void GoBack()
    {
        if (_pages.TryPop(out var current)) RenderPage(current);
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
            success = token is InheritedMenu.ViewToken or InheritedMenu.TabToken or InheritedMenu.WindowToken
                ? _viewTarget != null && await _viewTarget.RunViewCommandAsync(token)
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
