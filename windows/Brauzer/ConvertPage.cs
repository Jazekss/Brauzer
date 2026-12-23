using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>«Konvertēt…» lapas labā klikšķa izvēlnē un faila rīkos: iegūst failu no lapas un atver pārveidotāja logu</summary>
public partial class MainWindow
{
    static readonly HttpClient PageHttp = new(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(40) };

    /// <summary>Video vai audio elements punktā (x, y), arī zem atskaņotāja pogām: («video»|«audio», adrese)</summary>
    static async Task<(string Kind, string Src)?> MediaAtAsync(CoreWebView2 cw, double x, double y)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            var r = await cw.ExecuteScriptAsync("((x,y)=>{try{for(const e of document.elementsFromPoint(x,y))if(e.tagName==='VIDEO'||e.tagName==='AUDIO')return [e.tagName.toLowerCase(),e.currentSrc||e.src||''];}catch(e){}return null;})(" + x.ToString(c) + "," + y.ToString(c) + ")");
            var a = JsonSerializer.Deserialize<string[]?>(r);
            return a is { Length: 2 } ? (a[0], a[1]) : null;
        }
        catch { return null; }
    }

    static string ExtOf(string url) { try { return Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant(); } catch { return ""; } }

    void ConvertPick()
    {
        var all = ImageConvert.Exts.Concat(MediaConvert.Exts).Select(e => "*" + e);
        var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = L.T("Konvertēt"), Filter = L.T("Attēli, video un audio") + "|" + string.Join(";", all) };
        if (d.ShowDialog(this) == true) ConvertFiles(d.FileNames);
    }

    internal void ConvertFiles(IEnumerable<string> files)
    {
        var l = files.ToList();
        var img = l.Where(ImageConvert.Can).ToList(); var med = l.Where(MediaConvert.Can).ToList();
        if (img.Count > 0) ImageConvert.Open(this, img);
        if (med.Count > 0) MediaConvert.Open(this, med);
    }

    static string TempDir()
    {
        var root = Path.Combine(Path.GetTempPath(), "JKapps", "Brauzer", "convert"); Directory.CreateDirectory(root);
        // ja Brauzer tika aizvērts pārveidošanas laikā – vecās mapes iztīra
        foreach (var o in Directory.GetDirectories(root)) try { if (Directory.GetCreationTimeUtc(o) < DateTime.UtcNow.AddHours(-12)) Directory.Delete(o, true); } catch { }
        var d = Path.Combine(root, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d;
    }

    static string NameFor(string url, string fallback)
    {
        var n = "";
        if (url.StartsWith("http")) try { n = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(new Uri(url).AbsolutePath)); } catch { }
        n = string.Concat((n.Length > 0 ? n : fallback).Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        return n.Length == 0 ? "fails" : n.Length > 80 ? n[..80] : n;
    }

    /// <summary>Gatavo failu ieliek lejupielāžu sarakstā (privātajos režīmos – ne vēsturē)</summary>
    static void AddConverted(BrowserTab t, string path, string url)
    {
        Downloads.Load();
        var size = new FileInfo(path).Length;
        var it = new DlEntry { Url = url.StartsWith("http") ? url : t.Url, Path = path, Total = size, Received = size, Started = Store.Now(), Ended = Store.Now(), State = 1 };
        if (!t.Incognito && !t.Secret) try { it.Id = Store.AddDownload(it.Url, it.Path, it.Total); Store.FinishDownload(it.Id, it.Path, it.Total, 1); } catch { }
        Downloads.Items.Insert(0, it);
        Downloads.Unseen = true; Downloads.RaiseChanged();
    }

    async void ConvertImage(BrowserTab t, string url)
    {
        if (t.Web.CoreWebView2 is not { } cw) return;
        string? temp = null;
        try
        {
            byte[] data; string ext;
            if (url.StartsWith("data:") || url.StartsWith("blob:")) (data, ext) = await InPageAsync(cw, url);
            else if (await FromPageAsync(cw, url) is { } got) (data, ext) = (got.Item1, "." + got.Item2);
            else
            {
                temp = TempDir();
                var f = await FetchAsync(t, url, Path.Combine(temp, "x"), null, CancellationToken.None);
                (data, ext) = (await File.ReadAllBytesAsync(f), Path.GetExtension(f));
                File.Delete(f);
            }
            ext = Sniff(data) ?? ext;
            if (!ImageConvert.Can("x" + ext)) { Toast(L.T("Attēlu nevar nolasīt")); if (temp != null) Directory.Delete(temp, true); return; }
            temp ??= TempDir();
            var path = Path.Combine(temp, NameFor(url, t.Host.Length > 0 ? t.Host : "attels") + ext);
            await File.WriteAllBytesAsync(path, data);
            ImageConvert.Open(this, new[] { path }, temp, p => AddConverted(t, p, url));
        }
        catch (Exception ex)
        {
            App.Log(ex); Toast(L.T("Neizdevās: {0}", ex.Message));
            if (temp != null) try { Directory.Delete(temp, true); } catch { }
        }
    }

    /// <summary>Attēla veids pēc satura (serveri mēdz melot paplašinājumā)</summary>
    static string? Sniff(byte[] d)
    {
        if (d.Length < 16) return null;
        var s = System.Text.Encoding.Latin1.GetString(d, 0, 16);
        if (d[0] == 0x89 && s[1..4] == "PNG") return ".png";
        if (d[0] == 0xFF && d[1] == 0xD8) return ".jpg";
        if (s.StartsWith("GIF8")) return ".gif";
        if (s.StartsWith("RIFF") && s[8..12] == "WEBP") return ".webp";
        if (s.StartsWith("BM")) return ".bmp";
        if (s[4..8] == "ftyp") return s[8..12] is "avif" or "avis" ? ".avif" : s[8..11] is "hei" or "mif" ? ".heic" : null;
        if (d[0] == 0 && d[1] == 0 && d[2] == 1 && d[3] == 0) return ".ico";
        return System.Text.Encoding.UTF8.GetString(d, 0, Math.Min(d.Length, 2000)).Contains("<svg") ? ".svg" : null;
    }

    /// <summary>blob: un data: adreses nolasa pati lapa</summary>
    static async Task<(byte[] Data, string Ext)> InPageAsync(CoreWebView2 cw, string url)
    {
        var js = "(async()=>{const b=await(await fetch(" + JsonSerializer.Serialize(url) + ")).blob();if(b.size>3e8)throw 1;return await new Promise((r,j)=>{const f=new FileReader();f.onload=()=>r(f.result);f.onerror=j;f.readAsDataURL(b);});})()";
        using var d = JsonDocument.Parse(await cw.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression = js, awaitPromise = true, returnByValue = true })));
        if (d.RootElement.TryGetProperty("exceptionDetails", out _) || d.RootElement.GetProperty("result").GetProperty("value").GetString() is not { } v || v.IndexOf(',') is var c && c < 0)
            throw new InvalidOperationException(L.T("Šo failu lapa neļauj paņemt"));
        return (Convert.FromBase64String(v[(c + 1)..]), TypeExt(v[5..c].Split(';')[0]));
    }

    static string TypeExt(string type) => type.ToLowerInvariant() switch
    {
        "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", "image/avif" => ".avif", "image/gif" => ".gif", "image/svg+xml" => ".svg", "image/bmp" => ".bmp",
        "image/x-icon" or "image/vnd.microsoft.icon" => ".ico", "image/heic" => ".heic", "image/tiff" => ".tiff",
        "video/mp4" => ".mp4", "video/webm" => ".webm", "video/quicktime" => ".mov", "video/x-matroska" => ".mkv", "video/mp2t" => ".ts",
        "audio/mpeg" or "audio/mp3" => ".mp3", "audio/mp4" or "audio/x-m4a" => ".m4a", "audio/aac" => ".aac", "audio/ogg" => ".ogg", "audio/opus" => ".opus", "audio/wav" or "audio/x-wav" or "audio/wave" => ".wav", "audio/flac" or "audio/x-flac" => ".flac", "audio/webm" => ".webm",
        _ => "",
    };

    /// <summary>Faila lejupielāde kā lapai (sīkdatnes + Referer; katrai pārvirzīšanai – tikai tās vietnes sīkdatnes)</summary>
    static async Task<string> FetchAsync(BrowserTab t, string url, string basePath, IProgress<double>? progress, CancellationToken ct)
    {
        for (var hop = 0; hop < 8; hop++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            foreach (var (k, v) in await VideoGrab.HeadersAsync(t, url)) req.Headers.TryAddWithoutValidation(k, v);
            using var r = await PageHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)r.StatusCode is >= 300 and < 400 && r.Headers.Location is { } loc)
            {
                var next = new Uri(new Uri(url), loc);
                if (next.Scheme is not ("http" or "https")) break;
                url = next.ToString(); continue;
            }
            var type = r.Content.Headers.ContentType?.MediaType ?? "";
            if (!r.IsSuccessStatusCode || type.StartsWith("text/")) throw new InvalidOperationException(L.T("Šo failu lapa neļauj paņemt"));
            var ext = TypeExt(type) is { Length: > 0 } te ? te : ExtOf(url);
            if (!ImageConvert.Can("x" + ext) && !MediaConvert.Can("x" + ext)) throw new InvalidOperationException(L.T("Šo failu lapa neļauj paņemt"));
            var path = basePath + ext; var total = r.Content.Headers.ContentLength ?? 0;
            await using var s = await r.Content.ReadAsStreamAsync(ct); await using var f = File.Create(path);
            var buf = new byte[1 << 17]; long got = 0; int n, last = -1;
            while ((n = await s.ReadAsync(buf, ct)) > 0)
            {
                await f.WriteAsync(buf.AsMemory(0, n), ct); got += n;
                var pc = total > 0 ? (int)(got * 100 / total) : 0;
                if (pc != last) progress?.Report(last = pc);
            }
            return path;
        }
        throw new InvalidOperationException(L.T("Šo failu lapa neļauj paņemt"));
    }

    /// <summary>Video/audio no lapas. Atskaņotāja «blob:» adresei izmanto lapā pamanīto straumi vai failu.</summary>
    async void ConvertMedia(BrowserTab t, string kind, string src)
    {
        if (t.Web.CoreWebView2 is not { } cw) return;
        if (VideoGrab.YouTubeId(t.Url) is { } yt) { YouTubeDl.ShowMenu(this, t, yt); return; } // YouTube: savs izvēles logs (kvalitāte, MP3)
        if (src.StartsWith("http")) { OpenMedia(t, src, ExtOf(src) == ".m3u8" ? "hls" : kind, ""); return; }
        if (src.StartsWith("blob:") || src.StartsWith("data:"))
        {
            // vesels fails lapas atmiņā – ņem tieši to; straumes (MediaSource) tā nolasīt nevar
            string? temp = null;
            try
            {
                var (data, ext) = await InPageAsync(cw, src);
                if (MediaConvert.Can("x" + ext) && data.Length > 0)
                {
                    temp = TempDir();
                    var p = Path.Combine(temp, NameFor("", t.Title.Length > 0 ? t.Title : t.Host) + ext);
                    await File.WriteAllBytesAsync(p, data);
                    MediaConvert.Open(this, null, new List<string> { p }, temp, r => AddConverted(t, r, t.Url));
                    return;
                }
            }
            catch (Exception ex) { if (ex is not InvalidOperationException) App.Log(ex); if (temp != null) try { Directory.Delete(temp, true); } catch { } }
        }
        var found = t.Media.Where(x => x.Kind is "hls" or "video" or "audio").ToList();
        if (found.Count == 1) { OpenMedia(t, found[0].Url, found[0].Kind, found[0].Label); return; }
        if (found.Count > 1)
        {
            var m = new ContextMenu { PlacementTarget = this, Placement = PlacementMode.MousePoint };
            MI(m, L.T("Kuru failu konvertēt?"), "", () => { }, false);
            foreach (var x in found.Take(15)) MI(m, Short(MediaName(t, x), 60), x.Kind == "audio" ? "\uE8D6" : "\uE714", () => OpenMedia(t, x.Url, x.Kind, x.Label)).ToolTip = x.Url;
            m.IsOpen = true;
            return;
        }
        if (src.StartsWith("blob:")) { Toast(L.T("Šo failu lapa neļauj paņemt")); return; }
        Toast(L.T("Vispirms palaid video, tad mēģini vēlreiz"));
    }

    static string MediaName(BrowserTab t, (string Url, string Kind, string Label) x) =>
        x.Label.Length > 0 ? x.Label : x.Kind == "hls" ? t.Title + " · " + L.T("straume") : Uri.TryCreate(x.Url, UriKind.Absolute, out var u) && Path.GetFileName(u.AbsolutePath) is { Length: > 0 } f ? f : t.Title;

    void OpenMedia(BrowserTab t, string url, string kind, string label)
    {
        var temp = TempDir(); var title = label.Length > 0 ? label : t.Title.Length > 0 ? t.Title : t.Host;
        MediaConvert.Open(this, (p, ct) => kind == "hls"
            ? VideoGrab.FetchHlsAsync(t, url, Path.Combine(temp, NameFor("", title)), p, ct)
            : FetchAsync(t, url, Path.Combine(temp, NameFor(url, title)), p, ct), null, temp, p => AddConverted(t, p, url));
    }
}
