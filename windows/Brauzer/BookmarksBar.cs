using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Grāmatzīmju josla zem adreses joslas: mapes ar savu ikonu un krāsu, lapas ar favicon; var rādīt tikai ikonas.</summary>
public partial class MainWindow
{
    internal void RefreshBookmarksBar()
    {
        BookmarksBarBox.Visibility = S.BookmarksBar && !fullScreen ? Visibility.Visible : Visibility.Collapsed;
        if (!barDropInit) { barDropInit = true; InitBarDrop(); }
        if (!S.BookmarksBar) { BookmarksBar.ItemsSource = null; return; }
        var items = new List<UIElement>();
        barEntries = new();
        try
        {
            var entries = Store.Entries(0);
            barEntries = entries;
            foreach (var e in entries) items.Add(BarItem(e));
            BmFavicons.FetchMissing(); // grāmatzīmēm bez ikonas ielādē vietnes ikonu (vienreiz, glabājas datubāzē)
            if (entries.Count == 0)
            {
                var hint = UI.Text(L.T("Pievieno lapas grāmatzīmēm ar ☆ – tās parādīsies šeit"), 12, "Dim", margin: new Thickness(8, 4, 0, 2));
                items.Add(hint);
            }
        }
        catch { }
        BookmarksBar.ItemsSource = items;
    }

