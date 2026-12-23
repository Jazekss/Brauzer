using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>
/// Attēlu pārveidošana ar jau esošo WebView2 dzinēju (JPG, PNG, WebP, AVIF, GIF, BMP, SVG, ICO; HEIC/TIFF – ar Windows kodekiem). Nekas nav jālejupielādē.
/// Neredzama, no pārlūka profila nošķirta (InPrivate) lapa bez tīkla: dzīvo tikai, kamēr atvērts pārveidotāja logs.
/// </summary>
public sealed class ImageEngine : IDisposable
{
    const string Host = "https://convert.brauzer.invalid/";
    CoreWebView2Controller? ctl;
    CoreWebView2Environment env = null!;
    readonly ConcurrentDictionary<int, (byte[] In, string Mime)> input = new();
    readonly ConcurrentDictionary<int, byte[]> output = new();
    readonly ConcurrentDictionary<int, TaskCompletionSource<(int W, int H)>> wait = new();
    int next;

    const string Page = """
<!doctype html><meta charset=utf-8><script>
const wv = chrome.webview;
wv.addEventListener('message', async ev => {
  const o = ev.data;
  try {
    const src = await (await fetch('/in/' + o.id)).blob();
    const url = URL.createObjectURL(src), im = new Image();
    // onload, nevis decode(): bez redzama loga decode() gāž lapas procesu
    await new Promise((ok, no) => { im.onload = ok; im.onerror = () => no('decode'); im.src = url; });
    let w = im.naturalWidth, h = im.naturalHeight;
    if (!w || !h) { w = h = 1024; }
    const svg = src.type === 'image/svg+xml';
    let cw, ch, dx = 0, dy = 0, dw, dh;
    if (o.square) {
      const k = o.square / Math.max(w, h);
      dw = Math.max(1, Math.round(w * k)); dh = Math.max(1, Math.round(h * k));
      cw = ch = o.square; dx = Math.floor((cw - dw) / 2); dy = Math.floor((ch - dh) / 2);
    } else {
      const m = Math.max(w, h), k = o.max && (m > o.max || svg) ? o.max / m : 1;
      cw = dw = Math.max(1, Math.round(w * k)); ch = dh = Math.max(1, Math.round(h * k));
    }
    const c = document.createElement('canvas'); c.width = cw; c.height = ch;
    const g = c.getContext('2d');
    if (!g) throw 'big';
    g.imageSmoothingQuality = 'high';
    if (o.type === 'image/jpeg') { g.fillStyle = '#fff'; g.fillRect(0, 0, cw, ch); }
    g.drawImage(im, dx, dy, dw, dh);
    URL.revokeObjectURL(url);
    const b = await new Promise(r => c.toBlob(r, o.type, o.q));
    c.width = c.height = 0;
    if (!b) throw 'big';
    if (b.type !== o.type) throw 'type ' + b.type;
    const r = await fetch('/out/' + o.id, { method: 'POST', body: await b.arrayBuffer() });
    if (!r.ok) throw 'out';
    wv.postMessage({ id: o.id, w: cw, h: ch });
  } catch (e) { wv.postMessage({ id: o.id, err: String(e) }); }
});
wv.postMessage({ id: 0, w: 0, h: 0 });
</script>
""";

