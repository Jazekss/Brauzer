using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>
/// Izstrādātāja rīku kaste: sānu panelis ar mazākiem rīkiem vienuviet (elementi, krāsas, ekrāna izmēri un divi skati,
/// fonti, attēli, SEO, ātrums, krātuve, konsole, pārklājumi, ekrānuzņēmums). Lapā nekas netiek likts, kamēr kaste nav atvērta.
/// </summary>
public partial class MainWindow
{
    static string? devJs;
    string devTool = "element";
    StackPanel? devBody;
    TextBlock? devTarget;
    readonly HashSet<BrowserTab> devTabs = new();
    readonly Dictionary<BrowserTab, (int W, int H, bool Mobile, string Name)> devEmu = new();
    readonly List<(string Level, string Text, DateTime Time)> devLog = new();
    readonly HashSet<BrowserTab> devLogHooked = new();
    JsonObject? devPick;
    readonly Dictionary<string, bool> devToggles = new();

    const string MobileUA = "Mozilla/5.0 (Linux; Android 14; SM-A556B) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";

    static readonly (string Name, int W, int H, bool Mobile)[] DevSizes =
    {
        ("Telefons mazs", 360, 780, true), ("iPhone 15", 393, 852, true), ("Galaxy A55", 412, 915, true), ("Planšete", 768, 1024, true), ("Planšete guļus", 1024, 768, true),
        ("Klēpjdators", 1366, 768, false), ("Full HD", 1920, 1080, false),
    };

    internal Task ToggleDevBoxAsync(BrowserTab? t)
    {
        if (panelKind == "dev") { ClosePanel(); return Task.CompletedTask; }
        OpenDevBox();
        return Task.CompletedTask;
    }

    void OpenDevBox()
    {
        if (panelKind != null) ClosePanel();
        panelKind = "dev";
        var root = new DockPanel();
        var head = new DockPanel { Margin = new Thickness(16, 12, 8, 4) };
        var close = new Button { Style = (Style)FindResource("IconBtn"), Content = "", FontSize = 10, ToolTip = L.T("Aizvērt") };
        close.Click += (_, _) => ClosePanel();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        var title = UI.Text(L.T("Izstrādātāja rīki"), 16, "Text", FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(title);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        devTarget = UI.Text("", 11.5, "Dim", margin: new Thickness(16, 0, 16, 6));
        devTarget.TextTrimming = TextTrimming.CharacterEllipsis;
        DockPanel.SetDock(devTarget, Dock.Top);
        root.Children.Add(devTarget);

        // Rīki
        var tools = new WrapPanel { Margin = new Thickness(10, 0, 10, 4) };
        (string Id, string Glyph, string Name)[] list =
        {
            ("element", "", L.T("Elements")), ("colors", "", L.T("Krāsas")), ("screen", "", L.T("Ekrāni")), ("fonts", "", L.T("Fonti")),
            ("images", "", L.T("Attēli")), ("seo", "", "SEO"), ("perf", "", L.T("Ātrums")), ("storage", "", L.T("Krātuve")), ("console", "", L.T("Konsole")),
        };
        var group = "dev" + GetHashCode();
        foreach (var (id, glyph, name) in list)
        {
            var sp = new StackPanel { Width = 64 };
            var ic = UI.Icon(glyph, 16); ic.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(ic);
            var tx = UI.Text(name, 11); tx.HorizontalAlignment = HorizontalAlignment.Center; tx.Margin = new Thickness(0, 3, 0, 0);
            sp.Children.Add(tx);
            var r = new RadioButton { Content = sp, GroupName = group, IsChecked = id == devTool, Margin = new Thickness(2), Padding = new Thickness(2, 6, 2, 5) };
            r.SetResourceReference(StyleProperty, "Chip");
            System.Windows.Automation.AutomationProperties.SetName(r, name);
            var k = id;
            r.Checked += (_, _) => { devTool = k; _ = DevShowAsync(); };
            tools.Children.Add(r);
        }
        DockPanel.SetDock(tools, Dock.Top);
        root.Children.Add(tools);

        // Pārslēdzēji lapai
        var tg = new WrapPanel { Margin = new Thickness(12, 2, 12, 6) };
        void Toggle(string id, string glyph, string name, string call)
        {
            var b = UI.Button(name, () => { }, glyph: glyph);
            b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(8, 3, 8, 3); b.FontSize = 12;
            void Paint() { b.SetResourceReference(StyleProperty, devToggles.GetValueOrDefault(id) ? "AccentBtn" : "Btn"); }
            b.Click += async (_, _) =>
            {
                var t = cur; if (t == null || t.IsInternal) return;
                var on = await DevEvalAsync(t, call);
                devToggles[id] = on?.GetValueKind() == JsonValueKind.True;
                Paint();
            };
            Paint();
            tg.Children.Add(b);
        }
        Toggle("outline", "", L.T("Kontūras"), "__bzDev.outline()");
        Toggle("grid", "", L.T("Režģis"), "__bzDev.grid()");
        Toggle("css", "", L.T("Bez CSS"), "__bzDev.css()");
        Toggle("edit", "", L.T("Labot tekstu"), "__bzDev.edit()");
        var shot = UI.Button(L.T("Ekrānuzņēmums"), () => _ = DevScreenshotAsync(), glyph: "");
        shot.Margin = new Thickness(0, 0, 6, 6); shot.Padding = new Thickness(8, 3, 8, 3); shot.FontSize = 12;
        tg.Children.Add(shot);
        DockPanel.SetDock(tg, Dock.Top);
        root.Children.Add(tg);
        var line = new Border { Height = 1 };
        line.SetResourceReference(Border.BackgroundProperty, "Divider");
        DockPanel.SetDock(line, Dock.Top);
        root.Children.Add(line);

        devBody = new StackPanel { Margin = new Thickness(14, 10, 14, 20) };
        root.Children.Add(new ScrollViewer { Content = devBody, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });

        SidePanel.Width = 420;
        SidePanel.Child = root;
        SidePanel.Visibility = Visibility.Visible;
        _ = DevShowAsync();
    }

    /// <summary>Panelis aizvērts – no lapām viss tiek noņemts, ekrāna izmērs atjaunots</summary>
    void DevClosed()
    {
        SidePanel.Width = 380;
        foreach (var t in devTabs.ToList())
        {
            if (t.Web.CoreWebView2 is not { } cw) continue;
            _ = cw.ExecuteScriptAsync("window.__bzDev&&__bzDev.end()");
        }
        foreach (var t in devEmu.Keys.ToList()) _ = DevSetSizeAsync(t, null);
        devTabs.Clear(); devToggles.Clear(); devBody = null; devPick = null;
    }

    /// <summary>Cilne nomainīta vai pārlādēta – parāda rīku šai lapai</summary>
    internal void DevRefresh()
    {
        if (panelKind != "dev") return;
        devToggles.Clear();
        _ = DevShowAsync();
    }

    async Task<JsonNode?> DevEvalAsync(BrowserTab t, string expr)
    {
        var cw = t.Web.CoreWebView2;
        if (cw == null) return null;
        devJs ??= ReadScript("dev.js");
        if (devJs == null) return null;
        devTabs.Add(t);
        var code = "(async()=>{" + devJs + "\nreturn JSON.stringify(await (" + expr + "));})()";
        try
        {
            var res = await cw.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
                JsonSerializer.Serialize(new { expression = code, awaitPromise = true, returnByValue = true, userGesture = true }));
            var r = JsonNode.Parse(res)?["result"];
            var s = r?["value"]?.GetValue<string>();
            return s == null ? null : JsonNode.Parse(s);
        }
        catch (Exception ex) { App.Log(ex); return null; }
    }