    UIElement BarItem(object e)
    {
        var icons = S.BookmarksIconsOnly;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        string name, tip;
        if (e is BmFolder f)
        {
            var fic = BmIcons.Element(f.Glyph.Length > 0 ? f.Glyph : "", 16, "Dim", f.Color.Length > 0 ? BookmarkColors.Brush(f.Color) : null);
            sp.Children.Add(fic);
            name = f.Name; tip = f.Label; // tukšs nosaukums – tikai ikona; "Tikai ikonas" mapes neskar (visām mapēm līdzīga ikona)
        }
        else
        {
            var b = (Bookmark)e;
            sp.Children.Add(BookmarkIcon(b, 18));
            name = b.Title.Length > 0 ? b.Title : b.Orig.Length > 0 ? "" : b.Url; // nosaukums izdzēsts – tikai ikona
            tip = b.Name + "\n" + b.Url;
        }
        var hideName = icons && e is Bookmark;
        if (!hideName && name.Length > 0)
        {
            var t = UI.Text(name, 12.5);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.MaxWidth = 150; t.Margin = new Thickness(7, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(t);
        }
        // mape ar savu ikonu – aiz nosaukuma maza bultiņa, lai atšķiras no saites
        if (e is BmFolder bf && bf.Glyph.Length > 0)
        {
            var chev = UI.Icon("\uE70D", 8, "Dim"); chev.Margin = new Thickness(name.Length > 0 ? 5 : 3, 2, 0, 0); chev.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(chev);
        }
        var iconOnly = hideName || name.Length == 0;
        // IconBtn stils neņem vērā Padding – atstarpes liek pašam saturam
        sp.Margin = new Thickness(iconOnly ? 6 : 8, 0, iconOnly ? 6 : 10, 0);
        var btn = new Button { Content = sp, ToolTip = tip, Height = 28, Width = double.NaN, Margin = new Thickness(0, 0, 3, 0) };
        btn.SetResourceReference(StyleProperty, "IconBtn");
        btn.FontFamily = FontFamily;
        btn.Width = double.NaN;
        System.Windows.Automation.AutomationProperties.SetName(btn, tip.Split('\n')[0]);
        btn.Click += (_, _) =>
        {
            if (e is BmFolder fo)
            {
                var m = new ContextMenu { PlacementTarget = btn, Placement = PlacementMode.Bottom };
                FillBookmarksMenu(m, fo.Id);
                if (m.Items.Count == 0) MI(m, L.T("(tukša)"), "", () => { }, false);
                Sep(m);
                MI(m, L.T("Atvērt visas cilnēs"), "", () => { foreach (var b in Store.BookmarksIn(fo.Id)) OpenTab(b.Url, cur?.Incognito == true, activate: false); });
                m.IsOpen = true;
            }
            else OpenBookmark(((Bookmark)e).Url);
        };
        btn.PreviewMouseUp += (_, ev) =>
        {
            if (ev.ChangedButton == MouseButton.Middle && e is Bookmark b) { OpenTab(b.Url, cur?.Incognito == true, activate: false); ev.Handled = true; }
            if (ev.ChangedButton == MouseButton.Right)
            {
                ev.Handled = true;
                var m = new ContextMenu { PlacementTarget = btn, Placement = PlacementMode.Bottom };
                if (e is BmFolder fo2) { var fm = SettingsPage.FolderMenu(this, fo2, () => { }); Sep(fm); MI(fm, L.T("Pārvaldīt grāmatzīmes"), "\uE8A4", () => OpenSettings("bookmarks")); fm.IsOpen = true; return; } // mapes izvēlne: ikona, krāsa, pārdēvēt, dzēst
                if (e is Bookmark bm) BookmarkActions(m, bm);
                Sep(m);
                MI(m, L.T("Pārvaldīt grāmatzīmes"), "", () => OpenSettings("bookmarks"));
                MI(m, L.T("Grāmatzīmēm tikai ikonas"), "", () => { S.BookmarksIconsOnly = !S.BookmarksIconsOnly; SettingsChanged(); }, check: S.BookmarksIconsOnly);
                MI(m, L.T("Grāmatzīmes atvērt jaunā cilnē"), "\uE8A7", () => { S.BookmarksNewTab = !S.BookmarksNewTab; S.Save(); }, check: S.BookmarksNewTab);
                MI(m, L.T("Pelēkas ikonas"), "", () => { S.BookmarksMono = !S.BookmarksMono; SettingsChanged(); }, check: S.BookmarksMono);
                MI(m, L.T("Paslēpt grāmatzīmju joslu"), "", () => { S.BookmarksBar = false; SettingsChanged(); }, keys: "Ctrl+Shift+B");
                m.IsOpen = true;
            }
        };
        BarDrag(btn, e);
        return btn;
    }

    // ---------- ievilkšana no ārpuses: saites no lapām un citām programmām, adreses josla, cilnes ----------

    bool barDropInit;
    Point siteDown; bool siteDragging;

    void InitBarDrop()
    {
        BookmarksBarBox.AllowDrop = true;
        BookmarksBarBox.DragOver += (_, ev) =>
        {
            if (ev.Data.GetDataPresent("bz-bar") || DraggedUrl(ev.Data) is null) return;
            ev.Effects = DragDropEffects.Copy | DragDropEffects.Link; ev.Handled = true;
            ShowDropMark(ev.GetPosition(BookmarksBar));
        };
        BookmarksBarBox.DragLeave += (_, _) => BmDropMark.Visibility = Visibility.Collapsed;
        BookmarksBarBox.Drop += (_, ev) =>
        {
            BmDropMark.Visibility = Visibility.Collapsed;
            if (ev.Data.GetDataPresent("bz-bar") || DraggedUrl(ev.Data) is not { } d) return;
            ev.Handled = true;
            AddBarBookmark(d.Url, d.Title, ev.GetPosition(BookmarksBar));
        };
        // adreses joslas ikonu (slēdzene) var aizvilkt uz grāmatzīmju joslu vai citu programmu
        SiteIcon.Cursor = Cursors.Hand;
        SiteIcon.PreviewMouseLeftButtonDown += (_, ev) => { siteDown = ev.GetPosition(this); SiteIcon.CaptureMouse(); };
        SiteIcon.PreviewMouseLeftButtonUp += (_, _) =>
        {
            var click = SiteIcon.IsMouseCaptured && !siteDragging;
            SiteIcon.ReleaseMouseCapture();
            if (click && cur is { IsInternal: false } t && t.Host.Length > 0) ShowSitePanel(t.Host, t.Secret, t, SiteIcon);
        };
        SiteIcon.PreviewMouseMove += (_, ev) =>
        {
            if (ev.LeftButton != MouseButtonState.Pressed || siteDragging || cur == null || IsBlank(cur.Url) || !cur.Url.StartsWith("http")) return;
            var p = ev.GetPosition(this);
            if (Math.Abs(p.X - siteDown.X) < 6 && Math.Abs(p.Y - siteDown.Y) < 6) return;
            siteDragging = true;
            SiteIcon.ReleaseMouseCapture();
            try { DragDrop.DoDragDrop(SiteIcon, UrlData(cur.Url, cur.Title), DragDropEffects.Copy | DragDropEffects.Link); }
            finally { siteDragging = false; BmDropMark.Visibility = Visibility.Collapsed; }
        };
    }

    static DataObject UrlData(string url, string title)
    {
        var d = new DataObject();
        d.SetData("bz-url", url + "\n" + title);
        d.SetData(DataFormats.UnicodeText, url);
        d.SetData("UniformResourceLocatorW", new MemoryStream(System.Text.Encoding.Unicode.GetBytes(url + "\0")));
        return d;
    }

    /// <summary>Adrese un nosaukums no ievilktajiem datiem (Brauzer, Chromium/Edge saite, Firefox, .url fails, teksts)</summary>
    static (string Url, string Title)? DraggedUrl(IDataObject d)
    {
        try
        {
            if (d.GetData("bz-url") is string bz) { var i = bz.IndexOf('\n'); return (bz[..i], bz[(i + 1)..]); }
            string? url = null, title = null;
            if (d.GetData("UniformResourceLocatorW") is MemoryStream w) url = System.Text.Encoding.Unicode.GetString(w.ToArray()).TrimEnd('\0');
            else if (d.GetData("UniformResourceLocator") is MemoryStream a) url = System.Text.Encoding.Default.GetString(a.ToArray()).TrimEnd('\0');
            else if (d.GetData("text/x-moz-url") is MemoryStream mz) { var l = System.Text.Encoding.Unicode.GetString(mz.ToArray()).TrimEnd('\0').Split('\n'); url = l[0]; if (l.Length > 1) title = l[1]; }
            else if (d.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1 && files[0].EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                url = File.ReadLines(files[0]).FirstOrDefault(x => x.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))?[4..];
                title = Path.GetFileNameWithoutExtension(files[0]);
            }
            else if (d.GetData(DataFormats.UnicodeText) is string t && t.Trim() is var tt && !tt.Contains(' ') && !tt.Contains('\n')) url = tt;
            if (url == null || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return null;
            // Chromium saitei nosaukums ir faila vārdā (<saites teksts>.url)
            if (title == null && d.GetData("FileGroupDescriptorW") is MemoryStream fg)
            {
                var b = fg.ToArray();
                if (b.Length >= 76 + 2) { var n = System.Text.Encoding.Unicode.GetString(b, 76, Math.Min(520, b.Length - 76)); n = n[..Math.Max(0, n.IndexOf('\0') is var z && z >= 0 ? z : n.Length)]; if (n.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) title = n[..^4]; }
            }
            return (u.AbsoluteUri, title ?? "");
        }
        catch { return null; }
    }

    /// <summary>Joslas vieta pēc X: (indekss starp joslas elementiem, mape, kurā ielikt, vai -1)</summary>
    (int Index, long Into, Button? Over) BarSlot(Point p)
    {
        var btns = BookmarksBar.Items.OfType<Button>().ToList();
        for (int i = 0; i < btns.Count && i < barEntries.Count; i++)
        {
            var b = btns[i];
            var x0 = b.TranslatePoint(new Point(0, 0), BookmarksBar).X;
            if (x0 > BookmarksBar.ActualWidth) break;
            var f = (p.X - x0) / Math.Max(1, b.ActualWidth);
            if (f < 0) return (i, -1, null);
            if (f <= 1)
            {
                if (barEntries[i] is BmFolder fo && f > 0.25 && f < 0.75) return (i, fo.Id, b);
                return (f < 0.5 ? i : i + 1, -1, b);
            }
        }
        return (barEntries.Count, -1, null);
    }

    void ShowDropMark(Point p)
    {
        var (idx, into, _) = BarSlot(p);
        if (into >= 0) { BmDropMark.Visibility = Visibility.Collapsed; return; }
        var btns = BookmarksBar.Items.OfType<Button>().ToList();
        double x = 0;
        if (idx < btns.Count) x = btns[idx].TranslatePoint(new Point(0, 0), BookmarksBar).X - 2;
        else if (btns.Count > 0) { var last = btns[^1]; x = last.TranslatePoint(new Point(last.ActualWidth, 0), BookmarksBar).X; }
        if (x > BookmarksBar.ActualWidth) x = BookmarksBar.ActualWidth - 2;
        System.Windows.Controls.Canvas.SetLeft(BmDropMark, Math.Max(0, x));
        BmDropMark.Visibility = Visibility.Visible;
    }

    /// <summary>Pievieno (vai pārvieto) grāmatzīmi joslā vietā, kur nomesta</summary>
    internal void AddBarBookmark(string url, string title, Point p)
    {
        var (idx, into, _) = BarSlot(p);
        var folder = into >= 0 ? into : 0;
        if (Store.IsBookmarked(url)) Store.MoveBookmark(url, folder);
        else Store.AddBookmark(url, title.Length > 0 ? title : (Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url), null, folder);
        if (into < 0)
        {
            var entries = Store.Entries(0);
            var me = entries.FirstOrDefault(x => x is Bookmark b && b.Url == url);
            if (me != null) { var old = entries.IndexOf(me); entries.Remove(me); if (old < idx) idx--; entries.Insert(Math.Clamp(idx, 0, entries.Count), me); Store.Reorder(0, entries); }
        }
        SettingsChanged();
        Toast(L.T("Pievienots grāmatzīmēm"));
    }

    /// <summary>Cilne nomesta uz grāmatzīmju joslas (punkts ekrānā) – grāmatzīme</summary>
    internal bool DropTabOnBar(BrowserTab t, Point screen)
    {
        if (!BookmarksBarBox.IsVisible || t.Secret || IsBlank(t.Url) || !t.Url.StartsWith("http")) return false;
        var p = BookmarksBarBox.PointFromScreen(screen);
        if (p.X < 0 || p.Y < 0 || p.X > BookmarksBarBox.ActualWidth || p.Y > BookmarksBarBox.ActualHeight) return false;
        AddBarBookmark(t.Url, t.Title, BookmarksBarBox.TranslatePoint(p, BookmarksBar));
        return true;
    }

    // ---------- » pārpilde un pārvilkšana ----------

    List<object> barEntries = new();

    /// <summary>Joslā neietilpušās grāmatzīmes un mapes</summary>
    void BmMore_Click(object sender, RoutedEventArgs ev)
    {
        if (FindBarPanel(BookmarksBar) is not BarPanel p) return;
        var m = new ContextMenu { PlacementTarget = BmMoreBtn, Placement = PlacementMode.Bottom };
        foreach (var e in barEntries.Skip(p.FirstHidden))
        {
            if (e is BmFolder f)
            {
                var sub = Sub(m, f.Label.Length > 0 ? f.Label : L.T("Mape"), f.Glyph.Length > 0 ? f.Glyph : "\uE8B7");
                if (f.Color.Length > 0) try { sub.Foreground = BookmarkColors.Brush(f.Color); } catch { }
                FillBookmarksMenu(sub, f.Id);
                if (sub.Items.Count == 0) MI(sub, L.T("(tukša)"), "", () => { }, false);
            }
            else if (e is Bookmark b)
            {
                var mi = MI(m, Short(b.Name, 50), "\uE774", () => OpenBookmark(b.Url));
                BookmarkItem(mi, b);
            }
        }
        m.IsOpen = true;
    }

    static BarPanel? FindBarPanel(DependencyObject d)
    {
        if (d is BarPanel b) return b;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) if (FindBarPanel(VisualTreeHelper.GetChild(d, i)) is { } r) return r;
        return null;
    }

