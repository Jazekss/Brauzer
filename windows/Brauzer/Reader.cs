using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace Brauzer;

/// <summary>Lasīšanas režīms un "Lasi man priekšā" (Windows runas balsis caur speechSynthesis).</summary>
public partial class MainWindow
{
    static string? readerJs;
    static string? ReaderJs => readerJs ??= ReadScript("reader.js");

    void Reader_Click(object sender, RoutedEventArgs e) { if (cur != null) ToggleReader(cur); }

    void ToggleReader(BrowserTab t)
    {
        if (t.ReaderUrl.Length > 0) ExitReader(t);
        else _ = EnterReaderAsync(t, speak: false);
    }

    void ReadAloud(BrowserTab t)
    {
        if (t.ReaderUrl.Length > 0) _ = t.Web.CoreWebView2?.ExecuteScriptAsync("window.bzPlay&&bzPlay()");
        else _ = EnterReaderAsync(t, speak: true);
    }

    internal void ExitReader(BrowserTab t)
    {
        var url = t.ReaderUrl;
        t.ReaderUrl = "";
        if (url.Length > 0) t.Web.CoreWebView2?.Navigate(url);
        if (t == cur) { UpdateAddress(); UpdateNav(); }
    }

    async Task EnterReaderAsync(BrowserTab t, bool speak)
    {
        var cw = t.Web.CoreWebView2;
        if (cw == null || ReaderJs == null) return;
        string raw;
        try { raw = await cw.ExecuteScriptAsync(ReaderJs); } catch { return; }
        JsonElement a;
        try
        {
            var json = JsonSerializer.Deserialize<string>(raw);
            if (json == null) { Toast(L.T("Šajā lapā raksts netika atrasts")); return; }
            a = JsonDocument.Parse(json).RootElement;
        }
        catch { Toast(L.T("Šajā lapā raksts netika atrasts")); return; }
        if (!a.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) { Toast(L.T("Šajā lapā raksts netika atrasts")); return; }
        string P(string k) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var url = t.Url;
        var html = BuildReaderHtml(P("title"), P("site"), P("by"), P("lang"), P("html"), a.GetProperty("words").GetInt32(), speak, url);
        t.ReaderUrl = url;
        t.Title = P("title");
        cw.NavigateToString(html);
        if (t == cur) { UpdateAddress(); UpdateNav(); }
    }

