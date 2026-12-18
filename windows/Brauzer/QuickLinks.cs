using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Jaunās cilnes ātrās saites: flīzes tukšā cilnē, pievienošana, rediģēšana un imports no citiem pārlūkiem.</summary>
public partial class MainWindow
{
    /// <summary>Rāda vai paslēpj ātrās saites cilnei. Kamēr tās redzamas, WebView2 ir paslēpts (citādi tā logs būtu virspusē).</summary>
    internal void UpdateStart(BrowserTab t, bool hide = false, bool rebuild = false)
    {
        var visible = t.Frame.Visibility == Visibility.Visible;
        var show = !hide && visible && S.QuickLinksOn && !t.IsInternal && IsBlank(t.Url);
        if (show && (rebuild || t.StartLayer.Child == null)) t.StartLayer.Child = BuildStart(t);
        else if (!show && rebuild) t.StartLayer.Child = null;
        t.StartLayer.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (visible) t.Web.Visibility = show ? Visibility.Hidden : Visibility.Visible;
    }

    internal static void RefreshStarts()
    {
        foreach (var w in App.Windows) foreach (var t in w.Tabs) w.UpdateStart(t, rebuild: true);
    }

    /// <summary>Chromium pārlūki, no kuriem var paņemt ātrās saites</summary>
    static List<Importer.Source> QuickLinkSources() => Importer.Find()
        .Where(s => !s.Firefox && (File.Exists(Path.Combine(s.Profile, "Top Sites")) || File.Exists(Path.Combine(s.Profile, "Preferences")))).ToList();

