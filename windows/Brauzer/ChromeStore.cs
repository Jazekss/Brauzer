using System.IO;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>
/// Chrome Web Store: veikala poga «Add to Chrome» WebView2 nestrādā (tā izmanto Chrome iekšējo API) – Brauzer to pārtver
/// un pievieno savu pogu «Pievienot Brauzer». Paplašinājuma .crx tiek lejupielādēts no Google atjauninājumu servera
/// un uzstādīts ar parasto apstiprinājumu.
/// </summary>
public static class ChromeStore
{
    public const string Host = "chromewebstore.google.com";

    public static string Script(string label) => @"(function(){if(location.hostname!=='" + Host + @"'||window.top!==window||window.__bzCws)return;window.__bzCws=1;
var L=" + JsonSerializer.Serialize(label) + @";
function id(){var m=/\/detail\/(?:[^\/]+\/)?([a-p]{32})(?:[\/?#]|$)/.exec(location.pathname);return m&&m[1]}
function go(){var i=id();if(i)try{window.chrome.webview.postMessage(JSON.stringify({t:'cws',id:i}))}catch(e){}}
// veikala paša poga («Add to Chrome» / «Pievienot pārlūkam Chrome» …) – pārtver
addEventListener('click',function(e){var b=e.target&&e.target.closest&&e.target.closest('button,[role=button]');if(!b||!id())return;
  var t=(b.innerText||b.getAttribute('aria-label')||'').trim();if(t.length>60||!/chrome/i.test(t)||/remove|noņemt|удал|видал|entfern/i.test(t))return;
  e.preventDefault();e.stopImmediatePropagation();go()},true);
var btn;function upd(){var on=!!id();if(on&&!btn){btn=document.createElement('button');btn.textContent='+ '+L;
  btn.style.cssText='all:initial;position:fixed;right:20px;bottom:20px;z-index:2147483647;font:600 14px ""Segoe UI"",system-ui,sans-serif;color:#fff;background:#1a8cff;border-radius:22px;padding:11px 18px;cursor:pointer;box-shadow:0 6px 20px rgba(0,0,0,.35)';
  btn.onclick=go;(document.body||document.documentElement).appendChild(btn)}
  if(btn)btn.style.display=on?'':'none'}
setInterval(upd,700);document.addEventListener('DOMContentLoaded',upd);})();";

    static readonly HttpClient Http = new(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromMinutes(2) };

    public static async Task InstallAsync(MainWindow w, CoreWebView2 cw, string id)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-p]{32}$")) return;
        w.Toast(L.T("Lejupielādē paplašinājumu…"));
        try
        {
            var ver = cw.Environment.BrowserVersionString.Split(' ')[0];
            var url = "https://clients2.google.com/service/update2/crx?response=redirect&prodversion=" + Uri.EscapeDataString(ver) +
                      "&acceptformat=crx2,crx3&x=id%3D" + id + "%26installsource%3Dondemand%26uc";
            var bytes = await Http.GetByteArrayAsync(url);
            if (bytes.Length < 16) throw new InvalidDataException();
            var dir = Path.Combine(Path.GetTempPath(), "Brauzer-cws");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, id + ".crx");
            await File.WriteAllBytesAsync(path, bytes);
            await ExtFile.OfferAsync(w, path, "https://" + Host + "/detail/" + id);
        }
        catch (Exception ex) { App.Log(ex); w.Toast(L.T("Lejupielāde neizdevās")); }
    }
}