    internal void OnBarOverflow(bool any)
    {
        BmMoreBtn.ToolTip = L.T("Citas grāmatzīmes");
        System.Windows.Automation.AutomationProperties.SetName(BmMoreBtn, L.T("Citas grāmatzīmes"));
        BarOverflowVisible(any);
    }

    void BarOverflowVisible(bool any) => BmMoreBtn.Visibility = any ? Visibility.Visible : Visibility.Collapsed;

    Point barDown; object? barDragging;

    /// <summary>Grāmatzīmi vai mapi var pārvilkt citā vietā joslā; uzvelkot uz mapes vidus – ieliek mapē</summary>
    void BarDrag(Button btn, object e)
    {
        btn.AllowDrop = true;
        btn.PreviewMouseLeftButtonDown += (_, ev) => barDown = ev.GetPosition(BookmarksBar);
        btn.PreviewMouseMove += (_, ev) =>
        {
            if (ev.LeftButton != MouseButtonState.Pressed || barDragging != null) return;
            var p = ev.GetPosition(BookmarksBar);
            if (Math.Abs(p.X - barDown.X) < 6 && Math.Abs(p.Y - barDown.Y) < 6) return;
            barDragging = e;
            try { DragDrop.DoDragDrop(btn, new DataObject("bz-bar", e), DragDropEffects.Move); }
            finally { barDragging = null; BmDropMark.Visibility = Visibility.Collapsed; }
        };
        btn.DragOver += (_, ev) =>
        {
            if (!ev.Data.GetDataPresent("bz-bar")) return;
            ev.Effects = DragDropEffects.Move; ev.Handled = true;
            var (into, after) = DropZone(btn, e, ev.GetPosition(btn));
            if (into) { BmDropMark.Visibility = Visibility.Collapsed; btn.SetResourceReference(BackgroundProperty, "Selected"); return; }
            btn.ClearValue(BackgroundProperty);
            var x = btn.TranslatePoint(new Point(after ? btn.ActualWidth : 0, 0), BookmarksBar).X;
            System.Windows.Controls.Canvas.SetLeft(BmDropMark, Math.Max(0, x - (after ? 0 : 2)));
            BmDropMark.Visibility = Visibility.Visible;
        };
        btn.DragLeave += (_, _) => btn.ClearValue(BackgroundProperty);
        btn.Drop += (_, ev) =>
        {
            btn.ClearValue(BackgroundProperty);
            BmDropMark.Visibility = Visibility.Collapsed;
            if (ev.Data.GetData("bz-bar") is not { } src || ReferenceEquals(src, e)) return;
            ev.Handled = true;
            var (into, after) = DropZone(btn, e, ev.GetPosition(btn));
            if (into && e is BmFolder target)
            {
                if (src is Bookmark sb) Store.MoveBookmark(sb.Url, target.Id);
                else if (src is BmFolder sf) Store.MoveFolder(sf.Id, target.Id);
            }
            else
            {
                var list = barEntries.Where(x => !ReferenceEquals(x, src)).ToList();
                var i = list.FindIndex(x => ReferenceEquals(x, e));
                if (i < 0) return;
                list.Insert(after ? i + 1 : i, src);
                Store.Reorder(0, list);
            }
            SettingsChanged();
        };
    }

