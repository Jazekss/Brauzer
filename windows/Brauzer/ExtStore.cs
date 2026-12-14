using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>
/// Brauzer paplašinājumu veikals (jkdizains.lv/apps/brauzer/extensions).
/// Tikai šai vietnei pārlūks paziņo par sevi (window.brauzer) – citas vietnes pēc tā pārlūku neatpazīst.
/// Lapa var tikai palūgt uzstādīt paplašinājumu: pārlūks vienmēr jautā lietotājam, lejupielādē tikai no
/// jkdizains.lv vai github.com/Jazekss un pārbauda SHA-256.
/// </summary>
public static class ExtStore
{
    public const string Url = "https://jkdizains.lv/apps/brauzer/extensions";
    public const string Prefix = "store:";

    // izstrādei: lokālā mājaslapa (XAMPP)
#if DEBUG
    const string DevHosts = "||h==='localhost'";
#else
    const string DevHosts = "";
#endif

    static bool TrustedHost(string host) => host is "jkdizains.lv" or "www.jkdizains.lv"
#if DEBUG
        || host == "localhost"
#endif
        ;

    static bool TrustedPage(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var u) && TrustedHost(u.Host) && (u.Scheme == "https" || u.Host == "localhost");

    /// <summary>Lejupielāde tikai no savas vietnes vai savām GitHub laidienu saitēm</summary>
    static bool TrustedDownload(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" &&
        (TrustedHost(u.Host) || (u.Host == "github.com" && u.AbsolutePath.StartsWith("/Jazekss/", StringComparison.OrdinalIgnoreCase)))
#if DEBUG
        || (Uri.TryCreate(url, UriKind.Absolute, out var d) && d.Host == "localhost")
#endif
        ;

    /// <summary>Lapas skripts: window.brauzer = { version, platform, installed(), install(ext) } un notikums "brauzer-ready"</summary>
    public static string Script =>
        "(function(){if(window.top!==window)return;var h=location.hostname;if(!(h==='jkdizains.lv'||h==='www.jkdizains.lv'" + DevHosts + "))return;" +
        "var cb={},n=0;function ask(o){return new Promise(function(res){var id=++n;cb[id]=res;o.cb=id;try{window.chrome.webview.postMessage(JSON.stringify(o))}catch(e){res({ok:false,error:String(e)})}})}" +
        "window.brauzer={name:'Brauzer',version:" + JsonSerializer.Serialize(Updates.Current) + ",platform:'windows'," +
        "installed:function(){return ask({t:'extlist'})}," +
        "install:function(x){return ask({t:'extinstall',id:x.id,name:x.name,url:x.url,sha256:x.sha256,version:x.version||''})}," +
        "_done:function(id,r){if(cb[id]){cb[id](r);delete cb[id]}}};" +
        "var f=function(){document.documentElement.setAttribute('data-brauzer','windows');dispatchEvent(new Event('brauzer-ready'))};" +
        "if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',f);else f()})();";

    /// <summary>Uzstādītie veikala paplašinājumi: id → versija (UrlGuard arī, jo tas ir veikalā)</summary>
    static JsonObject Installed()
    {
        var o = new JsonObject();
        foreach (var (k, e) in App.S.Exts.Where(x => x.Value.Path.Length > 0))
            if (k.StartsWith(Prefix)) o[k[Prefix.Length..]] = e.Version;
            else if (k == UrlGuard.Id) o["urlguard"] = e.Version;
        return o;
    }

    public static async void OnMessage(MainWindow w, BrowserTab t, string source, JsonElement r, string kind)
    {
        if (!TrustedPage(source)) return;
        var cb = r.TryGetProperty("cb", out var c) && c.TryGetInt32(out var ci) ? ci : 0;
        JsonObject res;
        try { res = kind == "extlist" ? new JsonObject { ["ok"] = true, ["installed"] = Installed() } : await InstallAsync(w, r); }
        catch (Exception ex) { App.Log(ex); res = new JsonObject { ["ok"] = false, ["error"] = ex.Message }; }
        try { if (t.Web.CoreWebView2 is { } cw) await cw.ExecuteScriptAsync($"window.brauzer&&window.brauzer._done({cb},{res.ToJsonString()})"); } catch { }
    }

    static string Str(JsonElement r, string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    static async Task<JsonObject> InstallAsync(MainWindow w, JsonElement r)
    {
        string id = Str(r, "id"), name = Str(r, "name"), url = Str(r, "url"), sha = Str(r, "sha256").ToLowerInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"^[a-z0-9][a-z0-9-]{1,40}$") || name.Length is 0 or > 80 || !TrustedDownload(url) || sha.Length != 64)
            return Fail(L.T("Nederīgs paplašinājums"));
        if (id == "urlguard")
        {
            // URLguard Brauzer ir iebūvēts (atjaunojas pats no GitHub) – vajag tikai atgriezt, ja tas tika noņemts
            if (App.S.Exts.TryGetValue(UrlGuard.Id, out var ug) && ug.Path.Length > 0) return new JsonObject { ["ok"] = true, ["builtin"] = true, ["installed"] = Installed() };
            if (!await ExtFile.AskAsync(w, new ExtFile.Info(name, "", L.T("Brīdina par krāpnieku saitēm un viltotām pieteikšanās lapām.")), "jkdizains.lv", true, false))
                return new JsonObject { ["ok"] = false, ["cancelled"] = true };
            App.S.UrlguardRemoved = false; App.S.Save();
            UrlGuard.EnsureLocal();
            await UrlGuard.UpdateAsync();
            foreach (var x in App.Windows) x.ExtensionsChanged();
            return new JsonObject { ["ok"] = true, ["installed"] = Installed() };
        }
        var key = Prefix + id;
        var update = App.S.Exts.ContainsKey(key);
        // vispirms lejupielādē un pārbauda (pagaidu mapē), lai apstiprinājumā rādītu īsto ikonu, versiju un aprakstu
        var tmp = Path.Combine(Path.GetTempPath(), "Brauzer-ext", id + ".zip");
        Directory.CreateDirectory(Path.GetDirectoryName(tmp)!);
        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) })
        {
            var data = await http.GetByteArrayAsync(url);
            if (Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant() != sha) return Fail(L.T("Faila kontrolsumma nesakrīt – paplašinājums netika uzstādīts"));
            await File.WriteAllBytesAsync(tmp, data);
        }
        string? err;
        try
        {
            var info = ExtFile.Probe(tmp);
            if (info == null) return Fail(L.T("Tas nav paplašinājums: nav atrasts manifest.json"));
            if (!await ExtFile.AskAsync(w, info, "jkdizains.lv", true, update)) return new JsonObject { ["ok"] = false, ["cancelled"] = true };
            name = info.Name;
            err = await Extensions.InstallAsync(tmp, key);
        }
        finally { try { File.Delete(tmp); } catch { } }
        if (err != null) return Fail(err);
        // veikala rīki darbojas ar pogas klikšķi – jaunam uzreiz poga rīkjoslā (atspraust var paplašinājumu izvēlnē)
        if (!update && !App.S.PinnedExts.Contains(key)) { App.S.PinnedExts.Add(key); App.S.Save(); foreach (var x in App.Windows) x.ExtensionsChanged(); }
        w.Toast(update ? L.T("Atjaunināts: {0}", name) : L.T("Uzstādīts: {0}", name));
        return new JsonObject { ["ok"] = true, ["installed"] = Installed() };
    }

    static JsonObject Fail(string msg) => new() { ["ok"] = false, ["error"] = msg };
}
