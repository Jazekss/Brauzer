using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>
/// Video lejupielāde: (1) ārējs serviss vietnēm, kuru video nav tieši lejupielādējami (YouTube u.c.) – saite tiek atvērta
/// izvēlētajā servisā; (2) tīklā pamanīti audio/video faili un HLS straumes (.m3u8), kuras lejupielādē pa segmentiem.
/// </summary>
public static class VideoGrab
{
    public record Svc(string Id, string Name, string Template);

    /// <summary>{url} – lapas adrese (URI kodēta), {id} – YouTube video ID</summary>
    public static readonly Svc[] Services =
    {
        new("cobalt", "cobalt.tools", "https://cobalt.tools/#{url}"),
        new("ssyoutube", "ssyoutube.com", "https://ssyoutube.com/watch?v={id}"),
        new("y2mate", "y2mate", "https://www.y2mate.com/youtube/{id}"),
    };

    static readonly Regex YtId = new(@"(?:youtube(?:-nocookie)?\.com/(?:watch\?(?:.*&)?v=|shorts/|embed/|live/)|youtu\.be/)([\w-]{11})", RegexOptions.IgnoreCase);
    static readonly Regex Hosts = new(@"^https?://([\w-]+\.)*(youtube\.com|youtu\.be|tiktok\.com|instagram\.com|x\.com|twitter\.com|vimeo\.com|reddit\.com|soundcloud\.com|twitch\.tv|facebook\.com|bilibili\.com|pinterest\.\w+|dailymotion\.com|tumblr\.com|vk\.com|ok\.ru|rutube\.ru|streamable\.com|bsky\.app|loom\.com)/.+", RegexOptions.IgnoreCase);

    public static string? YouTubeId(string url) => YtId.Match(url) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>Lapa, kuras video var lejupielādēt ar servisu (YouTube – tikai video lapas, ne sākumlapa)</summary>
    public static bool Supported(string url)
    {
        if (!Hosts.IsMatch(url)) return false;
        if (Regex.IsMatch(url, @"youtube\.com|youtu\.be", RegexOptions.IgnoreCase)) return YouTubeId(url) != null;
        return true;
    }

    /// <summary>Vietnes atslēga servisu vērtējumiem (youtu.be → youtube.com, bez www.)</summary>
    public static string SiteKey(string page)
    {
        if (YouTubeId(page) != null) return "youtube.com";
        return Uri.TryCreate(page, UriKind.Absolute, out var u) ? Regex.Replace(u.Host.ToLowerInvariant(), @"^(www|m|mobile)\.", "") : "";
    }

    /// <summary>Visi servisi: iebūvētie + paša pievienotie, bez pavisam noņemtajiem</summary>
    public static List<Svc> All(Settings s) =>
        Services.Concat(s.VideoCustom.Select(t => new Svc("c:" + t, HostOf(t), t)))
            .Where(x => !s.VideoBad.Contains(x.Id + "|*")).ToList();

    /// <summary>Servisi, kas der šai lapai (bez tiem, kurus lietotājs atzīmēja kā nestrādājošus šajā vietnē; {id} – tikai YouTube)</summary>
    public static List<Svc> ForPage(Settings s, string page)
    {
        var site = SiteKey(page); var yt = YouTubeId(page) != null;
        return All(s).Where(x => !s.VideoBad.Contains(x.Id + "|" + site) && (yt || !x.Template.Contains("{id}"))).ToList();
    }

    /// <summary>Galvenais serviss šai lapai: izvēlētais, ja der, citādi pirmais derīgais</summary>
    public static Svc? Current(Settings s, string page)
    {
        var list = ForPage(s, page);
        var id = s.VideoService.Contains('{') ? "c:" + s.VideoService : s.VideoService;
        return list.FirstOrDefault(x => x.Id == id) ?? list.FirstOrDefault();
    }

    public static string ServiceUrl(Svc svc, string page)
    {
        var id = YouTubeId(page);
        if (id != null) page = "https://www.youtube.com/watch?v=" + id; // bez saraksta/laika parametriem
        return svc.Template.Replace("{url}", Uri.EscapeDataString(page)).Replace("{id}", id ?? "");
    }

    public static bool ValidTemplate(string v) => v.StartsWith("http") && (v.Contains("{url}") || v.Contains("{id}")) && Uri.TryCreate(v.Replace("{url}", "x").Replace("{id}", "x"), UriKind.Absolute, out _);

