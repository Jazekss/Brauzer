using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace Brauzer;

/// <summary>
/// Grāmatzīmēm bez ikonas (importētas, sinhronizētas vai pievienotas pirms lapas ielādes) ielādē vietnes ikonu
/// tieši no pašas vietnes (lapas &lt;link rel="icon"&gt; vai /favicon.ico – nekādi trešo pušu servisi) un saglabā datubāzē.
/// </summary>
public static class BmFavicons
{
    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = TimeSpan.FromSeconds(10) };
    static readonly HashSet<string> tried = new(StringComparer.OrdinalIgnoreCase);
    static bool running;

    static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "";

    /// <summary>Vietnes ikona no apmeklēto lapu ikonu keša</summary>
    public static byte[]? Cached(string url, bool secret = false) => Store.IconFor(Host(url), secret);

    /// <summary>Ikona no keša vai no vietnes (saglabā kešā)</summary>
    public static async Task<byte[]?> IconAsync(string url, bool secret = false)
    {
        var h = Host(url);
        if (h.Length == 0) return null;
        if (Store.IconFor(h, secret) is { } c) return c;
        lock (tried) if (!tried.Add((secret ? "s:" : "") + h)) return null;
        try { var png = await LoadAsync(url); if (png != null) Store.SaveIcon(h, png, secret); return png; }
        catch { return null; }
    }

    public static async void FetchMissing()
    {
        if (running) return;
        running = true;
        try
        {
            var missing = Store.Bookmarks().Where(b => b.Icon == null && b.Url.StartsWith("http") && !tried.Contains(Host(b.Url))).ToList();
            var got = false;
            foreach (var g in missing.GroupBy(b => Host(b.Url)).Where(g => g.Key.Length > 0).Take(60))
            {
                tried.Add(g.Key);
                var png = Store.IconFor(g.Key) ?? await LoadAsync(g.First().Url);
                if (png == null) continue;
                Store.SaveIcon(g.Key, png);
                foreach (var b in g) Store.SetBookmarkIcon(b.Url, png);
                got = true;
            }
            if (got) foreach (var w in App.Windows) w.RefreshBookmarksBar();
        }
        catch (Exception ex) { App.Log(ex); }
        finally { running = false; }
    }

    static async Task<byte[]?> LoadAsync(string pageUrl)
    {
        if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out var page)) return null;
        var root = new Uri(page.GetLeftPart(UriPartial.Authority) + "/");
        var candidates = new List<Uri>();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, root);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Brauzer");
            using var r = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            if (r.IsSuccessStatusCode && r.Content.Headers.ContentType?.MediaType == "text/html")
            {
                var html = await r.Content.ReadAsStringAsync();
                if (html.Length > 400_000) html = html[..400_000];
                var baseUri = r.RequestMessage?.RequestUri ?? root;
                foreach (Match m in Regex.Matches(html, @"<link\b[^>]*>", RegexOptions.IgnoreCase))
                {
                    var tag = m.Value;
                    if (!Regex.IsMatch(tag, @"rel\s*=\s*[""']?[^""'>]*\b(icon|apple-touch-icon)\b", RegexOptions.IgnoreCase)) continue;
                    var href = Regex.Match(tag, @"href\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase).Groups[1].Value;
                    if (href.Length == 0 || href.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || href.StartsWith("data:")) continue;
                    if (Uri.TryCreate(baseUri, System.Net.WebUtility.HtmlDecode(href), out var u) && u.Scheme.StartsWith("http")) candidates.Add(u);
                }
            }
        }
        catch { }
        candidates.Add(new Uri(root, "favicon.ico"));
        foreach (var u in candidates.Distinct().Take(4))
        {
            try
            {
                var data = await Http.GetByteArrayAsync(u);
                if (data.Length is > 0 and < 500_000 && ToPng(data) is { } png) return png;
            }
            catch { }
        }
        return null;
    }

    /// <summary>ICO/PNG/JPG/GIF/BMP → PNG 32×32 (no lielākā kadra līdz 64 px)</summary>
    static byte[]? ToPng(byte[] data)
    {
        try
        {
            var dec = BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = dec.Frames.OrderBy(f => f.PixelWidth > 64 ? 1000 + f.PixelWidth : -f.PixelWidth).First();
            BitmapSource src = frame;
            if (frame.PixelWidth > 32) src = new TransformedBitmap(frame, new System.Windows.Media.ScaleTransform(32.0 / frame.PixelWidth, 32.0 / frame.PixelHeight));
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }
        catch { return null; }
    }
}
