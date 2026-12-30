using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>Rinda sānu panelī vai ieteikumu sarakstā.</summary>
public class PanelItem
{
    public string Glyph { get; init; } = "";
    public string Title { get; init; } = "";
    public string Sub { get; init; } = "";
    public string Url { get; init; } = "";
    public object? Data { get; init; }
}

public partial class MainWindow
{
    // ================================================================
    //  Lapās ievadāmie skripti un to ziņas
    // ================================================================

    static string? overlayScript, passwordScript;

    static string? ReadScript(string file)
    {
        var f = Path.Combine(AppContext.BaseDirectory, "scripts", file);
        return File.Exists(f) ? File.ReadAllText(f) : null;
    }

    static string? darkScript, castBtnScript;
    static string? eyeScript, fixScript, videoScript, ytdlScript, h264Script;
    static string? OverlayScript => overlayScript ??= ReadScript("overlays.js");

    /// <summary>Android paroļu skripts ar BzPw aizstājēju, kas sūta caur chrome.webview.</summary>
    static string? PasswordScript => passwordScript ??= ReadScript("passwords.js") is { } js
        ? "(function(){if(window.top!==window)return;var BzPw={postMessage:function(s){try{window.chrome.webview.postMessage(JSON.stringify({pw:s}))}catch(e){}}};\n" + js + "\n})();"
        : null;

    async Task AddScriptsAsync(BrowserTab t, CoreWebView2 cw)
    {
        // Katrs iebūvētais paplašinājums ir ieslēdzams/izslēdzams atsevišķi parastajā un inkognito režīmā.
        // Skripts tiek pievienots vienmēr, bet pats pārbauda, vai ir ieslēgts (lai pārslēgšana strādātu bez cilnes atkārtotas atvēršanas).
        var inc = t.Incognito ? "true" : "false";
        async Task Add(string? js, string id)
        {
            if (js == null) return;
            var allow = id is "cookies" or "popups" ? "&&!(window.__bzCa&&window.__bzCa(location.hostname))"
                : id == "adblock" ? "&&!(window.__bzAa&&window.__bzAa(location.hostname))" : "";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync("if((!window.__bzOff||!window.__bzOff['" + id + "'])" + allow + ")" + "{" + js + "}");
        }
        await UpdateOffScriptAsync(t);
        await UpdateHideScriptAsync(t);
        await Add(CookieScript, "cookies");
        await Add(OverlayScript, "popups");
        await Add(PasswordScript, "passwords"); // slepenajā režīmā – sava paroļu glabātuve; inkognito – tikai aizpilda (ja ieslēgts)
        await Add(MediaScript, "media");
        if ((castBtnScript ??= ReadScript("castbtn.js")) is { } cb) await Add("window.__bzCastLabel=" + JsonSerializer.Serialize(L.T("Straumēt uz TV")) + ";" + cb, "media");
        await cw.AddScriptToExecuteOnDocumentCreatedAsync(ExtStore.Script);
        // vidējais klikšķis / Ctrl + klikšķis (bez Shift) uz saites → cilne fonā
        await cw.AddScriptToExecuteOnDocumentCreatedAsync("(function(){function f(e){if(e.isTrusted&&!e.shiftKey&&(e.button===1||e.button===0&&e.ctrlKey))try{window.chrome.webview.postMessage('{\"t\":\"bgclick\"}')}catch(x){}}addEventListener('mouseup',f,true);addEventListener('auxclick',f,true)})();");
        await cw.AddScriptToExecuteOnDocumentCreatedAsync(ChromeStore.Script(L.T("Pievienot Brauzer")));
        // veikala «Krāsu pipete»: paplašinājuma skripts (izolētā pasaulē) prasa Brauzer pipeti caur window.postMessage
        await cw.AddScriptToExecuteOnDocumentCreatedAsync("if(window.top===window)addEventListener('message',function(e){if(e.source===window&&e.data&&e.data.bzEyeDrop===1)try{window.chrome.webview.postMessage(JSON.stringify({t:'eyedrop'}))}catch(x){}});");
        if ((ytdlScript ??= ReadScript("ytdl.js")) is { } yd) await Add("window.__bzYtLabel=" + JsonSerializer.Serialize(L.T("Lejupielādēt")) + ";" + yd, "ytdl");
        if ((eyeScript ??= ReadScript("pweye.js")) is { } eye) await cw.AddScriptToExecuteOnDocumentCreatedAsync(eye);
        if ((fixScript ??= ReadScript("sitefix.js")) is { } fix) await cw.AddScriptToExecuteOnDocumentCreatedAsync(fix.Replace("__BZLANG__", L.Code));
        await Add(adSkipScript ??= ReadScript("adskip.js"), "adblock");
        if ((darkScript ??= ReadScript("darkpage.js")) is { } dk) await cw.AddScriptToExecuteOnDocumentCreatedAsync(dk);
        if (S.VideoBuffer && (videoScript ??= ReadScript("videobuf.js")) is { } vb) await cw.AddScriptToExecuteOnDocumentCreatedAsync(vb);
        if (S.YtH264 && (h264Script ??= ReadScript("yth264.js")) is { } h2) await cw.AddScriptToExecuteOnDocumentCreatedAsync(h2);
        cw.WebMessageReceived += (_, e) => OnPageMessage(t, e);
    }

    /// <summary>Kuri iebūvētie paplašinājumi šajā režīmā ir izslēgti (JSON objekts lapas skriptiem)</summary>
    static string OffJson(bool incognito) =>
        JsonSerializer.Serialize(new[] { "cookies", "popups", "passwords", "media", "ytdl" }.Where(id => !App.S.ExtOn(id, incognito)).ToDictionary(id => id, _ => true));

    readonly Dictionary<BrowserTab, string> offScripts = new();

