using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>Jaunās cilnes lapa (start/start.html, kopīga ar Android). Lapu ieraksta tukšā about:blank dokumentā, tāpēc
/// adrese paliek tukša; lapa ar Brauzer sarunājas ar ziņām, kurām jābūt šīs cilnes atslēgai (StartKey).</summary>
public partial class MainWindow
{
    static string? startHtml, startLogo;
    static string StartDir => Path.Combine(AppContext.BaseDirectory, "start");

    /// <summary>Atjauno jauno cilni pēc iestatījumu maiņas; hide – cilne dodas uz citu lapu.</summary>
    internal void UpdateStart(BrowserTab t, bool hide = false, bool rebuild = false)
    {
        if (hide) { t.StartKey = ""; return; }
        if (!rebuild || t.IsInternal || !IsBlank(t.Url) || t.Web.CoreWebView2 is not { } cw) return;
        if (t.StartKey.Length > 0 && !S.StartOn) { t.StartKey = ""; cw.Navigate("about:blank"); }
        else if (t.StartSig != StartSig()) _ = InjectStartAsync(t);
    }

    /// <summary>Kas mainot liek lapu ielādēt no jauna</summary>
    static string StartSig() => L.Code + Theme.IsDark + App.S.StartOn;

    async Task InjectStartAsync(BrowserTab t)
    {
        if (!S.StartOn || t.IsInternal || t.ReaderUrl.Length > 0 || t.Web.CoreWebView2 is not { } cw || cw.Source != "about:blank") return;
        try
        {
            startHtml ??= File.ReadAllText(Path.Combine(StartDir, "start.html"));
            t.StartSig = StartSig();
            var key = t.StartKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
            var tr = new JsonObject();
            if (L.Code != "lv") foreach (Match m in Regex.Matches(startHtml, @"\bT\('([^']+)'")) { var k = m.Groups[1].Value; var v = L.T(k); if (v != k) tr[k] = v; }
            var d = new JsonObject { ["k"] = key, ["lang"] = L.Code, ["theme"] = Theme.IsDark || IncognitoWindow ? "dark" : "light", ["tr"] = tr };
            if (t.Private)
            {
                // privātā cilne: tikai debesis un logo – ne saišu, ne pierakstu, ne pieprasījumu tīklā
                d["plain"] = true;
                d["logo"] = startLogo ??= "data:image/png;base64," + Convert.ToBase64String(Png(RenderLogo(176)));
                if (FindResource("Bg") is SolidColorBrush b) d["bg"] = $"#{b.Color.R:X2}{b.Color.G:X2}{b.Color.B:X2}";
            }
            else
            {
                var links = await Task.Run(StartPage.Links);
                if (t.StartKey != key) return;
                StartPage.Fill(d);
                d["links"] = links;
            }
            var html = startHtml.Replace("/*%%DATA%%*/{}", d.ToJsonString());
            await cw.ExecuteScriptAsync("document.open();document.write(" + JsonSerializer.Serialize(html) + ");document.close()");
            if (!t.Private) StartPage.FetchIcons();
        }
        catch (Exception ex) { App.Log(ex); }
    }

    static byte[] Png(System.Windows.Media.Imaging.BitmapSource s)
    {
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(s));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Saites mainījušās – atjauno visās atvērtajās jaunajās cilnēs</summary>
    internal static async void RefreshStarts()
    {
        try
        {
            StartPage.ForgetTop();
            var o = new JsonObject { ["linksOn"] = App.S.QuickLinksOn, ["links"] = await Task.Run(StartPage.Links) };
            StartPage.Push(o);
        }
        catch (Exception ex) { App.Log(ex); }
    }