    async Task StartAsync()
    {
        if (ctl != null) return;
        env = await App.EnvAsync();
        var opt = env.CreateCoreWebView2ControllerOptions();
        opt.IsInPrivateModeEnabled = true;
        opt.ProfileName = "convert";
        var c = await env.CreateCoreWebView2ControllerAsync(new IntPtr(-3), opt); // HWND_MESSAGE – bez loga
        c.IsVisible = false;
        var v = c.CoreWebView2;
        v.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        v.WebResourceRequested += (_, e) => e.Response = Answer(e.Request);
        v.WebMessageReceived += (_, e) =>
        {
            using var d = JsonDocument.Parse(e.WebMessageAsJson);
            var r = d.RootElement;
            if (!wait.TryRemove(r.GetProperty("id").GetInt32(), out var t)) return;
            if (r.TryGetProperty("err", out var er)) t.TrySetException(new InvalidOperationException(er.GetString()));
            else t.TrySetResult((r.GetProperty("w").GetInt32(), r.GetProperty("h").GetInt32()));
        };
        v.ProcessFailed += (_, e) => { if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)) return; foreach (var k in wait.Keys) if (wait.TryRemove(k, out var t)) t.TrySetException(new InvalidOperationException("crash " + e.ProcessFailedKind + " " + e.Reason)); Dispose(); };
        var ready = wait[0] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ctl = c;
        v.Navigate(Host);
        try { await ready.Task.WaitAsync(TimeSpan.FromSeconds(20)); }
        catch { Dispose(); throw; }
    }

    CoreWebView2WebResourceResponse Answer(CoreWebView2WebResourceRequest q)
    {
        CoreWebView2WebResourceResponse R(Stream? s, int code, string type) => env.CreateWebResourceResponse(s, code, code == 200 ? "OK" : "No", "Content-Type: " + type + "\r\nCache-Control: no-store");
        var p = q.Uri.StartsWith(Host) ? q.Uri[Host.Length..] : "x";
        if (p.Length == 0) return R(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Page)), 200, "text/html; charset=utf-8");
        var a = p.Split('/');
        if (a.Length == 2 && int.TryParse(a[1], out var id))
        {
            if (a[0] == "in" && input.TryRemove(id, out var f)) return R(new MemoryStream(f.In), 200, f.Mime);
            if (a[0] == "out" && q.Content is { } body)
            {
                var ms = new MemoryStream(); body.CopyTo(ms);
                output[id] = ms.ToArray();
                return R(null, 200, "text/plain");
            }
        }
        return R(null, 404, "text/plain"); // tīkla nav: viss pārējais atteikts
    }

    /// <param name="max">Lielākā mala (0 – sākotnējais izmērs); mazākus attēlus nepalielina</param>
    /// <param name="square">Kvadrāts ar caurspīdīgām malām (ikonām)</param>
    public async Task<(byte[] Data, int W, int H)> RunAsync(byte[] data, string mime, string outMime, double quality, int max = 0, int square = 0)
    {
        await StartAsync();
        var id = ++next;
        input[id] = (data, mime);
        var t = wait[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ctl!.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, type = outMime, q = quality, max, square }));
        try
        {
            var (w, h) = await t.Task.WaitAsync(TimeSpan.FromSeconds(120));
            return output.TryRemove(id, out var o) && o.Length > 0 ? (o, w, h) : throw new InvalidOperationException("out");
        }
        finally { input.TryRemove(id, out _); output.TryRemove(id, out _); wait.TryRemove(id, out _); }
    }

    public void Dispose() { try { ctl?.Close(); } catch { } ctl = null; }
}