    /// <summary>Kur nomest: mapes vidū – mapē; citur – pirms vai pēc elementa</summary>
    static (bool Into, bool After) DropZone(Button btn, object target, Point p)
    {
        var f = p.X / Math.Max(1, btn.ActualWidth);
        if (target is BmFolder && f > 0.25 && f < 0.75) return (true, false);
        return (false, f >= 0.5);
    }

    static readonly Dictionary<System.Windows.Media.Imaging.BitmapSource, System.Windows.Media.Imaging.BitmapSource> grayCache = new();
    static bool grayDark = Theme.IsDark;

    /// <summary>Ikonas pelēkā versija (caurspīdīgums saglabājas)</summary>
    /// <summary>Grāmatzīmes atvēršana: Ctrl – fona cilnē; iestatījums "jaunā cilnē" – jaunā aktīvā cilnē; citādi pašreizējā</summary>
    internal void OpenBookmark(string url)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) OpenTab(url, cur?.Incognito == true, activate: false);
        else if (S.BookmarksNewTab && cur != null && !IsBlank(cur.Url)) OpenTab(url, cur.Incognito, activate: true, index: Tabs.IndexOf(cur) + 1);
        else Navigate(url);
    }

    /// <summary>Grāmatzīme izvēlnē: ikona (asa, nedaudz lielāka), adrese uzbraucot, ripulīša klikšķis – fona cilnē</summary>
    internal void BookmarkItem(MenuItem mi, Bookmark b)
    {
        mi.Icon = BookmarkIcon(b, 18);
        mi.ToolTip = b.Url;
        // labais klikšķis – grāmatzīmes darbības (MenuItem citādi to uztver kā klikšķi un atver lapu)
        mi.PreviewMouseRightButtonDown += (_, ev) => ev.Handled = true;
        mi.PreviewMouseRightButtonUp += (_, ev) =>
        {
            ev.Handled = true;
            for (DependencyObject? p = mi; p != null; p = p is FrameworkElement fe ? fe.Parent ?? VisualTreeHelper.GetParent(p) : VisualTreeHelper.GetParent(p))
                if (p is ContextMenu cm) { cm.IsOpen = false; break; }
            var m = new ContextMenu { Placement = PlacementMode.MousePoint };
            BookmarkActions(m, b);
            m.IsOpen = true;
        };
        mi.PreviewMouseUp += (_, ev) =>
        {
            if (ev.ChangedButton != MouseButton.Middle) return;
            ev.Handled = true;
            OpenTab(b.Url, cur?.Incognito == true, activate: false);
            for (DependencyObject? p = mi; p != null; p = p is FrameworkElement fe ? fe.Parent ?? VisualTreeHelper.GetParent(p) : VisualTreeHelper.GetParent(p))
                if (p is ContextMenu cm) { cm.IsOpen = false; break; }
        };
    }

    /// <summary>Grāmatzīmes darbības (joslā un izvēlnēs – labais klikšķis)</summary>
    void BookmarkActions(ItemsControl m, Bookmark bm)
    {
        MI(m, L.T("Atvērt jaunā cilnē"), "", () => OpenTab(bm.Url));
        if (!SecretMode) MI(m, L.T("Atvērt inkognito cilnē"), "", () => OpenTab(bm.Url, incognito: true));
        BookmarkIconItems(m, this, bm);
        MI(m, L.T("Pārdēvēt"), "", () => { var n = Prompt(L.T("Nosaukums"), bm.Title, L.T("Atstāj tukšu – joslā būs tikai ikona, sākotnējais nosaukums saglabāsies")); if (n != null) { Store.RenameBookmark(bm.Url, n); SettingsChanged(); } });
        MI(m, L.T("Mainīt adresi…"), "\uE70F", () =>
        {
            var u = Prompt(L.T("Adrese"), bm.Url, "")?.Trim();
            if (string.IsNullOrEmpty(u) || u == bm.Url) return;
            if (!u.Contains("://")) u = "https://" + u;
            if (!Uri.TryCreate(u, UriKind.Absolute, out _) || Store.IsBookmarked(u)) { Toast(L.T("Šāda grāmatzīme jau ir vai adrese nav derīga")); return; }
            Store.SetBookmarkUrl(bm.Url, u); SettingsChanged();
        });
        MI(m, L.T("Dzēst"), "", () => { Store.DeleteBookmark(bm.Url); SettingsChanged(); });
    }

    /// <summary>Grāmatzīmes ikona: sava (SVG), vietnes ikona vai, ja tādas nav, globuss</summary>
    internal FrameworkElement BookmarkIcon(Bookmark b, double size)
    {
        if (b.Glyph.Length > 0) return BmIcons.Element(b.Glyph, size - 2, "Text");
        if (BrowserTab.ToImage(b.Icon ?? BmFavicons.Cached(b.Url)) is { } img) return BmImage(img, size);
        return UI.Icon("\uE774", size - 2, "Text");
    }

    /// <summary>Izvēlnē: "Ikona…" (sava SVG vai simpleicons.org) un "Vietnes ikona" (atiestatīt)</summary>
    internal static void BookmarkIconItems(ItemsControl m, Window owner, Bookmark b, Action? after = null)
    {
        MI(m, L.T("Ikona…"), "\uE8B9", () =>
        {
            if (IconPicker.Show(owner, b.Glyph, L.T("Grāmatzīmes ikona")) is { } g) { Store.SetBookmarkGlyph(b.Url, g); after?.Invoke(); SettingsChanged(); }
        });
        if (b.Glyph.Length > 0) MI(m, L.T("Vietnes ikona"), "\uE72C", () => { Store.SetBookmarkGlyph(b.Url, ""); after?.Invoke(); SettingsChanged(); });
    }

    /// <summary>Grāmatzīmes ikona: augstas kvalitātes mērogošana, pelēkā versija pēc iestatījuma</summary>
    Image BmImage(System.Windows.Media.Imaging.BitmapSource img, double size)
    {
        var im = new Image { Source = S.BookmarksMono ? Gray(img) : img, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
        RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
        return im;
    }

    internal static System.Windows.Media.Imaging.BitmapSource Gray(System.Windows.Media.Imaging.BitmapSource src)
    {
        if (grayCache.TryGetValue(src, out var c) && grayDark == Theme.IsDark) return c;
        if (grayDark != Theme.IsDark) { grayCache.Clear(); grayDark = Theme.IsDark; }
        var b = new System.Windows.Media.Imaging.FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = b.PixelWidth, h = b.PixelHeight, stride = w * 4;
        var px = new byte[h * stride];
        b.CopyPixels(px, stride, 0);
        // pelēks, bet labi saskatāms: tumšā tēmā tumšas ikonas apgriež gaišas (un otrādi), kontrastu pastiprina
        double sum = 0, n = 0;
        for (var i = 0; i < px.Length; i += 4) if (px[i + 3] > 64) { sum += 0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2]; n++; }
        var avg = n > 0 ? sum / n : 128;
        var invert = Theme.IsDark ? avg < 110 : avg > 170;
        for (var i = 0; i < px.Length; i += 4)
        {
            var y = 0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2];
            if (invert) y = 255 - y;
            y = Theme.IsDark ? 90 + y * 165 / 255 : y * 150 / 255; // tumšā fonā 90…255, gaišā 0…150
            px[i] = px[i + 1] = px[i + 2] = (byte)y;
        }
        var res = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
        res.Freeze();
        if (grayCache.Count > 500) grayCache.Clear();
        return grayCache[src] = res;
    }
}

