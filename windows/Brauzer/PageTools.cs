using System.Text.RegularExpressions;

namespace Brauzer;

/// <summary>Clean Links: izņem izsekošanas parametrus no adresēm</summary>
public static class CleanUrl
{
    static readonly Regex Tracking = new(@"^(utm_[a-z_]+|fbclid|gclid|gclsrc|dclid|gbraid|wbraid|msclkid|mc_cid|mc_eid|yclid|ysclid|_hsenc|_hsmi|__hssc|__hstc|__hsfp|hsctatracking|igshid|igsh|mkt_tok|oly_anon_id|oly_enc_id|vero_id|vero_conv|_openstat|twclid|ttclid|li_fat_id|epik|s_cid|wickedid|rb_clickid|srsltid)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Atgriež attīrīto adresi vai null, ja nekas nav jāmaina</summary>
    public static string? Clean(string url)
    {
        var q = url.IndexOf('?');
        if (q < 0 || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
        var hash = url.IndexOf('#', q);
        var query = hash < 0 ? url[(q + 1)..] : url[(q + 1)..hash];
        string host;
        try { host = new Uri(url).Host; } catch { return null; }
        var yt = host.EndsWith("youtube.com") || host == "youtu.be";
        var parts = query.Split('&');
        var keep = parts.Where(p =>
        {
            var k = Uri.UnescapeDataString(p.Split('=')[0]);
            if (Tracking.IsMatch(k)) return false;
            if (yt && k == "si") return false; // YouTube kopīgošanas izsekotājs
            if ((host.EndsWith("twitter.com") || host.EndsWith("x.com")) && (k == "ref_src" || k == "s" || k == "t")) return false;
            return true;
        }).ToArray();
        if (keep.Length == parts.Length) return null;
        return url[..q] + (keep.Length > 0 ? "?" + string.Join("&", keep) : "") + (hash < 0 ? "" : url[hash..]);
    }
}

public partial class MainWindow
{
    /// <summary>Piespiedu tumšais režīms šajā vietnē ieslēgts / izslēgts</summary>
    internal async void ToggleDarkHere(BrowserTab t)
    {
        string host;
        try { host = new Uri(t.Url).Host; } catch { return; }
        if (host.StartsWith("www.")) host = host[4..];
        var had = S.DarkOff.RemoveAll(h => h == host || host.EndsWith("." + h)) > 0;
        if (!had) S.DarkOff.Add(host);
        S.Save();
        foreach (var w in App.Windows) foreach (var x in w.Tabs) await w.UpdateOffScriptAsync(x);
        t.Web.CoreWebView2?.Reload();
    }

    internal bool DarkOffHere(BrowserTab t)
    {
        try { var h = new Uri(t.Url).Host; return S.DarkOff.Any(x => h == x || h.EndsWith("." + x)); } catch { return false; }
    }
}
