using RightKit.Core;

namespace RightKit;

internal sealed partial class PopupWindow
{
    private readonly bool _sample;

    // Use the actual popup surface, keyboard handling and DPI placement, but
    // never read the user's selection, invoke Shell commands or launch apps.
    internal static void TryLook(Appearance style, Language language)
    {
        var popup = new PopupWindow(new Layout { Style = style, InheritNative = false },
            language, Scene.Folder, [], sample: true);
        popup.ShowDirect();
    }

    private void RenderSample(PageStep? returning)
    {
        _list.Children.Clear();
        _actions.Clear();
        void Item(string key, string glyph) => AddAction(_language[key], Glyph(glyph), null, Dismiss);
        void Group(string key, string glyph)
        {
            var item = new MenuEntry { Name = _language[key], Id = key, Kind = EntryKind.Group };
            AddAction(item.Name, Glyph(glyph), item, () =>
            {
                _pages.Push(new(item, _scroll.VerticalOffset));
                RenderSample(null);
            });
        }
        if (_pages.TryPeek(out var page))
        {
            AddAction(page.Item.Name, Glyph("\uE72B"), null, GoBack);
            Separator();
            if (page.Item.Id == "DevTools") Item("OpenTerminal", "\uE756");
            else Item("Desktop", "\uE7F4");
            Item("CopyAddress", "\uE8C8");
        }
        else
        {
            Item("Open", "\uE8B7");
            Item("OpenTerminal", "\uE756");
            Separator();
            Group("DevTools", "\uE8B7");
            Group("SendTo", "\uE724");
            Separator();
            Item("CopyAddress", "\uE8C8");
            Item("OpenEditor", "\uE713");
        }
        FinishPage(returning == null ? 0 : _actions.FindIndex(row => row.Item?.Id == returning.Item.Id),
            returning?.Offset);
    }
}