/// <summary>Grāmatzīmju joslas panelis: elementi rindā, kas neietilpst – paslēpti (tos rāda » poga)</summary>
public class BarPanel : Panel
{
    public int FirstHidden { get; private set; } = int.MaxValue;

    protected override Size MeasureOverride(Size avail)
    {
        double w = 0, h = 0;
        foreach (UIElement c in InternalChildren) { c.Measure(new Size(double.PositiveInfinity, avail.Height)); w += c.DesiredSize.Width; h = Math.Max(h, c.DesiredSize.Height); }
        return new Size(double.IsInfinity(avail.Width) ? w : Math.Min(w, avail.Width), h);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0; int hidden = int.MaxValue;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var c = InternalChildren[i]; var cw = c.DesiredSize.Width;
            if (hidden == int.MaxValue && x + cw <= final.Width + 0.5) { c.Arrange(new Rect(x, 0, cw, final.Height)); x += cw; }
            else { if (hidden == int.MaxValue) hidden = i; c.Arrange(new Rect(final.Width + 10000, 0, cw, final.Height)); } // ārpus redzamās daļas (ItemsControl apgriež)
        }
        if (hidden != FirstHidden)
        {
            FirstHidden = hidden;
            var any = hidden != int.MaxValue;
            Dispatcher.BeginInvoke(() => { if (Window.GetWindow(this) is MainWindow w) w.OnBarOverflow(any); });
        }
        return final;
    }
}