    public static string HostOf(string url) => Uri.TryCreate(url.Replace("{url}", "x").Replace("{id}", "x"), UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : url;

    // ------------------------------------------------------------
    //  Tīklā pamanīti mediju faili
    // ------------------------------------------------------------

    static readonly Regex SegName = new(@"^(seg|segment|chunk|frag|fragment|init|part|range)[\W_\d]|^\d+\.(mp4|m4a|m4v|webm|aac)$", RegexOptions.IgnoreCase);
    static readonly Regex MediaExt = new(@"\.(m3u8|mp4|m4a|m4v|mp3|webm|ogg|oga|opus|flac|wav|aac|mov)$", RegexOptions.IgnoreCase);

    /// <summary>Tīkla pieprasījums – ja tas ir audio/video fails vai HLS saraksts, pievieno cilnes sarakstam</summary>
    public static bool Sniff(BrowserTab t, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return false;
        var m = MediaExt.Match(u.AbsolutePath);
        if (!m.Success) return false;
        // straumju gabali (DASH/HLS segmenti), nevis veseli faili
        if (SegName.IsMatch(Path.GetFileName(u.AbsolutePath)) || Regex.IsMatch(u.Query, @"(^|[?&])(range|bytestart|byterange)=", RegexOptions.IgnoreCase)) return false;
        var ext = m.Groups[1].Value.ToLowerInvariant();
        var kind = ext == "m3u8" ? "hls" : ext is "mp3" or "m4a" or "oga" or "opus" or "flac" or "wav" or "aac" ? "audio" : "video";
        if (t.Media.Any(x => x.Url == url) || t.MediaChildren.Contains(url) || t.Media.Count >= 50) return false;
        if (kind != "hls")
        {
            // daudz failu no vienas mapes = straumes segmenti, nevis atsevišķi faili
            var dir = url.Split('?')[0];
            dir = dir[..dir.LastIndexOf('/')];
            var n = t.MediaDirs.TryGetValue(dir, out var c) ? c + 1 : 1;
            t.MediaDirs[dir] = n;
            if (n > 2) { t.Media.RemoveAll(x => x.Url.Split('?')[0].StartsWith(dir + "/")); return true; }
        }
        else if (Regex.IsMatch(url, @"[_/-](\d{3,4}p?|video|audio|chunklist|index-[a-z]\d)[^/]*\.m3u8", RegexOptions.IgnoreCase) && t.Media.Any(x => x.Kind == "hls"))
            return false; // apakšsaraksts – galvenais jau ir
        t.Media.Add((url, kind, ""));
        return true;
    }

    /// <summary>Atbilde ar Content-Type: straumes bez .m3u8 adresē atrod pēc tipa; HTML «video» adreses izmet</summary>
    public static bool SniffResponse(BrowserTab t, string url, string ctype)
    {
        ctype = ctype.ToLowerInvariant();
        if (ctype.StartsWith("text/html")) return t.Media.RemoveAll(x => x.Url == url) > 0;
        if (!ctype.Contains("mpegurl") || !url.StartsWith("http") || t.Media.Any(x => x.Url == url) || t.MediaChildren.Contains(url) || t.Media.Count >= 50) return false;
        if (t.Media.Any(x => x.Kind == "hls")) return false; // galvenais saraksts jau ir (šis, visticamāk, apakšsaraksts)
        t.Media.Add((url, "hls", ""));
        return true;
    }

    // ------------------------------------------------------------
    //  HLS lejupielāde
    // ------------------------------------------------------------

    record Variant(string Url, string Label, int Height, long Bw, string? Audio);
    record Seg(string Url, long? Offset, long? Length, byte[]? Key, byte[]? Iv);

    static readonly HttpClient Http = new(new HttpClientHandler { UseCookies = false, AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(40) };

    internal static async Task<Dictionary<string, string>> HeadersAsync(BrowserTab t, string url)
    {
        var h = new Dictionary<string, string>();
        var cw = t.Web.CoreWebView2;
        if (cw == null) return h;
        h["User-Agent"] = cw.Settings.UserAgent;
        if (!t.IsInternal) h["Referer"] = cw.Source;
        try
        {
            var list = await cw.CookieManager.GetCookiesAsync(url);
            if (list.Count > 0) h["Cookie"] = string.Join("; ", list.Select(c => c.Name + "=" + c.Value));
        }
        catch { }
        return h;
    }

    static async Task<byte[]> GetAsync(string url, Dictionary<string, string> h, CancellationToken ct, long? off = null, long? len = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        foreach (var (k, v) in h) req.Headers.TryAddWithoutValidation(k, v);
        if (off != null && len != null) req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(off, off + len - 1);
        using var r = await Http.SendAsync(req, ct);
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadAsByteArrayAsync(ct);
    }

    static string Abs(string baseUrl, string u) => new Uri(new Uri(baseUrl), u.Trim()).ToString();
    static string? Attr(string line, string name) => Regex.Match(line, name + "=(\"[^\"]*\"|[^,]*)") is { Success: true } m ? m.Groups[1].Value.Trim('"') : null;

    static List<Variant> Variants(string baseUrl, string text)
    {
        var audio = new Dictionary<string, string>();
        foreach (var l in text.Split('\n').Select(x => x.Trim()).Where(x => x.StartsWith("#EXT-X-MEDIA:") && x.Contains("TYPE=AUDIO")))
            if (Attr(l, "GROUP-ID") is { } g && Attr(l, "URI") is { } u && (!audio.ContainsKey(g) || l.Contains("DEFAULT=YES"))) audio[g] = Abs(baseUrl, u);
        var res = new List<Variant>();
        var lines = text.Split('\n').Select(x => x.Trim()).ToArray();
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith("#EXT-X-STREAM-INF:")) continue;
            var l = lines[i];
            var j = i + 1; while (j < lines.Length && (lines[j].Length == 0 || lines[j].StartsWith("#"))) j++;
            if (j >= lines.Length) break;
            long.TryParse(Attr(l, "BANDWIDTH"), out var bw);
            var h = Attr(l, "RESOLUTION") is { } r && r.Split('x') is { Length: 2 } p && int.TryParse(p[1], out var hh) ? hh : 0;
            var a = Attr(l, "AUDIO") is { } ag && audio.TryGetValue(ag, out var au) ? au : null;
            var label = (h > 0 ? h + "p" : L.T("Kvalitāte")) + (bw > 0 ? $" · {bw / 1000} kbit/s" : "");
            res.Add(new Variant(Abs(baseUrl, lines[j]), label, h, bw, a));
        }
        return res.GroupBy(v => v.Height > 0 ? v.Height.ToString() : v.Url).Select(g => g.OrderByDescending(v => v.Bw).First())
            .OrderByDescending(v => v.Height).ThenByDescending(v => v.Bw).ToList();
    }

