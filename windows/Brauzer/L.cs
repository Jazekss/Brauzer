using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Brauzer;

/// <summary>
/// Tulkojumi – tāda pati shēma kā Android versijā: kodā raksta Tr("Latviešu teksts {0}", x),
/// citām valodām tulkojumu meklē i18n/&lt;kods&gt;.json (kopīgs ar Android) un i18n-win/&lt;kods&gt;.json (tikai Windows).
/// </summary>
public static class L
{
    public static readonly (string Code, string Name)[] Langs =
    {
        ("lv", "Latviešu"), ("en", "English"), ("lt", "Lietuvių"), ("et", "Eesti"), ("ru", "Русский"),
        ("uk", "Українська"), ("pl", "Polski"), ("de", "Deutsch"), ("sv", "Svenska"), ("nb", "Norsk"),
    };

    public static string Code { get; private set; } = "lv";
    static Dictionary<string, string> map = new();
    /// <summary>Pašreizējās valodas vārdnīca – moduļi pievieno savus tulkojumus</summary>
    internal static Dictionary<string, string> Map => map;

    /// <param name="chosen">"" = pēc sistēmas</param>
    public static void Init(string chosen)
    {
        var c = string.IsNullOrWhiteSpace(chosen) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : chosen;
        if (c is "no" or "nn") c = "nb";
        if (!Langs.Any(l => l.Code == c)) c = "en";
        Code = c;
        map = new();
        if (c == "lv") return;
        foreach (var dir in new[] { "i18n", "i18n-win" })
        {
            var f = Path.Combine(AppContext.BaseDirectory, dir, c + ".json");
            if (!File.Exists(f)) continue;
            try
            {
                var d = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f));
                if (d != null) foreach (var kv in d) map[kv.Key] = kv.Value;
            }
            catch { /* bojāts fails – paliek latviski */ }
        }
    }

    public static string T(string lv, params object?[] args)
    {
        var s = map.TryGetValue(lv, out var v) ? v : lv;
        for (int i = 0; i < args.Length; i++) s = s.Replace("{" + i + "}", args[i]?.ToString());
        return s;
    }
}
