using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>
/// Ko pārlūks darījis katrā vietnē: bloķētās reklāmas, sīkdatņu logs (noraidīts/apstiprināts), aizvērtie uznirstošie logi.
/// Glabājas sites.json (tikai parastajā režīmā – inkognito un slepenais netiek pierakstīti).
/// </summary>
public static class SiteStats
{
    public class Entry
    {
        public long Blocked { get; set; }
        public string Consent { get; set; } = "";   // "rejected" | "accepted"
        public int Popups { get; set; }
        public DateTime Seen { get; set; }
    }

    static readonly string FilePath = Path.Combine(Settings.Root, "sites.json");
    static Dictionary<string, Entry>? data;
    static System.Windows.Threading.DispatcherTimer? saveTimer;

    public static Dictionary<string, Entry> All
    {
        get
        {
            if (data != null) return data;
            try { data = File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath)) : null; } catch { }
            if (Application.Current != null) Application.Current.Exit += (_, _) => Save();
            return data ??= new();
        }
    }

    public static string Key(string host) => host.StartsWith("www.") ? host[4..] : host;

    static Entry? Get(BrowserTab t)
    {
        if (t.Incognito || t.Secret || t.Host.Length == 0) return null;
        var k = Key(t.Host);
        if (!All.TryGetValue(k, out var e)) All[k] = e = new Entry();
        e.Seen = DateTime.UtcNow;
        return e;
    }

    public static void AddBlocked(BrowserTab t) { if (Get(t) is { } e) { e.Blocked++; Changed(); } }
    public static void SetConsent(BrowserTab t, bool accepted) { if (Get(t) is { } e) { e.Consent = accepted ? "accepted" : "rejected"; Changed(); } }
    public static void AddPopup(BrowserTab t) { if (Get(t) is { } e) { e.Popups++; Changed(); } }

    public static void Remove(string host) { All.Remove(Key(host)); Changed(); }
    public static void Clear() { All.Clear(); Changed(); }

    static void Changed()
    {
        if (saveTimer == null)
        {
            saveTimer = new() { Interval = TimeSpan.FromSeconds(5) };
            saveTimer.Tick += (_, _) => { saveTimer.Stop(); Save(); };
        }
        if (!saveTimer.IsEnabled) saveTimer.Start();
    }

    public static void Save()
    {
        if (data == null) return;
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { App.Log(ex); }
    }
}

public partial class MainWindow
{
    static string DomainOf(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return "";
        return u.Host.StartsWith("www.") ? u.Host[4..] : u.Host;
    }

    /// <summary>Bloķētāja pieprasījums – skaitītāji cilnei un vietnei</summary>
    void CountBlocked(BrowserTab t, string url)
    {
        t.Blocked++;
        var d = DomainOf(url);
        if (d.Length > 0) t.BlockedHosts[d] = t.BlockedHosts.TryGetValue(d, out var n) ? n + 1 : 1;
        SiteStats.AddBlocked(t);
    }

    static void ResetSiteState(BrowserTab t)
    {
        t.Blocked = 0; t.BlockedHosts.Clear(); t.Consent = ""; t.PopupsClosed = 0;
    }

    void UpdateConsentBadge()
    {
        var t = cur;
        var host = t?.Host ?? "";
        var on = t != null && host.Length > 0 && (S.ExtOn("cookies", t.Incognito) || S.ExtOn("popups", t.Incognito));
        var allowed = on && S.ConsentAllowed(host);
        ConsentBadge.Visibility = on && (t!.Consent.Length > 0 || t.PopupsClosed > 0 || allowed) ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;
        ConsentBadge.Opacity = allowed ? 0.55 : 1;
        ConsentBadge.ToolTip = allowed ? L.T("Šajā vietnē sīkdatņu un uznirstošos logus neaizver")
            : t!.Consent == "accepted" ? L.T("Sīkdatņu logs apstiprināts (noraidīt nevarēja)")
            : t.Consent == "rejected" ? L.T("Sīkdatņu logs noraidīts")
            : L.T("Aizvērti uznirstošie logi: {0}", t.PopupsClosed);
    }

    static Border PanelRoot(out StackPanel p)
    {
        p = new StackPanel { Margin = new Thickness(16, 14, 16, 12) };
        return new Border { Width = 330, Child = p };
    }

    static FrameworkElement SwitchRow(string text, string desc, bool on, Action<bool> changed)
    {
        var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tx = new StackPanel();
        tx.Children.Add(UI.Text(text, 13, "Text", FontWeights.SemiBold, wrap: true));
        if (desc.Length > 0) tx.Children.Add(UI.Text(desc, 12, "Dim", wrap: true, margin: new Thickness(0, 2, 8, 0)));
        g.Children.Add(tx);
        var sw = UI.Switch(on, changed);
        sw.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(sw, 1);
        g.Children.Add(sw);
        return g;
    }

