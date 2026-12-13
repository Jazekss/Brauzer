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

    /// <summary>Lejupielādē attēlu (vai ņem data: saturu) un noliek inbox mapē</summary>
    public static async Task SendImageAsync(string app, string imageUrl, string pageUrl, string title)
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
