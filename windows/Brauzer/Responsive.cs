using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Brauzer;

/// <summary>
/// "Ekrāna izmēri": tā pati lapa vairākos WebView2 ar fiksētu CSS platumu (telefoni, planšetes, klēpjdators, monitors),
/// samazināti, lai ietilptu logā (CDP Emulation.setDeviceMetricsOverride ar scale). Telefoniem un planšetēm – mobilais UA
/// un skāriens. Iframe nederētu – daudzas vietnes to aizliedz (X-Frame-Options / CSP).
/// </summary>
public partial class MainWindow
{
    enum RespKind { Phone, Tablet, Desktop }

    sealed class RespSlot
    {
        public required WebView2 Web;
        public required Border Box;
        public required TextBlock Label;
        public (string Name, int W, int H, RespKind Kind) Dev;
        public RespKind? AppliedKind;
        public bool Ready;
        /// <summary>Emulāciju iestata pa vienai reizei – citādi lapa var sākt ielādēties pirms mobilā UA (vietne atdod datora versiju)</summary>
        public readonly System.Threading.SemaphoreSlim Gate = new(1, 1);
    }

    static readonly (string Id, string Name, int W, int H, RespKind Kind)[] RespPresets =
    {
        ("p1", "Telefons S", 360, 780, RespKind.Phone),
        ("p2", "Telefons M", 390, 844, RespKind.Phone),
        ("p3", "Telefons L", 430, 932, RespKind.Phone),
        ("t1", "Planšete", 768, 1024, RespKind.Tablet),
        ("t2", "Planšete L", 820, 1180, RespKind.Tablet),
        ("l1", "Mazs klēpjdators", 1280, 800, RespKind.Desktop),
        ("d1", "Liels monitors", 1920, 1080, RespKind.Desktop),
    };

    const string TabletUA = "Mozilla/5.0 (Linux; Android 14; SM-X710) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    const string RespScript = @"(()=>{if(window.top!==window||window.__bzResp)return;window.__bzResp=1;let lock=0,q=0;
addEventListener('scroll',()=>{if(Date.now()<lock||q)return;q=1;requestAnimationFrame(()=>{q=0;const e=document.scrollingElement||document.documentElement;
const h=e.scrollHeight-innerHeight;try{chrome.webview.postMessage({bzResp:'scroll',r:h>0?scrollY/h:0});}catch(_){}});},{passive:true});
window.__bzRespScroll=r=>{lock=Date.now()+300;const e=document.scrollingElement||document.documentElement;scrollTo(0,r*(e.scrollHeight-innerHeight));};})();";

    Grid? respRoot;
    StackPanel? respStage;
    Grid? respStageHost;
    TextBlock? respUrlText;
    BrowserTab? respTab;
    string respUrl = "";
    string respMode = "side";
    bool respRotated, respSync = true;
    (int W, int H) respCustom = (1024, 768);
    readonly List<RespSlot> respSlots = new();
    DispatcherTimer? respResize;

    internal bool ResponsiveOpen => respRoot != null;

    internal void ToggleResponsive(BrowserTab? t)
    {
        if (respRoot != null) { CloseResponsive(); return; }
        if (t == null || t.IsInternal || !(t.Url.StartsWith("http://") || t.Url.StartsWith("https://") || t.Url.StartsWith("file:")))
        {
            Toast(L.T("Ekrāna izmērus var skatīt tikai tīmekļa lapai"));
            return;
        }
        OpenResponsive(t);
    }

