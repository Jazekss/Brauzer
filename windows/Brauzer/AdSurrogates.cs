using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>
/// Bloķētas reklāmu SDK vietā – aizstājējs, kas saka "reklāmu nav" (citādi video atskaņotāji gaida bezgalīgi),
/// VAST pieprasījumam – tukšs VAST. Skripti kopīgi ar Android: app/src/main/assets/scripts/surrogates.
/// </summary>
public static class AdSurrogates
{
    static readonly Dictionary<string, byte[]> cache = new();
    static readonly Regex VastUrl = new(@"vast|vmap|adtag|preroll|/ads\?|vpaid|splash\.php|idzone=|zoneid=", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly byte[] EmptyVast = System.Text.Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><VAST version=\"3.0\"></VAST>");

    static byte[]? Script(string name)
    {
        lock (cache)
        {
            if (cache.TryGetValue(name, out var b)) return b;
            var f = Path.Combine(AppContext.BaseDirectory, "scripts", "surrogates", name);
            b = File.Exists(f) ? File.ReadAllBytes(f) : null;
            if (b != null) cache[name] = b;
            return b;
        }
    }

    public static CoreWebView2WebResourceResponse? For(CoreWebView2Environment env, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var u)) return null;
        var p = u.AbsolutePath.ToLowerInvariant();
        var name = p.EndsWith("/ima3.js") || p.EndsWith("/ima3_debug.js") || p.EndsWith("/ima3_dai.js") ? "ima3.js"
            : p.EndsWith("/gpt.js") || p.Contains("/pubads_impl") ? "gpt.js"
            : p.EndsWith("/adsbygoogle.js") || p.EndsWith("/show_ads.js") ? "adsbygoogle.js" : null;
        if (name != null && Script(name) is { } js)
            return env.CreateWebResourceResponse(new MemoryStream(js), 200, "OK", "Content-Type: application/javascript; charset=utf-8");
        var ctx = e.ResourceContext;
        if (ctx is CoreWebView2WebResourceContext.XmlHttpRequest or CoreWebView2WebResourceContext.Fetch or CoreWebView2WebResourceContext.Other
            // bloķēts reklāmu tīkla XHR – atskaņotāji to parasti lūdz kā VAST; tukšs VAST = "reklāmas nav", video sākas uzreiz
            && (VastUrl.IsMatch(p + u.Query) || e.Request.Method == "GET" && ctx == CoreWebView2WebResourceContext.XmlHttpRequest))
        {
            var origin = e.Request.Headers.Contains("Origin") ? e.Request.Headers.GetHeader("Origin") : "*";
            return env.CreateWebResourceResponse(new MemoryStream(EmptyVast), 200, "OK",
                "Content-Type: application/xml; charset=utf-8\r\nAccess-Control-Allow-Origin: " + origin + "\r\nAccess-Control-Allow-Credentials: true");
        }
        return null;
    }
}
