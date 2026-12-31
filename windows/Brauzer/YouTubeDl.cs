using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Brauzer;

/// <summary>
/// YouTube video lejupielāde bez ārēja servisa: InnerTube player atbilde (klients no config/youtube.json – to var
/// nomainīt GitHub bez jaunas versijas), faili pa 10 MB gabaliem, video + audio apvieno Fmp4.Merge (bez pārkodēšanas).
/// Ja YouTube prasa apstiprināt, ka neesi robots, to neapiet – piedāvā servisu.
/// </summary>
public static class YouTubeDl
{
    const string RemoteConfig = "https://raw.githubusercontent.com/Jazekss/Brauzer/main/config/youtube.json";
    static JsonObject? cfg; static DateTime cfgAt;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public record Fmt(int Itag, string Mime, string Codecs, int Height, long Size, string Url, bool Audio, bool Progressive)
    {
        public string Ext => Mime.Contains("webm") ? "webm" : Audio ? "m4a" : "mp4";
    }
    public record Info(string Title, List<Fmt> Formats, double Seconds);

    static async Task<JsonObject> ConfigAsync()
    {
        if (cfg != null && (DateTime.Now - cfgAt).TotalHours < 12) return cfg;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, RemoteConfig);
            req.Headers.UserAgent.ParseAdd("Brauzer");
            using var r = await Http.SendAsync(req);
            if (r.IsSuccessStatusCode && JsonNode.Parse(await r.Content.ReadAsStringAsync()) is JsonObject o && o["client"] is JsonObject) { cfg = o; cfgAt = DateTime.Now; return o; }
        }
        catch { }
        var f = Path.Combine(AppContext.BaseDirectory, "ext", "youtube.json");
        cfg = (JsonObject)JsonNode.Parse(File.ReadAllText(f))!; cfgAt = DateTime.Now.AddHours(-11); // vietējais – mēģina vēlreiz pēc stundas
        return cfg;
    }

    static string UA(JsonObject c) => c["userAgent"]?.GetValue<string>() ?? "Mozilla/5.0";

    /// <summary>Video formāti; izņēmums ar lietotājam saprotamu tekstu, ja YouTube nedod</summary>
    public static async Task<Info> InfoAsync(string videoId)
    {
        var c = await ConfigAsync();
        var client = (JsonObject)c["client"]!.DeepClone();
        client["hl"] = "en";
        var body = new JsonObject { ["videoId"] = videoId, ["context"] = new JsonObject { ["client"] = client }, ["contentCheckOk"] = true, ["racyCheckOk"] = true };
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://www.youtube.com/youtubei/v1/player?prettyPrint=false")
        { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        req.Headers.TryAddWithoutValidation("User-Agent", UA(c));
        if (c["clientId"]?.GetValue<string>() is { } cid) req.Headers.TryAddWithoutValidation("X-YouTube-Client-Name", cid);
        req.Headers.TryAddWithoutValidation("X-YouTube-Client-Version", client["clientVersion"]?.GetValue<string>() ?? "");
        using var r = await Http.SendAsync(req);
        r.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        var o = doc.RootElement;
        var status = o.TryGetProperty("playabilityStatus", out var ps) && ps.TryGetProperty("status", out var st) ? st.GetString() : "";
        if (status != "OK")
        {
            var reason = ps.ValueKind == JsonValueKind.Object && ps.TryGetProperty("reason", out var rs) ? rs.GetString() ?? "" : "";
            throw new InvalidOperationException(status == "LOGIN_REQUIRED" ? L.T("YouTube šobrīd prasa pieteikties vai apstiprināt, ka neesi robots – izmanto lejupielādes servisu vai mēģini vēlāk") : reason.Length > 0 ? reason : status ?? "");
        }
        var title = o.TryGetProperty("videoDetails", out var vd) && vd.TryGetProperty("title", out var tt) ? tt.GetString() ?? "video" : "video";
        double secs = vd.ValueKind == JsonValueKind.Object && vd.TryGetProperty("lengthSeconds", out var ls) && double.TryParse(ls.GetString(), out var sec) ? sec : 0;
        var list = new List<Fmt>();
        if (o.TryGetProperty("streamingData", out var sd))
            foreach (var (key, prog) in new[] { ("formats", true), ("adaptiveFormats", false) })
                if (sd.TryGetProperty(key, out var arr))
                    foreach (var f in arr.EnumerateArray())
                    {
                        if (!f.TryGetProperty("url", out var u)) continue; // šifrētu (signatureCipher) neizmanto
                        var mime = f.GetProperty("mimeType").GetString() ?? "";
                        var codecs = System.Text.RegularExpressions.Regex.Match(mime, "codecs=\"([^\"]+)\"").Groups[1].Value;
                        long size = f.TryGetProperty("contentLength", out var cl) && long.TryParse(cl.GetString(), out var n) ? n : 0;
                        list.Add(new Fmt(f.GetProperty("itag").GetInt32(), mime.Split(';')[0], codecs, f.TryGetProperty("height", out var h) ? h.GetInt32() : 0,
                            size, u.GetString()!, mime.StartsWith("audio"), prog));
                    }
        if (list.Count == 0) throw new InvalidOperationException(L.T("YouTube nedeva lejupielādējamus failus"));
        return new Info(title, list, secs);
    }

    // pēdējās atbildes (adreses derīgas vairākas stundas): pogas pārbaude un izvēlne izmanto vienu pieprasījumu
    static readonly Dictionary<string, (DateTime At, Info? Info, string? Error)> cache = new();

    static async Task<(Info? Info, string? Error)> GetAsync(string videoId)
    {
        if (cache.TryGetValue(videoId, out var c) && (DateTime.Now - c.At).TotalMinutes < (c.Info != null ? 60 : 2)) return (c.Info, c.Error);
        Info? info = null; string? err = null;
        try { info = await InfoAsync(videoId); }
        catch (Exception ex) { err = ex is HttpRequestException ? L.T("Nav savienojuma ar YouTube") : ex.Message; }
        if (cache.Count > 50) cache.Clear();
        cache[videoId] = (DateTime.Now, info, err);
        return (info, err);
    }

    /// <summary>Vai šo video var lejupielādēt tieši (YouTube lapas poga tad iekrāsojas un pulsē)</summary>
    public static async Task<bool> ProbeAsync(string videoId) => (await GetAsync(videoId)).Info != null;

    /// <summary>Kvalitātes izvēlne: no multivides pogas (place == null) vai pie lejupielādes pogas YouTube lapā</summary>
    public static async void ShowMenu(MainWindow w, BrowserTab t, string videoId, Point? place = null)
    {
        var page = "https://www.youtube.com/watch?v=" + videoId;
        var (info, err) = await GetAsync(videoId);
        var m = new ContextMenu();
        if (place is { } pt) { m.PlacementTarget = t.Web; m.Placement = System.Windows.Controls.Primitives.PlacementMode.RelativePoint; m.HorizontalOffset = pt.X; m.VerticalOffset = pt.Y + 4; }
        else { m.PlacementTarget = w.MediaBtn; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; }
        if (info == null)
        {
            // YouTube nedod (piem., prasa apstiprināt, ka neesi robots): to neapiet – piedāvā servisu jaunā cilnē
            MainWindow.MI(m, L.T("YouTube šobrīd neļauj lejupielādēt tieši"), "", () => { }, false).ToolTip = err;
            foreach (var x in VideoGrab.ForPage(App.S, page))
                MainWindow.MI(m, L.T("Lejupielādēt ar {0}", x.Name), "\uE8A7", () => w.OpenInService(t, x, page));
            MainWindow.MI(m, L.T("Kopēt video saiti"), "\uE8C8", () => { try { Clipboard.SetText(page); w.Toast(L.T("Saite nokopēta")); } catch { } });
            m.IsOpen = true;
            return;
        }
        // MP4 audio (AAC) – apvienojams ar MP4 video
        var audio = info.Formats.Where(f => f.Audio && f.Mime == "audio/mp4" && f.Size > 0).OrderByDescending(f => f.Size).FirstOrDefault();
        MainWindow.MI(m, Short(info.Title), "", () => { }, false);
        if (audio != null)
        {
            // katram augstumam: H.264 (atskaņo visur), ja nav – AV1
            var vids = info.Formats.Where(f => !f.Audio && !f.Progressive && f.Mime == "video/mp4" && f.Size > 0 && f.Height > 0)
                .GroupBy(f => f.Height).OrderByDescending(g => g.Key)
                .Select(g => g.FirstOrDefault(f => f.Codecs.StartsWith("avc1")) ?? g.First());
            foreach (var v in vids)
            {
                var label = $"{v.Height}p" + (v.Codecs.StartsWith("av01") ? " · AV1" : "") + "   " + Fmt0(v.Size + audio.Size);
                MainWindow.MI(m, label, "", () => Start(w, t, page, info.Title, v, audio));
            }
        }
        else foreach (var p in info.Formats.Where(f => f.Progressive)) MainWindow.MI(m, $"{p.Height}p   " + Fmt0(p.Size), "", () => Start(w, t, page, info.Title, p, null));
        if (audio != null)
        {
            m.Items.Add(new Separator());
            MainWindow.MI(m, L.T("MP3 mūzikai") + "   ≈" + Fmt0(Mp3Size(info, audio)), "\uE8D6", () => Start(w, t, page, info.Title, audio, null, mp3: true))
                .ToolTip = L.T("Tikai skaņa MP3 formātā (192 kbit/s) – klausīties bez interneta jebkurā atskaņotājā");
            MainWindow.MI(m, L.T("Tikai audio (M4A)") + "   " + Fmt0(audio.Size), "\uE896", () => Start(w, t, page, info.Title, audio, null));
        }
        m.IsOpen = true;
    }

    static string Short(string s) => s.Length > 60 ? s[..59] + "…" : s;
    static string Fmt0(long b) => b <= 0 ? "" : b >= 1_000_000_000 ? $"{b / 1e9:0.0} GB" : $"{b / 1e6:0} MB";
    static string Safe(string s) { s = System.Text.RegularExpressions.Regex.Replace(s, @"[\\/:*?""<>|\r\n\t]+", " ").Trim(); return s.Length > 100 ? s[..100] : s.Length == 0 ? "video" : s; }

    static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!; var n = Path.GetFileNameWithoutExtension(path); var e = Path.GetExtension(path);
        for (int i = 2; ; i++) { var p = Path.Combine(dir, $"{n} ({i}){e}"); if (!File.Exists(p)) return p; }
    }

    /// <summary>MP3 192 kbit/s izmērs pēc ilguma</summary>
    static long Mp3Size(Info info, Fmt audio) => info.Seconds > 0 ? (long)(info.Seconds * 24_000) : audio.Size * 3 / 2;

    static async void Start(MainWindow w, BrowserTab t, string page, string title, Fmt main, Fmt? audio, bool mp3 = false)
    {
        Downloads.Load();
        var cts = new CancellationTokenSource();
        Directory.CreateDirectory(App.S.Downloads);
        var final = Unique(Path.Combine(App.S.Downloads, Safe(title) + "." + (mp3 ? "mp3" : main.Ext)));
        var it = new DlEntry { Url = page, Path = final, Started = Store.Now(), State = 0, Cancel = cts, Total = main.Size + (audio?.Size ?? 0), Profile = t.Incognito ? "Incognito" : t.Secret ? "Secret" : "Default" };
        Downloads.Items.Insert(0, it);
        w.ShowDownloads();
        var tmpV = final + ".v.part"; var tmpA = final + ".a.part";
        try
        {
            var c = await ConfigAsync();
            var chunk = c["chunk"]?.GetValue<long>() ?? 10_000_000;
            var tasks = new List<Task> { FetchAsync(main, audio == null ? final + ".part" : tmpV, chunk, UA(c), it, cts.Token) };
            if (audio != null) tasks.Add(FetchAsync(audio, tmpA, chunk, UA(c), it, cts.Token));
            await Task.WhenAll(tasks);
            if (audio != null)
            {
                await Task.Run(() => Fmp4.Merge(tmpV, tmpA, final + ".part"), cts.Token);
                File.Delete(tmpV); File.Delete(tmpA);
            }
            if (mp3)
            {
                it.Label = L.T("Pārveido par MP3…"); it.Refresh();
                var m4a = final + ".m4a.part";
                File.Move(final + ".part", m4a, true);
                try { await Task.Run(() => Mp3.FromM4a(m4a, final + ".part", title), cts.Token); }
                finally { try { File.Delete(m4a); } catch { } }
                it.Label = null;
            }
            File.Move(final + ".part", final, true);
            it.State = 1; it.Received = it.Total = new FileInfo(final).Length;
            Downloads.Unseen = true;
            (App.LastActive ?? w).Toast(L.T("Lejupielādēts: {0}", Path.GetFileName(final)));
        }
        catch (OperationCanceledException) { it.State = 3; }
        catch (Exception ex) { App.Log(ex); it.State = 2; (App.LastActive ?? w).Toast(L.T("Neizdevās: {0}", ex.Message)); }
        if (it.State != 1) foreach (var f in new[] { tmpV, tmpA, final + ".part" }) try { File.Delete(f); } catch { }
        it.Ended = Store.Now(); it.Cancel = null;
        if (!it.Private) try { if (it.State == 1) it.Id = Store.AddDownload(page, it.Path, it.Total); if (it.Id > 0) Store.FinishDownload(it.Id, it.Path, it.Total, it.State); } catch { }
        it.Refresh();
        Downloads.RaiseChanged();
    }

    /// <summary>Fails pa gabaliem (&amp;range=a-b) – tā YouTube nepalēnina lejupielādi</summary>
    static async Task FetchAsync(Fmt f, string path, long chunk, string ua, DlEntry it, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        await using var file = File.Create(path);
        long pos = 0, size = f.Size;
        while (size <= 0 || pos < size)
        {
            var end = size > 0 ? Math.Min(size, pos + chunk) - 1 : pos + chunk - 1;
            byte[]? data = null;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, f.Url + $"&range={pos}-{end}");
                    req.Headers.TryAddWithoutValidation("User-Agent", ua);
                    using var r = await http.SendAsync(req, ct);
                    r.EnsureSuccessStatusCode();
                    data = await r.Content.ReadAsByteArrayAsync(ct);
                    break;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch when (attempt < 3) { await Task.Delay(1000 * (attempt + 1), ct); }
            }
            if (data.Length == 0) break;
            await file.WriteAsync(data, ct);
            pos += data.Length;
            it.Received += data.Length; it.Tick();
            if (size <= 0 && data.Length < chunk) break;
        }
    }
}