    /// <summary>Atjauno lapas skriptu, kas saka, kuri iebūvētie paplašinājumi ir izslēgti (darbojas no nākamās ielādes)</summary>
    internal async Task UpdateOffScriptAsync(BrowserTab t)
    {
        var cw = t.Web.CoreWebView2;
        if (cw == null) return;
        try
        {
            if (offScripts.TryGetValue(t, out var old)) cw.RemoveScriptToExecuteOnDocumentCreated(old);
            offScripts[t] = await cw.AddScriptToExecuteOnDocumentCreatedAsync("window.__bzOff=" + OffJson(t.Incognito) + ";window.__bzCkAccept=" + (S.ConsentAccept ? "true" : "false") + ";window.__bzCa=function(h){var l=" + JsonSerializer.Serialize(S.ConsentAllow) + ";return l.some(function(x){return h===x||h.endsWith('.'+x)})};"
                + "window.__bzAa=function(h){var l=" + JsonSerializer.Serialize(S.AdAllow) + ";return l.some(function(x){return h===x||h.endsWith('.'+x)})};"
                + "window.__bzDark=" + (S.PageDark == 2 ? "true" : "false") + ";window.__bzDo=function(h){var l=" + JsonSerializer.Serialize(S.DarkOff) + ";return l.some(function(x){return h===x||h.endsWith('.'+x)})};");
            cw.Profile.PreferredColorScheme = S.PageDark > 0 ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Auto;
        }
        catch { }
    }

    /// <summary>Sīkdatņu/uznirstošo logu aizvērējs šajā vietnē ieslēgts vai izslēgts (izņēmums)</summary>
    internal async void ToggleConsentAllow(string host, BrowserTab? reload = null)
    {
        if (host.Length == 0) return;
        if (host.StartsWith("www.")) host = host[4..];
        var had = S.ConsentAllow.RemoveAll(h => h == host || host.EndsWith("." + h)) > 0;
        if (!had) S.ConsentAllow.Add(host);
        S.Save();
        foreach (var w in App.Windows) foreach (var x in w.Tabs) await w.UpdateOffScriptAsync(x);
        Toast(had ? L.T("Sīkdatņu logus vietnē {0} atkal aizvērs automātiski", host) : L.T("Vietnē {0} sīkdatņu un uznirstošos logus vairs neaizvērs", host));
        reload?.Web.CoreWebView2?.Reload();
    }

    static string? adSkipScript;
    readonly HashSet<string> cookieToastHosts = new();