    void OpenResponsive(BrowserTab t)
    {
        if (env == null) return;
        respTab = t;
        respUrl = t.Url;
        if (panelKind != null) ClosePanel();

        respRoot = new Grid();
        respRoot.SetResourceReference(Panel.BackgroundProperty, "Bg");
        respRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        respRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(respRoot, 1);
        Grid.SetColumnSpan(respRoot, 2);

        // Josla
        var bar = new Border { Padding = new Thickness(12, 8, 8, 6), BorderThickness = new Thickness(0, 0, 0, 1) };
        bar.SetResourceReference(Border.BackgroundProperty, "Bar");
        bar.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var barStack = new StackPanel();
        bar.Child = barStack;

        var top = new DockPanel { LastChildFill = true };
        var close = UI.IconButton("", CloseResponsive, L.T("Aizvērt") + " (Esc)", 10);
        DockPanel.SetDock(close, Dock.Right);
        top.Children.Add(close);
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var sync = UI.Switch(respSync, v => respSync = v);
        sync.VerticalAlignment = VerticalAlignment.Center;
        var syncTx = UI.Text(L.T("Sinhronizēt ritināšanu un saites"), 12, "Dim", margin: new Thickness(6, 0, 14, 0));
        syncTx.VerticalAlignment = VerticalAlignment.Center;
        right.Children.Add(sync); right.Children.Add(syncTx);
        Button Small(string text, string glyph, Action a, bool rotate = false)
        {
            var b = UI.Button(text, a, glyph: glyph);
            b.Padding = new Thickness(8, 3, 8, 3); b.FontSize = 12; b.Margin = new Thickness(0, 0, 6, 0);
            // "Pagriezt" ir pārslēdzējs – ieslēgts izskatās kā akcenta poga
            if (rotate)
            {
                void Paint() => b.SetResourceReference(StyleProperty, respRotated ? "AccentBtn" : "Btn");
                b.Click += (_, _) => Paint();
                Paint();
            }
            return b;
        }
        right.Children.Add(Small(L.T("Pagriezt"), "", () => { respRotated = !respRotated; ApplyRespMode(); }, rotate: true));
        right.Children.Add(Small(L.T("Pārlādēt visus"), "", () => { foreach (var s in respSlots) s.Web.CoreWebView2?.Reload(); }));
        DockPanel.SetDock(right, Dock.Right);
        top.Children.Add(right);
        var ic = UI.Icon("", 16, "Accent");
        ic.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(ic, Dock.Left);
        top.Children.Add(ic);
        var title = UI.Text(L.T("Ekrāna izmēri"), 14, "Text", FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(title, Dock.Left);
        top.Children.Add(title);
        respUrlText = UI.Text(respUrl, 12, "Dim", margin: new Thickness(12, 0, 12, 0));
        respUrlText.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(respUrlText);
        barStack.Children.Add(top);

        // Režīmi
        var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var group = "resp" + GetHashCode();
        RadioButton Chip(string id, string text, string? glyph = null)
        {
            object content = text;
            if (glyph != null)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                var g = UI.Icon(glyph, 12); g.Margin = new Thickness(0, 0, 6, 0);
                sp.Children.Add(g);
                sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                content = sp;
            }
            var r = new RadioButton { Content = content, GroupName = group, IsChecked = id == respMode, Margin = new Thickness(0, 0, 4, 4) };
            r.SetResourceReference(StyleProperty, "Chip");
            System.Windows.Automation.AutomationProperties.SetName(r, text);
            r.Checked += (_, _) => { respMode = id; ApplyRespMode(); };
            chips.Children.Add(r);
            return r;
        }
        Chip("side", L.T("Dators + planšete + telefons"), "");
        Chip("phones", L.T("Visi telefoni"), "");
        foreach (var p in RespPresets)
            Chip(p.Id, L.T(p.Name) + "  " + p.W + "×" + p.H, p.Kind switch { RespKind.Phone => "", RespKind.Tablet => "", _ => "" });
        var customChip = Chip("custom", L.T("Savs"), "");
        var w = UI.Input(respCustom.W.ToString(), 58); var h = UI.Input(respCustom.H.ToString(), 58);
        w.Margin = h.Margin = new Thickness(0, 0, 0, 4);
        w.FontSize = h.FontSize = 12;
        void ApplyCustom()
        {
            if (!int.TryParse(w.Text, out var ww) || !int.TryParse(h.Text, out var hh)) return;
            respCustom = (Math.Clamp(ww, 200, 3840), Math.Clamp(hh, 200, 2400));
            w.Text = respCustom.W.ToString(); h.Text = respCustom.H.ToString();
            if (customChip.IsChecked == true) ApplyRespMode(); else customChip.IsChecked = true;
        }
        w.KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyCustom(); };
        h.KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyCustom(); };
        var x = UI.Text("×", 12, "Dim", margin: new Thickness(4, 0, 4, 4)); x.VerticalAlignment = VerticalAlignment.Center;
        var ok = UI.Button(L.T("Lietot"), ApplyCustom);
        ok.Padding = new Thickness(8, 2, 8, 2); ok.FontSize = 12; ok.Margin = new Thickness(6, 0, 0, 4);
        var customRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 0) };
        customRow.Children.Add(w); customRow.Children.Add(x); customRow.Children.Add(h); customRow.Children.Add(ok);
        chips.Children.Add(customRow);
        barStack.Children.Add(chips);
        respRoot.Children.Add(bar);

        // Skatuve
        respStage = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 0, 0) };
        respStageHost = new Grid { ClipToBounds = true };
        respStageHost.Children.Add(respStage);
        Grid.SetRow(respStageHost, 1);
        respRoot.Children.Add(respStageHost);
        respResize = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        respResize.Tick += (_, _) => { respResize.Stop(); LayoutResp(); };
        respStageHost.SizeChanged += (_, _) => { respResize?.Stop(); respResize?.Start(); };

        Pages.Visibility = Visibility.Collapsed;
        SidePanel.Visibility = Visibility.Collapsed;
        ContentArea.Children.Add(respRoot);
        Dispatcher.BeginInvoke(ApplyRespMode, DispatcherPriority.Loaded);
    }

    internal void CloseResponsive()
    {
        if (respRoot == null) return;
        respResize?.Stop(); respResize = null;
        foreach (var s in respSlots) DisposeSlot(s);
        respSlots.Clear();
        ContentArea.Children.Remove(respRoot);
        respRoot = null; respStage = null; respStageHost = null; respUrlText = null;
        Pages.Visibility = Visibility.Visible;
        var t = respTab; respTab = null;
        // lietotājs pārvietojās priekšskatījumā – cilne turpina tur
        if (t != null && Tabs.Contains(t) && respUrl.Length > 0 && respUrl != t.Url) t.Web.CoreWebView2?.Navigate(respUrl);
        LayoutPages();
        if (cur != null && !cur.IsInternal) Dispatcher.BeginInvoke(() => { Keyboard.Focus(cur.Web); cur.Web.Focus(); }, DispatcherPriority.Input);
    }

    static void DisposeSlot(RespSlot s)
    {
        try { (s.Box.Parent as Panel)?.Children.Remove(s.Box); } catch { }
        try { s.Web.Dispose(); } catch { }
    }

    List<(string Name, int W, int H, RespKind Kind)> RespDevices()
    {
        (string, int, int, RespKind) P(string id) { var p = RespPresets.First(x => x.Id == id); return (L.T(p.Name), p.W, p.H, p.Kind); }
        var list = respMode switch
        {
            "side" => new List<(string, int, int, RespKind)> { (L.T("Dators"), 1920, 1080, RespKind.Desktop), P("t1"), P("p2") },
            "phones" => new List<(string, int, int, RespKind)> { P("p1"), P("p2"), P("p3") },
            "custom" => new List<(string, int, int, RespKind)> { (L.T("Savs"), respCustom.W, respCustom.H, respCustom.W <= 480 ? RespKind.Phone : respCustom.W < 1024 ? RespKind.Tablet : RespKind.Desktop) },
            _ => new List<(string, int, int, RespKind)> { P(respMode) },
        };
        return respRotated ? list.Select(d => (d.Item1, d.Item3, d.Item2, d.Item4)).ToList() : list;
    }

    void ApplyRespMode()
    {
        if (respStage == null) return;
        var devs = RespDevices();
        while (respSlots.Count > devs.Count) { DisposeSlot(respSlots[^1]); respSlots.RemoveAt(respSlots.Count - 1); }
        for (int i = 0; i < devs.Count; i++)
        {
            if (i >= respSlots.Count) respSlots.Add(NewRespSlot());
            respSlots[i].Dev = devs[i];
        }
        LayoutResp();
    }

    RespSlot NewRespSlot()
    {
        var web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.White, Width = 10, Height = 10 };
        var label = UI.Text("", 12, "Dim", margin: new Thickness(2, 0, 0, 6));
        var frame = new Border { BorderThickness = new Thickness(1), Child = web, HorizontalAlignment = HorizontalAlignment.Left };
        frame.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var sp = new StackPanel();
        sp.Children.Add(label);
        sp.Children.Add(frame);
        var box = new Border { Child = sp, Margin = new Thickness(10, 0, 10, 0) };
        respStage!.Children.Add(box);
        var s = new RespSlot { Web = web, Box = box, Label = label };
        _ = InitRespSlotAsync(s);
        return s;
    }

    async Task InitRespSlotAsync(RespSlot s)
    {
        var t = respTab;
        if (env == null || t == null) return;
        var o = env.CreateCoreWebView2ControllerOptions();
        o.ProfileName = t.Incognito ? "Incognito" : t.Secret ? "Secret" : "Default";
        o.IsInPrivateModeEnabled = t.Incognito;
        try { await s.Web.EnsureCoreWebView2Async(env, o); }
        catch (Exception ex) { App.Log(ex); return; }
        var cw = s.Web.CoreWebView2;
        if (cw == null || !respSlots.Contains(s)) return;
        var incognito = t.Incognito;
        cw.Settings.IsStatusBarEnabled = false;
        cw.Settings.IsPasswordAutosaveEnabled = false;
        cw.Settings.IsGeneralAutofillEnabled = false;
        cw.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        cw.WebResourceRequested += (_, e) =>
        {
            if (!S.ExtOn("adblock", incognito) || e.ResourceContext == CoreWebView2WebResourceContext.Document) return;
            var host = Uri.TryCreate(cw.Source, UriKind.Absolute, out var u) ? u.Host : "";
            if (!AdBlock.ShouldBlock(e.Request.Uri, host)) return;
            e.Response = AdSurrogates.For(env, e) ?? env.CreateWebResourceResponse(null, 403, "Blocked", "");
        };
        cw.NewWindowRequested += (_, e) => { e.Handled = true; RespNavigateAll(e.Uri, null); };
        cw.NavigationStarting += (_, e) =>
        {
            if (!e.IsUserInitiated || e.IsRedirected) return;
            var url = e.Uri;
            Dispatcher.BeginInvoke(() =>
            {
                if (respSync) RespNavigateAll(url, s);
                else if (respSlots.IndexOf(s) == 0) respUrl = url;
            });
        };
        cw.SourceChanged += (_, _) => { if (respSlots.IndexOf(s) == 0 && respUrlText != null) respUrlText.Text = cw.Source; };
        cw.WebMessageReceived += (_, e) =>
        {
            if (!respSync) return;
            try
            {
                using var d = JsonDocument.Parse(e.WebMessageAsJson);
                if (d.RootElement.ValueKind != JsonValueKind.Object || !d.RootElement.TryGetProperty("bzResp", out var k) || k.GetString() != "scroll") return;
                var r = d.RootElement.GetProperty("r").GetDouble().ToString("0.####", CultureInfo.InvariantCulture);
                foreach (var o2 in respSlots)
                    if (o2 != s) _ = o2.Web.CoreWebView2?.ExecuteScriptAsync("window.__bzRespScroll&&__bzRespScroll(" + r + ")");
            }
            catch { }
        };
        try { await cw.AddScriptToExecuteOnDocumentCreatedAsync(RespScript); } catch { }
        s.Ready = true;
        await ApplyRespEmulationAsync(s);
        if (respSlots.Contains(s)) cw.Navigate(respUrl);
    }

    /// <summary>Lietotājs uzklikšķināja saiti vienā skatā – pārējie seko (ja ieslēgta sinhronizācija)</summary>
    void RespNavigateAll(string url, RespSlot? from)
    {
        if (respRoot == null || !(url.StartsWith("http://") || url.StartsWith("https://") || url.StartsWith("file:"))) return;
        respUrl = url;
        foreach (var s in respSlots)
        {
            if (s == from) continue;
            if (from == null || respSync) s.Web.CoreWebView2?.Navigate(url);
        }
    }

    /// <summary>Kopīgs mērogs visiem skatiem, lai to izmēri savā starpā būtu salīdzināmi; nekad lielāks par 100 %</summary>
    void LayoutResp()
    {
        if (respStageHost == null || respSlots.Count == 0) return;
        var aw = respStageHost.ActualWidth - 20 * respSlots.Count - 16;
        var ah = respStageHost.ActualHeight - 12 - 28 - 12;
        if (aw < 50 || ah < 50) return;
        var sumW = respSlots.Sum(s => s.Dev.W);
        var maxH = respSlots.Max(s => s.Dev.H);
        var scale = Math.Floor(Math.Min(1, Math.Min(aw / sumW, ah / maxH)) * 1000) / 1000;
        foreach (var s in respSlots)
        {
            s.Web.Width = Math.Ceiling(s.Dev.W * scale);
            s.Web.Height = Math.Ceiling(s.Dev.H * scale);
            var kind = s.Dev.Kind switch { RespKind.Phone => L.T("telefons"), RespKind.Tablet => L.T("planšete"), _ => L.T("dators") };
            s.Label.Text = $"{s.Dev.Name} · {s.Dev.W}×{s.Dev.H} · {Math.Round(scale * 100)} %";
            s.Label.MaxWidth = Math.Max(80, s.Web.Width);
            s.Label.ToolTip = $"{s.Dev.Name} – {kind}, {s.Dev.W} × {s.Dev.H} CSS px, {Math.Round(scale * 100)} %";
            _ = ApplyRespEmulationAsync(s, scale);
        }
    }

    double RespScale(RespSlot s) => s.Dev.W > 0 ? Math.Min(1, s.Web.Width / s.Dev.W) : 1;

    async Task ApplyRespEmulationAsync(RespSlot s, double? scale = null)
    {
        var cw = s.Web.CoreWebView2;
        if (cw == null || !s.Ready) return;
        var d = s.Dev;
        var touch = d.Kind != RespKind.Desktop;
        var sc = Math.Max(0.05, scale ?? RespScale(s));
        await s.Gate.WaitAsync();
        try
        {
            await cw.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", JsonSerializer.Serialize(new
            {
                width = d.W, height = d.H, deviceScaleFactor = touch ? 2 : 0, mobile = touch, scale = sc,
                screenWidth = d.W, screenHeight = d.H,
                screenOrientation = new { type = d.W > d.H ? "landscapePrimary" : "portraitPrimary", angle = d.W > d.H && touch ? 90 : 0 },
            }));
            if (s.AppliedKind == d.Kind) return;
            var first = s.AppliedKind == null;
            s.AppliedKind = d.Kind;
            await cw.CallDevToolsProtocolMethodAsync("Emulation.setTouchEmulationEnabled", JsonSerializer.Serialize(new { enabled = touch, maxTouchPoints = touch ? 5 : 0 }));
            await cw.CallDevToolsProtocolMethodAsync("Emulation.setEmitTouchEventsForMouse", JsonSerializer.Serialize(new { enabled = touch, configuration = "mobile" }));
            if (d.Kind == RespKind.Desktop)
                await cw.CallDevToolsProtocolMethodAsync("Emulation.setUserAgentOverride", JsonSerializer.Serialize(new { userAgent = cw.Settings.UserAgent }));
            else
            {
                var phone = d.Kind == RespKind.Phone;
                await cw.CallDevToolsProtocolMethodAsync("Emulation.setUserAgentOverride", JsonSerializer.Serialize(new
                {
                    userAgent = phone ? MobileUA : TabletUA,
                    platform = "Linux armv8l",
                    userAgentMetadata = new
                    {
                        brands = new[] { new { brand = "Chromium", version = "131" }, new { brand = "Google Chrome", version = "131" }, new { brand = "Not_A Brand", version = "24" } },
                        fullVersion = "131.0.0.0", platform = "Android", platformVersion = "14.0.0", architecture = "", model = phone ? "SM-A556B" : "SM-X710", mobile = phone,
                    },
                }));
            }
            // UA un skāriens nomainījās jau atvērtai lapai – lai vietne to redz, pārlādē
            if (!first) cw.Reload();
        }
        catch (Exception ex) { App.Log(ex); }
        finally { s.Gate.Release(); }
    }
}
