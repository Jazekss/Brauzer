using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Brauzer;

/// <summary>Media Deck: skaņas pastiprinātājs (līdz 600 %) ar ierobežotāju, ekvalaizeris un kino režīms – katrai cilnei atsevišķi.
/// Nekas netiek ielādēts, kamēr lietotājs cilnē neko nemaina.</summary>
public partial class MainWindow
{
    static string? deckScript;

    static bool DeckActive(BrowserTab t) => t.DeckGain != 1 || t.DeckBass != 0 || t.DeckMid != 0 || t.DeckTreble != 0 || t.DeckDim;

    static string DeckObj(BrowserTab t) => string.Create(CultureInfo.InvariantCulture,
        $"{{g:{t.DeckGain},b:{t.DeckBass},m:{t.DeckMid},t:{t.DeckTreble},dim:{(t.DeckDim ? 1 : 0)}}}");
    static string DeckCfg(BrowserTab t) => "window.__bzMDc=" + DeckObj(t) + ";";

    /// <summary>Piemēro iestatījumus pašreizējai lapai un nākamajām lapām šajā cilnē; atgriež lapas stāvokli</summary>
    async Task<(int Hooked, int Cross, int All)> ApplyDeckAsync(BrowserTab t)
    {
        if (t.Web.CoreWebView2 is not { } cw) return (0, 0, 0);
        if ((deckScript ??= ReadScript("mediadeck.js")) == null) return (0, 0, 0);
        if (t.DeckScriptId != null) { cw.RemoveScriptToExecuteOnDocumentCreated(t.DeckScriptId); t.DeckScriptId = null; }
        var active = DeckActive(t);
        if (active) t.DeckScriptId = await cw.AddScriptToExecuteOnDocumentCreatedAsync(DeckCfg(t) + deckScript);
        // pašreizējā lapā: ja skripts jau ielādēts – tikai jaunie iestatījumi; ja nav un nekas nav mainīts – neko neielādē
        var js = active ? DeckCfg(t) + deckScript : "window.__bzMD?window.__bzMD(window.__bzMDc=" + DeckObj(t) + "):'{}'";
        try
        {
            var r = await cw.ExecuteScriptAsync(js);
            var s = JsonSerializer.Deserialize<string>(r) ?? "{}";
            using var d = JsonDocument.Parse(s);
            int I(string k) => d.RootElement.TryGetProperty(k, out var v) ? v.GetInt32() : 0;
            return (I("n"), I("x"), I("v"));
        }
        catch { return (0, 0, 0); }
    }

    internal void ShowMediaDeck()
    {
        var t = cur;
        if (t == null || t.IsInternal) return;
        var root = new StackPanel { Width = 340, Margin = new Thickness(16, 12, 16, 14) };
        var head = new DockPanel();
        var reset = new Button { Style = (Style)FindResource("LinkBtn"), Content = L.T("Atiestatīt") };
        DockPanel.SetDock(reset, Dock.Right);
        head.Children.Add(reset);
        head.Children.Add(UI.Text(L.T("Skaņa un video"), 15, "Text", FontWeights.SemiBold));
        root.Children.Add(head);
        var status = UI.Text(L.T("Tikai šajā cilnē"), 12, "Dim", wrap: true, margin: new Thickness(0, 2, 0, 8));
        root.Children.Add(status);

        int gen = 0;
        async void Apply()
        {
            var my = ++gen;
            await Task.Delay(60);
            if (my != gen) return;
            var (n, x, all) = await ApplyDeckAsync(t);
            status.Text = !DeckActive(t) ? L.T("Tikai šajā cilnē")
                : x > 0 && n == 0 ? L.T("Šī video skaņu nevar mainīt – tas nāk no cita domēna")
                : all == 0 ? L.T("Lapā vēl nav audio vai video – iestatījumi stāsies spēkā, kad sāksies atskaņošana")
                : L.T("Tikai šajā cilnē");
        }

        var sliders = new List<Action>();
        void Row(string label, double min, double max, Func<double> get, Action<double> set, Func<double, string> fmt, double tick)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var val = UI.Text("", 12.5, "Dim"); val.Width = 52; val.TextAlignment = TextAlignment.Right; val.VerticalAlignment = VerticalAlignment.Center;
            var lbl = UI.Text(label, 13); lbl.Width = 92; lbl.VerticalAlignment = VerticalAlignment.Center;
            var sl = new Slider { Minimum = min, Maximum = max, Value = get(), TickFrequency = tick, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(lbl, Dock.Left); DockPanel.SetDock(val, Dock.Right);
            dp.Children.Add(lbl); dp.Children.Add(val); dp.Children.Add(sl);
            val.Text = fmt(sl.Value);
            sl.ValueChanged += (_, e) => { set(e.NewValue); val.Text = fmt(e.NewValue); Apply(); };
            sliders.Add(() => sl.Value = get());
            root.Children.Add(dp);
        }
        string Db(double v) => (v > 0 ? "+" : "") + v.ToString("0", CultureInfo.InvariantCulture) + " dB";
        Row(L.T("Skaļums"), 0, 600, () => t.DeckGain * 100, v => t.DeckGain = v / 100, v => v.ToString("0") + " %", 10);
        Row(L.T("Zemie"), -12, 12, () => t.DeckBass, v => t.DeckBass = v, Db, 1);
        Row(L.T("Vidējie"), -12, 12, () => t.DeckMid, v => t.DeckMid = v, Db, 1);
        Row(L.T("Augstie"), -12, 12, () => t.DeckTreble, v => t.DeckTreble = v, Db, 1);

        var dim = UI.Switch(t.DeckDim, on => { t.DeckDim = on; Apply(); });
        var dimRow = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(dim, Dock.Right);
        dimRow.Children.Add(dim);
        dimRow.Children.Add(UI.Text(L.T("Kino režīms (aptumšot lapu ap video)"), 13, wrap: true));
        root.Children.Add(dimRow);

        reset.Click += (_, _) =>
        {
            t.DeckGain = 1; t.DeckBass = t.DeckMid = t.DeckTreble = 0; t.DeckDim = false;
            foreach (var s in sliders) s();
            dim.IsChecked = false;
            Apply();
        };
        MakeFlyout(root, ExtensionsBtn).IsOpen = true;
    }
}