public static class ImageConvert
{
    static readonly Dictionary<string, string> Mimes = new()
    {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".jfif"] = "image/jpeg", [".png"] = "image/png", [".webp"] = "image/webp", [".avif"] = "image/avif",
        [".gif"] = "image/gif", [".bmp"] = "image/bmp", [".svg"] = "image/svg+xml", [".ico"] = "image/x-icon", [".heic"] = "", [".heif"] = "", [".tif"] = "", [".tiff"] = "",
    };
    static readonly (string Name, string Ext, string Mime)[] Outs = { ("JPG", ".jpg", "image/jpeg"), ("PNG", ".png", "image/png"), ("WebP", ".webp", "image/webp"), ("ICO", ".ico", "image/png"),
        ("GIF", ".gif", "image/png"), ("BMP", ".bmp", "image/png"), ("TIFF", ".tiff", "image/png"), ("PDF", ".pdf", "image/jpeg") };
    static readonly int[] Sides = { 0, 3840, 2560, 1920, 1280, 800, 400 };
    const long MaxFile = 300L << 20;

    public static bool Can(string path) => Mimes.ContainsKey(Path.GetExtension(path).ToLowerInvariant());

    public static IEnumerable<string> Exts => Mimes.Keys;

    static string[]? PickFiles(Window w)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = L.T("Konvertēt attēlus"), Filter = L.T("Attēli") + "|" + string.Join(";", Mimes.Keys.Select(k => "*" + k)) };
        return d.ShowDialog(w) == true ? d.FileNames : null;
    }

    /// <summary>Pārveido vienu failu; jauno liek blakus oriģinālam (esošus failus neaizstāj). Atgriež jaunā faila ceļu.</summary>
    public static async Task<(string Path, int W, int H)> FileAsync(ImageEngine eng, string path, int format, double quality, int max, string? outDir = null)
    {
        if (new FileInfo(path).Length > MaxFile) throw new InvalidOperationException("big");
        var data = await File.ReadAllBytesAsync(path);
        var mime = Mimes[Path.GetExtension(path).ToLowerInvariant()];
        if (mime.Length == 0) { data = await Task.Run(() => Wic(data)); mime = "image/png"; }
        var (_, ext, outMime) = Outs[format];
        byte[] res; int w, h;
        if (ext == ".ico")
        {
            var imgs = new List<(int, byte[])>();
            foreach (var s in new[] { 16, 32, 48, 256 }) imgs.Add((s, (await eng.RunAsync(data, mime, outMime, 1, 0, s)).Data));
            res = Ico(imgs); w = h = 256;
        }
        else (res, w, h) = await eng.RunAsync(data, mime, outMime, quality, max);
        if (ext is ".gif" or ".bmp" or ".tiff") { var png = res; res = await Task.Run(() => Enc(png, ext)); }
        else if (ext == ".pdf") res = Pdf(res, w, h);
        var dir = outDir ?? Path.GetDirectoryName(path)!; Directory.CreateDirectory(dir); var name = Path.GetFileNameWithoutExtension(path);
        for (var i = 1; ; i++)
        {
            var dst = Path.Combine(dir, i == 1 ? name + ext : $"{name} ({i}){ext}");
            try
            {
                using var fs = new FileStream(dst, FileMode.CreateNew, FileAccess.Write);
                await fs.WriteAsync(res);
                return (dst, w, h);
            }
            catch (IOException) when (File.Exists(dst) && i < 1000) { }
        }
    }

    /// <summary>HEIC / TIFF: Windows kodeki → PNG</summary>
    static byte[] Wic(byte[] d)
    {
        try
        {
            var f = BitmapDecoder.Create(new MemoryStream(d), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create((BitmapSource)f));
            var ms = new MemoryStream(); e.Save(ms); return ms.ToArray();
        }
        catch { throw new InvalidOperationException("codec"); }
    }

    static byte[] Enc(byte[] png, string ext)
    {
        BitmapSource f = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        if (ext == ".bmp") // BMP caurspīdīgumu nerāda – balts fons
        {
            var px = new byte[f.PixelWidth * 4 * f.PixelHeight];
            new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0).CopyPixels(px, f.PixelWidth * 4, 0);
            for (var i = 0; i < px.Length; i += 4) { int a = px[i + 3]; for (var c = 0; c < 3; c++) px[i + c] = (byte)((px[i + c] * a + 255 * (255 - a)) / 255); }
            f = BitmapSource.Create(f.PixelWidth, f.PixelHeight, 96, 96, PixelFormats.Bgr32, null, px, f.PixelWidth * 4);
        }
        BitmapEncoder e = ext == ".gif" ? new GifBitmapEncoder() : ext == ".bmp" ? new BmpBitmapEncoder() : new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw };
        e.Frames.Add(BitmapFrame.Create(f));
        var ms = new MemoryStream(); e.Save(ms); return ms.ToArray();
    }

    /// <summary>Vienas lapas PDF ar JPEG attēlu (garākā mala ne vairāk kā A4 augstums)</summary>
    static byte[] Pdf(byte[] jpg, int w, int h)
    {
        var k = Math.Min(0.75, 842.0 / Math.Max(w, h));
        string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var ms = new MemoryStream(); var at = new List<long>();
        void T(string s) => ms.Write(System.Text.Encoding.ASCII.GetBytes(s));
        void Obj(string s) { at.Add(ms.Position); T($"{at.Count} 0 obj\n{s}"); }
        var draw = $"q {N(w * k)} 0 0 {N(h * k)} 0 0 cm /I Do Q";
        T("%PDF-1.4\n");
        Obj("<</Type/Catalog/Pages 2 0 R>>\nendobj\n");
        Obj("<</Type/Pages/Kids[3 0 R]/Count 1>>\nendobj\n");
        Obj($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 {N(w * k)} {N(h * k)}]/Resources<</XObject<</I 4 0 R>>>>/Contents 5 0 R>>\nendobj\n");
        Obj($"<</Type/XObject/Subtype/Image/Width {w}/Height {h}/ColorSpace/DeviceRGB/BitsPerComponent 8/Filter/DCTDecode/Length {jpg.Length}>>\nstream\n"); ms.Write(jpg); T("\nendstream\nendobj\n");
        Obj($"<</Length {draw.Length}>>\nstream\n{draw}\nendstream\nendobj\n");
        var x = ms.Position;
        T("xref\n0 6\n0000000000 65535 f \n"); foreach (var a in at) T($"{a:0000000000} 00000 n \n");
        T($"trailer\n<</Size 6/Root 1 0 R>>\nstartxref\n{x}\n%%EOF");
        return ms.ToArray();
    }

    /// <summary>«WEBP · 1200×800 · 340 KB»</summary>
    static string Describe(string f)
    {
        var dim = "";
        try { using var s = File.OpenRead(f); var fr = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0]; dim = $"{fr.PixelWidth}×{fr.PixelHeight} · "; } catch { }
        return Path.GetExtension(f).TrimStart('.').ToUpperInvariant() + " · " + dim + Fmt.Size(new FileInfo(f).Length);
    }

    static byte[] Ico(List<(int Size, byte[] Png)> l)
    {
        var ms = new MemoryStream(); var b = new BinaryWriter(ms);
        b.Write((short)0); b.Write((short)1); b.Write((short)l.Count);
        var at = 6 + 16 * l.Count;
        foreach (var (s, p) in l)
        {
            b.Write((byte)(s == 256 ? 0 : s)); b.Write((byte)(s == 256 ? 0 : s)); b.Write((short)0); b.Write((short)1); b.Write((short)32); b.Write(p.Length); b.Write(at);
            at += p.Length;
        }
        foreach (var (_, p) in l) b.Write(p);
        return ms.ToArray();
    }

    static string Error(Exception e) => e switch
    {
        InvalidOperationException { Message: "decode" } => L.T("Attēlu nevar nolasīt"),
        InvalidOperationException { Message: "big" } => L.T("Attēls ir par lielu"),
        InvalidOperationException { Message: "codec" } => L.T("Windows nav kodeka šim formātam"),
        InvalidOperationException or TimeoutException => L.T("Neizdevās"),
        _ => e.Message,
    };

    /// <param name="temp">Attēls no lapas: pagaidu mape (izdzēš pēc aizvēršanas), rezultāts – lejupielāžu mapē</param>
    public static void Open(MainWindow owner, IEnumerable<string> start, string? temp = null, Action<string>? done = null)
    {
        var (w, body) = FileTools.Card(owner, L.T("Konvertēt attēlus"), 600);
        var files = new List<string>();
        var status = new Dictionary<string, TextBlock>();
        int format = 0, side = 0; double quality = 85; var busy = false; string? last = null;
        ImageEngine? eng = null;

        var list = new StackPanel();
        body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 8) });
        var help = new ContentControl { Visibility = Visibility.Collapsed, Focusable = false }; body.Children.Add(help);
        var go = UI.Button(L.T("Konvertēt"), () => { }, "AccentBtn");
        var show = UI.Button(L.T("Rādīt mapē"), () => { if (last != null) try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + last + "\""); } catch { } });
        var copy = UI.Button(L.T("Kopēt failu"), () => { if (last != null) try { Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { last }); owner.Toast(L.T("Nokopēts")); } catch { } });
        show.Visibility = copy.Visibility = Visibility.Collapsed;
        var first = start.ToList();
        // no lapas parasti nāk WebP/AVIF – tiem piedāvā JPG, JPG failiem – WebP
        if (first.Count > 0 && first.All(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".jfif")) format = 2;
        void Clean() { if (temp != null) try { Directory.Delete(temp, true); } catch { } }

        void Add(IEnumerable<string> fs)
        {
            if (busy) return;
            foreach (var f in fs.Where(f => File.Exists(f) && Can(f) && !files.Contains(f, StringComparer.OrdinalIgnoreCase)))
            {
                files.Add(f);
                var row = new DockPanel { Margin = new Thickness(0, 2, 6, 2) };
                var del = UI.IconButton("\uE711", () => { if (busy) return; files.Remove(f); list.Children.Remove(row); go.IsEnabled = files.Count > 0; }, L.T("Noņemt no saraksta"), 10);
                DockPanel.SetDock(del, Dock.Right); row.Children.Add(del);
                var st = UI.Text(Describe(f), 12, "Dim"); st.VerticalAlignment = VerticalAlignment.Center; st.Margin = new Thickness(10, 0, 4, 0);
                DockPanel.SetDock(st, Dock.Right); row.Children.Add(st); status[f] = st;
                var n = UI.Text(Path.GetFileName(f), 12.5, "Text"); n.TextTrimming = TextTrimming.CharacterEllipsis; n.VerticalAlignment = VerticalAlignment.Center; n.ToolTip = f;
                row.Children.Add(n);
                list.Children.Add(row);
            }
            go.IsEnabled = files.Count > 0;
        }

        Grid Line(string title, FrameworkElement c)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var t = UI.Text(title, 12.5, "Dim"); t.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(t); Grid.SetColumn(c, 1); g.Children.Add(c);
            return g;
        }
        var qv = UI.Text("85 %", 12.5, "Text"); qv.Width = 44; qv.VerticalAlignment = VerticalAlignment.Center;
        var sl = new Slider { Minimum = 30, Maximum = 100, Value = quality, Width = 260, VerticalAlignment = VerticalAlignment.Center, IsSnapToTickEnabled = true, TickFrequency = 1 };
        sl.ValueChanged += (_, _) => { quality = sl.Value; qv.Text = $"{quality:0} %"; };
        System.Windows.Automation.AutomationProperties.SetName(sl, L.T("Kvalitāte"));
        var qLine = Line(L.T("Kvalitāte"), UI.HStack(10, sl, qv));
        var sides = UI.Combo(Sides.Select(s => s == 0 ? L.T("Kā oriģinālam") : L.T("līdz {0} px", s)), 0, i => side = Sides[i], 180);
        sides.HorizontalAlignment = HorizontalAlignment.Left;
        var sLine = Line(L.T("Lielākā mala"), sides);
        body.Children.Add(Line(L.T("Formāts"), UI.Chips(Outs.Select(o => o.Name).ToArray(), format, i =>
        {
            format = i;
            qLine.Visibility = i is 0 or 2 or 7 ? Visibility.Visible : Visibility.Collapsed;
            sLine.Visibility = i == 3 ? Visibility.Collapsed : Visibility.Visible;
        })));
        body.Children.Add(qLine); body.Children.Add(sLine);
        body.Children.Add(UI.Text(temp != null ? L.T("Jaunais fails nonāk lejupielāžu mapē. Viss notiek šajā datorā.") : L.T("Jaunie faili tiek saglabāti blakus oriģināliem, oriģināli paliek. Foto metadati (vieta, kamera) netiek pārnesti. Viss notiek šajā datorā."), 11.5, "Dim", wrap: true, margin: new Thickness(0, 6, 0, 10)));
        var more = UI.Button(L.T("Pievienot failus…"), () => { if (PickFiles(w) is { } f) Add(f); });
        body.Children.Add(temp != null ? UI.HStack(8, go, show, copy) : UI.HStack(8, go, more, show, copy));

        go.Click += async (_, _) =>
        {
            if (busy || files.Count == 0) return;
            busy = true; go.IsEnabled = false; help.Visibility = Visibility.Collapsed;
            var noCodec = new List<string>();
            var closed = false; void Closed(object? s, EventArgs e) => closed = true; w.Closed += Closed;
            eng ??= new ImageEngine();
            foreach (var f in files.ToList())
            {
                if (closed) break;
                var st = status[f]; st.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); st.Text = L.T("Pārveido…");
                try
                {
                    var r = await FileAsync(eng, f, format, quality / 100, side, temp != null ? App.S.Downloads : null);
                    long a = new FileInfo(f).Length, b = new FileInfo(r.Path).Length;
                    var pc = a > 0 ? (int)Math.Round((b - a) * 100.0 / a) : 0;
                    st.Text = $"✓ {r.W}×{r.H} · {Fmt.Size(a)} → {Fmt.Size(b)} ({(pc > 0 ? "+" : pc < 0 ? "−" : "")}{Math.Abs(pc)} %)";
                    st.SetResourceReference(TextBlock.ForegroundProperty, "Text");
                    last = r.Path; show.Visibility = copy.Visibility = Visibility.Visible; done?.Invoke(r.Path);
                }
                catch (Exception ex) { st.Text = "✗ " + Error(ex); st.SetResourceReference(TextBlock.ForegroundProperty, "Danger"); if (ex is InvalidOperationException { Message: "codec" }) noCodec.Add(f); }
            }
            // HEIC/TIFF bez kodeka: pogas uz lejupielādi
            if (noCodec.Count > 0 && !closed) { help.Content = CodecHelp.Panel(owner, noCodec, null); help.Visibility = Visibility.Visible; }
            w.Closed -= Closed;
            busy = false; go.IsEnabled = true;
            if (closed) { eng?.Dispose(); eng = null; Clean(); }
        };
        w.AllowDrop = temp == null;
        w.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) Add(f); };
        w.Closed += (_, _) => { if (!busy) { eng?.Dispose(); eng = null; Clean(); } };
        Add(first);
        w.Show();
    }
}