    /// <summary>Ziņa no jaunās cilnes lapas</summary>
    void OnStartMessage(BrowserTab t, JsonElement r)
    {
        string P(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        bool Is(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        if (t.StartKey.Length == 0 || P("k") != t.StartKey || !IsBlank(t.Url) || t.Private) return;
        var u = P("u");
        switch (P("a"))
        {
            case "save": if (r.TryGetProperty("s", out var s) && s.ValueKind == JsonValueKind.Object) StartPage.Save(s.GetRawText(), t); break;
            case "open": var (bg, sh) = (Is("bg"), Is("sh")); if (StartPage.WebUrl(u) is { } go) Dispatcher.BeginInvoke(() => OpenFromStart(t, go, bg, sh)); break; // r pēc atgriešanās vairs nav lasāms
            case "ladd":
            case "ledit":
                if (StartPage.WebUrl(u) is not { } nu) { Dispatcher.BeginInvoke(() => Toast(L.T("Nederīga adrese"))); break; }
                var q = S.QuickLinks.FirstOrDefault(x => x.Url == P("old")) ?? S.QuickLinks.FirstOrDefault(x => x.Url == nu);
                if (q == null) S.QuickLinks.Add(q = new QuickLink());
                q.Url = nu; q.Title = P("n");
                S.StartHidden.Remove(StartPage.Site(nu));
                S.Save(); RefreshStarts(); break;
            case "lpin":
                S.QuickLinks.RemoveAll(x => x.Url == u);
                if (Is("on") && StartPage.WebUrl(u) != null) S.QuickLinks.Add(new QuickLink { Url = u, Title = P("n") });
                S.Save(); RefreshStarts(); break;
            case "ldel":
                S.QuickLinks.RemoveAll(x => x.Url == u);
                if (StartPage.Site(u) is { Length: > 0 } site && !S.StartHidden.Contains(site)) S.StartHidden.Add(site);
                S.Save(); RefreshStarts(); break;
            case "lmove":
                var i = S.QuickLinks.FindIndex(x => x.Url == u); var j = i + (r.TryGetProperty("by", out var by) && by.GetInt32() < 0 ? -1 : 1);
                if (i < 0 || j < 0 || j >= S.QuickLinks.Count) break;
                (S.QuickLinks[i], S.QuickLinks[j]) = (S.QuickLinks[j], S.QuickLinks[i]);
                S.Save(); RefreshStarts(); break;
            case "linkson": S.QuickLinksOn = Is("on"); S.Save(); RefreshStarts(); break;
            case "srcs": _ = Task.Run(() => QuickLinkSources().Select(x => x.Name).Take(4).ToArray()).ContinueWith(x => { if (x.IsCompletedSuccessfully) StartPage.PushTo(t, new JsonObject { ["srcs"] = new JsonArray(x.Result.Select(n => (JsonNode)n!).ToArray()) }); }, TaskScheduler.FromCurrentSynchronizationContext()); break;
            case "imp": var n = P("n"); Dispatcher.BeginInvoke(() => { if (QuickLinkSources().FirstOrDefault(x => x.Name == n) is { } src) ImportQuickLinks(src); }); break;
            case "news":
                var topics = r.TryGetProperty("topics", out var tp) && tp.ValueKind == JsonValueKind.Array ? tp.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : Array.Empty<string>();
                StartFeeds.News(P("key"), P("lang"), topics, Is("img")); break;
            case "wx": if (r.TryGetProperty("city", out var c) && c.ValueKind == JsonValueKind.Object) StartFeeds.Weather(c.GetProperty("lat").GetDouble(), c.GetProperty("lon").GetDouble()); break;
            case "city": StartFeeds.FindCity(t, P("q")); break;
            case "timer": StartPage.SetTimer(r.TryGetProperty("end", out var e) && e.ValueKind == JsonValueKind.Number ? e.GetInt64() : 0); break;
            case "mname": StartFeeds.PlaylistName(P("s"), P("id")); break;
            case "mplay": var (ms, mi, mn) = (P("s"), P("id"), P("n")); Dispatcher.BeginInvoke(() => MusicPlayer.Play(this, ms, mi, mn)); break;
            case "mtoggle": Dispatcher.BeginInvoke(MusicPlayer.Toggle); break;
            case "mshow": Dispatcher.BeginInvoke(() => MusicPlayer.ShowWindow(this)); break;
            case "mstop": Dispatcher.BeginInvoke(MusicPlayer.Stop); break;
        }
    }

    void OpenFromStart(BrowserTab t, string url, bool background, bool newTab)
    {
        if (!Tabs.Contains(t)) return;
        if (!background && !newTab)
        {
            if (cur != t) Activate(t, focus: false);
            Navigate(url);
            return;
        }
        var i = Tabs.IndexOf(t) + 1;
        var bg = background && !newTab && S.MiddleBackground;
        if (bg) while (i < Tabs.Count && Tabs[i].OpenedFrom == t) i++;
        var n = OpenTab(url, false, activate: !bg, index: i, group: t.Group);
        if (bg) { n.OpenedFrom = t; _ = InitTabAsync(n); }
    }

    void Player_Click(object sender, RoutedEventArgs e) => MusicPlayer.ShowWindow(this);
}

/// <summary>Jaunās cilnes dati: saites, lietotāja bloki (newtab.json), taimeris</summary>
static class StartPage
{
    static string StatePath => Path.Combine(Settings.Root, "newtab.json");
    static string? state;
    static bool loaded;
    static DispatcherTimer? saver, timer;
    static long timerEnd;

    static string? State
    {
        get
        {
            if (loaded) return state;
            loaded = true;
            try { if (File.Exists(StatePath)) { var s = File.ReadAllText(StatePath); using var _ = JsonDocument.Parse(s); state = s; } } catch (Exception ex) { App.Log(ex); }
            return state;
        }
    }

    internal static void Fill(JsonObject d)
    {
        if (State is { } s) d["s"] = JsonNode.Parse(s);
        d["linksOn"] = App.S.QuickLinksOn;
        var tp = new JsonObject(); var langs = new JsonArray();
        foreach (var (code, name) in L.Langs)
        {
            if (!StartFeeds.Feeds.TryGetValue(code, out var f)) continue;
            tp[code] = new JsonObject { ["name"] = f.Name, ["t"] = new JsonArray(f.Topics.Keys.Select(k => (JsonNode)k!).ToArray()) };
            langs.Add(new JsonArray(code, name));
        }
        d["topics"] = tp; d["langs"] = langs;
        d["news"] = StartFeeds.LastNews?.DeepClone(); d["wx"] = StartFeeds.LastWeather?.DeepClone(); d["mu"] = MusicPlayer.State();
    }

    internal static void Save(string json, BrowserTab from)
    {
        if (json.Length > 2_000_000 || json == State) return;
        state = json;
        Push(new JsonObject { ["s"] = JsonNode.Parse(json) }, except: from);
        saver ??= NewSaver();
        saver.Stop(); saver.Start();
    }

    static DispatcherTimer NewSaver()
    {
        var x = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        x.Tick += (_, _) => Flush();
        return x;
    }

    /// <summary>Ieraksta diskā, ja kas mainīts (arī aizverot Brauzer)</summary>
    internal static void Flush()
    {
        if (saver?.IsEnabled != true) return;
        saver.Stop();
        try
        {
            Directory.CreateDirectory(Settings.Root);
            File.WriteAllText(StatePath + ".tmp", state);
            File.Move(StatePath + ".tmp", StatePath, true);
        }
        catch (Exception ex) { App.Log(ex); }
    }

    internal static void Push(JsonObject o, BrowserTab? except = null)
    {
        var js = "window.__bz&&__bz(" + o.ToJsonString() + ")";
        foreach (var w in App.Windows) foreach (var t in w.Tabs) if (t != except) Send(t, js);
    }
    internal static void PushTo(BrowserTab t, JsonObject o) => Send(t, "window.__bz&&__bz(" + o.ToJsonString() + ")");
    static async void Send(BrowserTab t, string js)
    {
        if (t.StartKey.Length == 0 || t.Private || t.Sleeping || t.Web.CoreWebView2 is not { } cw || !MainWindow.IsBlank(cw.Source)) return;
        try { await cw.ExecuteScriptAsync(js); } catch { }
    }

    // ---------- Saites ----------
    internal static string? WebUrl(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return null;
        if (!s.Contains("://")) s = "https://" + s;
        return Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u.Host.Length > 0 ? u.ToString() : null;
    }

    internal static string Site(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return "";
        var a = u.Authority.ToLowerInvariant();
        return a.StartsWith("www.") ? a[4..] : a;
    }

    static List<(string Url, string Title)>? top;
    static DateTime topAt;
    internal static void ForgetTop() => top = null;

    static readonly Regex Skip = new(@"^(accounts|login|auth|sso|consent|id|signin)\.", RegexOptions.Compiled);

    /// <summary>Visbiežāk apmeklētās vietnes (pēdējais mēnesis sver vairāk)</summary>
    static List<(string Url, string Title)> Top()
    {
        if (top is { } c && DateTime.UtcNow - topAt < TimeSpan.FromMinutes(2)) return c;
        var month = DateTimeOffset.UtcNow.AddDays(-30).ToUnixTimeMilliseconds();
        var res = Store.MostVisited(800)
            .Select(h => (Site: Site(h.Url), h.Url, h.Title, Score: h.Visits * (h.Last > month ? 3.0 : 1)))
            .Where(h => h.Site.Length > 0 && !Skip.IsMatch(h.Site))
            .GroupBy(h => h.Site)
            .Select(g => (g, Sum: g.Sum(x => x.Score), N: g.Count()))
            .Where(x => x.Sum >= 6).OrderByDescending(x => x.Sum).Take(24)
            .Select(x =>
            {
                var u = new Uri(x.g.First().Url);
                var home = u.GetLeftPart(UriPartial.Authority) + "/";
                return (home, Name(x.g.Key, x.g.FirstOrDefault(y => y.Url == home).Title, x.g.Select(y => y.Title)));
            }).ToList();
        topAt = DateTime.UtcNow;
        return top = res;
    }

    /// <summary>Īss nosaukums: sākumlapas virsraksts, ja tas ir īss, citādi vietnes vārds</summary>
    static string Name(string site, string? title, IEnumerable<string>? titles = null)
    {
        var t = Regex.Replace(title ?? "", @"^\(\d+\+?\)\s*", "").Trim();
        if (t.Length is > 0 and <= 18) return t;
        var h = site.Split(':')[0];
        if (Regex.IsMatch(h, @"^[\d.]+$") || !h.Contains('.')) return site;
        var p = h.Split('.');
        var w = p.Length > 2 && p[^2].Length > 3 ? (p[0].Length > 2 ? p[0] + "." : "") + p[^2] : p[^2].Length > 3 || p.Length == 2 ? p[^2] : p[^3];
        // zīmols, kā to raksta pati vietne: «Video – YouTube» → YouTube
        foreach (var x in titles ?? Array.Empty<string>())
            if (Regex.Match(x ?? "", @"\b" + Regex.Escape(w) + @"\b", RegexOptions.IgnoreCase) is { Success: true } m && m.Value != w) return m.Value;
        return char.ToUpperInvariant(w[0]) + w[1..];
    }

    internal static JsonArray Links()
    {
        var s = App.S;
        var pins = s.QuickLinks.ToArray();
        var hidden = s.StartHidden.ToArray();
        var have = pins.Select(q => Site(q.Url)).ToHashSet();
        var all = pins.Select(q => (q.Url, Title: q.Title.Length > 0 ? q.Title : Name(Site(q.Url), null), Pin: true))
            .Concat(Top().Where(x => !have.Contains(Site(x.Url)) && !hidden.Contains(Site(x.Url))).Take(Math.Max(0, 11 - pins.Length)).Select(x => (x.Url, x.Title, Pin: false)));
        var a = new JsonArray();
        foreach (var (url, title, pin) in all)
        {
            var png = BmFavicons.Cached(url);
            a.Add(new JsonObject { ["u"] = url, ["n"] = title, ["p"] = pin ? 1 : 0, ["ic"] = png == null ? null : "data:image/png;base64," + Convert.ToBase64String(png) });
        }
        return a;
    }

    static bool fetching;
    /// <summary>Trūkstošās ikonas – no pašām vietnēm; pēc tam atjauno lapu</summary>
    internal static async void FetchIcons()
    {
        if (fetching) return;
        fetching = true;
        try
        {
            var miss = (await Task.Run(Links)).Where(x => x!["ic"] == null).Select(x => (string)x!["u"]!).ToList();
            if (miss.Count == 0) return;
            var got = await Task.WhenAll(miss.Select(BmFavicons.IconAsync));
            if (got.Any(x => x != null)) MainWindow.RefreshStarts();
        }
        catch (Exception ex) { App.Log(ex); }
        finally { fetching = false; }
    }

    // ---------- Taimeris: atskan arī tad, ja cilne ir fonā vai aizvērta ----------
    internal static void SetTimer(long end)
    {
        if (end == timerEnd) return;
        timer?.Stop();
        timerEnd = end;
        var left = end - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (end == 0 || left <= 0 || left > 86_400_000) return;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(left) };
        timer.Tick += (_, _) =>
        {
            timer!.Stop();
            System.Media.SystemSounds.Exclamation.Play();
            (App.LastActive ?? App.Windows.LastOrDefault())?.Toast(L.T("Taimeris: laiks ir beidzies"));
        };
        timer.Start();
    }
}