    string BuildReaderHtml(string title, string site, string by, string lang, string body, int words, bool autoplay, string origUrl)
    {
        string E(string s) => WebUtility.HtmlEncode(s);
        var dark = Theme.IsDark;
        var minutes = Math.Max(1, words / 200);
        var voiceLang = (lang.Length >= 2 ? lang[..2] : L.Code).ToLowerInvariant();
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang='").Append(E(voiceLang)).Append("'><head><meta charset='utf-8'><title>").Append(E(title)).Append("</title><style>");
        sb.Append(dark
            ? ":root{--bg:#1c1c20;--fg:#e6e6ec;--dim:#9a9aa6;--acc:#4da3ff;--hl:#2a3a55;--bar:#26262c}"
            : ":root{--bg:#fbfaf7;--fg:#1d1d22;--dim:#6b6b76;--acc:#0c64f0;--hl:#fff1b8;--bar:#ffffff}");
        sb.Append(@"
html{background:var(--bg)}body{margin:0;color:var(--fg);font:20px/1.7 Georgia,'Segoe UI',serif;padding:48px 24px 140px}
main{max-width:720px;margin:0 auto}h1{font:700 34px/1.25 'Segoe UI Variable Display','Segoe UI',sans-serif;margin:0 0 10px}
.meta{color:var(--dim);font:14px 'Segoe UI',sans-serif;margin-bottom:32px}img{max-width:100%;height:auto;border-radius:8px;margin:12px 0}
a{color:var(--acc)}blockquote{border-left:3px solid var(--acc);margin:0;padding-left:18px;color:var(--dim)}pre{white-space:pre-wrap}
.now{background:var(--hl);border-radius:6px;box-shadow:0 0 0 6px var(--hl)}
#bar{position:fixed;left:50%;bottom:22px;transform:translateX(-50%);background:var(--bar);border:1px solid rgba(128,128,128,.25);border-radius:14px;
box-shadow:0 6px 24px rgba(0,0,0,.25);display:flex;gap:6px;align-items:center;padding:8px 10px;font:14px 'Segoe UI',sans-serif}
#bar button,#bar select{background:transparent;color:var(--fg);border:0;border-radius:8px;padding:6px 10px;font:inherit;cursor:pointer}
#bar button:hover,#bar select:hover{background:rgba(128,128,128,.18)}#bar select{max-width:220px}#bar option{background:var(--bar);color:var(--fg)}
#play{font-size:16px;min-width:44px;background:var(--acc)!important;color:#fff!important}#note{color:var(--dim);font-size:12px;max-width:260px}
#back{position:fixed;left:18px;top:14px;background:var(--bar);color:var(--fg);border:1px solid rgba(128,128,128,.3);border-radius:10px;padding:7px 14px;font:14px 'Segoe UI',sans-serif;cursor:pointer;text-decoration:none;box-shadow:0 2px 10px rgba(0,0,0,.15)}
#back:hover{border-color:var(--acc);color:var(--acc)}
</style></head><body><main>");
        sb.Append("<a id='back' href='").Append(E(origUrl)).Append("'>← ").Append(E(L.T("Atpakaļ uz rakstu"))).Append("</a>");
        sb.Append("<h1 id='rt'>").Append(E(title)).Append("</h1><div class='meta'>").Append(E(site));
        if (by.Length > 0) sb.Append(" · ").Append(E(by));
        sb.Append(" · ").Append(E(L.T("{0} min lasīšana", minutes))).Append("</div>");
        // Android skripts jau numurē rindkopas (id r0, r1 …); virsraksts ir rt
        sb.Append(body).Append("</main><div id='bar'>");
        sb.Append("<button id='play' title='").Append(E(L.T("Lasi man priekšā"))).Append("'>▶</button>");
        sb.Append("<button id='stop' title='").Append(E(L.T("Apturēt"))).Append("'>■</button>");
        sb.Append("<select id='rate' title='").Append(E(L.T("Ātrums"))).Append("'>");
        foreach (var r in new[] { 0.8, 1.0, 1.2, 1.4, 1.7, 2.0 })
            sb.Append("<option value='").Append(r.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(r == 1.0 ? "' selected>" : "'>").Append(r.ToString("0.0#")).Append("×</option>");
        sb.Append("</select><select id='voice' title='").Append(E(L.T("Balss"))).Append("'></select>");
        sb.Append("<button id='smaller' title='A−'>A−</button><button id='bigger' title='A+'>A+</button><span id='note'></span></div>");
        sb.Append("<script>(function(){var LANG='").Append(voiceLang).Append("',AUTO=").Append(autoplay ? "true" : "false")
          .Append(",NOVOICE=").Append(JsonSerializer.Serialize(L.T("Šai valodai Windows nav runas balss. Pievieno to: Iestatījumi → Laiks un valoda → Runa.")))
          .Append(",GOOGLE=").Append(JsonSerializer.Serialize(L.T("Google (tiešsaistē)")))
          .Append(",GNOTE=").Append(JsonSerializer.Serialize(L.T("Windows nav balss šai valodai – lasa Google tiešsaistes balss (teksts tiek sūtīts Google).")))
          .Append(";");
        sb.Append(@"
var S=speechSynthesis,ps=[],i=0,playing=false,size=20;
document.querySelectorAll('[id^=r]').forEach(function(e){if(/^r\d+$/.test(e.id))ps.push(e)});
ps.sort(function(a,b){return +a.id.slice(1)-+b.id.slice(1)});ps.unshift(document.getElementById('rt'));
var vs=document.getElementById('voice'),play=document.getElementById('play'),note=document.getElementById('note');
function voices(){var all=S.getVoices(),own=all.filter(function(v){return v.lang.toLowerCase().indexOf(LANG)===0});
 var list=own.length?own:all;vs.innerHTML='';
 if(!own.length){var g=document.createElement('option');g.value='__g';g.textContent=GOOGLE;vs.appendChild(g)}
 list.forEach(function(v,k){var o=document.createElement('option');o.value=v.name;o.textContent=v.name.replace(/^Microsoft /,'');vs.appendChild(o)});
 note.textContent=own.length?'':GNOTE}
voices();S.onvoiceschanged=voices;
function mark(){ps.forEach(function(e){e.classList.remove('now')});if(ps[i]){ps[i].classList.add('now');ps[i].scrollIntoView({block:'center',behavior:'smooth'})}}
var A=null,paused=false,gen=0;
function cancel(){gen++;S.cancel();if(A){A.pause();A=null}paused=false}
// Google tiešsaistes balss – teksts pa gabaliem līdz ~180 zīmēm
function chunks(t){var out=[];t=t.replace(/\s+/g,' ').trim();while(t.length>180){var c=t.lastIndexOf('. ',180);if(c<60)c=t.lastIndexOf(', ',180);if(c<60)c=t.lastIndexOf(' ',180);if(c<1)c=180;out.push(t.slice(0,c+1));t=t.slice(c+1).trim()}if(t)out.push(t);return out}
function gspeak(text,done){var my=gen,cs=chunks(text),k=0;function next(){if(my!==gen)return;if(k>=cs.length){A=null;done();return}
 A=new Audio('https://translate.google.com/translate_tts?ie=UTF-8&client=tw-ob&tl='+encodeURIComponent(LANG)+'&q='+encodeURIComponent(cs[k++]));
 A.playbackRate=+document.getElementById('rate').value;A.onended=next;A.onerror=next;var pr=A.play();if(pr&&pr.catch)pr.catch(next)}next()}
function speak(){if(i>=ps.length){stop();return}mark();var text=ps[i].textContent,my=gen;
 var fin=function(){if(!playing||my!==gen)return;i++;speak()};
 if(vs.value==='__g'){gspeak(text,fin);return}
 var u=new SpeechSynthesisUtterance(text);
 var v=S.getVoices().filter(function(x){return x.name===vs.value})[0];if(v){u.voice=v;u.lang=v.lang}else u.lang=LANG;
 u.rate=+document.getElementById('rate').value;u.onend=fin;S.speak(u)}
window.bzPlay=function(){if(playing&&!paused){paused=true;if(A)A.pause();else S.pause();play.textContent='▶';return}
 if(playing&&paused){paused=false;if(A)A.play();else S.resume();play.textContent='❚❚';return}
 playing=true;play.textContent='❚❚';cancel();speak()};
function stop(){playing=false;cancel();play.textContent='▶';ps.forEach(function(e){e.classList.remove('now')});i=0}
play.onclick=bzPlay;document.getElementById('stop').onclick=stop;
document.getElementById('rate').onchange=function(){if(playing){cancel();speak()}};
vs.onchange=function(){if(playing){cancel();speak()}};
ps.forEach(function(e,k){e.addEventListener('dblclick',function(){i=k;playing=true;play.textContent='❚❚';cancel();speak()})});
function fs(d){size=Math.max(14,Math.min(30,size+d));document.body.style.fontSize=size+'px'}
document.getElementById('smaller').onclick=function(){fs(-2)};document.getElementById('bigger').onclick=function(){fs(2)};
window.addEventListener('beforeunload',function(){cancel()});
document.addEventListener('keydown',function(e){if(e.key==='Escape')document.getElementById('back').click()});
if(AUTO)setTimeout(bzPlay,400);
})();</script></body></html>");
        return sb.ToString();
    }