    void ReloadSite(BrowserTab t)
    {
        foreach (var w in App.Windows) foreach (var x in w.Tabs) _ = w.UpdateOffScriptAsync(x);
        t.Web.CoreWebView2?.Reload();
    }

    void BlockedBadge_Click(object sender, MouseButtonEventArgs e) => ShowAdPanel();
    void ConsentBadge_Click(object sender, MouseButtonEventArgs e) => ShowConsentPanel();

    /// <summary>Klikšķis uz bloķētāja skaitītāja adreses joslā</summary>
    void ShowAdPanel()
    {
        var t = cur;
        if (t == null || t.Host.Length == 0) return;
        var host = SiteStats.Key(t.Host);
        var root = PanelRoot(out var p);
        p.Children.Add(UI.Text(L.T("Reklāmu bloķētājs"), 15, "Text", FontWeights.SemiBold));
        p.Children.Add(UI.Text(host, 12.5, "Dim", margin: new Thickness(0, 2, 0, 8)));
        var allowed = S.AdAllowed(t.Host);
        if (allowed) p.Children.Add(UI.Text(L.T("Šajā vietnē bloķētājs ir izslēgts."), 13, "Dim", wrap: true));
        else
        {
            p.Children.Add(UI.Text(L.T("Šajā lapā bloķēti: {0}", t.Blocked), 13));
            if (t.BlockedHosts.Count > 0)
            {
                var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var (d, n) in t.BlockedHosts.OrderByDescending(x => x.Value).Take(8))
                {
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var a = UI.Text(d, 12.5, "Dim"); a.TextTrimming = TextTrimming.CharacterEllipsis;
                    var b = UI.Text(n.ToString(), 12.5, "Dim"); Grid.SetColumn(b, 1);
                    g.Children.Add(a); g.Children.Add(b);
                    list.Children.Add(g);
                }
                if (t.BlockedHosts.Count > 8) list.Children.Add(UI.Text(L.T("… un vēl {0}", t.BlockedHosts.Count - 8), 12, "Dim"));
                p.Children.Add(list);
            }
        }
        if (SiteStats.All.TryGetValue(host, out var st) && st.Blocked > t.Blocked)
            p.Children.Add(UI.Text(L.T("Šajā vietnē kopā bloķēti: {0}", st.Blocked.ToString("N0")), 12, "Dim", margin: new Thickness(0, 6, 0, 0)));
        Popup? pop = null;
        p.Children.Add(SwitchRow(L.T("Bloķēt šajā vietnē"), L.T("Izslēdz, ja lapa bez bloķētāja strādā labāk"), !allowed, v =>
        {
            S.AdAllow.RemoveAll(h => h == host || host.EndsWith("." + h));
            if (!v) S.AdAllow.Add(host);
            S.Save();
            if (pop != null) pop.IsOpen = false;
            Toast(v ? L.T("Bloķētājs vietnē {0} ieslēgts", host) : L.T("Bloķētājs vietnē {0} izslēgts", host));
            ReloadSite(t);
        }));
        p.Children.Add(Foot(() => pop!));
        pop = MakeFlyout(root, BlockedBadge);
        pop.IsOpen = true;
    }

    FrameworkElement Foot(Func<Popup> pop)
    {
        var all = UI.Button(L.T("Visas vietnes…"), () => { pop().IsOpen = false; ShowSitesWindow(); });
        all.HorizontalAlignment = HorizontalAlignment.Right;
        all.Margin = new Thickness(0, 12, 0, 0);
        return all;
    }

    /// <summary>Klikšķis uz sīkdatņu/uznirstošo logu ikonas adreses joslā</summary>
    void ShowConsentPanel()
    {
        var t = cur;
        if (t == null || t.Host.Length == 0) return;
        var host = SiteStats.Key(t.Host);
        var root = PanelRoot(out var p);
        p.Children.Add(UI.Text(L.T("Sīkdatņu un uznirstošie logi"), 15, "Text", FontWeights.SemiBold));
        p.Children.Add(UI.Text(host, 12.5, "Dim", margin: new Thickness(0, 2, 0, 8)));
        var allowed = S.ConsentAllowed(t.Host);
        p.Children.Add(UI.Text(allowed ? L.T("Šajā vietnē logus neaizver – vari tos apstiprināt pats.")
            : t.Consent == "accepted" ? L.T("Sīkdatņu logs apstiprināts (noraidīt nevarēja)")
            : t.Consent == "rejected" ? L.T("Sīkdatņu logs noraidīts")
            : L.T("Sīkdatņu logs šajā lapā nav atrasts"), 13, "Text", wrap: true));
        if (t.PopupsClosed > 0) p.Children.Add(UI.Text(L.T("Aizvērti uznirstošie logi: {0}", t.PopupsClosed), 13, margin: new Thickness(0, 4, 0, 0)));
        Popup? pop = null;
        p.Children.Add(SwitchRow(L.T("Aizvērt logus šajā vietnē"), L.T("Izslēdz, ja lapa bez tā nestrādā – logs parādīsies, un to varēsi apstiprināt pats"), !allowed, v =>
        {
            if (pop != null) pop.IsOpen = false;
            if (v == !S.ConsentAllowed(t.Host)) return;
            ToggleConsentAllow(host, t);
        }));
        var again = UI.Button(L.T("Rādīt sīkdatņu logu vēlreiz"), async () =>
        {
            if (pop != null) pop.IsOpen = false;
            // izvēle glabājas vietnes sīkdatnēs – tās izdzēšot, vietne jautās no jauna (logus šeit vairs neaizver)
            if (t.Web.CoreWebView2 is { } cw)
            {
                var cookies = await cw.CookieManager.GetCookiesAsync("https://" + t.Host + "/");
                foreach (var c in cookies) cw.CookieManager.DeleteCookie(c);
            }
            if (!S.ConsentAllowed(t.Host)) ToggleConsentAllow(host, t); else t.Web.CoreWebView2?.Reload();
        });
        again.Margin = new Thickness(0, 10, 0, 0);
        again.HorizontalAlignment = HorizontalAlignment.Left;
        again.ToolTip = L.T("Dzēš šīs vietnes sīkdatnes (arī pieteikšanos tajā) un rāda logu, lai izvēlies pats");
        p.Children.Add(again);
        p.Children.Add(Foot(() => pop!));
        pop = MakeFlyout(root, ConsentBadge);
        pop.IsOpen = true;
    }

    /// <summary>Visu vietņu informācija un izņēmumi vienā logā</summary>
    internal void ShowSitesWindow()
    {
        var w = new Window
        {
            Title = L.T("Vietnes"), Width = 640, Height = 620, Owner = this, ResizeMode = ResizeMode.CanResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, Background = Brushes.Transparent, FontFamily = FontFamily, FontSize = 13,
        };
        var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(12),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 } };
        card.SetResourceReference(Border.BackgroundProperty, "Popup");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var dock = new DockPanel { Margin = new Thickness(20, 16, 20, 16) };

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ht = new StackPanel();
        ht.Children.Add(UI.Text(L.T("Vietnes"), 17, "Text", FontWeights.SemiBold));
        ht.Children.Add(UI.Text(L.T("Bloķētās reklāmas, sīkdatņu un uznirstošie logi katrā vietnē. Izslēdz, ja vietne bez tā strādā labāk."), 12.5, "Dim", wrap: true, margin: new Thickness(0, 2, 0, 0)));
        head.Children.Add(ht);
        var close = UI.IconButton("\uE711", () => w.Close(), L.T("Aizvērt"));
        Grid.SetColumn(close, 1); close.VerticalAlignment = VerticalAlignment.Top;
        head.Children.Add(close);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);

        string filter = "";
        var list = new StackPanel();
        var count = UI.Text("", 12, "Dim");
        var (sbox, _) = UI.Search(L.T("Meklēt vietni"), s => { filter = s.Trim().ToLowerInvariant(); Fill(); });
        sbox.Margin = new Thickness(0, 12, 0, 8);
        DockPanel.SetDock(sbox, Dock.Top);
        dock.Children.Add(sbox);

        var foot = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        count.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(count);
        var clear = UI.HoldButton(L.T("Dzēst visu informāciju"), () =>
        {
            SiteStats.Clear(); S.SitePerms.Clear(); S.AdAllow.Clear(); S.ConsentAllow.Clear(); S.Save();
            foreach (var mw in App.Windows) { foreach (var x in mw.Tabs) _ = mw.UpdateOffScriptAsync(x); mw.UpdateBlocked(); }
            Fill();
        });
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        clear.ToolTip = L.T("Turi, lai dzēstu statistiku un visus izņēmumus");
        foot.Children.Add(clear);
        DockPanel.SetDock(foot, Dock.Bottom);
        dock.Children.Add(foot);

        // kolonnu nosaukumi virs slēdžiem
        var cols = new Grid { Margin = new Thickness(0, 0, 4, 2) };
        cols.ColumnDefinitions.Add(new ColumnDefinition());
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        var c1 = UI.Text(L.T("Reklāmas"), 11.5, "Dim"); c1.HorizontalAlignment = HorizontalAlignment.Center; Grid.SetColumn(c1, 1);
        var c2 = UI.Text(L.T("Logi"), 11.5, "Dim"); c2.HorizontalAlignment = HorizontalAlignment.Center; Grid.SetColumn(c2, 2);
        cols.Children.Add(c1); cols.Children.Add(c2);
        DockPanel.SetDock(cols, Dock.Top);
        dock.Children.Add(cols);
        var sv = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        dock.Children.Add(sv);

        void Changed()
        {
            S.Save();
            foreach (var mw in App.Windows) { foreach (var x in mw.Tabs) _ = mw.UpdateOffScriptAsync(x); mw.UpdateBlocked(); }
        }

        void Fill()
        {
            list.Children.Clear();
            var hosts = SiteStats.All.Keys.Concat(S.SitePerms.Keys).Concat(S.AdAllow).Concat(S.ConsentAllow).Distinct()
                .Where(h => filter.Length == 0 || h.Contains(filter))
                .OrderByDescending(h => S.AdAllow.Contains(h) || S.ConsentAllow.Contains(h))
                .ThenByDescending(h => SiteStats.All.TryGetValue(h, out var e) ? e.Seen : default)
                .ToList();
            count.Text = L.T("Vietnes: {0}", hosts.Count);
            if (hosts.Count == 0) list.Children.Add(UI.Text(L.T("Vēl nav informācijas"), 13, "Dim", margin: new Thickness(4, 10, 0, 0)));
            foreach (var h in hosts.Take(300))
            {
                var hh = h;
                SiteStats.All.TryGetValue(h, out var e);
                var parts = new List<string>();
                if (e != null && e.Blocked > 0) parts.Add(L.T("bloķēti {0}", e.Blocked.ToString("N0")));
                if (e?.Consent == "rejected") parts.Add(L.T("sīkdatnes noraidītas"));
                if (e?.Consent == "accepted") parts.Add(L.T("sīkdatnes apstiprinātas"));
                if (e != null && e.Popups > 0) parts.Add(L.T("logi aizvērti {0}", e.Popups));
                var row = new Grid { Margin = new Thickness(0, 0, 4, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                var tx = new StackPanel { Margin = new Thickness(4, 7, 8, 7) };
                var name = UI.Text(h, 13.5); name.TextTrimming = TextTrimming.CharacterEllipsis;
                tx.Children.Add(name);
                tx.Children.Add(UI.Text(parts.Count > 0 ? string.Join(" · ", parts) : "—", 12, "Dim"));
                row.Children.Add(tx);
                name.Cursor = Cursors.Hand; name.ToolTip = L.T("Atļaujas un paroles");
                name.MouseLeftButtonUp += (_, _) => ShowSitePanel(hh, false, null, name);
                var ad = UI.Switch(!S.AdAllow.Contains(h), v => { S.AdAllow.Remove(hh); if (!v) S.AdAllow.Add(hh); Changed(); });
                ad.ToolTip = L.T("Reklāmu bloķētājs"); ad.VerticalAlignment = VerticalAlignment.Center; ad.HorizontalAlignment = HorizontalAlignment.Center;
                Grid.SetColumn(ad, 1); row.Children.Add(ad);
                var ck = UI.Switch(!S.ConsentAllow.Contains(h), v => { S.ConsentAllow.Remove(hh); if (!v) S.ConsentAllow.Add(hh); Changed(); });
                ck.ToolTip = L.T("Aizvērt sīkdatņu un uznirstošos logus"); ck.VerticalAlignment = VerticalAlignment.Center; ck.HorizontalAlignment = HorizontalAlignment.Center;
                Grid.SetColumn(ck, 2); row.Children.Add(ck);
                var del = UI.IconButton("\uE74D", () => { SiteStats.Remove(hh); S.SitePerms.Remove(hh); S.AdAllow.Remove(hh); S.ConsentAllow.Remove(hh); Changed(); Fill(); }, L.T("Dzēst informāciju un izņēmumus"));
                del.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(del, 3); row.Children.Add(del);
                var b = new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1) };
                b.SetResourceReference(Border.BorderBrushProperty, "Divider");
                list.Children.Add(b);
            }
        }

        // jaunas vietnes izņēmums
        var (abox, ain) = UI.Search(L.T("Pievienot vietni, kur logus neaizvērt (piem., google.com)"), _ => { });
        ain.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            var v = ain.Text.Trim().ToLowerInvariant();
            if (Uri.TryCreate(v.Contains("://") ? v : "https://" + v, UriKind.Absolute, out var u) && u.Host.Contains('.'))
            {
                var host = SiteStats.Key(u.Host);
                if (!S.ConsentAllow.Contains(host)) { S.ConsentAllow.Add(host); Changed(); }
                ain.Text = ""; Fill();
            }
        };
        abox.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(abox, Dock.Bottom);
        dock.Children.Insert(dock.Children.Count - 1, abox);

        Fill();
        card.Child = dock;
        card.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == card) w.DragMove(); };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.Content = card;
        w.ShowDialog();
    }
}