    void OnPageMessage(BrowserTab t, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.TryGetWebMessageAsString());
            var r = doc.RootElement;
            if (r.TryGetProperty("pw", out var pw)) { OnPasswordMessage(t, e.Source, pw.GetString() ?? ""); return; }
            var kind = r.TryGetProperty("t", out var k) ? k.GetString() : null;
            if (kind is "pick" or "pickx") { OnPickMessage(t, r, kind); return; }
            if (kind == "unhide") { OnUnhideMessage(t, r); return; }
            if (kind == "dev") { DevOnMessage(t, r); return; }
            if (kind == "start") { OnStartMessage(t, r); return; }
            if (kind == "bgclick") { t.BgClickUntil = DateTime.UtcNow.AddSeconds(1); return; }
            if (kind == "eyedrop") { OnEyeDropMessage(t); return; }
            if (kind == "cws" && e.Source.StartsWith("https://" + ChromeStore.Host + "/") && r.TryGetProperty("id", out var cid) && cid.GetString() is { } cids && t.Web.CoreWebView2 is { } ccw)
            { Dispatcher.BeginInvoke(() => _ = ChromeStore.InstallAsync(this, ccw, cids)); return; }
            if (kind == "saveimg" && r.TryGetProperty("u", out var su) && su.GetString() is { } sus) { Dispatcher.BeginInvoke(() => SaveImageFromPage(t, sus)); return; }
            if (kind == "media" && r.TryGetProperty("d", out var d))
            {
                var url = d.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                if (!S.ExtOn("media", t.Incognito) || !url.StartsWith("http") || t.Media.Any(m => m.Url == url) || t.Media.Count >= 50) return;
                t.Media.Add((url, d.TryGetProperty("kind", out var kk) ? kk.GetString() ?? "" : "", d.TryGetProperty("label", out var lb) ? lb.GetString() ?? "" : ""));
                if (t == cur) UpdateMedia();
                return;
            }
            if (kind == "m3u8" && r.TryGetProperty("src", out var ms0) && ms0.GetString() is { } msrc)
            { Dispatcher.BeginInvoke(() => { if (S.ExtOn("media", t.Incognito) && VideoGrab.SniffResponse(t, msrc, "application/vnd.apple.mpegurl") && t == cur) UpdateMedia(); }); return; }
            if (kind == "cast") { var src = r.TryGetProperty("src", out var cs0) ? cs0.GetString() ?? "" : ""; var ttl = r.TryGetProperty("title", out var ct0) ? ct0.GetString() ?? "" : ""; Dispatcher.BeginInvoke(() => CastFromPage(t, src, ttl)); return; }
            if (kind == "adtap") { AdTap(t, e.Source, r); return; }
            if (kind is "ytdl" or "ytready") { OnYtMessage(t, e.Source, r, kind); return; }
            if (kind is "extinstall" or "extlist") { ExtStore.OnMessage(this, t, e.Source, r, kind); return; }
            if (kind == "cookie")
            {
                var accepted = r.TryGetProperty("d", out var cd) && cd.ValueKind == JsonValueKind.Object && cd.TryGetProperty("accepted", out var ca) && ca.ValueKind == JsonValueKind.True;
                t.Consent = accepted ? "accepted" : "rejected";
                SiteStats.SetConsent(t, accepted);
                if (t == cur) UpdateConsentBadge();
                if (t == cur && cookieToastHosts.Add(t.Host))
                    Toast(accepted ? L.T("Sīkdatņu logs apstiprināts") : L.T("Sīkdatnes noraidītas"));
            }
            else if (kind == "overlay")
            {
                t.PopupsClosed++;
                SiteStats.AddPopup(t);
                if (t == cur) { UpdateConsentBadge(); Toast(L.T("Paslēpts uznirstošais logs")); }
            }
        }
        catch { }
    }

    /// <summary>YouTube lejupielādes poga lapā: "ytready" – pārbauda, vai var lejupielādēt (poga tad iekrāsojas); "ytdl" – izvēlne pie pogas</summary>
    async void OnYtMessage(BrowserTab t, string source, JsonElement r, string kind)
    {
        try
        {
            if (!S.ExtOn("ytdl", t.Incognito)) return;
            if (!Uri.TryCreate(source, UriKind.Absolute, out var u) || !System.Text.RegularExpressions.Regex.IsMatch(u.Host, @"(^|\.)youtube\.com$")) return;
            var id = r.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"^[\w-]{11}$")) return;
            if (kind == "ytready")
            {
                var ok = await YouTubeDl.ProbeAsync(id);
                if (t.Web.CoreWebView2 is { } cw) await cw.ExecuteScriptAsync($"window.__bzYt&&window.__bzYt.ok('{id}',{(ok ? "true" : "false")})");
                return;
            }
            var z = t.Web.ZoomFactor;
            YouTubeDl.ShowMenu(this, t, id, new Point(r.GetProperty("x").GetDouble() * z, r.GetProperty("y").GetDouble() * z));
        }
        catch { }
    }

    DateTime lastAdTap;

    /// <summary>Īsts klikšķis uz YouTube reklāmas pogas "Izlaist" (skripta click() YouTube neņem vērā)</summary>
    async void AdTap(BrowserTab t, string source, JsonElement r)
    {
        try
        {
            if (!S.ExtOn("adblock", t.Incognito) || (DateTime.Now - lastAdTap).TotalMilliseconds < 1000) return;
            if (!Uri.TryCreate(source, UriKind.Absolute, out var u) || !System.Text.RegularExpressions.Regex.IsMatch(u.Host, @"(^|\.)youtube\.com$")) return;
            var cw = t.Web.CoreWebView2; if (cw == null) return;
            double x = r.GetProperty("x").GetDouble(), y = r.GetProperty("y").GetDouble();
            lastAdTap = DateTime.Now;
            string Ev(string type) => JsonSerializer.Serialize(new { type, x, y, button = "left", clickCount = 1 });
            await cw.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", Ev("mousePressed"));
            await cw.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", Ev("mouseReleased"));
        }
        catch { }
    }

    // ================================================================
    //  Vēsture
    // ================================================================

    void RecordVisit(BrowserTab t)
    {
        if (t.Incognito || t.Popup != null) return; // pieteikšanās lodziņi vēsturē nav vajadzīgi
        var url = t.Url; var title = t.Web.CoreWebView2?.DocumentTitle ?? ""; var sec = t.Secret;
        if (IsBlank(url)) return;
        Task.Run(() => { try { Store.AddVisit(url, title, sec); } catch { } });
    }

    void RecordTitle(BrowserTab t)
    {
        if (t.Incognito) return;
        var url = t.Url; var title = t.Web.CoreWebView2?.DocumentTitle ?? ""; var sec = t.Secret;
        Task.Run(() => { try { Store.SetTitle(url, title, sec); } catch { } });
    }

    // ================================================================
    //  Grāmatzīmes
    // ================================================================

    void UpdateStar()
    {
        var u = cur?.Url ?? "";
        var can = cur != null && !IsBlank(u) && !cur.IsInternal;
        StarBtn.Visibility = can ? Visibility.Visible : Visibility.Collapsed;
        if (!can) return;
        var on = Store.IsBookmarked(u);
        StarBtn.Content = on ? "" : "";
        StarBtn.Foreground = (Brush)FindResource(on ? "Accent" : "Text");
        StarBtn.ToolTip = (on ? L.T("Noņemt no grāmatzīmēm") : L.T("Pievienot grāmatzīmēm")) + " (Ctrl+D)";
        System.Windows.Automation.AutomationProperties.SetName(StarBtn, on ? L.T("Noņemt no grāmatzīmēm") : L.T("Pievienot grāmatzīmēm"));
    }

    void Star_Click(object sender, RoutedEventArgs e) => ToggleBookmark();

    void ToggleBookmark()
    {
        if (cur == null || IsBlank(cur.Url)) return;
        if (Store.IsBookmarked(cur.Url)) { Store.DeleteBookmark(cur.Url); Toast(L.T("Noņemts no grāmatzīmēm")); }
        else { Store.AddBookmark(cur.Url, cur.Title, cur.IconPng); Toast(L.T("Pievienots grāmatzīmēm")); }
        UpdateStar();
        foreach (var w in App.Windows) w.RefreshBookmarksBar();
        if (panelKind == "bookmarks") RefreshPanel();
    }

    // ================================================================
    //  Ieteikumi adreses joslā
    // ================================================================

    bool suppressSuggest;

    void Address_TextChanged(object sender, TextChangedEventArgs e)
    {
        AddressHint.Visibility = Address.Text.Length == 0 && !Address.IsKeyboardFocusWithin ? Visibility.Visible : Visibility.Collapsed;
        if (suppressSuggest || !Address.IsKeyboardFocusWithin) return;
        var q = Address.Text;
        var items = new List<PanelItem>();
        if (q.Trim().Length > 0)
        {
            items.Add(new PanelItem { Glyph = "", Title = q.Trim(), Sub = LooksLikeUrl(q) ? L.T("Atvērt") : L.T("Meklēt: {0}", EngineName), Url = "" });
            if (cur?.Incognito != true)
                foreach (var (url, title, bm) in Store.Suggest(q, 7, SecretMode))
                    items.Add(new PanelItem { Glyph = bm ? "" : "", Title = string.IsNullOrWhiteSpace(title) ? url : title, Sub = url, Url = url });
        }
        SuggestList.ItemsSource = items;
        SuggestList.SelectedIndex = -1;
        Suggest.IsOpen = items.Count > 1;
    }

    /// <summary>Adreses josla fokusā, nekas nav rakstīts: atsūtītās saites un citu ierīču pēdējās atvērtās lapas</summary>
    void ShowSyncSuggestions()
    {
        if (!Sync.On || SecretMode || cur?.Incognito == true) return;
        var items = new List<PanelItem>();
        foreach (var r in Sync.Received.Take(6))
            items.Add(new PanelItem { Glyph = "\uE896", Title = r.Title.Length > 0 ? r.Title : r.Url, Sub = L.T("Atsūtīts no {0}", r.From) + " · " + r.Url, Url = r.Url, Data = r });
        foreach (var d in Sync.OtherTabs.OrderByDescending(x => x.Time))
        {
            var c = d.Cur ?? (d.Tabs.Count > 0 ? d.Tabs[0] : null);
            if (c is not { } ct) continue;
            items.Add(new PanelItem { Glyph = d.Platform == "android" ? "\uE8EA" : "\uE7F8", Title = ct.Title.Length > 0 ? ct.Title : ct.Url, Sub = L.T("Atvērts ierīcē {0}", d.Name) + " · " + ct.Url, Url = ct.Url });
        }
        Sync.MarkSeen();
        if (items.Count == 0) return;
        SuggestList.ItemsSource = items;
        SuggestList.SelectedIndex = -1;
        Suggest.IsOpen = true;
    }

    string EngineName => S.Engine switch { 1 => "DuckDuckGo", 2 => "Bing", _ => "Google" };
    bool LooksLikeUrl(string s) => !ToUrl(s).StartsWith(S.SearchUrl("").Split('?')[0]);

    void Address_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!Suggest.IsOpen) return;
        var n = SuggestList.Items.Count;
        if (e.Key == Key.Down) { SuggestList.SelectedIndex = (SuggestList.SelectedIndex + 1) % n; PreviewSelected(); e.Handled = true; }
        else if (e.Key == Key.Up) { SuggestList.SelectedIndex = SuggestList.SelectedIndex <= 0 ? n - 1 : SuggestList.SelectedIndex - 1; PreviewSelected(); e.Handled = true; }
        else if (e.Key == Key.Escape) { Suggest.IsOpen = false; e.Handled = true; }
        else if (e.Key == Key.Enter && SuggestList.SelectedItem is PanelItem { Url.Length: > 0 } it)
        {
            Suggest.IsOpen = false; if (it.Data is Sync.Recv r) Sync.RemoveReceived(r.Key); Navigate(it.Url); e.Handled = true;
        }
        else if (e.Key == Key.Enter) Suggest.IsOpen = false;
    }

    void PreviewSelected()
    {
        if (SuggestList.SelectedItem is not PanelItem it) return;
        suppressSuggest = true;
        Address.Text = it.Url.Length > 0 ? it.Url : it.Title;
        Address.CaretIndex = Address.Text.Length;
        suppressSuggest = false;
    }

    void SuggestList_Click(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not PanelItem it) return;
        Suggest.IsOpen = false;
        if (it.Data is Sync.Recv r) Sync.RemoveReceived(r.Key);
        if (it.Url.Length > 0) Navigate(it.Url); else Go(it.Title);
    }

    // ================================================================
    //  Paroles
    // ================================================================

    void OnPasswordMessage(BrowserTab t, string source, string data)
    {
        // inkognito: paroles nesaglabā, bet pēc izvēles piedāvā parastā režīma saglabātās
        if (t.Incognito && !S.ExtOn("passwords", true) || !Uri.TryCreate(source, UriKind.Absolute, out var origin)) return;
        var sec = t.Secret;
        if (origin.Scheme != "https" && origin.Host != "localhost") return;
        var host = origin.Host;
        using var doc = JsonDocument.Parse(data);
        var o = doc.RootElement;
        switch (o.GetProperty("t").GetString())
        {
            case "save":
                if (!S.SavePasswords || t.Incognito) return;
                var user = Str(o, "u"); var pass = Str(o, "p");
                if (user.Length > 200) user = user[..200];
                if (pass.Length == 0 || pass.Length > 500 || Store.IsAddress(host, pass)) return; // vietnes adrese, nevis parole
                if (pass.Equals(host, StringComparison.OrdinalIgnoreCase) || source.Contains(pass, StringComparison.OrdinalIgnoreCase) && pass.Contains('.')) return; // adrese, nevis parole
                var known = Store.PasswordsFor(host, sec).Concat(Store.RelatedPasswords(host, sec)).ToList();
                if (user.Length > 0) { if (known.Any(c => c.User == user && c.Pass == pass)) return; }
                else
                {
                    // lapa to pašu paroli ziņo bez lietotāja (lodziņš jau aizvērts) – jau saglabāta; citādi piedāvā zināmo lietotāju
                    if (known.Any(c => c.Pass == pass)) return;
                    var names = known.Select(c => c.User).Where(x => x.Length > 0).Distinct().ToList();
                    user = t.PwUser.Site == Store.Site(host) && DateTime.UtcNow - t.PwUser.At < TimeSpan.FromMinutes(5) ? t.PwUser.User : names.Count == 1 ? names[0] : "";
                }
                if (t.PwNo.Contains(host + "\n" + pass)) return;
                ShowSavePrompt(t, host, user, pass, sec, user.Length > 0 && known.Any(c => c.Host == host && c.User == user));
                break;
            case "user":
                t.PwUser = (Store.Site(host), Str(o, "u"), DateTime.UtcNow);
                break;
            case "need":
                // precīza adrese ar vienu kontu – aizpilda uzreiz, kā līdz šim; izvēlni rāda tikai pie lauka (focus)
                var creds = Store.LoginsFor(host, sec).Exact;
                if (creds.Count == 1) FillPassword(t, creds[0], false);
                break;
            case "other":
                // laukā jau ir cits lietotājs: ja tas ir saglabāts – viņa parole, citādi neaiztiek
                var (ex, rel) = Store.LoginsFor(host, sec);
                if (ex.Concat(rel).FirstOrDefault(c => c.User.Equals(Str(o, "u"), StringComparison.OrdinalIgnoreCase)) is { } same) FillPassword(t, same, true);
                break;
            case "focus":
                ShowLoginMenu(t, host, sec, new Rect(Num(o, "x"), Num(o, "y"), Num(o, "w"), Num(o, "h")));
                break;
        }
    }

    static string Str(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static double Num(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    ContextMenu? loginMenu;

    /// <summary>Saglabātie konti zem lapas lauka, uz kura uzklikšķināja (rect – lapas CSS pikseļos)</summary>
    void ShowLoginMenu(BrowserTab t, string host, bool sec, Rect field)
    {
        if (loginMenu?.IsOpen == true || t != Current && t.Popup == null) return;
        // related – tās pašas vietnes citas adreses (piem. saglabāts telefonā m.… vai importēts ar www.) – ar adresi
        var (creds, related) = Store.LoginsFor(host, sec);
        if (creds.Count + related.Count == 0) return;
        var z = t.Web.ZoomFactor;
        var m = new ContextMenu { PlacementTarget = t.Web, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            PlacementRectangle = new Rect(field.X * z, field.Y * z, Math.Max(1, field.Width * z), Math.Max(1, field.Height * z)) };
        m.Items.Add(new MenuItem { Header = L.T("Pieteikties vietnē {0}", host), IsEnabled = false });
        foreach (var c in creds)
        {
            var mi = new MenuItem { Header = c.User.Length > 0 ? c.User : L.T("(bez lietotājvārda)"), Tag = "" };
            mi.Click += (_, _) => FillPassword(t, c, true);
            m.Items.Add(mi);
        }
        foreach (var c in related)
        {
            var mi = new MenuItem { Header = (c.User.Length > 0 ? c.User : L.T("(bez lietotājvārda)")) + "  ·  " + c.Host, Tag = "" };
            mi.Click += (_, _) => FillPassword(t, c, true);
            m.Items.Add(mi);
        }
        // sāk rakstīt pats – izvēlne pazūd, fokuss atpakaļ laukā
        m.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Up or Key.Down or Key.Enter or Key.Escape or Key.Tab) { if (e.Key is Key.Escape or Key.Tab) { m.IsOpen = false; t.Web.Focus(); e.Handled = true; } return; }
            m.IsOpen = false; t.Web.Focus();
        };
        m.Closed += (_, _) => { if (loginMenu == m) loginMenu = null; };
        loginMenu = m;
        m.IsOpen = true;
    }

    /// <summary>force – kontu izvēlējies lietotājs: pārraksta arī jau ielikto; citādi neaiztiek, ja laukā cits lietotājs</summary>
    void FillPassword(BrowserTab t, Credential c, bool force) =>
        _ = t.Web.CoreWebView2?.ExecuteScriptAsync("window.__bzFill&&window.__bzFill(" + JsonSerializer.Serialize(c.User) + "," + JsonSerializer.Serialize(c.Pass) + (force ? ",true)" : ",false)"));

    System.Windows.Threading.DispatcherTimer? promptTimer;
    /// <summary>Josla aizvērta vai aizstāta bez atbildes (vietnes atļaujas jautājums jāpabeidz)</summary>
    Action? barClosed;
    void EndBar() { var a = barClosed; barClosed = null; a?.Invoke(); }

    /// <summary>Josla virs lapas ar ikonu, tekstu un pogām (paroles saglabāšana, slodzes brīdinājums u.c.)</summary>
    internal void ShowBar(string glyph, string title, string sub, params (string Text, bool Primary, Action Click)[] buttons)
    {
        EndBar();
        var row = new DockPanel { Margin = new Thickness(14, 6, 10, 6), LastChildFill = true };
        var ic = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("Icons"), FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        ic.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        row.Children.Add(ic);
        void Hide() { PromptBar.Visibility = Visibility.Collapsed; PromptBar.Child = null; promptTimer?.Stop(); }
        var close = new Button { Style = (Style)FindResource("IconBtn"), Content = "\uE8BB", FontSize = 10, ToolTip = L.T("Aizvērt"), Margin = new Thickness(6, 0, 0, 0) };
        close.Click += (_, _) => { Hide(); EndBar(); };
        DockPanel.SetDock(close, Dock.Right);
        row.Children.Add(close);
        foreach (var (text, primary, click) in buttons.Reverse())
        {
            var b = PromptButton(text, primary);
            b.Click += (_, _) => { Hide(); barClosed = null; click(); };
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
        }
        var txt = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        txt.Inlines.Add(new System.Windows.Documents.Run(title) { FontWeight = FontWeights.SemiBold });
        if (sub.Length > 0) txt.Inlines.Add(new System.Windows.Documents.Run("   " + sub) { Foreground = (Brush)FindResource("Dim") });
        txt.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        row.Children.Add(txt);
        PromptBar.Child = row;
        PromptBar.Visibility = Visibility.Visible;
        promptTimer?.Stop();
        promptTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        promptTimer.Tick += (_, _) => Hide();
        promptTimer.Start();
    }

    void ShowSavePrompt(BrowserTab t, string host, string user, string pass, bool sec, bool update)
    {
        void Edit()
        {
            if (CredentialPrompt(L.T("Saglabāt paroli vietnei {0}?", host), host, user, pass) is not { } r) return;
            Store.ReplacePassword(host, r.User, r.User, r.Pass, sec); Saved();
        }
        void Saved() { Toast(L.T("Parole saglabāta")); if (panelKind == "passwords") RefreshPanel(); }
        var none = user.Length == 0;
        ShowBar("\uE8D7", update ? L.T("Atjaunināt paroli vietnei {0}?", host) : L.T("Saglabāt paroli vietnei {0}?", host),
            (none ? L.T("Lietotājs lapā nav atrasts – pievieno to") : user) + " · " + new string('•', Math.Clamp(pass.Length, 1, 12)),
            (L.T("Nē"), false, () => t.PwNo.Add(host + "\n" + pass)),
            (none ? L.T("Pievienot lietotāju") : L.T("Labot"), none, Edit),
            (L.T("Saglabāt"), !none, () => { Store.ReplacePassword(host, user, user, pass, sec); Saved(); }));
    }

    Button PromptButton(string text, bool primary)
    {
        var b = new Button { Style = (Style)FindResource("IconBtn"), Width = double.NaN, Height = 30, Margin = new Thickness(6, 0, 0, 0), FontFamily = FontFamily, FontSize = 13 };
        b.Content = new TextBlock { Text = text, Margin = new Thickness(12, 0, 12, 0), FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal };
        b.SetResourceReference(ForegroundProperty, primary ? "Accent" : "Dim");
        return b;
    }

    // ================================================================
    //  Sānu panelis: vēsture, grāmatzīmes, paroles
    // ================================================================

    string? panelKind;
    TextBox? panelSearch;
    ListBox? panelList;

    void TogglePanel(string kind)
    {
        if (panelKind == kind) { ClosePanel(); return; }
        if (panelKind != null) ClosePanel();
        panelKind = kind;
        var root = new DockPanel();
        // Virsraksts
        var head = new DockPanel { Margin = new Thickness(16, 12, 8, 8) };
        var close = new Button { Style = (Style)FindResource("IconBtn"), Content = "", FontSize = 10, ToolTip = L.T("Aizvērt") };
        close.Click += (_, _) => ClosePanel();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        if (kind == "history")
        {
            var clear = new Button { Style = (Style)FindResource("IconBtn"), Content = "", ToolTip = L.T("Notīrīt vēsturi") };
            UI.Hold(clear, () =>
            {
                Store.ClearHistory(SecretMode); RefreshPanel();
            });
            DockPanel.SetDock(clear, Dock.Right);
            head.Children.Add(clear);
        }
        var title = new TextBlock
        {
            Text = kind switch { "history" => L.T("Vēsture"), "bookmarks" => L.T("Grāmatzīmes"), _ => L.T("Saglabātās paroles") },
            FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        head.Children.Add(title);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        // Meklēšana
        var sb = new Border { CornerRadius = new CornerRadius(8), Margin = new Thickness(14, 0, 14, 8), Height = 32, Padding = new Thickness(10, 0, 10, 0) };
        sb.SetResourceReference(Border.BackgroundProperty, "Field");
        var sg = new Grid();
        panelSearch = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center };
        panelSearch.SetResourceReference(ForegroundProperty, "Text");
        panelSearch.SetResourceReference(TextBox.CaretBrushProperty, "Text");
        var hint = new TextBlock { Text = L.T("Meklēt"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
        panelSearch.TextChanged += (_, _) => { hint.Visibility = panelSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; RefreshPanel(); };
        sg.Children.Add(panelSearch); sg.Children.Add(hint);
        sb.Child = sg;
        DockPanel.SetDock(sb, Dock.Top);
        root.Children.Add(sb);

        panelList = new ListBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(6, 0, 6, 8),
            ItemContainerStyle = (Style)FindResource("RowItem"), ItemTemplate = (DataTemplate)FindResource("PanelRow"),
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(panelList, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(panelList, true);
        panelList.PreviewMouseLeftButtonUp += PanelList_Click;
        panelList.PreviewMouseRightButtonUp += PanelList_RightClick;
        panelList.PreviewMouseUp += (s, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle && (e.OriginalSource as FrameworkElement)?.DataContext is PanelItem { Url.Length: > 0 } it)
                OpenTab(it.Url, activate: false);
        };
        root.Children.Add(panelList);

        SidePanel.Child = root;
        SidePanel.Visibility = Visibility.Visible;
        RefreshPanel();
        Dispatcher.BeginInvoke(() => panelSearch?.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    internal void ShowPanel(string kind) { if (panelKind != kind) TogglePanel(kind); }

    void ClosePanel()
    {
        if (panelKind == "dev") DevClosed();
        panelKind = null;
        SidePanel.Visibility = Visibility.Collapsed;
        SidePanel.Child = null;
        panelList = null; panelSearch = null;
    }

    void RefreshPanel()
    {
        if (panelList == null || panelKind == null) return;
        var q = panelSearch?.Text.Trim() ?? "";
        var items = new List<PanelItem>();
        switch (panelKind)
        {
            case "history":
                string? lastDay = null;
                foreach (var h in Store.History(q, 500, SecretMode))
                {
                    var t = DateTimeOffset.FromUnixTimeMilliseconds(h.Last).LocalDateTime;
                    var day = DayLabel(t);
                    if (day != lastDay) { items.Add(new PanelItem { Glyph = "", Title = day, Sub = "" }); lastDay = day; }
                    items.Add(new PanelItem { Glyph = "", Title = h.Title.Length > 0 ? h.Title : h.Url, Sub = t.ToString("HH:mm") + " · " + HostOf(h.Url) + (h.Dev.Length > 0 ? " · " + (h.DevName.Length > 0 ? h.DevName : L.T("cita ierīce")) : ""), Url = h.Url, Data = h });
                }
                if (items.Count == 0) items.Add(new PanelItem { Title = L.T("Vēsture ir tukša.\nTā tiek glabāta 30 dienas.").Replace("\n", " ") });
                break;
            case "bookmarks":
                foreach (var b in Store.Bookmarks(q))
                    items.Add(new PanelItem { Glyph = "", Title = b.Name, Sub = HostOf(b.Url), Url = b.Url, Data = b });
                if (items.Count == 0) items.Add(new PanelItem { Title = L.T("Grāmatzīmju vēl nav. Spied ☆ adreses joslā vai Ctrl+D.") });
                break;
            case "passwords":
                foreach (var c in Store.AllPasswords(q, secret))
                    items.Add(new PanelItem { Glyph = "", Title = c.Host, Sub = c.User.Length > 0 ? c.User : L.T("(bez lietotājvārda)"), Data = c });
                if (items.Count == 0) items.Add(new PanelItem { Title = L.T("Saglabātu paroļu nav.\nTās tiek piedāvātas saglabāt, kad piesakies vietnē.").Replace("\n", " ") });
                break;
        }
        panelList.ItemsSource = items;
    }

    static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : url;

    static string DayLabel(DateTime t)
    {
        var d = (DateTime.Today - t.Date).Days;
        return d == 0 ? L.T("Šodien") : d == 1 ? L.T("Vakar") : t.ToString("dddd, d. MMMM", System.Globalization.CultureInfo.GetCultureInfo(L.Code == "nb" ? "nb-NO" : L.Code));
    }

    void PanelList_Click(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not PanelItem it) return;
        if (it.Url.Length > 0)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) OpenTab(it.Url, activate: false);
            else if (cur != null && IsBlank(cur.Url)) Navigate(it.Url);
            else OpenTab(it.Url);
        }
        else if (it.Data is Credential c) PasswordMenu(c);
    }

    void PanelList_RightClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not PanelItem it || it.Data == null) return;
        e.Handled = true;
        if (it.Data is Credential c) { PasswordMenu(c); return; }
        var m = new ContextMenu();
        void Add(string text, string icon, Action a) { var mi = new MenuItem { Header = text, Tag = icon }; mi.Click += (_, _) => a(); m.Items.Add(mi); }
        Add(L.T("Atvērt jaunā cilnē"), "", () => OpenTab(it.Url));
        if (!SecretMode) Add(L.T("Atvērt inkognito cilnē"), "", () => OpenTab(it.Url, incognito: true));
        Add(L.T("Kopēt saiti"), "", () => Clipboard.SetText(it.Url));
        m.Items.Add(new Separator());
        if (it.Data is Bookmark b)
        {
            Add(L.T("Pārdēvēt"), "", () =>
            {
                var name = Prompt(L.T("Nosaukums"), b.Title);
                if (name != null) { Store.RenameBookmark(b.Url, name); RefreshPanel(); }
            });
            Add(L.T("Dzēst"), "", () => { Store.DeleteBookmark(b.Url); RefreshPanel(); UpdateStar(); });
        }
        else if (it.Data is HistoryItem h)
            Add(L.T("Dzēst"), "", () => { Store.DeleteHistory(h.Url, SecretMode); RefreshPanel(); });
        m.IsOpen = true;
    }

    void PasswordMenu(Credential c)
    {
        var m = new ContextMenu();
        void Add(string text, string icon, Action a) { var mi = new MenuItem { Header = text, Tag = icon }; mi.Click += (_, _) => a(); m.Items.Add(mi); }
        if (c.User.Length > 0) Add(L.T("Kopēt lietotājvārdu"), "", () => Clipboard.SetText(c.User));
        Add(L.T("Kopēt paroli"), "\uE8C8", async () =>
        {
            if (!await Verify.UserAsync(this, L.T("Apstiprini, ka tas esi tu, lai kopētu paroli"))) return;
            try { Clipboard.SetText(c.Pass); Toast(L.T("Parole nokopēta")); } catch { }
        });
        Add(L.T("Rādīt vai labot paroli"), "\uE70F", async () => await EditCredentialAsync(c));
        Add(L.T("Atvērt vietni"), "", () => OpenTab("https://" + c.Host));
        m.Items.Add(new Separator());
        Add(L.T("Dzēst"), "", () =>
        {
            if (MessageBox.Show(this, L.T("Dzēst paroli vietnei {0}?", c.Host), "Brauzer", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            Store.DeletePassword(c.Host, c.User, c.Secret); RefreshPanel();
        });
        m.IsOpen = true;
    }

    /// <summary>Teksta ievades logs Brauzer stilā (bez Windows rāmja, tēmas krāsās).</summary>
    /// <returns>null – atcelts; "" – apstiprināts tukšs</returns>
    internal string? Prompt(string title, string value, string hint = "")
    {
        var w = new Window
        {
            Title = title, Width = 440, SizeToContent = SizeToContent.Height, Owner = this, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, Background = Brushes.Transparent, FontFamily = FontFamily, FontSize = 13,
        };
        var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Margin = new Thickness(12), Padding = new Thickness(20, 16, 20, 16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 } };
        card.SetResourceReference(Border.BackgroundProperty, "Popup");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var p = new StackPanel();
        p.Children.Add(UI.Text(title, 15, "Text", FontWeights.SemiBold, margin: new Thickness(0, 0, 0, 12)));
        var tb = UI.Input(value);
        p.Children.Add(tb);
        if (hint.Length > 0) p.Children.Add(UI.Text(hint, 12, "Dim", wrap: true, margin: new Thickness(0, 8, 0, 0)));
        string? res = null;
        var ok = UI.Button(L.T("Saglabāt"), () => { res = tb.Text.Trim(); w.Close(); }, "AccentBtn");
        ok.IsDefault = true;
        var cancel = UI.Button(L.T("Atcelt"), () => w.Close());
        cancel.IsCancel = true;
        var btns = UI.HStack(8, cancel, ok);
        btns.HorizontalAlignment = HorizontalAlignment.Right;
        btns.Margin = new Thickness(0, 16, 0, 0);
        p.Children.Add(btns);
        card.Child = p;
        card.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == card) w.DragMove(); };
        w.Content = card;
        w.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
        w.ShowDialog();
        return res;
    }

    // ================================================================
    //  Multivide lapā (video / audio / attēli lejupielādei)
    // ================================================================

    /// <summary>👍/👎 adreses joslā cilnei, kas atvērta video servisā</summary>
    void UpdateSvcRate()
    {
        var r = cur?.SvcRate;
        SvcRateBox.Visibility = r != null ? Visibility.Visible : Visibility.Collapsed;
        if (r == null) return;
        var name = VideoGrab.All(S).FirstOrDefault(x => r.StartsWith(x.Id + "|"))?.Name ?? "";
        SvcRateBox.ToolTip = L.T("Vai {0} lejupielādēja video?", name);
    }

    void SvcGood_Click(object sender, RoutedEventArgs e)
    {
        if (cur?.SvcRate == null) return;
        cur.SvcRate = null; UpdateSvcRate();
        Toast(L.T("Paldies! Serviss paliek sarakstā"));
    }

    void SvcBad_Click(object sender, RoutedEventArgs e)
    {
        if (cur?.SvcRate is not { } r) return;
        var t = cur;
        var i = r.LastIndexOf('|'); var id = r[..i]; var site = r[(i + 1)..];
        var name = VideoGrab.All(S).FirstOrDefault(x => x.Id == id)?.Name ?? id;
        var m = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Done(string key, string msg) { if (!S.VideoBad.Contains(key)) S.VideoBad.Add(key); S.Save(); t.SvcRate = null; UpdateSvcRate(); Toast(msg); }
        if (site.Length > 0)
            MI(m, L.T("Nerādīt {0} vietnei {1}", name, site), "\uE8E0", () => Done(id + "|" + site, L.T("{0} vairs netiks piedāvāts vietnei {1}", name, site)));
        MI(m, L.T("Noņemt {0} pavisam", name), "\uE74D", () =>
        {
            if (id.StartsWith("c:")) { S.VideoCustom.Remove(id[2..]); S.Save(); t.SvcRate = null; UpdateSvcRate(); Toast(L.T("{0} noņemts", name)); }
            else Done(id + "|*", L.T("{0} noņemts", name));
        });
        MI(m, L.T("Atcelt"), "", () => { });
        m.IsOpen = true;
    }

    void UpdateMedia()
    {
        var n = cur?.Media.Count ?? 0;
        var svc = cur != null && !cur.IsInternal && S.ExtOn("media", cur.Incognito) && VideoGrab.Supported(cur.Url);
        MediaBtn.Visibility = (n > 0 || svc) && !(cur?.IsInternal ?? true) ? Visibility.Visible : Visibility.Collapsed;
        MediaBtn.ToolTip = L.T("Multivide lapā: {0}", n);
        System.Windows.Automation.AutomationProperties.SetName(MediaBtn, L.T("Multivide lapā"));
    }

    /// <summary>Atver video adresi lejupielādes servisā jaunā cilnē blakus</summary>
    internal void OpenInService(BrowserTab t, VideoGrab.Svc x, string url)
    {
        S.VideoService = x.Id.StartsWith("c:") ? x.Template : x.Id; S.Save();
        var nt = OpenTab(VideoGrab.ServiceUrl(x, url), t.Incognito, activate: true, index: Tabs.IndexOf(t) + 1, group: t.Group);
        nt.SvcRate = x.Id + "|" + VideoGrab.SiteKey(url);
        UpdateSvcRate();
    }

    void Media_Click(object sender, RoutedEventArgs e)
    {
        if (cur == null) return;
        var t = cur;
        var svc = !t.IsInternal && VideoGrab.Supported(t.Url);
        if (t.Media.Count == 0 && !svc) return;
        var m = new ContextMenu { PlacementTarget = MediaBtn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        if (VideoGrab.YouTubeId(t.Url) is { } ytId)
            MI(m, L.T("Lejupielādēt video…"), "\uE896", () => YouTubeDl.ShowMenu(this, t, ytId)).ToolTip = L.T("Izvēlies kvalitāti; video un skaņa tiek apvienoti vienā MP4 failā");
        var castable = t.Media.Where(x => x.Kind is "video" or "hls" or "audio").ToList();
        if (castable.Count > 0)
        {
            string CName((string Url, string Kind, string Label) x) => x.Label.Length > 0 ? x.Label : t.Title;
            if (castable.Count == 1) MI(m, L.T("Straumēt uz TV"), "\uEC15", () => CastMedia(t, castable[0].Url, castable[0].Kind, CName(castable[0]))).ToolTip = L.T("Google TV / Chromecast tajā pašā tīklā");
            else
            {
                var cs = Sub(m, L.T("Straumēt uz TV"), "\uEC15");
                foreach (var x in castable) MI(cs, Short(CName(x) + (x.Kind == "hls" ? " · " + L.T("straume") : ""), 60), "", () => CastMedia(t, x.Url, x.Kind, CName(x))).ToolTip = x.Url;
            }
            if (Converter.On(t.Incognito) && VideoGrab.YouTubeId(t.Url) == null)
            {
                if (castable.Count == 1) MI(m, L.T("Konvertēt…"), "\uE8AB", () => Converter.Run(this, c => c.Media(this, t, castable[0].Url, castable[0].Kind, castable[0].Label)));
                else
                {
                    var cv = Sub(m, L.T("Konvertēt…"), "\uE8AB");
                    foreach (var x in castable) MI(cv, Short(MediaName(t, x), 60), "", () => Converter.Run(this, c => c.Media(this, t, x.Url, x.Kind, x.Label))).ToolTip = x.Url;
                }
            }
            Sep(m);
        }
        if (svc)
        {
            void Go(VideoGrab.Svc x) => OpenInService(t, x, t.Url);
            var list = VideoGrab.ForPage(S, t.Url);
            var s = VideoGrab.Current(S, t.Url);
            if (s != null)
                MI(m, L.T("Lejupielādēt video ar {0}", s.Name), "\uE896", () => Go(s)).ToolTip = L.T("Atver video adresi lejupielādes servisā. Ja serviss nestrādā, atzīmē to ar 👎 adreses joslā.");
            else m.Items.Add(new MenuItem { Header = L.T("Šai vietnei nav strādājoša servisa"), IsEnabled = false });
            var other = Sub(m, L.T("Cits serviss"), "\uE8AB");
            foreach (var x in list.Where(x => x.Id != s?.Id)) MI(other, x.Name, "", () => Go(x));
            if (list.Count > 1) other.Items.Add(new Separator());
            MI(other, L.T("Pievienot servisu…"), "\uE710", () =>
            {
                var v = Prompt(L.T("Video lejupielādes serviss"), "https://example.com/?u={url}", L.T("Adrese, kur {url} – video lapas adrese, {id} – YouTube video ID"))?.Trim();
                if (v == null) return;
                if (!VideoGrab.ValidTemplate(v)) { Toast(L.T("Adresē jābūt {url} vai {id}")); return; }
                if (!S.VideoCustom.Contains(v)) S.VideoCustom.Add(v);
                Go(new VideoGrab.Svc("c:" + v, VideoGrab.HostOf(v), v));
            });
            if (t.Media.Count > 0) Sep(m);
        }
        if (t.Media.Count > 0) m.Items.Add(new MenuItem { Header = L.T("Lejupielādēt no šīs lapas"), IsEnabled = false });
        foreach (var (url, kind, label) in t.Media.ToList())
        {
            var name = label.Length > 0 ? label : Uri.TryCreate(url, UriKind.Absolute, out var u) ? Path.GetFileName(u.AbsolutePath) is { Length: > 0 } f ? f : u.Host : url;
            if (kind == "hls") name = (label.Length > 0 ? label : t.Title) + " · " + L.T("straume");
            var glyph = kind switch { "video" or "hls" => "\uE714", "audio" => "\uE8D6", "image" => "\uEB9F", _ => "\uE896" };
            var mi = MI(m, Short(name, 60), glyph, () => { if (kind == "hls") VideoGrab.DownloadHls(this, t, url, label); else Download(url); });
            mi.ToolTip = url;
        }
        m.IsOpen = true;
    }
}
