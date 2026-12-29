using System.Globalization;
using System.Xml.Linq;

namespace RightKit.Core;

public sealed class Language
{
    // Keep language names in their own script, regardless of the current UI language.
    private static readonly Dictionary<string, (string Name, string Culture)> Locales = new()
    {
        ["zh-Hans"] = ("简体中文", "zh-CN"),
        ["zh-Hant"] = ("繁體中文", "zh-TW"),
        ["en"] = ("English", "en-US"),
        ["ja"] = ("日本語", "ja-JP"),
        ["vi"] = ("Tiếng Việt", "vi-VN"),
        ["ko"] = ("한국어", "ko-KR")
    };
    public static readonly string[] Tags = [.. Locales.Keys];
    public static string NativeName(string tag) => Locales[tag].Name;

    // A single popup process generally needs only the active locale.
    private static readonly Dictionary<string, Lazy<Dictionary<string, string>>> Resources =
        Tags.ToDictionary(tag => tag, tag => new Lazy<Dictionary<string, string>>(() => Load(tag)));

    private static Dictionary<string, string> Load(string tag)
    {
        using var stream = typeof(Language).Assembly.GetManifestResourceStream($"RightKit.Core.Strings.{tag.Replace('-', '_')}.Resources.resw")
            ?? throw new InvalidDataException(tag);
        return XDocument.Load(stream).Root!.Elements("data")
            .ToDictionary(e => e.Attribute("name")!.Value, e => e.Element("value")!.Value);
    }

    public string Preference { get; }
    public string Code { get; }
    public CultureInfo Culture => CultureInfo.GetCultureInfo(Locales[Code].Culture);
    public IReadOnlyDictionary<string, string> Strings => Resources[Code].Value;
    public Language(string? preference)
    {
        Preference = Match(preference) ?? "";
        Code = Preference.Length == 0 ? Resolve(CultureInfo.CurrentUICulture.Name) : Preference;
    }

    public static string Resolve(string language) => Match(language) ?? "en";

    private static string? Match(string? language)
    {
        if (string.IsNullOrWhiteSpace(language)) return null;
        var parts = language.Trim().Split('-', '_');
        var primary = parts[0].ToLowerInvariant();
        if (primary != "zh") return Locales.ContainsKey(primary) ? primary : null;
        if (parts.Contains("Hans", StringComparer.OrdinalIgnoreCase)) return "zh-Hans";
        return parts.Any(p => p.ToLowerInvariant() is "hant" or "tw" or "hk" or "mo") ? "zh-Hant" : "zh-Hans";
    }

    public string this[string key] => Strings.GetValueOrDefault(key) ?? Resources["en"].Value.GetValueOrDefault(key) ?? key;
    public string JoinList(IEnumerable<string> labels) =>
        string.Join(Code is "zh-Hans" or "zh-Hant" or "ja" ? "、" : ", ", labels);
    public string Count(int count) => string.Format(Culture, this[count == 1 ? "OnePending" : "Pending"], count);
    public string AppliedCount(int count) => string.Format(Culture, this[count == 1 ? "OneApplied" : "AppliedCount"], count);
}
