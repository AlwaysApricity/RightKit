using System.Globalization;
using System.Xml.Linq;

namespace RightKit.Core;

public sealed class Language
{
    public static readonly string[] Tags = ["zh-Hans", "zh-Hant", "en"];
    private static readonly Dictionary<string, Dictionary<string, string>> Resources =
        Tags.ToDictionary(tag => tag, tag =>
        {
            using var stream = typeof(Language).Assembly.GetManifestResourceStream($"RightKit.Core.Strings.{tag.Replace('-', '_')}.Resources.resw")
                ?? throw new InvalidDataException(tag);
            return XDocument.Load(stream).Root!.Elements("data")
                .ToDictionary(e => e.Attribute("name")!.Value, e => e.Element("value")!.Value);
        });

    public string Code { get; }
    public IReadOnlyDictionary<string, string> Strings => Resources[Code];
    public Language(string preference)
    {
        Code = Tags.Contains(preference) ? preference : Resolve(CultureInfo.CurrentUICulture.Name);
    }

    public static string Resolve(string language)
    {
        var parts = language.Split('-');
        if (!parts[0].Equals("zh", StringComparison.OrdinalIgnoreCase)) return "en";
        if (parts.Contains("Hans", StringComparer.OrdinalIgnoreCase)) return "zh-Hans";
        return parts.Any(p => p.ToLowerInvariant() is "hant" or "tw" or "hk" or "mo") ? "zh-Hant" : "zh-Hans";
    }

    public string this[string key] => Strings.GetValueOrDefault(key) ?? Resources["en"].GetValueOrDefault(key) ?? key;
    public string Count(int count) => string.Format(CultureInfo.CurrentCulture, this[count == 1 ? "OnePending" : "Pending"], count);
}
