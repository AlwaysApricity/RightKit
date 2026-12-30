namespace RightKit.Core;

// This is a presentation preference for an existing, live submenu. It is
// never a command, COM registration, persistent menu ID or executable path.
public sealed record ClassicPopupRule(string Provider, string Name = "", string Group = "",
    string Anchor = "", bool After = false)
{
    public const string Zip = "handler:{23170F69-40C1-278A-1000-000100020000}";
    public const string WpsCloud = "handler:{AA147FFB-0B1F-4BB1-9B1E-8D062B35C146}";
    public const string Top = "\u0001", Bottom = "\u0002";
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Original => Name == "" && Group == "" && Anchor == "";

    public static bool Supports(MenuEntry entry) => entry.Surface == Surface.Classic &&
        (Coodesker.IsEntry(entry) && entry.Can(Capability.Hide) ||
         entry is { Kind: EntryKind.Handler, Id: Zip or WpsCloud, ExternalDisabled: false } &&
         entry.Id == "handler:" + entry.Clsid);

    public static bool TextAllowed(string? text, int max = 64) =>
        text != null && text.Length <= max && text.Trim() == text &&
        !text.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) is
            System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator
            or System.Globalization.UnicodeCategory.ParagraphSeparator);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => Provider is Coodesker.EntryId or Zip or WpsCloud && TextAllowed(Name) && TextAllowed(Group) &&
        (Anchor is Top or Bottom or "" ? !After : TextAllowed(Anchor, 256));

    public static bool ValidSet(IReadOnlyList<ClassicPopupRule>? rules) =>
        rules is { Count: <= 3 } && rules.All(r => r != null && r.Valid && !r.Original) &&
        rules.DistinctBy(r => r.Provider).Count() == rules.Count;

    public static string Normalize(string caption)
    {
        int end = caption.IndexOf('\t');
        var label = caption.AsSpan(0, end < 0 ? caption.Length : end).Trim();
        // Most Shell labels have no accelerator. Return the original string
        // without allocating or running the escape replacements on each row.
        if (label.IndexOfAny('&', '\0') < 0)
            return label.Length == caption.Length ? caption : label.ToString();

        // A localized access key can precede an ellipsis, e.g. 格式化(&A)...
        int tail = label.EndsWith("...") ? 3 : label[^1] == '…' ? 1 : 0;
        int i = label.Length - tail - 4;
        if (i >= 0 && label[i] is '(' or '（' && label[i + 1] == '&' &&
            char.IsAsciiLetterOrDigit(label[i + 2]) && label[i + 3] is ')' or '）')
        {
            var prefix = label[..i].TrimEnd();
            caption = string.Concat(prefix, label[(i + 4)..]);
            if (prefix.IndexOfAny('&', '\0') < 0) return caption;
        }
        else if (label.Length != caption.Length) caption = label.ToString();

        return caption.Replace("&&", "\0").Replace("&", "").Replace('\0', '&');
    }

    public bool Matches(string caption) => Provider switch
    {
        Coodesker.EntryId => caption is "酷呆桌面" or "酷呆桌面®" || caption.Equals("Coodesker", StringComparison.OrdinalIgnoreCase),
        Zip => caption.Equals("7-Zip", StringComparison.OrdinalIgnoreCase),
        WpsCloud => caption is "WPS 云盘" or "WPS云盘" or "WPS 雲端硬碟" or "WPS 雲盤" ||
            caption.Equals("WPS Cloud", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    // Anchors are literal menu captions, never registry names or partial
    // matches. If the anchor vanishes or occurs twice, leave the order alone.
    public int Destination(IReadOnlyList<string> labels, int source)
    {
        if (Anchor == "") return source;
        int index = -1;
        for (int i = 0; i < labels.Count; i++)
        {
            if (labels[i].Length == 0) continue;
            if (Anchor == Top) return i;
            if (Anchor == Bottom) { index = i; continue; }
            if (i == source || !Anchor.Equals(labels[i], StringComparison.OrdinalIgnoreCase)) continue;
            if (index >= 0) return source;
            index = i;
        }
        if (index < 0) return source;
        if (Anchor == Bottom) return index;
        if (After == (index < source))
        {
            int direction = After ? 1 : -1;
            do { index += direction; } while (index != source && labels[index].Length == 0);
        }
        return index;
    }
}
