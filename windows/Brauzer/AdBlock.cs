using System.IO;
using System.Net.Http;

namespace Brauzer;

/// <summary>
/// Vienkāršs reklāmu un izsekotāju bloķētājs: no EasyList/EasyPrivacy ņem domēnu noteikumus "||domēns^"
/// (un izņēmumus "@@||domēns^") un bloķē pieprasījumus uz šiem domēniem un to apakšdomēniem.
/// Saraksti glabājas %LOCALAPPDATA%\JKapps\Brauzer\filters, atjaunojas reizi nedēļā.
/// </summary>
public static class AdBlock
{
    static readonly (string Id, string Url)[] Lists =
    {
        ("easylist", "https://easylist.to/easylist/easylist.txt"),
        ("easyprivacy", "https://easylist.to/easylist/easyprivacy.txt"),
    };

    static HashSet<string> block = new(StringComparer.OrdinalIgnoreCase);
    static HashSet<string> allow = new(StringComparer.OrdinalIgnoreCase);
    static string Dir => Path.Combine(Settings.Root, "filters");
    public static int RuleCount => block.Count;

    public static void Load()
    {
        var b = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var a = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, _) in Lists)
        {
            var f = Path.Combine(Dir, id + ".txt");
            if (!File.Exists(f)) continue;
            foreach (var raw in File.ReadLines(f)) Parse(raw, b, a);
        }
        block = b; allow = a;
    }

    static void Parse(string line, HashSet<string> b, HashSet<string> a)
    {
        var exc = line.StartsWith("@@");
        var s = exc ? line[2..] : line;
        if (!s.StartsWith("||")) return;
        var end = s.IndexOf('^');
        if (end < 0) return;
        var host = s[2..end];
        if (host.Length == 0 || host.IndexOfAny(new[] { '/', '*', ':' }) >= 0) return;
        var rest = s[(end + 1)..];
        // Tikai vienkārši noteikumi: bez ceļa un bez $domain= ierobežojumiem
        if (rest.Length > 0 && rest[0] != '$') return;
        if (rest.Contains("domain=") || rest.Contains("$popup") || rest.Contains("badfilter")) return;
        (exc ? a : b).Add(host);
    }

    /// <summary>Vai pieprasījums jābloķē. Galveno lapu (document) nebloķē nekad.</summary>
    /// <summary>Piekrišanas (sīkdatņu, privātuma) platformas: ja tās bloķē, logu nevar apstiprināt un lapa iestrēgst</summary>
    static readonly HashSet<string> consent = new(StringComparer.OrdinalIgnoreCase)
    { "cookiebot.com", "consensu.org", "quantcast.com", "onetrust.com", "cookielaw.org", "didomi.io", "privacy-center.org", "usercentrics.eu", "cookiefirst.com", "cookieyes.com", "iubenda.com", "consentmanager.net", "trustarc.com", "privacy-mgmt.com", "fundingchoicesmessages.google.com", "osano.com" };

    public static bool ShouldBlock(string url, string pageHost)
    {
        if (block.Count == 0) return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return false;
        var h = u.Host;
        // Pirmās puses pieprasījumi (tā pati vietne) netiek bloķēti
        if (!string.IsNullOrEmpty(pageHost) && SameSite(h, pageHost)) return false;
        for (var d = h; d.Length > 0;)
        {
            if (allow.Contains(d) || consent.Contains(d)) return false;
            if (block.Contains(d)) return true;
            var i = d.IndexOf('.');
            if (i < 0) break;
            d = d[(i + 1)..];
        }
        return false;
    }

    static bool SameSite(string a, string b)
    {
        static string Base(string h) { var p = h.Split('.'); return p.Length >= 2 ? p[^2] + "." + p[^1] : h; }
        return string.Equals(Base(a), Base(b), StringComparison.OrdinalIgnoreCase);
    }

    public static async Task UpdateAsync(Settings s, bool force)
    {
        if (!force && DateTime.UtcNow - s.FiltersUpdated < TimeSpan.FromDays(7) && block.Count > 0) return;
        Directory.CreateDirectory(Dir);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Brauzer");
        var ok = false;
        foreach (var (id, url) in Lists)
        {
            try
            {
                var txt = await http.GetStringAsync(url);
                if (txt.Length < 1000) continue;
                await File.WriteAllTextAsync(Path.Combine(Dir, id + ".txt"), txt);
                ok = true;
            }
            catch { }
        }
        if (ok) { s.FiltersUpdated = DateTime.UtcNow; Load(); }
    }
}