    FrameworkElement BuildStart(BrowserTab t)
    {
        var edit = !SecretMode;
        var root = new Grid();
        root.SetResourceReference(Panel.BackgroundProperty, "Bg");
        var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24, 90, 24, 24), MaxWidth = 820 };
        var links = S.QuickLinks;
        if (links.Count == 0 && edit)
        {
            col.Children.Add(UI.Text(L.T("Ātrās saites"), 18, "Text", FontWeights.SemiBold, margin: new Thickness(0, 0, 0, 6)));
            var d = UI.Text(L.T("Pievieno biežāk lietotās lapas, lai tās atvērtu ar vienu klikšķi."), 13, "Dim", wrap: true, margin: new Thickness(0, 0, 0, 14));
            d.TextAlignment = TextAlignment.Center;
            col.Children.Add(d);
            var btns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var add = UI.Button(L.T("Pievienot"), () => EditQuickLink(null), "AccentBtn", "\uE710");
            add.Margin = new Thickness(4);
            btns.Children.Add(add);
            foreach (var src in QuickLinkSources().Take(4))
            {
                var b = UI.Button(L.T("Importēt no {0}", src.Name), () => ImportQuickLinks(src), glyph: "\uE8B5");
                b.Margin = new Thickness(4);
                btns.Children.Add(b);
            }
            col.Children.Add(btns);
            ((TextBlock)col.Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
        }
        else
        {
            var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            for (var i = 0; i < links.Count; i++) wrap.Children.Add(Tile(t, links[i], i, edit));
            if (edit) wrap.Children.Add(Tile(t, null, -1, true));
            col.Children.Add(wrap);
        }
        var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = col, Focusable = false };
        root.Children.Add(sv);
        if (edit)
            root.MouseRightButtonUp += (_, e) =>
            {
                if (e.Handled) return;
                var m = new ContextMenu();
                MI(m, L.T("Pievienot ātro saiti"), "\uE710", () => EditQuickLink(null));
                var srcs = QuickLinkSources();
                if (srcs.Count > 0)
                {
                    var sub = Sub(m, L.T("Importēt ātrās saites"), "\uE8B5");
                    foreach (var s in srcs) MI(sub, s.Name, "", () => ImportQuickLinks(s));
                }
                Sep(m);
                MI(m, L.T("Paslēpt ātrās saites"), "\uED1A", () => { S.QuickLinksOn = false; SettingsChanged(); Toast(L.T("Ātrās saites var ieslēgt atkal Iestatījumos → Izskats")); });
                m.IsOpen = true;
                e.Handled = true;
            };
        return root;
    }

    /// <summary>Viena flīze (q == null – poga «Pievienot»)</summary>
    FrameworkElement Tile(BrowserTab t, QuickLink? q, int index, bool edit)
    {
        var circle = new Border { Width = 52, Height = 52, CornerRadius = new CornerRadius(26), HorizontalAlignment = HorizontalAlignment.Center };
        circle.SetResourceReference(Border.BackgroundProperty, "Field");
        var title = q == null ? L.T("Pievienot") : q.Title.Length > 0 ? q.Title : HostOf(q.Url);
        if (q == null) circle.Child = UI.Icon("\uE710", 20, "Dim");
        else
        {
            var letter = UI.Text((HostOf(q.Url).Replace("www.", "") + "?")[..1].ToUpperInvariant(), 20, "Text", FontWeights.SemiBold);
            letter.HorizontalAlignment = HorizontalAlignment.Center; letter.VerticalAlignment = VerticalAlignment.Center;
            circle.Child = letter;
            void SetIcon(byte[]? png)
            {
                if (BrowserTab.ToImage(png) is { } img) circle.Child = new Image { Source = img, Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            var cached = BmFavicons.Cached(q.Url);
            if (cached != null) SetIcon(cached);
            else if (!t.Private) _ = BmFavicons.IconAsync(q.Url).ContinueWith(r => Dispatcher.BeginInvoke(() => SetIcon(r.Result)), TaskScheduler.Default);
        }
        var name = UI.Text(title, 12, q == null ? "Dim" : "Text", margin: new Thickness(0, 8, 0, 0));
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextAlignment = TextAlignment.Center;
        name.MaxWidth = 96;
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(circle);
        sp.Children.Add(name);
        var tile = new Border { Width = 108, Height = 108, Margin = new Thickness(4), CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Child = sp, Cursor = Cursors.Hand };
        if (q != null) tile.ToolTip = q.Title.Length > 0 ? q.Title + "\n" + q.Url : q.Url;
        tile.MouseEnter += (_, _) => tile.SetResourceReference(Border.BackgroundProperty, "Hover");
        tile.MouseLeave += (_, _) => tile.Background = Brushes.Transparent;
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (q == null) { EditQuickLink(null); return; }
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { OpenTab(q.Url, t.Incognito, activate: false, index: Tabs.IndexOf(t) + 1); return; }
            if (cur != t) Activate(t, focus: false);
            Navigate(q.Url);
        };
        tile.MouseUp += (_, e) =>
        {
            if (q != null && e.ChangedButton == MouseButton.Middle) { e.Handled = true; OpenTab(q.Url, t.Incognito, activate: false, index: Tabs.IndexOf(t) + 1); }
        };
        if (q != null)
            tile.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                var m = new ContextMenu();
                MI(m, L.T("Atvērt jaunā cilnē"), "\uE8A7", () => OpenTab(q.Url, t.Incognito, index: Tabs.IndexOf(t) + 1));
                if (edit)
                {
                    Sep(m);
                    MI(m, L.T("Labot"), "\uE70F", () => EditQuickLink(q));
                    MI(m, L.T("Pārvietot pa kreisi"), "\uE72B", () => MoveQuickLink(index, -1), index > 0);
                    MI(m, L.T("Pārvietot pa labi"), "\uE72A", () => MoveQuickLink(index, 1), index < S.QuickLinks.Count - 1);
                    Sep(m);
                    MI(m, L.T("Noņemt"), "\uE74D", () =>
                    {
                        S.QuickLinks.Remove(q); S.Save(); RefreshStarts();
                        Toast(L.T("Noņemts: {0}", title));
                    });
                }
                m.IsOpen = true;
            };
        return tile;
    }


    void MoveQuickLink(int i, int d)
    {
        var l = S.QuickLinks;
        if (i < 0 || i + d < 0 || i + d >= l.Count) return;
        (l[i], l[i + d]) = (l[i + d], l[i]);
        S.Save(); RefreshStarts();
    }

    /// <summary>Pievienot (q == null) vai rediģēt ātro saiti. Jaunai piedāvā pašreizējās lapas adresi.</summary>
    internal void EditQuickLink(QuickLink? q, string? url = null, string? title = null)
    {
        var body = new StackPanel();
        body.Children.Add(UI.Text(L.T("Nosaukums"), 12.5, "Dim", margin: new Thickness(0, 0, 0, 4)));
        var tb = UI.Input(q?.Title ?? title ?? "");
        body.Children.Add(tb);
        body.Children.Add(UI.Text(L.T("Adrese"), 12.5, "Dim", margin: new Thickness(0, 10, 0, 4)));
        var ub = UI.Input(q?.Url ?? url ?? "");
        body.Children.Add(ub);
        Dispatcher.BeginInvoke(() => { (ub.Text.Length == 0 ? ub : tb).Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
        if (!Dialog(q == null ? L.T("Pievienot ātro saiti") : L.T("Labot ātro saiti"), body, L.T("Saglabāt"), L.T("Atcelt"))) return;
        var u = ub.Text.Trim();
        if (u.Length == 0) return;
        if (!u.Contains("://")) u = "https://" + u;
        if (!Uri.TryCreate(u, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https")) { Toast(L.T("Nederīga adrese")); return; }
        var t = tb.Text.Trim();
        if (q == null) S.QuickLinks.Add(new QuickLink { Url = uri.ToString(), Title = t });
        else { q.Url = uri.ToString(); q.Title = t; }
        S.Save(); RefreshStarts();
    }

    internal void ImportQuickLinks(Importer.Source src, bool quiet = false)
    {
        try
        {
            var n = Importer.AddQuickLinks(Importer.ChromiumQuickLinks(src.Profile));
            if (n > 0 || !quiet) Toast(n > 0 ? L.T("{0}: pievienotas ātrās saites – {1}", src.Name, n) : L.T("{0}: jaunu ātro saišu nav", src.Name));
        }
        catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās importēt: {0}", ex.Message)); }
        RefreshStarts();
    }
}
