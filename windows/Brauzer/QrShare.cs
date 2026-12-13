using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;

namespace Brauzer;

/// <summary>
/// Saites kopīgošana ar QR kodu: telefons (Brauzer → «Skenēt QR» vai jebkura kamera) atver to pašu lapu.
/// Saitei var pievienot vietu lapā – teksta fragmentu (#:~:text=…, tīmekļa standarts): iezīmēto tekstu vai
/// to, kas pašlaik redzams ekrāna augšā. Chrome/Edge/Brauzer lapu atver un aizritina līdz tai vietai un to izceļ.
/// </summary>
public partial class MainWindow
{
    const string SnippetJs = @"(function(){
function enc(s){return encodeURIComponent(s).replace(/-/g,'%2D').replace(/,/g,'%2C').replace(/&/g,'%26');}
function words(s){return s.replace(/\s+/g,' ').trim().split(' ').filter(Boolean);}
var sel=(getSelection()+'').trim();
if(sel){var w=words(sel);if(w.length<=8)return {f:'text='+enc(w.join(' ')),sel:1};return {f:'text='+enc(w.slice(0,4).join(' '))+','+enc(w.slice(-4).join(' ')),sel:1};}
if(scrollY<150||!document.body)return {f:''};
var xs=[.5,.4,.6,.3,.7];
for(var y=.1;y<.7;y+=.04)for(var k=0;k<xs.length;k++){
 var el=document.elementFromPoint(innerWidth*xs[k],innerHeight*y);
 while(el&&el!==document.body&&!/^(P|LI|H[1-6]|TD|TH|BLOCKQUOTE|DD|DT|FIGCAPTION|PRE)$/.test(el.tagName))el=el.parentElement;
 if(!el||el===document.body)continue;
 var cs=getComputedStyle(el);if(cs.position=='fixed'||cs.position=='sticky')continue;
 var w=words((el.innerText||'').split('\n')[0]);if(w.length>=4)return {f:'text='+enc(w.slice(0,6).join(' '))};}
return {f:''};
})()";

    /// <summary>Atver QR koda logu pašreizējai lapai</summary>
    internal async void ShareQr(BrowserTab? t)
    {
        if (t?.Web.CoreWebView2 == null || t.IsInternal || IsBlank(t.Url)) return;
        var baseUrl = t.Url;
        var hash = baseUrl.IndexOf(":~:", StringComparison.Ordinal);
        if (hash >= 0) baseUrl = baseUrl[..hash].TrimEnd('#');
        string frag = ""; var fromSel = false;
        try
        {
            using var doc = JsonDocument.Parse(await t.Web.CoreWebView2.ExecuteScriptAsync(SnippetJs));
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                frag = doc.RootElement.TryGetProperty("f", out var f) ? f.GetString() ?? "" : "";
                fromSel = doc.RootElement.TryGetProperty("sel", out _);
            }
        }
        catch { }
        string Url(bool place) => place && frag.Length > 0 ? baseUrl + (baseUrl.Contains('#') ? ":~:" : "#:~:") + frag : baseUrl;

        var body = new StackPanel();
        var img = new Image { Width = 260, Height = 260, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        var qrBox = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(8), Padding = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Center, Child = img };
        body.Children.Add(qrBox);
        var urlText = UI.Text("", 12, "Dim", wrap: true, margin: new Thickness(0, 10, 0, 0));
        urlText.MaxHeight = 52; urlText.TextTrimming = TextTrimming.CharacterEllipsis;
        var place = frag.Length > 0;
        void Render()
        {
            var u = Url(place);
            img.Source = Qr(u);
            urlText.Text = u;
        }
        if (frag.Length > 0)
        {
            var sw = UI.Switch(true, v => { place = v; Render(); });
            body.Children.Add(OptionRow(sw, fromSel ? L.T("Ar iezīmēto tekstu") : L.T("Ar vietu lapā"),
                fromSel ? L.T("Telefonā lapa aizritinās līdz iezīmētajam tekstam un to izcels") : L.T("Telefonā lapa atvērsies tajā pašā vietā, kur esi tagad")));
        }
        body.Children.Add(urlText);
        body.Children.Add(UI.Text(L.T("Noskenē ar Brauzer telefonā (izvēlne → «Skenēt QR») vai ar kameru."), 12, "Dim", wrap: true, margin: new Thickness(0, 8, 0, 0)));
        Render();
        if (Dialog(L.T("Kopīgot ar QR kodu"), body, L.T("Kopēt saiti"), L.T("Aizvērt")))
            try { Clipboard.SetText(Url(place)); Toast(L.T("Saite nokopēta")); } catch { }
    }

    internal static BitmapSource Qr(string text, bool quiet = false)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, quiet ? QRCodeGenerator.ECCLevel.L : QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8, new byte[] { 0, 0, 0, 255 }, new byte[] { 255, 255, 255, 255 }, drawQuietZones: quiet);
        var bi = new BitmapImage();
        bi.BeginInit(); bi.StreamSource = new System.IO.MemoryStream(png); bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit();
        bi.Freeze();
        return bi;
    }
}
