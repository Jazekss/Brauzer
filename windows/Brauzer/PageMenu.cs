using System.IO;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

public partial class MainWindow
{
    /// <summary>
    /// Lapas labā klikšķa izvēlne: noņem "Copy link to highlight" un "More tools", pievieno Brauzer punktus
    /// (Note+ / AniSprite – tikai ja tās ir datorā), "Inspect" – pašās beigās.
    /// </summary>
    /// <summary>Attēla adrese punktā (x, y): img, picture vai CSS fons, arī zem citiem elementiem</summary>
    static async Task<string?> ImageAtAsync(CoreWebView2 cw, double x, double y)
    {
        var js = @"((x,y)=>{try{for(const el of document.elementsFromPoint(x,y)){const t=el.tagName;
if(t==='IMG'&&(el.currentSrc||el.src))return el.currentSrc||el.src;
if(t==='PICTURE'){const i=el.querySelector('img');if(i&&(i.currentSrc||i.src))return i.currentSrc||i.src;}
if(t==='VIDEO'||t==='CANVAS'||t==='IFRAME')return null;
const bg=getComputedStyle(el).backgroundImage;const m=bg&&bg!=='none'&&/url\(/.test(bg)&&bg.match(/url\([""']?(.*?)[""']?\)/);
if(m)return new URL(m[1],location.href).href;
if(t==='BODY'||t==='HTML')break;}}catch(e){}return null;})(" + x.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + y.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
        try
        {
            var r = await cw.ExecuteScriptAsync(js);
            var s = System.Text.Json.JsonSerializer.Deserialize<string?>(r);
            return s != null && (s.StartsWith("http") || s.StartsWith("data:image/")) ? s : null;
        }
        catch { return null; }
    }

    /// <summary>Video vai audio elements punktā (x, y), arī zem atskaņotāja pogām: («video»|«audio», adrese)</summary>
    static async Task<(string Kind, string Src)?> MediaAtAsync(CoreWebView2 cw, double x, double y)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            var r = await cw.ExecuteScriptAsync("((x,y)=>{try{for(const e of document.elementsFromPoint(x,y))if(e.tagName==='VIDEO'||e.tagName==='AUDIO')return [e.tagName.toLowerCase(),e.currentSrc||e.src||''];}catch(e){}return null;})(" + x.ToString(c) + "," + y.ToString(c) + ")");
            var a = System.Text.Json.JsonSerializer.Deserialize<string[]?>(r);
            return a is { Length: 2 } ? (a[0], a[1]) : null;
        }
        catch { return null; }
    }

    internal static string ExtOf(string url) { try { return Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant(); } catch { return ""; } }

    internal static string MediaName(BrowserTab t, (string Url, string Kind, string Label) x) =>
        x.Label.Length > 0 ? x.Label : x.Kind == "hls" ? t.Title + " · " + L.T("straume") : Uri.TryCreate(x.Url, UriKind.Absolute, out var u) && Path.GetFileName(u.AbsolutePath) is { Length: > 0 } f ? f : t.Title;

    void BuildPageMenu(BrowserTab t, CoreWebView2 cw, CoreWebView2ContextMenuRequestedEventArgs e, string? probedImage = null, (string Kind, string Src)? probedMedia = null)
    {
        var env = cw.Environment;
        var items = e.MenuItems;
        CoreWebView2ContextMenuItem? inspect = null;
        for (int i = items.Count - 1; i >= 0; i--)
        {
            var n = items[i].Name;
            if (n is "copyLinkToHighlight" or "moreTools") items.RemoveAt(i);
            else if (n == "inspectElement") { inspect = items[i]; items.RemoveAt(i); }
        }
        CoreWebView2ContextMenuItem Cmd(string text, Action a)
        {
            var it = env.CreateContextMenuItem(text, null, CoreWebView2ContextMenuItemKind.Command);
            it.CustomItemSelected += (_, _) => Dispatcher.BeginInvoke(a);
            return it;
        }
        void Sep() { if (items.Count > 0 && items[^1].Kind != CoreWebView2ContextMenuItemKind.Separator) items.Add(env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator)); }

        if (pwAtMenu) items.Insert(0, Cmd(L.T("Kopēt paroli"), () => _ = CopyPasswordFieldAsync(cw))); // paroles laukā «Copy» pārlūka dzinējs neļauj

        var tg = e.ContextMenuTarget;
        var page = tg.PageUri ?? t.Url;
        var title = t.Title;

        // Sūtīt uz manām lietotnēm
        var send = new List<CoreWebView2ContextMenuItem>();
        // attēls (arī saitē – tad WebView2 to sauc par saiti, bet SourceUri ir attēla adrese)
        var imgSrc = tg.HasSourceUri && tg.Kind is not (CoreWebView2ContextMenuTargetKind.Video or CoreWebView2ContextMenuTargetKind.Audio) ? tg.SourceUri : probedImage;
        if (Inbox.Has(Inbox.NotePlus))
        {
            if (tg.HasSelection && tg.SelectionText.Trim().Length > 0)
            {
                var txt = tg.SelectionText;
                send.Add(Cmd(L.T("Nosūtīt uz Note+"), () => SendSelectionNote(t, title, txt, page)));
            }
            else if (imgSrc != null)
            {
                // attēls (+ saite, ja tas ir saitē) – vienā ierakstā
                var src = imgSrc; var link = tg.HasLinkUri ? tg.LinkUri : page;
                send.Add(Cmd(L.T("Nosūtīt attēlu uz Note+"), async () =>
                {
                    try { await Inbox.SendNoteAsync(title, new[] { (true, src) }, link, page, u => FromPageAsync(cw, u)); Toast(L.T("Pievienots lietotnē {0}", "Note+")); }
                    catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās nosūtīt: {0}", ex.Message)); }
                }));
            }
            else if (tg.HasLinkUri)
            {
                var link = tg.LinkUri; var lt = tg.HasLinkText ? tg.LinkText : link;
                send.Add(Cmd(L.T("Nosūtīt saiti uz Note+"), () => SendNote(lt, link, link)));
            }
            else if (tg.Kind == CoreWebView2ContextMenuTargetKind.Page)
                send.Add(Cmd(L.T("Nosūtīt lapu uz Note+"), () => SendNote(title, page, page)));
        }
        if (imgSrc != null && Inbox.Has(Inbox.AniSprite))
        {
            var src = imgSrc;
            send.Add(Cmd(L.T("Nosūtīt attēlu uz AniSprite"), async () =>
            {
                try { await Inbox.SendImageAsync(Inbox.AniSprite, src, page, title, u => FromPageAsync(cw, u)); Toast(L.T("Attēls nosūtīts uz {0}", "AniSprite")); }
                catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās nosūtīt: {0}", ex.Message)); }
            }));
        }
        if (Sync.On && !t.Secret && !t.Incognito)
        {
            if (tg.HasLinkUri)
            {
                var link = tg.LinkUri; var lt = tg.HasLinkText ? tg.LinkText : link;
                send.Add(Cmd(L.T("Sūtīt saiti uz telefonu"), () => SendToPhone("tab", lt, "", link)));
            }
            else if (tg.Kind == CoreWebView2ContextMenuTargetKind.Page && !tg.HasSelection)
                send.Add(Cmd(L.T("Sūtīt lapu uz telefonu"), () => SendToPhone("tab", title, "", page)));
        }
        if (Sync.On && !t.Secret && !t.Incognito && imgSrc != null && imgSrc.StartsWith("http"))
        {
            var isrc = imgSrc;
            send.Add(Cmd(L.T("Sūtīt attēlu uz telefonu"), () => SendToPhone("tab", title, "", isrc)));
        }
        if (send.Count > 0) { Sep(); foreach (var s in send) items.Add(s); }
        if (Converter.On(t.Incognito))
        {
            var media = tg.Kind == CoreWebView2ContextMenuTargetKind.Video ? ("video", tg.HasSourceUri ? tg.SourceUri : probedMedia?.Src ?? "")
                : tg.Kind == CoreWebView2ContextMenuTargetKind.Audio ? ("audio", tg.HasSourceUri ? tg.SourceUri : probedMedia?.Src ?? "") : probedMedia;
            if (media is var (mk, ms)) { Sep(); items.Add(Cmd(mk == "audio" ? L.T("Konvertēt audio…") : L.T("Konvertēt video…"), () => Converter.Run(this, c => c.Element(this, t, mk, ms)))); }
            else if (imgSrc != null) { var isrc = imgSrc; Sep(); items.Add(Cmd(L.T("Konvertēt attēlu…"), () => Converter.Run(this, c => c.Image(this, t, isrc)))); }
            else if (tg.HasLinkUri && tg.LinkUri.StartsWith("http") && ExtOf(tg.LinkUri) is { Length: > 0 } le && (Converter.IsImage(le) || Converter.IsMedia(le)))
            {
                // saite uz failu
                var link = tg.LinkUri; Sep();
                items.Add(Cmd(L.T("Konvertēt failu…"), () => Converter.Run(this, c => { if (Converter.IsImage(le)) c.Image(this, t, link); else c.Media(this, t, link, "video", ""); })));
            }
        }
        if (tg.HasSelection && tg.SelectionText.Trim().Length > 0)
        {
            var sel = tg.SelectionText.Trim();
            Sep();
            items.Add(Cmd(L.T("Tulkot «{0}»", sel.Length > 24 ? sel[..24] + "…" : sel), () => ShowTranslator(sel)));
        }
        else if (tg.Kind == CoreWebView2ContextMenuTargetKind.Page && t.Url.StartsWith("http"))
        {
            Sep();
            items.Add(Cmd(L.T("Tulkot lapu"), () => TranslatePage(t)));
        }

        Sep();
        if (tg.Kind == CoreWebView2ContextMenuTargetKind.Page && t.Host.Length > 0 && (S.ExtOn("cookies", t.Incognito) || S.ExtOn("popups", t.Incognito)))
        {
            var host = t.Host;
            items.Add(Cmd(S.ConsentAllowed(host) ? L.T("Aizvērt sīkdatņu logus šajā vietnē") : L.T("Neaizvērt sīkdatņu logus šajā vietnē"), () => ToggleConsentAllow(host, t)));
        }
        items.Add(Cmd(L.T("Bloķēt elementu"), () => { if (cur == t) StartPicker(); }));
        items.Add(Cmd(L.T("Kopīgot ar QR kodu"), () => { if (cur == t) ShareQr(t); }));
        items.Add(Cmd(L.T("Izstrādātāja rīki"), () => { if (cur == t) _ = ToggleDevBoxAsync(t); }));
        items.Add(Cmd(L.T("Ekrāna izmēri"), () => { if (cur == t) ToggleResponsive(t); }));
        if (inspect != null) { Sep(); items.Add(inspect); }
    }

    static readonly System.Net.Http.HttpClient ImgHttp = new(new System.Net.Http.HttpClientHandler { UseCookies = false, AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(40) };

    /// <summary>Attēla lapas (lightbox) poga «Lejupielādēt»: attēls no lapas kešatmiņas → lejupielāžu mapē</summary>
    async void SaveImageFromPage(BrowserTab t, string url)
    {
        if (!(url.StartsWith("https://") || url.StartsWith("http://") || url.StartsWith("data:image/")) || t.Web.CoreWebView2 is not { } cw) return;
        try
        {
            var got = await FromPageAsync(cw, url);
            if (got == null && url.StartsWith("http"))
            {
                // rezerve: tā pati pieprasījuma forma kā lapai (sīkdatnes + Referer)
                var cookies = await cw.CookieManager.GetCookiesAsync(url);
                using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
                if (cookies.Count > 0) req.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", cookies.Select(c => c.Name + "=" + c.Value)));
                if (t.Url.StartsWith("http")) req.Headers.Referrer = new Uri(t.Url);
                req.Headers.TryAddWithoutValidation("User-Agent", cw.Settings.UserAgent);
                using var res = await ImgHttp.SendAsync(req);
                var data = res.IsSuccessStatusCode ? await res.Content.ReadAsByteArrayAsync() : Array.Empty<byte>();
                var ct = res.Content.Headers.ContentType?.MediaType ?? "";
                if (data.Length > 16 && ct.StartsWith("image/")) got = (data, ct[6..].Replace("jpeg", "jpg").Replace("svg+xml", "svg"));
            }
            if (got is not var (bytes, kind)) { Toast(L.T("Lejupielāde neizdevās")); return; }
            var ext = "." + (kind.Length is > 0 and < 6 ? kind : "jpg");
            var name = "";
            if (url.StartsWith("http")) try { name = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(new Uri(url).AbsolutePath)); } catch { }
            name = string.Concat((name.Length > 0 ? name : (t.Host.Length > 0 ? t.Host : "attels")).Split(Path.GetInvalidFileNameChars()));
            if (name.Length > 80) name = name[..80];
            Directory.CreateDirectory(S.Downloads);
            var path = Downloads.Unique(Path.Combine(S.Downloads, name + ext));
            await File.WriteAllBytesAsync(path, bytes);
            Downloads.Load();
            var it = new DlEntry { Url = url.StartsWith("data:") ? t.Url : url, Path = path, Total = bytes.Length, Received = bytes.Length, Started = Store.Now(), Ended = Store.Now(), State = 1, Profile = t.Incognito ? "Incognito" : t.Secret ? "Secret" : "Default" };
            if (!it.Private) try { it.Id = Store.AddDownload(it.Url, it.Path, it.Total); Store.FinishDownload(it.Id, it.Path, it.Total, 1); } catch { }
            Downloads.Items.Insert(0, it);
            Downloads.Unseen = true; Downloads.RaiseChanged();
            Toast(L.T("Lejupielādēts: {0}", Path.GetFileName(path)));
        }
        catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās: {0}", ex.Message)); }
    }

    /// <summary>Attēls no lapas kešatmiņas (DevTools Page.getResourceContent) – arī ja vietne bloķē tiešu lejupielādi</summary>
    internal static async Task<(byte[], string)?> FromPageAsync(CoreWebView2 cw, string url)
    {
        try
        {
            using var tree = System.Text.Json.JsonDocument.Parse(await cw.CallDevToolsProtocolMethodAsync("Page.getResourceTree", "{}"));
            var frame = tree.RootElement.GetProperty("frameTree").GetProperty("frame").GetProperty("id").GetString();
            var arg = System.Text.Json.JsonSerializer.Serialize(new { frameId = frame, url });
            using var r = System.Text.Json.JsonDocument.Parse(await cw.CallDevToolsProtocolMethodAsync("Page.getResourceContent", arg));
            var content = r.RootElement.GetProperty("content").GetString() ?? "";
            var bytes = r.RootElement.GetProperty("base64Encoded").GetBoolean() ? Convert.FromBase64String(content) : System.Text.Encoding.UTF8.GetBytes(content);
            if (bytes.Length < 16) return null;
            string ext = bytes[0] == 0x89 && bytes[1] == 0x50 ? "png" : bytes[0] == 0xFF && bytes[1] == 0xD8 ? "jpg" : bytes[0] == 'G' && bytes[1] == 'I' ? "gif"
                : bytes[8] == 'W' && bytes[9] == 'E' ? "webp" : content.TrimStart().StartsWith("<svg") || content.Contains("<svg") ? "svg" : "png";
            return (bytes, ext);
        }
        catch (Exception ex) { App.Log(ex); return null; }
    }

    async void SendToPhone(string app, string title, string text, string url)
    {
        var ok = await Sync.SendAsync("android", app, title, text, url);
        Toast(ok ? L.T("Nosūtīts uz telefonu") : L.T("Neizdevās nosūtīt: {0}", Sync.LastError));
    }

    /// <summary>Iezīmētais saturs ar attēliem (tādā secībā kā lapā); bez attēliem – vienkāršs teksts kā līdz šim</summary>
    async void SendSelectionNote(BrowserTab t, string title, string plain, string page)
    {
        const string js = @"(()=>{const s=getSelection();if(!s||!s.rangeCount)return null;const out=[];let buf='';
const flush=()=>{const v=buf.replace(/[ \t\u00a0]+/g,' ').replace(/ *\n */g,'\n').replace(/\n{3,}/g,'\n\n').trim();if(v)out.push([0,v]);buf='';};
const BL=/^(P|DIV|LI|H[1-6]|TR|BR|SECTION|ARTICLE|BLOCKQUOTE|PRE|UL|OL|TABLE|FIGURE)$/;
for(let i=0;i<s.rangeCount;i++){const f=s.getRangeAt(i).cloneContents();const w=document.createTreeWalker(f,5,{acceptNode:x=>x.nodeType===1&&/^(STYLE|SCRIPT|NOSCRIPT|TEMPLATE|svg)$/i.test(x.tagName)?2:1});let n;
while(n=w.nextNode()){if(n.nodeType===3)buf+=n.nodeValue;else if(n.tagName==='IMG'){const u=n.src||n.getAttribute('data-src');if(u&&(n.width>24||n.height>24||!n.width)){flush();out.push([1,u]);}}
else if(BL.test(n.tagName))buf+=n.tagName==='BR'?'\n':'\n\n';}}
flush();return out.some(b=>b[0]===1)?out:null;})()";
        try
        {
            var r = t.Web.CoreWebView2 == null ? "null" : await t.Web.CoreWebView2.ExecuteScriptAsync(js);
            using var doc = System.Text.Json.JsonDocument.Parse(r);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array) { SendNote(title, plain, page); return; }
            var blocks = doc.RootElement.EnumerateArray().Select(b => (b[0].GetInt32() == 1, b[1].GetString() ?? "")).ToList();
            Toast(L.T("Sūta uz Note+…"));
            await Inbox.SendNoteAsync(title, blocks, page, page, u => FromPageAsync(t.Web.CoreWebView2!, u));
            Toast(L.T("Pievienots lietotnē {0}", "Note+"));
        }
        catch (Exception ex) { App.Log(ex); SendNote(title, plain, page); }
    }

    void SendNote(string title, string text, string url)
    {
        try { Inbox.SendText(Inbox.NotePlus, title, text, url); Toast(L.T("Pievienots lietotnē {0}", "Note+")); }
        catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās nosūtīt: {0}", ex.Message)); }
    }
}
