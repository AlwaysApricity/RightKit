using RightKit.Core;

namespace RightKit;

// Tokens are local to one Shell session. Never persist a command number,
// executable or command line from a third-party menu.
internal sealed record NativeNode(int Token, string Name, string Verb, bool Submenu = false,
    bool Enabled = true, bool Separator = false, bool Checked = false, string Icon = "", bool Default = false,
    string PopupCaption = "", string MenuText = "", bool? IconVisible = null)
{
    // Keep accelerators and tab-separated shortcuts for display only.
    // The normalized name remains the key for matching and editing.
    public (string Label, string Shortcut) DisplayText(string title)
    {
        if (MenuText.Length == 0 || ClassicPopupRule.Normalize(MenuText) != title) return (title, "");
        var parts = MenuText.Split('\t', 2);
        var label = string.Join("&", parts[0].Split("&&").Select(p => p.Replace("&", ""))).Trim();
        var shortcut = parts.Length == 2 ? parts[1].Trim() : "";
        return (label, shortcut.Length <= 24 && !shortcut.Any(char.IsControl) ? shortcut : "");
    }
}