    // ================================================================
    //  Sekošana lapas izmaiņām
    // ================================================================

    async void ToggleWatch(BrowserTab t)
    {
        if (Store.IsWatched(t.Url)) { Store.DeleteWatch(t.Url); Toast(L.T("Vairs nesekojat šai lapai")); return; }
        var hash = await Watcher.HashAsync(t.Url);
        Store.AddWatch(t.Url, t.Title, hash ?? "");
        Toast(L.T("Sekoju lapai – paziņošu, kad tā mainīsies"));
    }
}

/// <summary>Reizi 30 minūtēs lejupielādē sekotās lapas, salīdzina teksta nospiedumu un paziņo par izmaiņām.</summary>
public static class Watcher
{
    static readonly System.Net.Http.HttpClient Http = new(new System.Net.Http.HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(25) };
    static System.Windows.Threading.DispatcherTimer? timer;

    static Watcher() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Brauzer");

    public static void Start()
    {
        if (timer != null) return;
        timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        timer.Tick += async (_, _) => await CheckAllAsync();
        timer.Start();
        _ = Task.Delay(TimeSpan.FromSeconds(40)).ContinueWith(_ => Application.Current.Dispatcher.Invoke(() => _ = CheckAllAsync()));
    }

    /// <summary>Lapas teksta nospiedums (bez skriptiem, stiliem un skaitļiem, kas mainās katrā ielādē)</summary>
    public static async Task<string?> HashAsync(string url)
    {
        try
        {
            var html = await Http.GetStringAsync(url);
            html = System.Text.RegularExpressions.Regex.Replace(html, @"<(script|style|noscript)[\s\S]*?</\1>", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var text = System.Text.RegularExpressions.Regex.Replace(html, "<[^>]+>", " ");
            text = System.Text.RegularExpressions.Regex.Replace(WebUtility.HtmlDecode(text), @"\s+", " ").Trim();
            var bytes = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text));
            return Convert.ToHexString(bytes)[..32];
        }
        catch { return null; }
    }

    public static async Task CheckAllAsync(bool force = false)
    {
        var changed = new List<Watch>();
        foreach (var w in Store.Watches())
        {
            if (!force && Store.Now() - w.Checked < 25 * 60_000) continue;
            var h = await HashAsync(w.Url);
            if (h == null) continue;
            var diff = w.Hash.Length > 0 && h != w.Hash;
            Store.UpdateWatch(w.Url, h, diff);
            if (diff) changed.Add(w);
        }
        var win = App.LastActive ?? App.Windows.FirstOrDefault();
        if (win == null) return;
        if (changed.Count > 0)
            win.Toast(L.T("Mainījušās sekotās lapas: {0}", string.Join(", ", changed.Select(c => c.Title.Length > 0 ? c.Title : c.Url).Take(3))));
        else if (force) win.Toast(L.T("Sekotās lapas nav mainījušās"));
    }
}
