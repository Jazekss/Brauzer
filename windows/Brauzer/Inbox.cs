using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace Brauzer;

/// <summary>
/// Sūtīšana uz citām JKapps lietotnēm, tās neatverot: ieraksts tiek nolikts lietotnes "inbox" mapē
/// (%LOCALAPPDATA%\JKapps\&lt;App&gt;\inbox), un lietotne to paņem, kad startē vai kad mape mainās.
/// Formāts (v1): &lt;id&gt;.json = { v, kind: "text"|"image", title, text, url, pageUrl, file, source, time }; attēlam blakus &lt;id&gt;.&lt;ext&gt;.
/// </summary>
public static class Inbox
{
    public const string NotePlus = "Note+";
    public const string AniSprite = "AniSprite";

    static string AppDir(string app) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JKapps", app);

    /// <summary>Lietotne ir šajā datorā (tās datu mape vai instalācija)</summary>
    public static bool Has(string app) =>
        Directory.Exists(AppDir(app)) ||
        Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "JKapps", app));

    static string NewId() => DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + "-" + Guid.NewGuid().ToString("N")[..6];

    static void WriteJson(string dir, string id, object o)
    {
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, id + ".tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(o));
        File.Move(tmp, Path.Combine(dir, id + ".json"), true); // lietotne redz tikai pabeigtu failu
    }

    public static void SendText(string app, string title, string text, string url)
    {
        var id = NewId();
        WriteJson(Path.Combine(AppDir(app), "inbox"), id, new
        {
            v = 1, kind = "text", title, text, url, source = "Brauzer", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
    }

    /// <summary>Attēls jau ir rokās (piem., atsūtīts no telefona)</summary>
    public static void SaveImage(string app, byte[] bytes, string ext, string title, string url, string pageUrl)
    {
        ext = new string(ext.Where(char.IsLetterOrDigit).Take(5).ToArray());
        if (ext.Length == 0) ext = "png";
        var id = NewId();
        var dir = Path.Combine(AppDir(app), "inbox");
        Directory.CreateDirectory(dir);
        var file = id + "." + ext;
        File.WriteAllBytes(Path.Combine(dir, file), bytes);
        WriteJson(dir, id, new { v = 1, kind = "image", title, file, url, pageUrl, source = "Brauzer", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
    }

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    static string Mime(string ext) => ext switch { "jpg" => "image/jpeg", "svg" => "image/svg+xml", _ => "image/" + ext };

    /// <summary>
    /// Piezīme ar tekstu un attēliem tādā secībā kā lapā (blocks: img=true → attēla adrese). Attēli tiek lejupielādēti un
    /// ielikti kā data: (Note+ strādā bez interneta). Lauks html ir tīrs – tikai p, br un img.
    /// </summary>
    public static async Task SendNoteAsync(string title, IEnumerable<(bool Img, string Val)> blocks, string url, string pageUrl, Func<string, Task<(byte[], string)?>>? fromPage = null)
    {
        var html = new System.Text.StringBuilder(); var text = new System.Text.StringBuilder(); int imgs = 0;
        foreach (var (img, val) in blocks)
        {
            if (img)
            {
                if (imgs >= 20) continue;
                try
                {
                    var (b, ext) = await FetchOrPageAsync(val, pageUrl, fromPage);
                    if (b.Length > 8_000_000) continue;
                    html.Append("<p><img src=\"data:").Append(Mime(ext)).Append(";base64,").Append(Convert.ToBase64String(b)).Append("\"></p>");
                    imgs++;
                }
                catch (Exception ex) { App.Log(ex); }
            }
            else
            {
                var t = val.Trim();
                if (t.Length == 0) continue;
                text.AppendLine(t).AppendLine();
                foreach (var para in System.Text.RegularExpressions.Regex.Split(t, @"\n\s*\n"))
                    if (para.Trim().Length > 0) html.Append("<p>").Append(System.Net.WebUtility.HtmlEncode(para.Trim()).Replace("\n", "<br>")).Append("</p>");
            }
        }
        var id = NewId();
        WriteJson(Path.Combine(AppDir(NotePlus), "inbox"), id, new
        {
            v = 1, kind = "text", title, text = text.ToString().Trim(), html = html.ToString(), url, pageUrl, images = imgs, source = "Brauzer",
            time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
    }

    /// <summary>Attēla baiti un paplašinājums (data: vai lejupielāde ar lapas Referer)</summary>
    public static async Task<(byte[] Bytes, string Ext)> FetchImageAsync(string imageUrl, string pageUrl)
    {
        byte[] bytes; string ext;
        if (imageUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            var comma = imageUrl.IndexOf(',');
            var head = imageUrl[11..comma];
            ext = head.Split(';')[0].Replace("jpeg", "jpg").Replace("svg+xml", "svg");
            bytes = head.Contains("base64") ? Convert.FromBase64String(imageUrl[(comma + 1)..]) : System.Text.Encoding.UTF8.GetBytes(Uri.UnescapeDataString(imageUrl[(comma + 1)..]));
        }
        else
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, imageUrl);
            if (pageUrl.StartsWith("http")) req.Headers.Referrer = new Uri(pageUrl);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
            using var res = await Http.SendAsync(req);
            res.EnsureSuccessStatusCode();
            bytes = await res.Content.ReadAsByteArrayAsync();
            var ct = res.Content.Headers.ContentType?.MediaType ?? "";
            ext = ct switch
            {
                "image/png" => "png", "image/gif" => "gif", "image/webp" => "webp", "image/jpeg" => "jpg", "image/svg+xml" => "svg", "image/avif" => "avif", "image/bmp" => "bmp",
                _ => Path.GetExtension(new Uri(imageUrl).AbsolutePath).TrimStart('.').ToLowerInvariant() is { Length: > 0 and <= 4 } e ? e : "png",
            };
        }
        return (bytes, ext);
    }

    /// <summary>Lejupielāde; ja vietne to neļauj (403, sīkdatnes), – no lapas, kur attēls jau ir ielādēts</summary>
    static async Task<(byte[], string)> FetchOrPageAsync(string imageUrl, string pageUrl, Func<string, Task<(byte[], string)?>>? fromPage)
    {
        try { return await FetchImageAsync(imageUrl, pageUrl); }
        catch when (fromPage != null)
        {
            if (await fromPage(imageUrl) is { } r) return r;
            throw;
        }
    }

    /// <summary>Lejupielādē attēlu (vai ņem data: saturu) un noliek inbox mapē</summary>
    public static async Task SendImageAsync(string app, string imageUrl, string pageUrl, string title, Func<string, Task<(byte[], string)?>>? fromPage = null)
    {
        var (bytes, ext) = await FetchOrPageAsync(imageUrl, pageUrl, fromPage);
        var id = NewId();
        var dir = Path.Combine(AppDir(app), "inbox");
        Directory.CreateDirectory(dir);
        var file = id + "." + ext;
        await File.WriteAllBytesAsync(Path.Combine(dir, file), bytes);
        WriteJson(dir, id, new
        {
            v = 1, kind = "image", title, file, url = imageUrl.StartsWith("data:") ? "" : imageUrl, pageUrl, source = "Brauzer",
            time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
    }
}
