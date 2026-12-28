using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Brauzer;

/// <summary>Jaunumi (vietņu RSS, bez sīkdatnēm) un laikapstākļi (Open-Meteo) jaunajai cilnei. Neko neielādē, kamēr lapa to neprasa.</summary>
static class StartFeeds
{
    internal record Lang(string Name, Dictionary<string, (string Source, string Url)[]> Topics);
    record Item(string Title, string Url, string Source, string Image, DateTimeOffset? Date);

    static readonly HttpClient Http = Make();
    static HttpClient Make()
    {
        var h = new HttpClient(new SocketsHttpHandler { UseCookies = false, AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(8), PooledConnectionIdleTimeout = TimeSpan.FromSeconds(20) }) { Timeout = TimeSpan.FromSeconds(15) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Brauzer");
        return h;
    }

    static Dictionary<string, Lang>? feeds;
    internal static Dictionary<string, Lang> Feeds => feeds ??= Load();
    static Dictionary<string, Lang> Load()
    {
        var res = new Dictionary<string, Lang>();
        try
        {
            using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "start", "feeds.json")));
            foreach (var l in d.RootElement.EnumerateObject())
                res[l.Name] = new Lang(l.Value.GetProperty("name").GetString()!, l.Value.GetProperty("topics").EnumerateObject()
                    .ToDictionary(t => t.Name, t => t.Value.EnumerateArray().Select(f => (f[0].GetString()!, f[1].GetString()!)).ToArray()));
        }
        catch (Exception ex) { App.Log(ex); }
        return res;
    }

    // ---------- Jaunumi ----------
    static string CachePath => Path.Combine(Settings.Root, "newtab-news.json");
    static JsonObject? news; static bool newsRead; static string busy = "";
    internal static JsonObject? LastNews
    {
        get
        {
            if (!newsRead) { newsRead = true; try { if (File.Exists(CachePath)) news = JsonNode.Parse(File.ReadAllText(CachePath)) as JsonObject; } catch { } }
            return news;
        }
    }
    static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    internal static async void News(string key, string lang, string[] topics, bool images)
    {
        var id = key + images;
        if (busy == id || !Feeds.TryGetValue(lang, out var f)) return;
        if (news is { } old && (string?)old["key"] == key && Now - (long)old["at"]! < 600_000) { StartPage.Push(new JsonObject { ["news"] = old.DeepClone() }); return; }
        busy = id;
        try
        {
            var l = await Task.Run(() => CollectAsync(f, lang, topics, images));
            if (busy != id) return; // tikmēr izvēlētas citas tēmas
            // nav interneta – paliek iepriekšējie raksti
            if (l.Count == 0 && news is { } keep && (string?)keep["key"] == key) { keep["at"] = Now - 1_500_000; }
            else news = new JsonObject
            {
                ["key"] = key, ["at"] = l.Count == 0 ? Now - 1_500_000 : Now,
                ["l"] = new JsonArray(l.Select(x => (JsonNode)new JsonObject { ["n"] = x.Title, ["u"] = x.Url, ["s"] = x.Source, ["i"] = x.Image, ["d"] = x.Date?.ToUnixTimeMilliseconds() ?? 0 }).ToArray()),
            };
            StartPage.Push(new JsonObject { ["news"] = news!.DeepClone() });
            if (l.Count > 0) { Directory.CreateDirectory(Settings.Root); await File.WriteAllTextAsync(CachePath, news.ToJsonString()); }
        }
        catch (Exception ex) { App.Log(ex); }
        finally { if (busy == id) busy = ""; }
    }

    static readonly Dictionary<string, string> Markets = new() { ["lv"] = "lv-LV", ["en"] = "en-US", ["ru"] = "ru-RU", ["uk"] = "uk-UA", ["de"] = "de-DE", ["et"] = "et-EE", ["lt"] = "lt-LT", ["nb"] = "nb-NO", ["pl"] = "pl-PL", ["sv"] = "sv-SE" };
    /// <summary>Papildu tēmas un lietotāja vārdi (q:vārds) – Bing ziņu RSS</summary>
    static string Search(string word, string lang)
    {
        var m = Markets.GetValueOrDefault(lang, "en-US");
        return $"https://www.bing.com/news/search?format=rss&q={Uri.EscapeDataString(word.Length > 40 ? word[..40] : word)}&setlang={m[..2]}&cc={m[3..]}&mkt={m}";
    }

    static async Task<List<Item>> CollectAsync(Lang f, string lang, string[] topics, bool images)
    {
        var max = Math.Clamp(topics.Length, 8, 16);
        using var gate = new SemaphoreSlim(6);
        var urls = topics.Take(40).SelectMany(t => t.StartsWith("q:") ? new[] { (Topic: t, Source: "", Url: Search(t[2..], lang)) } : f.Topics.TryGetValue(t, out var fs) ? fs.Select(s => (Topic: t, s.Source, s.Url)) : []).ToList();
        // viena plūsma var būt vairākās tēmās – ielādē vienreiz
        var got = (await Task.WhenAll(urls.GroupBy(x => x.Url).Select(async g =>
        {
            await gate.WaitAsync();
            try { return (g.First().Topic, Items: Parse(await GetAsync(g.Key, 4_000_000), g.First().Source, g.Key)); }
            catch { return (g.First().Topic, Items: new List<Item>()); }
            finally { gate.Release(); }
        }))).ToList();
        // no katras tēmas pēc kārtas svaigākais raksts, bez atkārtojumiem; avoti tēmā mijas
        var queues = got.GroupBy(x => x.Topic).Select(g =>
        {
            var ls = g.Select(x => x.Items).ToList(); var o = new List<Item>();
            for (var i = 0; i < 8; i++) foreach (var x in ls) if (i < x.Count) o.Add(x[i]);
            return new Queue<Item>(o);
        }).ToList();
        var res = new List<Item>(); var seen = new HashSet<string>();
        while (res.Count < max && queues.Any(q => q.Count > 0))
            foreach (var q in queues)
                while (q.TryDequeue(out var it))
                    if (seen.Add(it.Url.Split('?')[0]) & seen.Add(it.Title.ToLowerInvariant())) { if (res.Count < max) res.Add(it); break; }
        if (images)
            res = (await Task.WhenAll(res.Select(async x =>
            {
                if (x.Image.Length > 0) return x;
                await gate.WaitAsync();
                try { return x with { Image = OgImage(Encoding.UTF8.GetString(await GetAsync(x.Url, 120_000, cut: true)), x.Url) }; }
                catch { return x; }
                finally { gate.Release(); }
            }))).ToList();
        return res.OrderByDescending(x => x.Date ?? DateTimeOffset.MinValue).ToList();
    }

    /// <summary>Ielādē līdz max baitiem; cut – vairāk nevajag (lapas sākums), citādi pārāk liels fails ir kļūda</summary>
    static async Task<byte[]> GetAsync(string url, int max, bool cut = false)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var r = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        r.EnsureSuccessStatusCode();
        using var s = await r.Content.ReadAsStreamAsync(cts.Token);
        using var ms = new MemoryStream();
        var buf = new byte[16384]; int n;
        while ((n = await s.ReadAsync(buf, cts.Token)) > 0)
        {
            ms.Write(buf, 0, n);
            if (ms.Length > max) { if (cut) break; throw new InvalidDataException("pārāk liels: " + url); }
        }
        return ms.ToArray();
    }

    static string Clean(string? s) => Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(WebUtility.HtmlDecode(s ?? ""), "<[^>]+>", "")), @"\s+", " ").Trim();

    static List<Item> Parse(byte[] data, string source, string feedUrl)
    {
        using var rd = XmlReader.Create(new MemoryStream(data), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, CheckCharacters = false });
        var doc = XDocument.Load(rd);
        var now = DateTimeOffset.UtcNow; var res = new List<Item>(); var bas = new Uri(feedUrl);
        foreach (var x in doc.Descendants().Where(e => e.Name.LocalName is "item" or "entry").Take(60))
        {
            string V(string n) => x.Elements().FirstOrDefault(e => e.Name.LocalName == n)?.Value ?? "";
            var title = Clean(x.Elements().FirstOrDefault(e => e.Name.LocalName == "title" && !e.Name.NamespaceName.Contains("media"))?.Value);
            var le = x.Elements().Where(e => e.Name.LocalName == "link").ToList();
            var link = le.FirstOrDefault(e => (string?)e.Attribute("rel") is null or "alternate") is { } a ? (string?)a.Attribute("href") ?? a.Value : "";
            if (title.Length == 0 || !Uri.TryCreate(bas, link.Trim(), out var u) || u.Scheme is not ("http" or "https")) continue;
            var ds = V("pubDate"); if (ds.Length == 0) ds = V("published"); if (ds.Length == 0) ds = V("updated"); if (ds.Length == 0) ds = V("date");
            var date = ParseDate(ds);
            if (date > now) date = now;
            if (date < now.AddDays(source.Length == 0 ? -400 : -45)) continue; // meklētajiem vārdiem der arī vecāki raksti
            // Bing saite ved caur skaitītāju – ņem īsto raksta adresi
            if (u.AbsolutePath.StartsWith("/news/apiclick") && Regex.Match(u.Query, @"[?&]url=([^&]+)") is { Success: true } q && Uri.TryCreate(Uri.UnescapeDataString(q.Groups[1].Value), UriKind.Absolute, out var real) && (real.Scheme is "http" or "https")) u = real;
            res.Add(new Item(title.Length > 220 ? title[..217] + "…" : title, u.ToString(), source.Length > 0 ? source : Clean(V("Source")), Image(x, u), date));
        }
        return res.OrderByDescending(i => i.Date ?? DateTimeOffset.MinValue).ToList();
    }

    static DateTimeOffset? ParseDate(string s)
    {
        s = Regex.Replace(s.Trim(), @"\s(GMT|UTC|UT|Z)$", " +0000");
        s = Regex.Replace(s, @"\s(EST|EDT|PST|PDT|CET|CEST|EET|EEST|MSK)$", m => m.Groups[1].Value switch { "EST" => " -0500", "EDT" => " -0400", "PST" => " -0800", "PDT" => " -0700", "CET" => " +0100", "CEST" or "EET" => " +0200", _ => " +0300" });
        s = Regex.Replace(s, @"([+-]\d\d)(\d\d)$", "$1:$2");
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
    }

    static string Image(XElement x, Uri page)
    {
        var c = x.Descendants().Where(e => e.Name.LocalName is "content" or "thumbnail" && e.Name.NamespaceName.Contains("media") || e.Name.LocalName == "enclosure")
            .Select(e => (Url: (string?)e.Attribute("url") ?? "", Type: (string?)e.Attribute("type") ?? "", Medium: (string?)e.Attribute("medium") ?? "", W: int.TryParse((string?)e.Attribute("width"), out var w) ? w : 0))
            .Where(e => e.Url.Length > 0 && !e.Type.StartsWith("video") && !e.Type.StartsWith("audio") && e.Medium is "" or "image").ToList();
        if (x.Elements().FirstOrDefault(e => e.Name.LocalName == "Image")?.Value.Trim() is { Length: > 0 } b) return Url(b.Contains("bing.com/th?") ? b.Replace("http://", "https://") + "&w=480&h=270&c=14" : b, page);
        // mazākais, kas kartītei vēl ir ass; ja tādu nav – lielākais
        var pick = c.Where(e => e.W is 0 or >= 400).OrderBy(e => e.W).Select(e => e.Url).FirstOrDefault() ?? c.OrderByDescending(e => e.W).Select(e => e.Url).FirstOrDefault() ?? "";
        if (pick.Length == 0)
            foreach (var e in x.Elements().Where(e => e.Name.LocalName is "description" or "encoded" or "content" or "summary" or "image"))
            {
                if (e.Name.LocalName == "image" && e.Value.Trim().StartsWith("http")) { pick = e.Value.Trim(); break; }
                var m = Regex.Match(WebUtility.HtmlDecode(e.Value), @"<img\b[^>]*?\bsrc\s*=\s*[""']([^""']+)", RegexOptions.IgnoreCase);
                if (m.Success && !Regex.IsMatch(m.Value, @"width\s*=\s*[""']?1\b")) { pick = m.Groups[1].Value; break; }
            }
        return Url(pick.Replace("/ace/standard/240/", "/ace/standard/480/"), page);
    }

    static string Url(string s, Uri page) => s.Length > 0 && Uri.TryCreate(page, WebUtility.HtmlDecode(s).Trim(), out var u) && u.Scheme is "http" or "https" && !u.AbsolutePath.EndsWith(".svg") ? u.AbsoluteUri : "";

    static string OgImage(string html, string page)
    {
        foreach (Match m in Regex.Matches(html, @"<meta\b[^>]*>", RegexOptions.IgnoreCase))
            if (Regex.IsMatch(m.Value, @"(property|name)\s*=\s*[""']?(og:image|twitter:image)[""'\s]", RegexOptions.IgnoreCase) && Regex.Match(m.Value, @"content\s*=\s*(""([^""]+)""|'([^']+)')", RegexOptions.IgnoreCase) is { Success: true } c)
                return Url(c.Groups[2].Value + c.Groups[3].Value, new Uri(page));
        return "";
    }

    // ---------- Laikapstākļi ----------
    static JsonObject? wx; static string wxPlace = ""; static bool wxBusy;
    internal static JsonObject? LastWeather => wx;

    static string F(double v) => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);

    internal static async void Weather(double lat, double lon)
    {
        var place = F(lat) + "," + F(lon);
        if (wxBusy) return;
        if (wx != null && place == wxPlace && Now - (long)wx["at"]! < 1_500_000) { StartPage.Push(new JsonObject { ["wx"] = wx.DeepClone() }); return; }
        wxBusy = true;
        try
        {
            using var d = JsonDocument.Parse(await GetAsync($"https://api.open-meteo.com/v1/forecast?latitude={F(lat)}&longitude={F(lon)}&current=temperature_2m,weather_code,wind_speed_10m&wind_speed_unit=ms&daily=sunrise,sunset&forecast_days=1&timezone=auto", 200_000));
            var c = d.RootElement.GetProperty("current"); var day = d.RootElement.GetProperty("daily");
            double? H(string k) => DateTime.TryParse(day.GetProperty(k)[0].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) && t.Year > 2000 ? t.TimeOfDay.TotalHours : null;
            var (rise, set) = (H("sunrise"), H("sunset"));
            // aiz polārā loka saule var nelēkt vai nerietēt – tad debesis seko pulkstenim
            if (rise >= set) (rise, set) = (null, null);
            wx = new JsonObject { ["t"] = c.GetProperty("temperature_2m").GetDouble(), ["c"] = c.GetProperty("weather_code").GetInt32(), ["w"] = c.TryGetProperty("wind_speed_10m", out var ws) && ws.ValueKind == JsonValueKind.Number ? ws.GetDouble() : null, ["rise"] = rise, ["set"] = set, ["at"] = Now };
            wxPlace = place;
            StartPage.Push(new JsonObject { ["wx"] = wx.DeepClone() });
        }
        catch (Exception ex) { App.Log(ex); }
        finally { wxBusy = false; }
    }

    internal static async void FindCity(BrowserTab t, string q)
    {
        if (q.Length is < 2 or > 60) return;
        var a = new JsonArray();
        try
        {
            using var d = JsonDocument.Parse(await GetAsync($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(q)}&count=4&language={L.Code}&format=json", 200_000));
            if (d.RootElement.TryGetProperty("results", out var r))
                foreach (var x in r.EnumerateArray())
                {
                    string V(string k) => x.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
                    a.Add(new JsonObject { ["n"] = V("name"), ["r"] = string.Join(", ", new[] { V("admin1"), V("country") }.Where(s => s.Length > 0).Distinct()), ["lat"] = x.GetProperty("latitude").GetDouble(), ["lon"] = x.GetProperty("longitude").GetDouble() });
                }
        }
        catch (Exception ex) { App.Log(ex); }
        StartPage.PushTo(t, new JsonObject { ["cities"] = a });
    }

    /// <summary>Saraksta nosaukums (pakalpojuma oEmbed) – tikai pievienojot sarakstu</summary>
    internal static async void PlaylistName(string service, string id)
    {
        try
        {
            if (MusicPlayer.Page(service, id) is not { } page) return;
            var api = service == "spotify" ? "https://open.spotify.com/oembed?url=" : "https://soundcloud.com/oembed?format=json&url=";
            using var d = JsonDocument.Parse(await GetAsync(api + Uri.EscapeDataString(page), 200_000));
            StartPage.Push(new JsonObject { ["mname"] = new JsonObject { ["id"] = id, ["n"] = Clean(d.RootElement.GetProperty("title").GetString()) } });
        }
        catch (Exception ex) { App.Log(ex); }
    }
}
