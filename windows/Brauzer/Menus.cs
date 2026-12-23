using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>
/// Divas izvēlnes: zem logo – Brauzer pašu funkcijas (lasīšana, uzdevumu pārvaldnieks, sekošana, taupīšana, rādīšanas iespējas);
/// labajā malā (≡) – parastās pārlūka darbības (cilnes, logi, vēsture, lejupielādes, drukāšana, iestatījumi).
/// </summary>
public partial class MainWindow
{
    // Logo: klikšķis atver izvēlni, bet nospiest un vilkt – pārvieto logu
    Point? logoDown; bool logoDragged;
    void Logo_Down(object sender, MouseButtonEventArgs e) { logoDown = e.GetPosition(this); logoDragged = false; }
    void Logo_Move(object sender, MouseEventArgs e)
    {
        if (logoDown is not Point p0 || e.LeftButton != MouseButtonState.Pressed) { logoDown = null; return; }
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - p0.X) < 5 && Math.Abs(p.Y - p0.Y) < 5) return;
        logoDown = null; logoDragged = true;
        LogoBtn.ReleaseMouseCapture();
        if (WindowState == WindowState.Maximized)
        {
            // No maksimizēta loga: atjauno un novieto tā, lai logo paliek zem peles
            var scr = PointToScreen(p); var dpi = VisualTreeHelper.GetDpi(this);
            WindowState = WindowState.Normal;
            Left = scr.X / dpi.DpiScaleX - p0.X; Top = scr.Y / dpi.DpiScaleY - p0.Y;
        }
        try { DragMove(); } catch (InvalidOperationException) { }
    }

    void LogoMenu_Click(object sender, RoutedEventArgs e)
    {
        if (logoDragged) { logoDragged = false; return; }
        var m = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
        var t = cur;
        var page = t != null && !t.IsInternal && !IsBlank(t.Url);

        MI(m, L.T("Lasi man priekšā"), "", () => ReadAloud(t!), page);
        MI(m, t?.ReaderUrl.Length > 0 ? L.T("Aizvērt lasīšanas režīmu") : L.T("Lasīšanas režīms"), "", () => ToggleReader(t!), page);
        MI(m, L.T("Tulkot lapu"), "\uE8C1", () => TranslatePage(t!), page);
        MI(m, L.T("Tulkotājs"), "", () => ShowTranslator(), true);
        MI(m, L.T("Skaņa un video…"), "\uE767", ShowMediaDeck, page);
        var tv = Sub(m, L.T("Straumēt uz TV"), "\uEC15");
        if (Casting) MI(tv, L.T("TV pults"), "\uE768", ShowCastRemote);
        MI(tv, L.T("Fails no datora…"), "\uE8E5", CastFile);
        if (t?.Media.Any(x => x.Kind is "video" or "hls" or "audio") == true) MI(tv, L.T("Video no šīs lapas…"), "\uE714", () => Media_Click(MediaBtn, new RoutedEventArgs()));
        if (S.PageDark == 2 && page) MI(m, L.T("Tumšais režīms šajā vietnē"), "\uE708", () => ToggleDarkHere(t!), true, check: !DarkOffHere(t!));
        var ft = Sub(m, L.T("Faila rīki"), "\uE8B7");
        if (Converter.On(cur?.Incognito == true)) MI(ft, L.T("Konvertēt failus…"), "\uE8AB", () => Converter.Run(this, c => c.Pick(this)));
        MI(ft, L.T("Notīrīt faila metadatus…"), "\uE72E", () => FileTools.CleanPick(this));
        MI(ft, L.T("Faila kontrolsumma…"), "\uE9D5", () => FileTools.ChecksumPick(this));
        MI(m, L.T("Bloķēt elementu"), "\uEA18", StartPicker, page);
        var hidden = page ? HiddenHere(t!) : new();
        if (hidden.Count > 0)
        {
            var hs = Sub(m, L.T("Paslēptie elementi šeit ({0})", hidden.Count), "\uE7B3");
            foreach (var (h, sel) in hidden)
                MI(hs, Short(sel, 60), "\uE7B3", () => { _ = UnhideAsync(h, sel, t); Toast(L.T("Elements atkal redzams")); });
            Sep(hs);
            MI(hs, L.T("Labot lapā…"), "\uE70F", () => _ = RunHideEditorAsync(t!));
            MI(hs, L.T("Rādīt visus"), "", () => { foreach (var h in hidden.Select(x => x.Host).Distinct()) _ = UnhideAsync(h, null, t); Toast(L.T("Elements atkal redzams")); });
        }
        MI(m, L.T("Uzdevumu pārvaldnieks"), "", OpenTaskManager, keys: "Shift+Esc");

        MI(m, L.T("Pievienot ātrajām saitēm"), "\uE840", () => EditQuickLink(null, t!.Url, t.Title), page && !SecretMode);
        var watched = page && Store.IsWatched(t!.Url);
        MI(m, watched ? L.T("Pārtraukt sekot šai lapai") : L.T("Sekot lapas izmaiņām"), "", () => ToggleWatch(t!), page && !t!.Private);
        var ws = Store.Watches();
        var changed = ws.Count(w => w.Changed);
        var sub = Sub(m, changed > 0 ? L.T("Sekotās lapas ({0} mainījušās)", changed) : L.T("Sekotās lapas"), "");
        if (ws.Count == 0) MI(sub, L.T("Vēl nesekojat nevienai lapai"), "", () => { }, false);
        foreach (var w in ws)
            MI(sub, Short(w.Title.Length > 0 ? w.Title : w.Url, 46) + (w.Changed ? "  •" : ""), w.Changed ? "" : "", () => { Store.SeenWatch(w.Url); OpenTab(w.Url); });
        if (ws.Count > 0) { Sep(sub); MI(sub, L.T("Pārbaudīt tagad"), "", () => _ = Watcher.CheckAllAsync(force: true)); }

        Sep(m);
        MI(m, L.T("Iemidzināt fona cilnes"), "", () => SleepBackground(force: true));
        var saver = Sub(m, L.T("Taupības režīms"), "");
        string[] modes = { L.T("Izslēgts"), L.T("Līdzsvarots"), L.T("Maksimālais") };
        for (int i = 0; i < 3; i++)
        {
            var k = i;
            MI(saver, modes[i], "", () => { S.Saver = k; SettingsChanged(); ApplySaver(); }, check: S.Saver == i);
        }
        Sep(m);
        var rowsMenu = Sub(m, L.T("Ciļņu rindas"), "\uE8A9");
        string[] rowNames = { L.T("Viena rinda"), L.T("Līdz 2 rindām"), L.T("Līdz 3 rindām"), L.T("Līdz 4 rindām") };
        for (int r = 1; r <= 4; r++)
        {
            var k = r;
            MI(rowsMenu, rowNames[r - 1], "", () => { S.TabRows = k; SettingsChanged(); }, check: Math.Clamp(S.TabRows, 1, 4) == r);
        }
        MI(m, L.T("Cilnes noslodze, uzbraucot ar peli"), "", () => { S.TabStats = !S.TabStats; SettingsChanged(); }, check: S.TabStats);
        MI(m, L.T("Rādīt CPU un RAM"), "", () => { S.ShowPerf = !S.ShowPerf; SettingsChanged(); }, check: S.ShowPerf);
        MI(m, L.T("Brīdināt par lielu slodzi"), "", () => { S.HeavyWarn = !S.HeavyWarn; SettingsChanged(); }, check: S.HeavyWarn);
        MI(m, L.T("Grāmatzīmju josla"), "", () => { S.BookmarksBar = !S.BookmarksBar; SettingsChanged(); }, keys: "Ctrl+Shift+B", check: S.BookmarksBar);
        Sep(m);
        MI(m, L.T("Iestatījumi"), "", () => OpenSettings(), keys: "Ctrl+,");
        MI(m, L.T("Par Brauzer"), "", () => OpenSettings("about"));
        m.IsOpen = true;
    }

    void Menu_Click(object sender, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
        var t = cur;
        var hasPage = t?.Web.CoreWebView2 != null && !t.IsInternal && !IsBlank(t.Url);

        HoldForSecret(MI(m, L.T("Jauna cilne"), "", () => OpenTab("", IncognitoWindow), keys: "Ctrl+T"));
        // Parastajā režīmā nekas neliecina, ka slepenais režīms eksistē (atver, turot "+" vai "Jauna cilne" 3 s)
        if (secret) MI(m, L.T("Iziet no slepenā režīma"), "\uE72E", () => SetSecret(false, animate: true));
        if (!secret) MI(m, L.T("Jauna inkognito cilne"), "", () => OpenTab("", incognito: true), keys: "Ctrl+Shift+N");
        MI(m, L.T("Jauns logs"), "", () => App.NewWindow(), keys: "Ctrl+N");
        MI(m, L.T("Jauns inkognito logs"), "", () => App.NewWindow(incognito: true));
        MI(m, L.T("Atvērt šo cilni jaunā logā"), "", () => MoveToNewWindow(t!), t != null && Tabs.Count > 1 && !t.Secret);
        MI(m, L.T("Atvērt aizvērto cilni"), "", ReopenClosed, CanReopen, "Ctrl+Shift+T");
        Sep(m);
        MI(m, L.T("Vēsture"), "", () => TogglePanel("history"), keys: "Ctrl+H");
        if (Sync.On && !SecretMode && Sync.Received.Count > 0)
        {
            var unseen = Sync.Unseen;
            var rs = Sub(m, L.T("Atsūtītās saites") + (unseen > 0 ? "  ● " + unseen : ""), "\uE896");
            foreach (var r in Sync.Received)
            {
                var rr = r;
                var ti = rr.Title.Length > 0 ? rr.Title : rr.Url;
                MI(rs, (ti.Length > 60 ? ti[..57] + "…" : ti) + "  ·  " + rr.From, "", () => { Sync.RemoveReceived(rr.Key); OpenTab(rr.Url); });
            }
            Sep(rs);
            MI(rs, L.T("Notīrīt"), "", () => Sync.RemoveReceived(null));
            Sync.MarkSeen();
        }
        if (Sync.On && !SecretMode && Sync.OtherTabs.Count > 0)
        {
            var ot = Sub(m, L.T("Cilnes citās ierīcēs"), "");
            foreach (var d in Sync.OtherTabs.OrderByDescending(x => x.Time))
            {
                var ds = Sub(ot, d.Name + "  (" + d.Tabs.Count + ")", d.Platform == "android" ? "" : "");
                foreach (var (u, ti) in d.Tabs.Take(60)) { var url = u; MI(ds, ti.Length > 0 ? (ti.Length > 60 ? ti[..57] + "…" : ti) : url, "", () => OpenTab(url)); }
                if (d.Tabs.Count > 1) { Sep(ds); MI(ds, L.T("Atvērt visas"), "", () => { foreach (var (u, _) in d.Tabs) OpenTab(u, activate: false); }); }
            }
        }
        var bm = Sub(m, L.T("Grāmatzīmes"), "");
        FillBookmarksMenu(bm, 0);
        if (bm.Items.Count > 0) Sep(bm);
        MI(bm, L.T("Pievienot grāmatzīmēm"), "", ToggleBookmark, hasPage && !Store.IsBookmarked(t!.Url), "Ctrl+D");
        MI(bm, L.T("Pārvaldīt grāmatzīmes"), "", () => OpenSettings("bookmarks"), keys: "Ctrl+Shift+O");
        MI(m, L.T("Saglabātās paroles"), "", () => OpenSettings("passwords"));
        MI(m, L.T("Lejupielādes"), "", ShowDownloads, keys: "Ctrl+J");
        MI(m, L.T("Paplašinājumi"), "", () => OpenSettings("extensions"));
        MI(m, L.T("Izstrādātāja rīki"), "\uEC7A", () => _ = ToggleDevBoxAsync(t), keys: "Ctrl+Shift+D");
        MI(m, L.T("Ekrāna izmēri"), "\uE7F4", () => ToggleResponsive(t), hasPage, "Ctrl+Shift+M");
        Sep(m);
        var zoom = Sub(m, L.T("Tālummaiņa") + (hasPage ? $"  {Math.Round(t!.Web.ZoomFactor * 100)} %" : ""), "");
        MI(zoom, L.T("Tuvināt"), "", () => t!.Web.ZoomFactor = Math.Min(5, t.Web.ZoomFactor + 0.1), hasPage, "Ctrl++");
        MI(zoom, L.T("Tālināt"), "", () => t!.Web.ZoomFactor = Math.Max(0.25, t.Web.ZoomFactor - 0.1), hasPage, "Ctrl+−");
        MI(zoom, L.T("Atiestatīt (100 %)"), "", () => t!.Web.ZoomFactor = 1, hasPage, "Ctrl+0");
        MI(m, L.T("Drukāt…"), "", () => t?.Web.CoreWebView2?.ShowPrintUI(), hasPage, "Ctrl+P");
        MI(m, L.T("Kopīgot ar QR kodu"), "\uED14", () => ShareQr(t), hasPage);
        MI(m, L.T("Saglabāt lapu kā PDF…"), "", () => SavePdf(t!), hasPage);
        MI(m, L.T("Pilnekrāns"), "", () => SetFullScreen(!fullScreen), keys: "F11");
        Sep(m);
        MI(m, L.T("Iestatījumi"), "", () => OpenSettings(), keys: "Ctrl+,");
        MI(m, L.T("Par Brauzer"), "", () => OpenSettings("about"));
        MI(m, L.T("Iziet"), "", () => { foreach (var w in App.Windows.ToList()) w.Close(); });
        m.IsOpen = true;
    }

    /// <summary>Grāmatzīmju apakšizvēlne (mapes – kā apakšizvēlnes)</summary>
    void FillBookmarksMenu(ItemsControl parent, long folder, int depth = 0)
    {
        foreach (var f in Store.Folders(folder))
        {
            var sub = Sub(parent, f.Label, f.Glyph.Length > 0 ? f.Glyph : "");
            if (f.Color.Length > 0) try { sub.Foreground = BookmarkColors.Brush(f.Color); } catch { }
            if (depth < 4) FillBookmarksMenu(sub, f.Id, depth + 1);
            if (sub.Items.Count == 0) MI(sub, L.T("(tukša)"), "", () => { }, false);
        }
        foreach (var b in Store.BookmarksIn(folder).Take(40))
        {
            var mi = MI(parent, Short(b.Name, 50), "", () => OpenBookmark(b.Url));
            BookmarkItem(mi, b);
        }
    }

    async void SavePdf(BrowserTab t)
    {
        var d = new Microsoft.Win32.SaveFileDialog
        {
            FileName = MakeFileName(t.Title) + ".pdf", Filter = "PDF|*.pdf", InitialDirectory = S.Downloads,
        };
        if (d.ShowDialog(this) != true || t.Web.CoreWebView2 == null) return;
        var ok = await t.Web.CoreWebView2.PrintToPdfAsync(d.FileName);
        Toast(ok ? L.T("Saglabāts: {0}", System.IO.Path.GetFileName(d.FileName)) : L.T("Neizdevās saglabāt"));
    }

    internal static string MakeFileName(string s)
    {
        foreach (var c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, ' ');
        s = s.Trim();
        return s.Length == 0 ? "Brauzer" : s.Length > 80 ? s[..80] : s;
    }
}