    void DevCopy(string? text, string what)
    {
        if (string.IsNullOrEmpty(text)) return;
        try { Clipboard.SetText(text); Toast(L.T("Nokopēts: {0}", what)); } catch { }
    }

    // ---------- Palīgi saturam ----------
    void DevH(string s) => devBody?.Children.Add(UI.Text(s, 13, "Text", FontWeights.SemiBold, margin: new Thickness(0, 10, 0, 6)));
    void DevNote(string s) => devBody?.Children.Add(UI.Text(s, 12, "Dim", wrap: true, margin: new Thickness(0, 2, 0, 6)));

    void DevKV(string k, string? v, bool copy = true)
    {
        if (devBody == null || string.IsNullOrEmpty(v)) return;
        var g = new DockPanel { Margin = new Thickness(0, 1, 0, 1), Background = Brushes.Transparent };
        var kt = UI.Text(k, 12, "Dim"); kt.Width = 92; kt.VerticalAlignment = VerticalAlignment.Top;
        g.Children.Add(kt);
        var vt = new TextBox { Text = v, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap, FontSize = 12, FontFamily = new FontFamily("Cascadia Mono, Consolas") };
        vt.SetResourceReference(ForegroundProperty, "Text");
        if (copy)
        {
            var c = UI.IconButton("", () => DevCopy(v, k), L.T("Kopēt"), 11);
            c.Width = 24; c.Height = 22; c.Opacity = 0.5;
            DockPanel.SetDock(c, Dock.Right);
            g.Children.Add(c);
            g.MouseEnter += (_, _) => c.Opacity = 1; g.MouseLeave += (_, _) => c.Opacity = 0.5;
        }
        g.Children.Add(vt);
        devBody.Children.Add(g);
    }

    WrapPanel DevButtons(params (string Text, string Glyph, Action A)[] bs)
    {
        var w = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        foreach (var (text, glyph, a) in bs)
        {
            var b = UI.Button(text, a, glyph: glyph);
            b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(8, 3, 8, 3); b.FontSize = 12;
            w.Children.Add(b);
        }
        devBody?.Children.Add(w);
        return w;
    }

    static string Kb(double b) => b >= 1048576 ? (b / 1048576).ToString("0.0") + " MB" : b >= 1024 ? (b / 1024).ToString("0") + " KB" : b.ToString("0") + " B";

