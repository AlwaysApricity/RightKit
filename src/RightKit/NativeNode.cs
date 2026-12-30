namespace RightKit;

// Tokens are local to one Shell session. Never persist a command number,
// executable or command line from a third-party menu.
internal sealed record NativeNode(int Token, string Name, string Verb, bool Submenu = false,
    bool Enabled = true, bool Separator = false, bool Checked = false, string Icon = "", bool Default = false,
    string PopupCaption = "");
