using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>
/// Paplašinājumi ar manifesta lauku "brauzer_vault": viss (kods un dati) glabājas šifrēts datubāzē (DPAPI), nevis WebView2 profilā.
/// Kods darbojas izolētā JavaScript pasaulē (kā Chrome satura skripti), ko lapa neredz; dati iet tikai starp to un šo klasi (CDP).
/// Datus sinhronizē kolekcija s.ext – tikai pievienojot un mainot, dzēšanu nesūta.
/// </summary>
public static class VaultExt
{
    public sealed record Script(List<string> Matches, List<string> Js, List<string> Css, bool Main);
    public sealed record Ext(string Id, string Name, string Version, string Description, string Action, string Home, string Glyph, List<Script> Scripts, Dictionary<string, string> Files)
    { public bool On { get; set; } = true; }

    const int MaxSize = 5 * 1024 * 1024, MaxValue = 200_000;
    static List<Ext>? all;
    /// <summary>Mainās līdz ar datiem – sinhronizācija tos pārlasa tikai tad</summary>
    public static long Rev { get; private set; } = 1;

    // ---------- Uzstādītie ----------

    public static List<Ext> All
    {
        get
        {
            if (all != null) return all;
            var l = new List<Ext>();
            try
            {
                foreach (var ((e, k), v) in Store.VaultAll())
                    if (e.Length == 0 && JsonNode.Parse(v) is JsonObject o && o["files"] is JsonObject f)
                        try { var x = Parse(f.ToDictionary(p => p.Key, p => (string?)p.Value ?? "")); x.On = (bool?)o["on"] ?? true; l.Add(x); }
                        catch (Exception ex) { App.Log(ex); }
            }
            catch (Exception ex) { App.Log(ex); return l; } // datubāze īslaicīgi nav pieejama – nākamreiz mēģina vēlreiz
            return all = l;
        }
    }
    public static bool Has(string id) => All.Any(x => x.Id == id);
    public static bool IsOn(string id) => All.FirstOrDefault(x => x.Id == id)?.On == true;