    Border Swatch(string hex, double size = 18)
    {
        var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
        b.SetResourceReference(Border.BorderBrushProperty, "Divider");
        try { b.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex.Length == 9 ? "#" + hex[7..9] + hex[1..7] : hex)); } catch { }
        return b;
    }

    void DevColor(JsonNode? c, string label)
    {
        if (c == null || devBody == null) return;
        var hex = (string?)c["hex"] ?? "";
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 2) };
        row.Children.Add(Swatch(hex, 22));
        row.Children.Add(UI.Text(label, 12.5, "Text", FontWeights.SemiBold));
        devBody.Children.Add(row);
        foreach (var k in new[] { "hex", "rgb", "hsl", "oklch" }) DevKV(k.ToUpper(), (string?)c[k]);
    }

    // ---------- Rīki ----------
    async Task DevShowAsync()
    {
        if (devBody == null) return;
        devBody.Children.Clear();
        var t = cur;
        if (devTarget != null) devTarget.Text = t == null ? "" : t.IsInternal ? "" : HostOf(t.Url);
        if (t == null || t.IsInternal || t.Web.CoreWebView2 == null)
        {
            DevNote(L.T("Atver kādu lapu – rīki strādā ar pašreizējo cilni."));
            return;
        }
        switch (devTool)
        {
            case "element": DevElement(t); break;
            case "colors": await DevColorsAsync(t); break;
            case "screen": DevScreen(t); break;
            case "fonts": await DevFontsAsync(t); break;
            case "images": await DevImagesAsync(t); break;
            case "seo": await DevSeoAsync(t); break;
            case "perf": await DevPerfAsync(t); break;
            case "storage": await DevStorageAsync(t); break;
            case "console": await DevConsoleAsync(t); break;
        }
    }

    void DevElement(BrowserTab t)
    {
        DevButtons((L.T("Izvēlēties lapā"), "", () => { _ = DevEvalAsync(t, "__bzDev.pick()"); t.Web.Focus(); }));
        if (devPick == null || !devTabs.Contains(t))
        {
            DevNote(L.T("Spied «Izvēlēties lapā» un uzklikšķini uz elementa. Esc – atcelt. Redzēsi izmērus, atstarpes, fontu, krāsas un varēsi nokopēt HTML, CSS vai visu kā koda fragmentu."));
            return;
        }
        var p = devPick;
        DevH("<" + p["tag"] + ">" + ((string?)p["id"] is { Length: > 0 } id ? "#" + id : ""));
        DevButtons(("", "", () => _ = DevEvalAsync(t, "__bzDev.parent()")), ("", "", () => _ = DevEvalAsync(t, "__bzDev.child()")),
            ("", "", () => _ = DevEvalAsync(t, "__bzDev.prev()")), ("", "", () => _ = DevEvalAsync(t, "__bzDev.next()")),
            (L.T("Paslēpt"), "", () => _ = DevEvalAsync(t, "__bzDev.hide()")));
        DevKV(L.T("Izmērs"), $"{p["w"]} × {p["h"]}   (x {p["x"]}, y {p["y"]})");
        DevKV("display", $"{p["display"]} · {p["position"]}" + ((string?)p["z"] is { } z && z != "auto" ? " · z " + z : ""), false);
        DevKV("margin", (string?)p["margin"]);
        DevKV("padding", (string?)p["padding"]);
        DevKV("border", (string?)p["border"] + ((string?)p["radius"] is { } rr && rr != "0px" ? " · radius " + rr : ""));
        DevKV(L.T("Fonts"), (string?)p["font"]);
        DevKV(L.T("Selektors"), (string?)p["sel"]);
        DevKV("XPath", (string?)p["xpath"]);
        if (p["attrs"] is JsonArray at && at.Count > 0) DevKV(L.T("Atribūti"), string.Join("\n", at.Select(a => (string?)a)));
        DevColor(p["color"], L.T("Teksta krāsa"));
        DevColor(p["bg"], L.T("Fons"));
        if (p["contrast"] is JsonNode cn)
        {
            var c = (double)cn;
            DevKV(L.T("Kontrasts"), c.ToString("0.00") + " : 1   " + (c >= 7 ? "AAA ✓" : c >= 4.5 ? "AA ✓" : c >= 3 ? L.T("AA tikai lielam tekstam") : L.T("par mazu ✗")), false);
        }
        DevH(L.T("Kopēt"));
        async void Cp(string k, string what) => DevCopy((string?)await DevEvalAsync(t, "__bzDev.copy('" + k + "')"), what);
        DevButtons(("HTML", "", () => Cp("html", "HTML")), ("CSS", "", () => Cp("css", "CSS")), (L.T("CSS noteikumi"), "", () => Cp("rules", L.T("CSS noteikumi"))),
            (L.T("Koda fragments"), "", () => Cp("snippet", L.T("koda fragments"))), (L.T("Selektors"), "", () => Cp("sel", L.T("selektors"))),
            ("JS", "", () => Cp("js", "JS")), ("XPath", "", () => Cp("xpath", "XPath")), (L.T("Teksts"), "", () => Cp("text", L.T("teksts"))));
        DevNote(L.T("«Koda fragments» = elementa HTML kopā ar visiem CSS noteikumiem, kas uz to un tā bērniem attiecas. Konsolē elements pieejams kā $bz."));
    }

    internal void DevOnMessage(BrowserTab t, JsonElement r)
    {
        if (panelKind != "dev" || t != cur) return;
        var ev = r.TryGetProperty("ev", out var e) ? e.GetString() : null;
        if (ev == "pick" && r.TryGetProperty("data", out var d))
        {
            devPick = JsonNode.Parse(d.GetRawText()) as JsonObject;
            if (devTool != "element") { devTool = "element"; OpenDevBox(); return; }
            _ = DevShowAsync();
        }
    }

    async Task DevColorsAsync(BrowserTab t)
    {
        DevButtons((L.T("Pipete – paņemt krāsu no ekrāna"), "", async () =>
        {
            var c = await DevEvalAsync(t, "__bzDev.eyedrop()");
            if (c?["hex"] == null) return;
            DevCopy((string?)c["hex"], "HEX");
            devBody?.Children.Insert(1, new Border());
            var keep = devBody!.Children.Cast<UIElement>().Skip(1).ToList();
            devBody.Children.RemoveRange(1, devBody.Children.Count - 1);
            DevColor(c, L.T("Paņemtā krāsa"));
            foreach (var x in keep.Skip(1)) devBody.Children.Add(x);
        }));
        var list = await DevEvalAsync(t, "__bzDev.colors()") as JsonArray;
        if (list == null) return;
        DevH(L.T("Lapas krāsas ({0})", list.Count));
        DevNote(L.T("Klikšķis nokopē HEX, labais klikšķis – citus formātus."));
        var wrap = new WrapPanel();
        foreach (var it in list)
        {
            var c = it!["c"]!; var hex = (string)c["hex"]!;
            var kinds = string.Join(", ", (it["k"] as JsonArray ?? new()).Select(k => (string?)k switch { "text" => L.T("teksts"), "bg" => L.T("fons"), _ => L.T("apmale") }));
            var sp = new StackPanel { Width = 74, Margin = new Thickness(0, 0, 6, 8), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            var sw = Swatch(hex, 0); sw.Width = 74; sw.Height = 30; sw.Margin = new Thickness(0);
            sp.Children.Add(sw);
            sp.Children.Add(UI.Text(hex, 11, "Text"));
            sp.Children.Add(UI.Text("×" + it["n"] + " " + kinds, 10, "Dim"));
            sp.ToolTip = $"{c["rgb"]}\n{c["hsl"]}\n{c["oklch"]}";
            sp.MouseLeftButtonUp += (_, _) => DevCopy(hex, hex);
            sp.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                var m = new ContextMenu();
                foreach (var k in new[] { "hex", "rgb", "hsl", "oklch" }) { var v = (string?)c[k]; MI(m, v ?? "", "", () => DevCopy(v, k.ToUpper())); }
                m.IsOpen = true;
            };
            wrap.Children.Add(sp);
        }
        devBody?.Children.Add(wrap);
        DevButtons((L.T("Kopēt kā CSS mainīgos"), "", () =>
            DevCopy(":root {\n" + string.Join("\n", list.Select((x, i) => $"  --c{i + 1}: {x!["c"]!["hex"]};")) + "\n}", L.T("CSS mainīgie"))));
    }

    void DevScreen(BrowserTab t)
    {
        devEmu.TryGetValue(t, out var on);
        DevNote(on.W > 0 ? L.T("Tagad: {0} – {1} × {2}", on.Name, on.W, on.H) : L.T("Tagad: īstais loga izmērs"));
        var wrap = new WrapPanel();
        foreach (var s in DevSizes)
        {
            var sz = s;
            var b = UI.Button(L.T(s.Name) + "\n" + s.W + "×" + s.H, () => { _ = DevSetSizeAsync(t, (sz.W, sz.H, sz.Mobile, L.T(sz.Name))); }, on.W == s.W && on.H == s.H ? "AccentBtn" : "Btn");
            b.Margin = new Thickness(0, 0, 6, 6); b.Width = 120; b.FontSize = 12;
            wrap.Children.Add(b);
        }
        devBody?.Children.Add(wrap);
        var w = UI.Input(on.W > 0 ? on.W.ToString() : "", 70); var h = UI.Input(on.H > 0 ? on.H.ToString() : "", 70);
        var mob = new CheckBox { Content = L.T("telefons (skāriens, UA)"), IsChecked = on.Mobile, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        var row = UI.HStack(6, UI.Text(L.T("Savs"), 12, "Dim"), w, UI.Text("×", 12, "Dim"), h, mob);
        row.Margin = new Thickness(0, 4, 0, 6);
        devBody?.Children.Add(row);
        DevButtons((L.T("Lietot"), "", () =>
            {
                if (int.TryParse(w.Text, out var ww) && int.TryParse(h.Text, out var hh) && ww >= 200 && hh >= 200)
                    _ = DevSetSizeAsync(t, (ww, hh, mob.IsChecked == true, L.T("Savs")));
            }),
            (L.T("Pagriezt"), "", () => { if (on.W > 0) _ = DevSetSizeAsync(t, (on.H, on.W, on.Mobile, on.Name)); }),
            (L.T("Īstais izmērs"), "", () => _ = DevSetSizeAsync(t, null)));
        DevButtons((L.T("Ekrāna izmēri – vairāki skati"), "\uE7F4", () => ToggleResponsive(t)));
        DevH(L.T("Divi skati blakus"));
        DevNote(L.T("Atver to pašu lapu blakus telefona skatā – vienlaikus redzi datora un telefona izskatu."));
        DevButtons((L.T("Dators + telefons"), "", () => _ = DevDualAsync(t, false)),
            (L.T("Mazs monitors + telefons"), "", () => _ = DevDualAsync(t, true)),
            (L.T("Pārlādēt abus"), "", () => { t.Web.CoreWebView2?.Reload(); t.SplitWith?.Web.CoreWebView2?.Reload(); }));
    }

    async Task DevSetSizeAsync(BrowserTab t, (int W, int H, bool Mobile, string Name)? s)
    {
        var cw = t.Web.CoreWebView2;
        if (cw == null) return;
        try
        {
            if (s == null)
            {
                devEmu.Remove(t);
                await cw.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
                await cw.CallDevToolsProtocolMethodAsync("Emulation.setTouchEmulationEnabled", "{\"enabled\":false}");
                await cw.CallDevToolsProtocolMethodAsync("Emulation.setUserAgentOverride", JsonSerializer.Serialize(new { userAgent = cw.Settings.UserAgent }));
            }
            else
            {
                var v = s.Value;
                devEmu[t] = v;
                // ja lapa nesatilpst panelī – samazina mērogu, lai redz visu
                var aw = Math.Max(200, t.Web.ActualWidth); var ah = Math.Max(200, t.Web.ActualHeight);
                var scale = Math.Min(1, Math.Min(aw / v.W, ah / v.H));
                await cw.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", JsonSerializer.Serialize(new
                {
                    width = v.W, height = v.H, deviceScaleFactor = v.Mobile ? 2.6 : 1, mobile = v.Mobile, scale = Math.Round(scale, 3),
                    screenWidth = v.W, screenHeight = v.H,
                }));
                await cw.CallDevToolsProtocolMethodAsync("Emulation.setTouchEmulationEnabled", JsonSerializer.Serialize(new { enabled = v.Mobile, maxTouchPoints = v.Mobile ? 5 : 0 }));
                await cw.CallDevToolsProtocolMethodAsync("Emulation.setUserAgentOverride", JsonSerializer.Serialize(new { userAgent = v.Mobile ? MobileUA : cw.Settings.UserAgent }));
            }
        }
        catch (Exception ex) { App.Log(ex); }
        if (panelKind == "dev" && devTool == "screen" && t == cur) await DevShowAsync();
    }

    async Task DevDualAsync(BrowserTab t, bool smallMonitor)
    {
        var other = t.SplitWith;
        if (other == null || other.IsInternal)
        {
            other = OpenTab(t.Url, t.Incognito, activate: false, index: Tabs.IndexOf(t) + 1, group: t.Group);
            SplitWith(t, other);
        }
        for (int i = 0; i < 50 && other.Web.CoreWebView2 == null; i++) await Task.Delay(100);
        if (other.Web.CoreWebView2 == null) return;
        await DevSetSizeAsync(other, (393, 852, true, "iPhone 15"));
        other.Web.CoreWebView2.Navigate(t.Url);
        if (smallMonitor) await DevSetSizeAsync(t, (1366, 768, false, L.T("Klēpjdators")));
        Activate(t);
    }

    async Task DevFontsAsync(BrowserTab t)
    {
        var r = await DevEvalAsync(t, "__bzDev.fonts()");
        if (r == null) return;
        var used = r["used"] as JsonArray ?? new();
        DevH(L.T("Izmantotie fonti ({0})", used.Count));
        foreach (var f in used)
        {
            var name = (string?)f!["name"] ?? "";
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var tb = new TextBlock { Text = (string?)f["sample"] is { Length: > 0 } smp ? smp : "Aa Bb Cc 123", FontSize = 18, TextTrimming = TextTrimming.CharacterEllipsis };
            try { tb.FontFamily = new FontFamily(name); } catch { }
            tb.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            sp.Children.Add(tb);
            sp.Children.Add(UI.Text(name + "  ·  ×" + f["n"], 12, "Text", FontWeights.SemiBold));
            sp.Children.Add(UI.Text(L.T("Izmēri") + ": " + string.Join(", ", (f["sizes"] as JsonArray ?? new()).Select(x => (string?)x)) + "   " + L.T("Biezumi") + ": " + string.Join(", ", (f["weights"] as JsonArray ?? new()).Select(x => (string?)x)), 11.5, "Dim", wrap: true));
            var fam = (string?)f["family"];
            sp.MouseLeftButtonUp += (_, _) => DevCopy("font-family: " + fam + ";", "font-family");
            sp.Cursor = Cursors.Hand; sp.Background = Brushes.Transparent; sp.ToolTip = L.T("Klikšķis – kopēt font-family");
            devBody?.Children.Add(sp);
        }
        if (r["loaded"] is JsonArray ld && ld.Count > 0)
        {
            DevH(L.T("Ielādētie tīmekļa fonti"));
            DevNote(string.Join("\n", ld.Select(x => (string?)x).Distinct()));
        }
    }

    async Task DevImagesAsync(BrowserTab t)
    {
        var list = await DevEvalAsync(t, "__bzDev.images()") as JsonArray;
        if (list == null) return;
        var big = list.Count(x => (bool?)x!["big"] == true); var noAlt = list.Count(x => x!["alt"] == null);
        var total = list.Sum(x => (double?)x!["bytes"] ?? 0);
        DevH(L.T("Attēli ({0}) · {1}", list.Count, Kb(total)));
        if (big > 0) DevNote("⚠ " + L.T("{0} attēli ir daudz lielāki nekā rādīti – var samazināt", big));
        if (noAlt > 0) DevNote("⚠ " + L.T("{0} attēliem nav alt teksta", noAlt));
        foreach (var i in list.OrderByDescending(x => (double?)x!["bytes"] ?? 0))
        {
            var src = (string?)i!["src"] ?? "";
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            var name = src.StartsWith("data:") ? "data:…" : Uri.TryCreate(src, UriKind.Absolute, out var u) ? Path.GetFileName(u.AbsolutePath) : src;
            row.Children.Add(UI.Text((name.Length > 0 ? name : src), 12, "Text"));
            var warn = ((bool?)i["big"] == true ? "  ⚠ " + L.T("par lielu") : "") + (i["alt"] == null ? "  ⚠ alt" : "") + ((bool?)i["visible"] == false ? "  · " + L.T("nav redzams") : "");
            row.Children.Add(UI.Text($"{i["w"]}×{i["h"]} " + L.T("rādīts") + $" · {i["nw"]}×{i["nh"]} " + L.T("īstais") + ((double?)i["bytes"] is > 0 ? " · " + Kb((double)i["bytes"]!) : "") + warn, 11, "Dim", wrap: true));
            row.ToolTip = src.Length > 300 ? src[..300] : src;
            row.MouseLeftButtonUp += (_, _) => DevCopy(src, L.T("attēla adrese"));
            devBody?.Children.Add(row);
        }
    }

    async Task DevSeoAsync(BrowserTab t)
    {
        var m = await DevEvalAsync(t, "__bzDev.meta()");
        if (m == null) return;
        string? S(string k) => (string?)m[k];
        var title = S("title") ?? ""; var desc = S("desc") ?? "";
        DevH(L.T("Pamati"));
        DevKV("title", title + "   (" + title.Length + ")");
        if (title.Length is 0 or > 60) DevNote("⚠ " + L.T("Virsrakstam ieteicams 30–60 zīmes"));
        DevKV("description", desc.Length > 0 ? desc + "   (" + desc.Length + ")" : "—");
        if (desc.Length is 0 or > 160) DevNote("⚠ " + L.T("Aprakstam ieteicams 70–160 zīmes"));
        DevKV("lang", S("lang") is { Length: > 0 } l ? l : "— ⚠");
        DevKV("viewport", S("viewport") ?? "— ⚠");
        DevKV("canonical", S("canonical") ?? "—");
        DevKV("robots", S("robots") ?? "—");
        DevKV("charset", S("charset"));
        DevKV("favicon", S("icon") ?? "— ⚠");
        DevKV(L.T("Saites"), m["links"]?.ToString(), false);
        if ((int?)m["noAlt"] is > 0) DevNote("⚠ " + L.T("{0} attēliem nav alt teksta", (int)m["noAlt"]!));
        if (m["og"] is JsonArray og && og.Count > 0) { DevH("Open Graph / Twitter"); DevNote(string.Join("\n", og.Select(x => (string?)x))); }
        else DevNote("⚠ " + L.T("Nav Open Graph tagu – dalīšanās sociālajos tīklos būs bez attēla"));
        if (m["headings"] is JsonArray hs)
        {
            DevH(L.T("Virsrakstu struktūra"));
            var h1 = hs.Count(x => (int?)x!["l"] == 1);
            if (h1 != 1) DevNote("⚠ " + L.T("H1 virsrakstu skaits: {0} (ieteicams 1)", h1));
            foreach (var h in hs.Take(80))
            {
                var lv = (int?)h!["l"] ?? 1;
                devBody?.Children.Add(UI.Text("H" + lv + "  " + h["t"], 12, lv == 1 ? "Text" : "Dim", margin: new Thickness((lv - 1) * 14, 1, 0, 1)));
            }
        }
        if (m["jsonld"] is JsonArray jl && jl.Count > 0) { DevH("JSON-LD"); foreach (var j in jl) DevKV("ld+json", (string?)j); }
    }

    async Task DevPerfAsync(BrowserTab t)
    {
        var p = await DevEvalAsync(t, "__bzDev.perf()");
        if (p == null) return;
        string Ms(string k) => (int?)p[k] is > 0 and var v ? v + " ms" : "—";
        DevH(L.T("Ielāde"));
        DevKV(L.T("Pirmais baits"), Ms("ttfb"), false);
        DevKV(L.T("Pirmais saturs"), Ms("fcp"), false);
        DevKV(L.T("Lielākais saturs"), Ms("lcp"), false);
        DevKV("DOMContentLoaded", Ms("dcl"), false);
        DevKV(L.T("Pilna ielāde"), Ms("load"), false);
        DevH(L.T("Apjoms"));
        DevKV(L.T("Pieprasījumi"), p["requests"]?.ToString(), false);
        DevKV(L.T("Pārsūtīts"), Kb((double?)p["bytes"] ?? 0), false);
        DevKV(L.T("DOM elementi"), p["dom"]?.ToString() + ((int?)p["dom"] > 1500 ? "  ⚠ " + L.T("daudz") : ""), false);
        if (p["mem"] is JsonNode mem) DevKV("JS heap", mem + " MB", false);
        if (p["by"] is JsonObject by)
            foreach (var (k, v) in by.OrderByDescending(x => (double?)x.Value!["b"] ?? 0))
                DevKV(k, v!["n"] + " · " + Kb((double?)v["b"] ?? 0), false);
        if (p["slow"] is JsonArray slow && slow.Count > 0)
        {
            DevH(L.T("Lēnākie pieprasījumi"));
            foreach (var s in slow)
            {
                var u = (string?)s!["u"] ?? "";
                var tb = UI.Text(s["ms"] + " ms · " + Kb((double?)s["b"] ?? 0) + "   " + u, 11.5, "Dim");
                tb.TextTrimming = TextTrimming.CharacterEllipsis; tb.ToolTip = u;
                devBody?.Children.Add(tb);
            }
        }
        DevButtons((L.T("Atjaunot"), "", () => _ = DevShowAsync()));
    }

    async Task DevStorageAsync(BrowserTab t)
    {
        var s = await DevEvalAsync(t, "__bzDev.storage()");
        if (s == null) return;
        void List(string title, JsonArray? a)
        {
            DevH(title + " (" + (a?.Count ?? 0) + ")");
            foreach (var x in a ?? new()) DevKV((string?)x!["k"] ?? "", (string?)x["v"]);
        }
        List("localStorage", s["local"] as JsonArray);
        List("sessionStorage", s["session"] as JsonArray);
        List(L.T("Sīkdatnes (bez HttpOnly)"), s["cookies"] as JsonArray);
        DevButtons((L.T("Notīrīt šīs vietnes datus"), "", async () =>
        {
            if (MessageBox.Show(this, L.T("Dzēst visus vietnes {0} datus (sīkdatnes, krātuvi, kešatmiņu)? Būs jāpiesakās no jauna.", HostOf(t.Url)), "Brauzer", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try
            {
                var origin = new Uri(t.Url).GetLeftPart(UriPartial.Authority);
                await t.Web.CoreWebView2.CallDevToolsProtocolMethodAsync("Storage.clearDataForOrigin", JsonSerializer.Serialize(new { origin, storageTypes = "all" }));
                t.Web.CoreWebView2.Reload();
                Toast(L.T("Vietnes dati notīrīti"));
            }
            catch (Exception ex) { App.Log(ex); }
        }));
    }

    async Task DevConsoleAsync(BrowserTab t)
    {
        await DevHookLogAsync(t);
        var input = new TextBox { AcceptsReturn = true, MinHeight = 60, MaxHeight = 200, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Padding = new Thickness(6), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        input.SetResourceReference(BackgroundProperty, "Field"); input.SetResourceReference(ForegroundProperty, "Text"); input.SetResourceReference(TextBox.CaretBrushProperty, "Text");
        input.BorderThickness = new Thickness(0);
        devBody?.Children.Add(input);
        var output = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        async void Run()
        {
            var code = input.Text;
            if (code.Trim().Length == 0 || t.Web.CoreWebView2 == null) return;
            try
            {
                var res = await t.Web.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new
                { expression = code, awaitPromise = true, returnByValue = false, generatePreview = true, userGesture = true, replMode = true, includeCommandLineAPI = true }));
                var n = JsonNode.Parse(res);
                var r = n?["result"];
                string text = n?["exceptionDetails"] is JsonNode ex ? "✗ " + ((string?)ex["exception"]?["description"] ?? (string?)ex["text"]) :
                    (string?)r?["description"] ?? r?["value"]?.ToJsonString() ?? (string?)r?["type"] ?? "";
                var tb = new TextBox { Text = "› " + code.Trim() + "\n" + text, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Margin = new Thickness(0, 0, 0, 6) };
                tb.SetResourceReference(ForegroundProperty, text.StartsWith("✗") ? "Danger" : "Text");
                output.Children.Insert(0, tb);
            }
            catch (Exception ex) { App.Log(ex); }
        }
        input.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; Run(); } };
        DevNote(L.T("Enter – izpildīt, Shift+Enter – jauna rinda. $bz = izvēlētais elements, $0/$$ – kā DevTools."));
        devBody?.Children.Add(output);
        DevH(L.T("Kļūdas un ziņas ({0})", devLog.Count));
        DevButtons((L.T("Notīrīt"), "", () => { devLog.Clear(); _ = DevShowAsync(); }), (L.T("Kopēt visu"), "", () => DevCopy(string.Join("\n", devLog.Select(l => $"[{l.Time:HH:mm:ss}] {l.Level}: {l.Text}")), L.T("žurnāls"))));
        foreach (var l in Enumerable.Reverse(devLog).Take(150))
        {
            var tb = new TextBox { Text = $"{l.Time:HH:mm:ss}  {l.Text}", IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11.5, Margin = new Thickness(0, 0, 0, 4) };
            tb.SetResourceReference(ForegroundProperty, l.Level is "error" or "exception" ? "Danger" : l.Level == "warning" ? "Accent" : "Dim");
            devBody?.Children.Add(tb);
        }
        Dispatcher.BeginInvoke(() => input.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    async Task DevHookLogAsync(BrowserTab t)
    {
        var cw = t.Web.CoreWebView2;
        if (cw == null || !devLogHooked.Add(t)) return;
        void Add(string level, string text)
        {
            Dispatcher.BeginInvoke(() =>
            {
                devLog.Add((level, text, DateTime.Now));
                if (devLog.Count > 500) devLog.RemoveRange(0, 100);
            });
        }
        cw.GetDevToolsProtocolEventReceiver("Runtime.consoleAPICalled").DevToolsProtocolEventReceived += (_, e) =>
        {
            try
            {
                var n = JsonNode.Parse(e.ParameterObjectAsJson);
                var type = (string?)n?["type"] ?? "log";
                var args = (n?["args"] as JsonArray ?? new()).Select(a => (string?)a!["value"]?.ToString() ?? (string?)a["description"] ?? (string?)a["type"]);
                Add(type == "warning" ? "warning" : type == "error" ? "error" : "log", string.Join(" ", args));
            }
            catch { }
        };
        cw.GetDevToolsProtocolEventReceiver("Runtime.exceptionThrown").DevToolsProtocolEventReceived += (_, e) =>
        {
            try
            {
                var d = JsonNode.Parse(e.ParameterObjectAsJson)?["exceptionDetails"];
                Add("exception", ((string?)d?["exception"]?["description"] ?? (string?)d?["text"] ?? "") + ((string?)d?["url"] is { Length: > 0 } u ? "  @ " + u + ":" + d?["lineNumber"] : ""));
            }
            catch { }
        };
        cw.GetDevToolsProtocolEventReceiver("Log.entryAdded").DevToolsProtocolEventReceived += (_, e) =>
        {
            try
            {
                var en = JsonNode.Parse(e.ParameterObjectAsJson)?["entry"];
                Add((string?)en?["level"] == "error" ? "error" : (string?)en?["level"] ?? "log", ((string?)en?["text"] ?? "") + ((string?)en?["url"] is { Length: > 0 } u ? "  @ " + u : ""));
            }
            catch { }
        };
        try
        {
            await cw.CallDevToolsProtocolMethodAsync("Runtime.enable", "{}");
            await cw.CallDevToolsProtocolMethodAsync("Log.enable", "{}");
        }
        catch { }
    }

    async Task DevScreenshotAsync()
    {
        var t = cur;
        if (t?.Web.CoreWebView2 is not { } cw || t.IsInternal) return;
        try
        {
            var lm = JsonNode.Parse(await cw.CallDevToolsProtocolMethodAsync("Page.getLayoutMetrics", "{}"));
            var cs = lm?["cssContentSize"];
            double w = (double?)cs?["width"] ?? 1280, h = Math.Min((double?)cs?["height"] ?? 800, 16000);
            var res = JsonNode.Parse(await cw.CallDevToolsProtocolMethodAsync("Page.captureScreenshot", JsonSerializer.Serialize(new
            { format = "png", captureBeyondViewport = true, clip = new { x = 0, y = 0, width = w, height = h, scale = 1 } })));
            var bytes = Convert.FromBase64String((string)res!["data"]!);
            var dir = S.Downloads.Length > 0 ? S.Downloads : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "screenshot-" + HostOf(t.Url).Replace(':', '_') + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            await File.WriteAllBytesAsync(file, bytes);
            try
            {
                var img = BrowserTab.ToImage(bytes);
                if (img != null) Clipboard.SetImage(img);
            }
            catch { }
            Toast(L.T("Visas lapas attēls saglabāts un nokopēts: {0}", Path.GetFileName(file)));
        }
        catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās: {0}", ex.Message)); }
    }
}