    static async Task<(List<Seg> Segs, Seg? Init, bool Live, bool Drm)> MediaAsync(string url, string text, Dictionary<string, string> h, CancellationToken ct)
    {
        var segs = new List<Seg>();
        Seg? init = null;
        byte[]? key = null; string? ivHex = null; bool drm = false;
        long seq = 0, next = 0;
        var keys = new Dictionary<string, byte[]>();
        long? off = null, len = null;
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.Trim();
            if (l.StartsWith("#EXT-X-MEDIA-SEQUENCE:")) long.TryParse(l[22..], out seq);
            else if (l.StartsWith("#EXT-X-KEY:"))
            {
                var method = Attr(l, "METHOD");
                if (method == "NONE") { key = null; ivHex = null; }
                else if (method == "AES-128" && Attr(l, "URI") is { } ku)
                {
                    var ka = Abs(url, ku);
                    if (!keys.TryGetValue(ka, out key)) keys[ka] = key = await GetAsync(ka, h, ct);
                    ivHex = Attr(l, "IV");
                }
                else drm = true;
            }
            else if (l.StartsWith("#EXT-X-MAP:") && Attr(l, "URI") is { } mu)
            {
                long? mo = null, ml = null;
                if (Attr(l, "BYTERANGE") is { } br) { var p = br.Split('@'); ml = long.Parse(p[0]); mo = p.Length > 1 ? long.Parse(p[1]) : 0; }
                init = new Seg(Abs(url, mu), mo, ml, null, null);
            }
            else if (l.StartsWith("#EXT-X-BYTERANGE:"))
            {
                var p = l[17..].Split('@'); len = long.Parse(p[0]); off = p.Length > 1 ? long.Parse(p[1]) : next;
            }
            else if (l.Length > 0 && !l.StartsWith("#"))
            {
                byte[]? iv = null;
                if (key != null)
                {
                    iv = new byte[16];
                    if (ivHex != null) iv = Convert.FromHexString(ivHex.Replace("0x", "").Replace("0X", "").PadLeft(32, '0'));
                    else { var n = seq + segs.Count; for (int i = 15; i >= 8; i--) { iv[i] = (byte)(n & 0xFF); n >>= 8; } }
                }
                segs.Add(new Seg(Abs(url, l), off, len, key, iv));
                if (off != null && len != null) next = off.Value + len.Value;
                off = len = null;
            }
        }
        return (segs, init, !text.Contains("#EXT-X-ENDLIST"), drm);
    }

    /// <summary>Izvēlne/darbība HLS ierakstam: ja vairākas kvalitātes – jautā, tad lejupielādē</summary>
    public static async void DownloadHls(MainWindow w, BrowserTab t, string url, string label)
    {
        try
        {
            var h = await HeadersAsync(t, url);
            var text = System.Text.Encoding.UTF8.GetString(await GetAsync(url, h, CancellationToken.None));
            if (!text.Contains("#EXTM3U")) { w.Toast(L.T("Tas nav straumes saraksts")); return; }
            var name = Safe(label.Length > 0 ? label : t.Title.Length > 0 ? t.Title : "video");
            if (text.Contains("#EXT-X-STREAM-INF"))
            {
                var vs = Variants(url, text);
                if (vs.Count == 0) return;
                if (vs.Count == 1) { Start(w, t, name, vs[0].Url, vs[0].Audio, h); return; }
                var m = new ContextMenu { PlacementTarget = w.MediaBtn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                MainWindow.MI(m, L.T("Izvēlies kvalitāti"), "", () => { }, false);
                foreach (var v in vs) MainWindow.MI(m, v.Label, "", () => Start(w, t, name, v.Url, v.Audio, h));
                m.IsOpen = true;
                return;
            }
            Start(w, t, name, url, null, h);
        }
        catch (Exception ex) { App.Log(ex); w.Toast(L.T("Neizdevās: {0}", ex.Message)); }
    }

    /// <summary>Straume → viens fails pārveidotājam (labākā kvalitāte līdz 1080p; atsevišķu skaņu pievieno)</summary>
    internal static async Task<string> FetchHlsAsync(BrowserTab t, string url, string basePath, IProgress<double> progress, CancellationToken ct)
    {
        var h = await HeadersAsync(t, url);
        var text = System.Text.Encoding.UTF8.GetString(await GetAsync(url, h, ct));
        if (!text.Contains("#EXTM3U")) throw new InvalidOperationException(L.T("Tas nav straumes saraksts"));
        string video = url; string? audio = null;
        if (text.Contains("#EXT-X-STREAM-INF"))
        {
            var vs = Variants(url, text);
            var v = vs.FirstOrDefault(x => x.Height is > 0 and <= 1080) ?? vs.FirstOrDefault() ?? throw new InvalidOperationException(L.T("tukša straume"));
            (video, audio) = (v.Url, v.Audio);
        }
        var it = new DlEntry();
        it.PropertyChanged += (_, _) => progress.Report(Math.Min(99, it.Progress));
        var vp = await OneAsync(video, h, it, ct, basePath, 0);
        if (audio == null) return vp;
        var ap = await OneAsync(audio, h, it, ct, basePath + " (audio)", 0);
        if (!vp.EndsWith(".mp4") || !ap.EndsWith(".mp4")) throw new InvalidOperationException(L.T("Šai straumei skaņa ir atsevišķi – lejupielādē to ar video pogu"));
        var merged = Unique(basePath + ".mp4");
        await Task.Run(() => Fmp4.Merge(vp, ap, merged), ct);
        return merged;
    }

    static string Safe(string s) { s = Regex.Replace(s, @"[\\/:*?""<>|\r\n\t]+", " ").Trim(); return s.Length > 80 ? s[..80] : s.Length == 0 ? "video" : s; }

    static async void Start(MainWindow w, BrowserTab t, string name, string video, string? audio, Dictionary<string, string> h)
    {
        Downloads.Load();
        var cts = new CancellationTokenSource();
        var it = new DlEntry { Url = video, Path = Path.Combine(App.S.Downloads, name + ".ts"), Started = Store.Now(), State = 0, Cancel = cts, Profile = t.Incognito ? "Incognito" : t.Secret ? "Secret" : "Default" };
        Downloads.Items.Insert(0, it);
        w.ShowDownloads();
        w.Toast(L.T("Lejupielādē straumi: {0}", name));
        try
        {
            Directory.CreateDirectory(App.S.Downloads);
            var parts = new List<string>();
            var v = await OneAsync(video, h, it, cts.Token, Path.Combine(App.S.Downloads, name), 0);
            parts.Add(v);
            it.Path = v;
            if (audio != null) parts.Add(await OneAsync(audio, h, it, cts.Token, Path.Combine(App.S.Downloads, name + " (audio)"), 0));
            it.State = 1; it.Total = it.Received;
            Downloads.Unseen = true;
            (App.LastActive ?? w).Toast(L.T("Lejupielādēts: {0}", Path.GetFileName(v)) + (audio != null ? " " + L.T("(skaņa atsevišķā failā)") : ""));
        }
        catch (OperationCanceledException) { it.State = 3; }
        catch (Exception ex) { App.Log(ex); it.State = 2; (App.LastActive ?? w).Toast(L.T("Neizdevās: {0}", ex.Message)); }
        it.Ended = Store.Now(); it.Cancel = null;
        if (!it.Private) try { if (it.State == 1) it.Id = Store.AddDownload(it.Url, it.Path, it.Total); if (it.Id > 0) Store.FinishDownload(it.Id, it.Path, it.Total, it.State); } catch { }
        it.Refresh();
        Downloads.RaiseChanged();
    }

    /// <summary>Viens media saraksts → fails (.mp4 fMP4 straumēm, .ts pārējām; .aac/.ts skaņai)</summary>
    static async Task<string> OneAsync(string url, Dictionary<string, string> h, DlEntry it, CancellationToken ct, string basePath, int _)
    {
        var text = System.Text.Encoding.UTF8.GetString(await GetAsync(url, h, ct));
        var (segs, init, live, drm) = await MediaAsync(url, text, h, ct);
        if (drm) throw new InvalidOperationException(L.T("aizsargāts (DRM)"));
        if (live) throw new InvalidOperationException(L.T("tiešraidi nevar lejupielādēt"));
        if (segs.Count == 0) throw new InvalidOperationException(L.T("tukša straume"));
        var first = segs[0].Url.Split('?')[0].ToLowerInvariant();
        var ext = init != null || first.EndsWith(".m4s") || first.EndsWith(".mp4") ? ".mp4" : first.EndsWith(".aac") ? ".aac" : ".ts";
        var path = Unique(basePath + ext);
        it.Path = path;
        var tmp = path + ".part";
        try
        {
            await using (var f = File.Create(tmp))
            {
                if (init != null) { var b = await GetAsync(init.Url, h, ct, init.Offset, init.Length); await f.WriteAsync(b, ct); it.Received += b.Length; }
                // 4 segmenti paralēli, rakstīti secībā
                var queue = new Queue<Task<byte[]>>();
                int i = 0;
                while (i < segs.Count || queue.Count > 0)
                {
                    while (i < segs.Count && queue.Count < 4) { var s = segs[i++]; queue.Enqueue(SegAsync(s, h, ct)); }
                    var data = await queue.Dequeue();
                    await f.WriteAsync(data, ct);
                    it.Received += data.Length;
                    it.Total = (long)(it.Received / Math.Max(1.0, i - queue.Count) * segs.Count);
                    it.Tick();
                }
            }
            File.Move(tmp, path);
        }
        catch { try { File.Delete(tmp); } catch { } throw; }
        return path;
    }

    static async Task<byte[]> SegAsync(Seg s, Dictionary<string, string> h, CancellationToken ct)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                var b = await GetAsync(s.Url, h, ct, s.Offset, s.Length);
                if (s.Key == null) return b;
                using var aes = Aes.Create();
                aes.Key = s.Key;
                return aes.DecryptCbc(b, s.Iv!, PaddingMode.PKCS7);
            }
            catch (Exception) when (attempt < 2 && !ct.IsCancellationRequested) { await Task.Delay(800, ct); }
        }
    }

    static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!; var n = Path.GetFileNameWithoutExtension(path); var ext = Path.GetExtension(path);
        for (int i = 1; ; i++) { var p = Path.Combine(dir, $"{n} ({i}){ext}"); if (!File.Exists(p)) return p; }
    }
}