    /// <summary>Vai mapē esošais paplašinājums glabājams šeit</summary>
    public static bool IsVault(string dir)
    {
        try { return JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "manifest.json")))?["brauzer_vault"] is JsonValue v && v.TryGetValue(out bool b) && b; }
        catch { return false; }
    }

    static Ext Parse(Dictionary<string, string> files)
    {
        var m = JsonNode.Parse(files["manifest.json"])!.AsObject();
        string P(string k) => m[k] is JsonValue v && v.TryGetValue(out string? s) ? s ?? "" : "";
        static List<string> L(JsonNode? n) => (n as JsonArray)?.Select(x => (string?)x ?? "").Where(x => x.Length > 0).ToList() ?? new();
        var id = P("id");
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z0-9][a-z0-9._-]{2,63}$")) throw new InvalidDataException("id");
        var sc = (m["content_scripts"] as JsonArray ?? new()).OfType<JsonObject>().Select(s => new Script(L(s["matches"]), L(s["js"]), L(s["css"]), (string?)s["world"] == "MAIN")).ToList();
        foreach (var f in sc.SelectMany(s => s.Js.Concat(s.Css))) if (!files.ContainsKey(f)) throw new InvalidDataException(f);
        return new Ext(id, P("name"), P("version"), P("description"), P("brauzer_action"), P("brauzer_home"), P("brauzer_glyph"), sc, files);
    }

    static void Write(Ext e) => Store.VaultPut("", new() { [e.Id] = new JsonObject
    { ["on"] = e.On, ["files"] = new JsonObject(e.Files.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value))) }.ToJsonString() });

    /// <summary>Uzstāda vai atjaunina no mapes; iepriekšējie dati paliek</summary>
    public static void Install(string dir)
    {
        var files = new Dictionary<string, string>(); long size = 0;
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".js" or ".css" or ".json"))
        {
            if ((size += new FileInfo(f).Length) > MaxSize) throw new InvalidDataException("> 5 MB");
            files[Path.GetRelativePath(dir, f).Replace('\\', '/')] = File.ReadAllText(f);
        }
        var e = Parse(files);
        Write(e);
        _ = All; all!.RemoveAll(x => x.Id == e.Id); all.Add(e);
        Refresh();
    }

    public static void Set(string id, bool on)
    {
        if (All.FirstOrDefault(x => x.Id == id) is not { } e || e.On == on) return;
        e.On = on; Write(e); Refresh(structural: false);
    }

    /// <summary>Noņem kodu; saglabātie dati paliek (uzstādot vēlreiz, tie ir atpakaļ)</summary>
    public static void Remove(string id)
    {
        Store.VaultDelete("", id);
        all?.RemoveAll(x => x.Id == id);
        Refresh();
    }

    static void Refresh(bool structural = true) { foreach (var w in App.Windows) w.ExtensionsChanged(structural); }

    // ---------- Dati ----------

    static string Get(string ext, JsonElement k)
    {
        var data = Store.VaultAll();
        IEnumerable<KeyValuePair<string, string>> pick = k.ValueKind switch
        {
            JsonValueKind.String => One(k.GetString()!),
            JsonValueKind.Array => k.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).SelectMany(x => One(x.GetString()!)),
            _ => data.Where(p => p.Key.E == ext).Select(p => KeyValuePair.Create(p.Key.K, p.Value)),
        };
        IEnumerable<KeyValuePair<string, string>> One(string key) { if (data.TryGetValue((ext, key), out var v)) yield return KeyValuePair.Create(key, v); }
        return "{" + string.Join(",", pick.DistinctBy(p => p.Key).Select(p => JsonSerializer.Serialize(p.Key) + ":" + p.Value)) + "}";
    }

    static void Put(string ext, JsonElement o)
    {
        var d = o.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetRawText());
        if (d.Any(p => p.Key.Length is 0 or > 500 || p.Key.Contains('\n') || p.Value.Length > MaxValue)) throw new InvalidDataException("size");
        Store.VaultPut(ext, d); // tikai pēc ieraksta diskā paplašinājums saņem «ok»
        Rev++;
    }

    // ---------- Sinhronizācija (atslēga: paplašinājums + "\n" + atslēga; vērtība kā JSON teksts, lai abās pusēs tā ir bez izmaiņām) ----------

    public static Dictionary<string, JsonObject> Snap() =>
        Store.VaultAll().Where(p => p.Key.E.Length > 0).ToDictionary(p => p.Key.E + "\n" + p.Key.K, p => new JsonObject { ["x"] = p.Value });

    public static void Apply(List<(string Key, JsonObject V)> items)
    {
        foreach (var g in items.Select(x => (P: x.Key.Split('\n', 2), X: (string?)x.V["x"])).Where(x => x.P.Length == 2 && x.P[0].Length > 0 && x.X != null && Valid(x.X)).GroupBy(x => x.P[0]))
            Store.VaultPut(g.Key, g.GroupBy(x => x.P[1]).ToDictionary(x => x.Key, x => x.Last().X!));
        Rev++;
        NotifyAll();
    }
    static bool Valid(string json) { try { using var _ = JsonDocument.Parse(json); return true; } catch { return false; } }

    // ---------- Darbība lapā ----------

    sealed class Live { public required CoreWebView2 Cw; public required string Ext; public int Ctx; }
    static readonly List<Live> live = new();
    static readonly Dictionary<BrowserTab, string> pendingAction = new();

    /// <summary>Tikai vienas adreses daļas – shēma un vietne; ceļš manifestā vienmēr ir /*</summary>
    static bool Match(string url, string pattern)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return false;
        var i = pattern.IndexOf("://"); if (i < 0) return false;
        var sch = pattern[..i]; var host = pattern[(i + 3)..].Split('/')[0].ToLowerInvariant();
        if (sch != "*" && sch != u.Scheme) return false;
        return host.StartsWith("*.") ? u.Host.EndsWith(host[1..], StringComparison.OrdinalIgnoreCase) || u.Host.Equals(host[2..], StringComparison.OrdinalIgnoreCase)
            : host.Length > 0 && u.Host.Equals(host, StringComparison.OrdinalIgnoreCase);
    }
    static bool Matches(Ext e, string url) => e.Scripts.Any(s => s.Matches.Any(m => Match(url, m)));

    public static void Hook(BrowserTab t, CoreWebView2 cw)
    {
        if (!t.Secret || t.Incognito) return;
        var gate = new SemaphoreSlim(1, 1);
        async void Go() { try { await AttachAsync(t, cw, gate); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); } } // lapa aizvērta vai jau cita
        cw.DOMContentLoaded += (_, _) => Go();
        cw.NavigationCompleted += (_, _) => Go(); // arī «atpakaļ» no pārlūka atmiņas, kad DOMContentLoaded nav
    }

    static async Task AttachAsync(BrowserTab t, CoreWebView2 cw, SemaphoreSlim gate)
    {
        var todo = new List<Live>();
        await gate.WaitAsync();
        try
        {
            var url = cw.Source;
            foreach (var e in All.Where(e => e.On && Matches(e, url)).ToList())
            {
                var tree = JsonNode.Parse(await cw.CallDevToolsProtocolMethodAsync("Page.getFrameTree", "{}"));
                var frame = (string?)tree?["frameTree"]?["frame"]?["id"];
                var w = JsonNode.Parse(await cw.CallDevToolsProtocolMethodAsync("Page.createIsolatedWorld", new JsonObject { ["frameId"] = frame, ["worldName"] = "bz." + e.Id }.ToJsonString()));
                var ctx = (int)w!["executionContextId"]!;
                if ((string?)await EvalAsync(cw, ctx, "typeof __bz") == "undefined")
                {
                    var use = e.Scripts.Where(s => s.Matches.Any(m => Match(url, m))).ToList();
                    foreach (var f in use.Where(s => s.Main).SelectMany(s => s.Js)) await cw.ExecuteScriptAsync(e.Files[f]);
                    var css = string.Concat(use.SelectMany(s => s.Css).Select(f => e.Files[f] + "\n"));
                    var js = string.Concat(use.Where(s => !s.Main).SelectMany(s => s.Js).Select(f => e.Files[f] + "\n;\n"));
                    await EvalAsync(cw, ctx, Shim.Replace("/*CSS*/''", JsonSerializer.Serialize(css)).Replace("/*CODE*/", js));
                }
                live.RemoveAll(x => x.Cw == cw && x.Ext == e.Id);
                var l = new Live { Cw = cw, Ext = e.Id, Ctx = ctx };
                live.Add(l); todo.Add(l);
                if (pendingAction.Remove(t, out var act) && act == e.Id) Post(cw, e);
            }
        }
        finally { gate.Release(); }
        foreach (var l in todo) _ = PumpAsync(l);
    }

    /// <summary>Gaida paplašinājuma pieprasījumus, līdz lapa aizveras vai to pārņem jauns cikls</summary>
    static async Task PumpAsync(Live l)
    {
        try
        {
            while (live.Contains(l))
            {
                var batch = (string?)await EvalAsync(l.Cw, l.Ctx, "__bz.next()", wait: true);
                if (batch == null) break;
                using var doc = JsonDocument.Parse(batch);
                foreach (var r in doc.RootElement.EnumerateArray())
                {
                    var i = r.GetProperty("i").GetInt32(); string res; var changed = false;
                    try
                    {
                        if (!IsOn(l.Ext)) throw new InvalidOperationException("off");
                        var op = r.GetProperty("op").GetString();
                        if (op == "get") { var k = r.GetProperty("k").Clone(); res = "{\"i\":" + i + ",\"ok\":1,\"v\":" + await Task.Run(() => Get(l.Ext, k)) + "}"; }
                        else if (op == "set") { var o = r.GetProperty("o").Clone(); await Task.Run(() => Put(l.Ext, o)); changed = true; res = "{\"i\":" + i + ",\"ok\":1}"; }
                        else throw new InvalidOperationException("op");
                    }
                    catch (Exception ex) { App.Log(ex); res = "{\"i\":" + i + ",\"ok\":0,\"e\":\"store\"}"; }
                    await EvalAsync(l.Cw, l.Ctx, "__bz.got(" + res + ")");
                    if (changed) { NotifyAll(l.Ext); Sync.TouchSoon(); }
                }
            }
        }
        catch { } // lapa pārlādēta vai aizvērta
        live.Remove(l);
    }

    static void NotifyAll(string? ext = null)
    {
        foreach (var l in live.Where(x => ext == null || x.Ext == ext).ToList()) _ = Tell(l);
        static async Task Tell(Live l) { try { await EvalAsync(l.Cw, l.Ctx, "__bz.got({ev:'changed'})"); } catch { } }
    }

    static async Task<JsonNode?> EvalAsync(CoreWebView2 cw, int ctx, string js, bool wait = false)
    {
        var r = JsonNode.Parse(await cw.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
            new JsonObject { ["contextId"] = ctx, ["expression"] = js, ["returnByValue"] = true, ["awaitPromise"] = wait }.ToJsonString()));
        if (r?["exceptionDetails"] is { } x) throw new InvalidOperationException((string?)x["exception"]?["description"] ?? "js");
        return r?["result"]?["value"];
    }

    static void Post(CoreWebView2 cw, Ext e) => _ = cw.ExecuteScriptAsync("window.postMessage({bzExtAction:" + JsonSerializer.Serialize(e.Action) + "},'*')");

    /// <summary>Paplašinājuma poga: darbojas atvērtajā lapā; ja tā nav paplašinājuma vietne – atver to jaunā cilnē</summary>
    public static void Run(MainWindow w, Ext e)
    {
        if (w.Current is { Secret: true } t && t.Web.CoreWebView2 is { } cw && Matches(e, cw.Source)) { Post(cw, e); return; }
        if (!w.SecretMode || !Matches(e, e.Home)) return;
        pendingAction[w.OpenTab(e.Home)] = e.Id;
    }

    /// <summary>chrome.storage.local un onChanged izolētajā pasaulē; __bz lapai nav redzams</summary>
    const string Shim = """
(function(){
if(globalThis.__bz)return;
var q=[],wake=null,pend={},n=0,subs=[],rt={};
globalThis.__bz={
 next:function(){return new Promise(function(r){if(wake){wake('[]');wake=null}if(q.length)r(JSON.stringify(q.splice(0)));else wake=r})},
 got:function(m){if(m.ev==='changed'){subs.forEach(function(f){f()});return}var f=pend[m.i];if(f){delete pend[m.i];f(m)}}
};
function ask(o){return new Promise(function(r){o.i=++n;pend[o.i]=r;q.push(o);if(wake){wake(JSON.stringify(q.splice(0)));wake=null}})}
function back(m,cb,a){if(!m.ok)rt.lastError={message:m.e||'store'};try{cb.apply(null,a)}finally{delete rt.lastError}}
var chrome={runtime:rt,storage:{local:{
 get:function(k,cb){ask({op:'get',k:k===undefined?null:k}).then(function(m){back(m,cb,[m.v||{}])})},
 set:function(o,cb){ask({op:'set',o:o}).then(function(m){back(m,cb||function(){},[])})}
},onChanged:{addListener:function(f){subs.push(f)}}}};
var css=/*CSS*/'';
if(css)try{var s=new CSSStyleSheet();s.replaceSync(css);document.adoptedStyleSheets=[...document.adoptedStyleSheets,s]}catch(e){}
try{
/*CODE*/
}catch(e){console.error(e)}
})();
""";
}

public partial class MainWindow
{
    /// <summary>Pogas aiz piespraustajiem paplašinājumiem</summary>
    void AddVaultButtons()
    {
        if (!secret) return;
        foreach (var e in VaultExt.All.Where(x => x.On && x.Action.Length > 0))
        {
            var b = new Button { ToolTip = e.Name, Content = e.Glyph.Length == 1 ? e.Glyph : "\uEA86" };
            b.SetResourceReference(StyleProperty, "NavBtn");
            System.Windows.Automation.AutomationProperties.SetName(b, e.Name);
            b.Click += (_, _) => VaultExt.Run(this, e);
            PinnedExtsBar.Children.Add(b);
        }
    }
}
