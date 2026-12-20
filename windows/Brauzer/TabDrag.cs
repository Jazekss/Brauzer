using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Brauzer;

/// <summary>
/// Ciļņu un grupu pārvilkšana:
/// - cilne seko kursoram, pārējās gludi atbrīvo vietu;
/// - cilne iekļūst grupā / iziet no tās jau vilkšanas laikā (rāmis parāda, kur tā nonāks);
/// - grupu velk aiz tās nosaukuma – visa grupa pārvietojas kopā un nekad neapvienojas ar citu grupu;
/// - izvelkot vairāk nekā 30 px ārpus ciļņu zonas, cilne "atlīp" no joslas un seko pelei kā attēls ar lapas priekšskatu;
///   atlaižot citā logā tā tur "piezemējas", atlaižot ārpus logiem – atveras jaunā logā.
/// Animācijas (izņemot pie peles pielipušo cilni) izslēdzas stingrajā taupīšanas režīmā.
/// </summary>
public partial class MainWindow
{
    internal bool Animations => S.Saver < 2;

    BrowserTab? pressTab; TabGroup? pressGroup; Point pressAt; bool dragging, detached, pressOnChip;
    List<BrowserTab> dragSet = new();
    readonly Dictionary<BrowserTab, Point> dragOrigin = new();
    Point grabOffset;
    TabGhost? ghost;
    const double TearMargin = 30;

    FrameworkElement? Container(BrowserTab t) => TabStrip.ItemContainerGenerator.ContainerFromItem(t) as FrameworkElement;

    /// <summary>Konteinera vieta joslā bez pārvietošanas transformācijas</summary>
    Point LayoutPos(FrameworkElement c)
    {
        var p = c.TranslatePoint(new Point(0, 0), TabStrip);
        if (c.RenderTransform is TranslateTransform ct) { p.X -= ct.X; p.Y -= ct.Y; }
        return p;
    }

    void InitTabDrag()
    {
        TabStrip.MouseMove += Strip_MouseMove;
        TabStrip.MouseLeftButtonUp += Strip_MouseUp;
        TabStrip.LostMouseCapture += (_, _) => { if (pressTab != null) EndDrag(null); };
    }

    void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not BrowserTab t) return;
        if (e.ChangedButton == MouseButton.Middle) { CloseTab(t); e.Handled = true; return; }
        if (e.ChangedButton == MouseButton.Right) { ShowTabMenu(t); e.Handled = true; return; }
        if (e.ChangedButton != MouseButton.Left) return;
        Activate(t);
        // Vienīgā grupas cilne pārvietojas kopā ar grupu (citādi grupa "pazustu")
        var solo = t.Group != null && Tabs.Count(x => x.Group == t.Group) == 1 ? t.Group : null;
        StartPress(t, solo, e);
    }

    void GroupChip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (((FrameworkElement)sender).DataContext is not BrowserTab { Group: { } g } t) return;
        StartPress(t, g, e);
        pressOnChip = true;
    }

    void StartPress(BrowserTab t, TabGroup? g, MouseButtonEventArgs e)
    {
        pressTab = t; pressGroup = g; dragging = false; detached = false; pressOnChip = false;
        pressAt = e.GetPosition(TabStrip);
        TabStrip.CaptureMouse();
        e.Handled = true;
    }

    void Strip_MouseMove(object sender, MouseEventArgs e)
    {
        if (pressTab == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(e); return; }
        var p = e.GetPosition(TabStrip);
        if (!dragging)
        {
            if (Math.Abs(p.X - pressAt.X) < 6 && Math.Abs(p.Y - pressAt.Y) < 12) return;
            dragging = true;
            dragSet = pressGroup != null ? Tabs.Where(x => x.Group == pressGroup).ToList() : new() { pressTab };
            dragOrigin.Clear();
            foreach (var x in dragSet)
                if (Container(x) is { } c) { dragOrigin[x] = LayoutPos(c); Panel.SetZIndex(c, 10); }
            grabOffset = dragOrigin.TryGetValue(dragSet[0], out var o0) ? new Point(pressAt.X - o0.X, pressAt.Y - o0.Y) : new Point(20, 15);
        }

        // Izvilkšana ārpus ciļņu zonas (ar 30 px rezervi uz visām pusēm)
        var a = e.GetPosition(TabArea);
        var w = e.GetPosition(this);
        var outside = a.Y < -TearMargin || a.Y > TabArea.ActualHeight + TearMargin || w.X < -TearMargin || w.X > ActualWidth + TearMargin;
        var inside = a.Y > -TearMargin / 2 && a.Y < TabArea.ActualHeight + TearMargin / 2 && w.X > -TearMargin / 2 && w.X < ActualWidth + TearMargin / 2;
        if (!detached && outside && CanDetach()) Detach();
        else if (detached && inside) Reattach();

        if (detached) { MoveGhost(); return; }

        ReorderDrag(p);
        if (pressGroup == null) UpdateDragGroup(p);
        FollowCursor(p);
    }

    bool CanDetach()
    {
        if (dragSet.Any(x => x.Secret)) return false;
        return Tabs.Count > dragSet.Count || App.Windows.Count > 1;
    }

    /// <summary>Velkamās cilnes seko kursoram (pārējo vietas mainās ar animāciju)</summary>
    void FollowCursor(Point p)
    {
        var dx = p.X - pressAt.X;
        var dy = (tabPanel?.Rows ?? 1) > 1 ? p.Y - pressAt.Y : 0;
        foreach (var x in dragSet)
        {
            if (Container(x) is not { } c || !dragOrigin.TryGetValue(x, out var o)) continue;
            var lp = LayoutPos(c);
            c.RenderTransform = new TranslateTransform(o.X + dx - lp.X, dy == 0 ? 0 : o.Y + dy - lp.Y);
        }
    }

    // ---------- Pārkārtošana ----------

    /// <summary>Vienība, ko velkamā kopa "apiet": viena cilne vai vesela grupa (velkot grupu / sakļauta grupa)</summary>
    (int From, int To) UnitAt(int k)
    {
        var g = Tabs[k].Group;
        if (g == null || (pressGroup == null && !g.Collapsed)) return (k, k);
        int a = k, b = k;
        while (a > 0 && Tabs[a - 1].Group == g) a--;
        while (b < Tabs.Count - 1 && Tabs[b + 1].Group == g) b++;
        return (a, b);
    }

    Rect? UnitRect(int from, int to)
    {
        Rect? r = null;
        for (int k = from; k <= to; k++)
        {
            if (Tabs[k].Hidden && k != from) continue;
            if (Container(Tabs[k]) is not { } c || c.ActualWidth < 1) continue;
            var rr = new Rect(LayoutPos(c), new Size(c.ActualWidth, c.ActualHeight));
            r = r is { } x ? Rect.Union(x, rr) : rr;
        }
        return r;
    }

    void ReorderDrag(Point p)
    {
        var first = Tabs.IndexOf(dragSet[0]);
        var last = first + dragSet.Count - 1;
        if (first < 0) return;
        var single = pressGroup == null;
        var dx = p.X - pressAt.X;
        double probeL = p.X, probeR = p.X;
        if (!single && dragOrigin.TryGetValue(dragSet[0], out var o1) && dragOrigin.TryGetValue(dragSet[^1], out var o2) && Container(dragSet[^1]) is { } lc)
        { probeL = o1.X + dx; probeR = o2.X + lc.ActualWidth + dx; }
        bool SameRow(Rect r) => (tabPanel?.Rows ?? 1) <= 1 || (p.Y >= r.Top - 4 && p.Y <= r.Bottom + 4);
        bool PinOk(int k) => Tabs[k].Pinned == dragSet[0].Pinned;

        // pa labi
        if (last + 1 < Tabs.Count && PinOk(last + 1))
        {
            var (u0, u1) = UnitAt(last + 1);
            if (UnitRect(u0, u1) is { } r && SameRow(r) && probeR > r.X + r.Width / 2)
            {
                Flip(() => { for (int k = 0; k <= u1 - u0; k++) Tabs.Move(u0 + k, first + k); });
                return;
            }
        }
        // pa kreisi
        if (first > 0 && PinOk(first - 1))
        {
            var (u0, u1) = UnitAt(first - 1);
            if (UnitRect(u0, u1) is { } r && SameRow(r) && probeL < r.X + r.Width / 2)
            {
                Flip(() => { for (int k = 0; k <= u1 - u0; k++) Tabs.Move(u0, last); });
                return;
            }
        }
        // vairākās rindās: pāreja uz citu rindu – vieta pēc tās cilnes, virs kuras ir kursors
        if (single && (tabPanel?.Rows ?? 1) > 1)
        {
            for (int k = 0; k < Tabs.Count; k++)
            {
                if (k == first || !PinOk(k) || Tabs[k].Hidden) continue;
                if (Container(Tabs[k]) is not { } c) continue;
                var r = new Rect(LayoutPos(c), new Size(c.ActualWidth, c.ActualHeight));
                if (!r.Contains(p)) continue;
                var to = p.X > r.X + r.Width / 2 ? (k > first ? k : k + 1) : (k > first ? k - 1 : k);
                to = Math.Clamp(to, 0, Tabs.Count - 1);
                if (to != first) Flip(() => Tabs.Move(first, to));
                return;
            }
        }
    }

    /// <summary>Kustina cilnes un gludi pārbīda pārējās no vecās vietas uz jauno</summary>
    void Flip(Action change)
    {
        var before = new Dictionary<BrowserTab, Point>();
        foreach (var o in Tabs)
            if (!dragSet.Contains(o) && Container(o) is { } c) before[o] = LayoutPos(c);
        change();
        UpdateGroups();
        TabStrip.UpdateLayout();
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        foreach (var (o, old) in before)
        {
            if (Container(o) is not { } c) continue;
            var (cx, cy) = c.RenderTransform is TranslateTransform ct ? (ct.X, ct.Y) : (0, 0);
            var now = LayoutPos(c);
            if (Math.Abs(old.X - now.X) < 1 && Math.Abs(old.Y - now.Y) < 1) continue;
            if (!Animations) { c.RenderTransform = Transform.Identity; continue; }
            var tt = new TranslateTransform(old.X - now.X + cx, old.Y - now.Y + cy);
            c.RenderTransform = tt;
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
        }
    }

    /// <summary>
    /// Vienas cilnes grupa vilkšanas laikā: starp vienas grupas cilnēm – grupā;
    /// pie grupas malas – grupā, ja cilne iebīdīta grupas virzienā (vairāk par 20 % platuma).
    /// </summary>
    void UpdateDragGroup(Point p)
    {
        var t = dragSet[0];
        if (t.Pinned) return;
        var i = Tabs.IndexOf(t);
        var lg = i > 0 ? Tabs[i - 1].Group : null;
        var rg = i < Tabs.Count - 1 ? Tabs[i + 1].Group : null;
        if (lg?.Collapsed == true) lg = null;
        if (rg?.Collapsed == true) rg = null;
        TabGroup? want;
        if (lg != null && lg == rg) want = lg;
        else
        {
            var d = 0.0;
            if (Container(t) is { } c && c.ActualWidth > 0 && dragOrigin.TryGetValue(t, out var o))
                d = (o.X + p.X - pressAt.X - LayoutPos(c).X) / Math.Max(40, TabWidth);
            want = t.Group == lg || t.Group == rg ? t.Group : null;
            if (lg != null && d < -0.2) want = lg;
            else if (rg != null && d > 0.2) want = rg;
            else if (want != null && ((want == lg && d > 0.35) || (want == rg && d < -0.35))) want = null;
        }
        if (want == t.Group) return;
        t.Group = want;
        UpdateGroups();
        UpdateTabWidth();
        TabStrip.UpdateLayout();
    }

    // ---------- Izvilkšana ----------

    void Detach()
    {
        detached = true;
        // Attēls: cilne(s) + aktīvās lapas priekšskats
        var parts = dragSet.Select(Container).Where(c => c != null && c.ActualWidth > 0).ToList();
        var w = parts.Sum(c => c!.ActualWidth);
        var h = parts.Count > 0 ? parts.Max(c => c!.ActualHeight) : 36;
        var dpi = VisualTreeHelper.GetDpi(this);
        BitmapSource? img = null;
        if (w > 0)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                double x = 0;
                foreach (var c in parts)
                {
                    dc.DrawRectangle(new VisualBrush(c) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(x, 0, c.ActualWidth, c.ActualHeight));
                    x += c.ActualWidth;
                }
            }
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY), 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            img = bmp;
        }
        ghost = new TabGhost(img, w, h, (Brush)FindResource("Bar"), Animations);
        MoveGhost();
        ghost.Show();
        var src = dragSet.Contains(cur!) ? cur : dragSet[0];
        if (src?.Web.CoreWebView2 != null && src.Page == null) _ = ghost.LoadPreviewAsync(src.Web.CoreWebView2);
        // Cilne(s) pazūd no joslas, blakus esošās sakļaujas
        foreach (var x in dragSet) if (Container(x) is { } c) Collapse(c, true);
    }

    void Reattach()
    {
        detached = false;
        ghost?.Close(); ghost = null;
        foreach (var x in dragSet) if (Container(x) is { } c) Collapse(c, false);
        TabStrip.UpdateLayout();
        foreach (var x in dragSet) if (Container(x) is { } c) dragOrigin[x] = LayoutPos(c);
        pressAt = Mouse.GetPosition(TabStrip);
        if (dragSet.Count > 0 && dragOrigin.TryGetValue(dragSet[0], out var o)) pressAt = new Point(o.X + grabOffset.X, o.Y + grabOffset.Y);
    }

    /// <summary>Paslēpj / parāda konteineru, gludi sašaurinot (blakus cilnes sakļaujas) vai paplašinot (atveras vieta)</summary>
    void Collapse(FrameworkElement c, bool hide)
    {
        c.IsHitTestVisible = !hide;
        if (hide) c.RenderTransform = Transform.Identity;
        var st = c.LayoutTransform as ScaleTransform;
        if (st == null || st.IsFrozen) { st = new ScaleTransform(hide ? 1 : 0, 1); c.LayoutTransform = st; }
        var to = hide ? 0.0 : 1.0;
        if (!Animations)
        {
            st.BeginAnimation(ScaleTransform.ScaleXProperty, null); st.ScaleX = to;
            c.Opacity = hide ? 0 : 1;
            return;
        }
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        c.BeginAnimation(OpacityProperty, new DoubleAnimation(hide ? 0 : 1, TimeSpan.FromMilliseconds(hide ? 90 : 200)));
    }

    void MoveGhost()
    {
        if (ghost == null) return;
        var s = PointToScreen(Mouse.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        ghost.Left = s.X / dpi.DpiScaleX - grabOffset.X;
        ghost.Top = s.Y / dpi.DpiScaleY - Math.Min(grabOffset.Y, 30);
    }

    // ---------- Atlaišana ----------

    void Strip_MouseUp(object sender, MouseButtonEventArgs e) => EndDrag(e);

    void EndDrag(MouseEventArgs? e)
    {
        var t = pressTab;
        if (t == null) return;
        var g = pressGroup;
        var wasDragging = dragging;
        pressTab = null; pressGroup = null; dragging = false;
        if (TabStrip.IsMouseCaptured) TabStrip.ReleaseMouseCapture();
        if (e != null) e.Handled = true;
        if (!wasDragging)
        {
            // Klikšķis uz grupas nosaukuma – sakļauj / izvērš
            if (g != null && pressOnChip && e != null) ToggleGroup(g);
            return;
        }
        var set = dragSet.ToList();
        if (detached)
        {
            detached = false;
            var screen = PointToScreen(Mouse.GetPosition(this));
            ghost?.Land(); ghost = null;
            // uz grāmatzīmju joslas – grāmatzīme, cilne paliek savā vietā
            if (e != null && set.Count == 1 && DropTabOnBar(set[0], screen)) { foreach (var x in set) if (Container(x) is { } c) Collapse(c, false); }
            else if (e != null && DropOnOtherWindow(set, g, screen)) return;
            else if (e != null && Tabs.Count > set.Count && !set.Any(x => x.Secret))
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                var at = new Point(screen.X / dpi.DpiScaleX - grabOffset.X - 60, screen.Y / dpi.DpiScaleY - 20);
                MoveSetToNewWindow(set, g, at);
                return;
            }
            // Nav kur likt – atgriežas savā vietā
            else foreach (var x in set) if (Container(x) is { } c) Collapse(c, false);
        }
        // Gluda "nosēšanās" savā vietā
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        foreach (var x in set)
        {
            if (Container(x) is not { } me) continue;
            Panel.SetZIndex(me, 0);
            var (x0, y0) = me.RenderTransform is TranslateTransform tt ? (tt.X, tt.Y) : (0, 0);
            if (!Animations) { me.RenderTransform = Transform.Identity; continue; }
            var nt = new TranslateTransform(x0, y0);
            me.RenderTransform = nt;
            nt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x0, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            nt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y0, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        }
        UpdateGroups();
        UpdateTabWidth();
        LayoutPages();
    }

    /// <summary>Vieta, kur ievietot cilni šajā logā (pēc ekrāna punkta)</summary>
    int InsertIndexAt(Point screen)
    {
        var p = TabStrip.PointFromScreen(screen);
        for (int k = 0; k < Tabs.Count; k++)
        {
            if (Tabs[k].Hidden || Tabs[k].Pinned) continue;
            if (Container(Tabs[k]) is not { } c) continue;
            var r = new Rect(LayoutPos(c), new Size(c.ActualWidth, c.ActualHeight));
            if (p.Y > r.Bottom + 4) continue;
            if (p.X < r.X + r.Width / 2 || p.Y < r.Top - 4) return k;
        }
        return Tabs.Count;
    }

    /// <summary>Ievilkta cita loga ciļņu joslā – cilnes pāriet uz to logu (ievietojas pie kursora, ar "piezemēšanos")</summary>
    bool DropOnOtherWindow(List<BrowserTab> set, TabGroup? g, Point screen)
    {
        foreach (var w in App.Windows)
        {
            if (w == this || !w.IsVisible || w.WindowState == WindowState.Minimized) continue;
            var local = w.TopBar.PointFromScreen(screen);
            if (local.X < 0 || local.Y < 0 || local.X > w.TopBar.ActualWidth || local.Y > w.TopBar.ActualHeight + 10) continue;
            if (set.Any(x => x.Secret) || w.secret) { Toast(L.T("Slepenās cilnes nevar pārvietot uz citu logu")); RestoreSet(set); return true; }
            if (w.IncognitoWindow && set.Any(x => !x.Incognito)) { Toast(L.T("Parastu cilni nevar ievietot inkognito logā")); RestoreSet(set); return true; }
            var index = w.InsertIndexAt(screen);
            // ievietojot cita loga grupas vidū – pievienojas tai grupai
            TabGroup? into = null;
            if (g == null && index > 0 && index < w.Tabs.Count && w.Tabs[index - 1].Group is { } ig && ig == w.Tabs[index].Group) into = ig;
            if (g != null && index > 0 && index < w.Tabs.Count && w.Tabs[index - 1].Group is { } bg && bg == w.Tabs[index].Group)
                index = w.Tabs.IndexOf(w.Tabs.Last(x => x.Group == bg)) + 1;
            var ng = g != null ? new TabGroup { Name = g.Name, Color = g.Color } : into;
            var added = new List<BrowserTab>();
            foreach (var x in set)
            {
                var n = w.OpenTab(x.Url, x.Incognito, activate: false, title: x.Title, index: index++, group: ng);
                n.Muted = x.Muted;
                added.Add(n);
            }
            var active = set.Contains(cur!) ? added[set.IndexOf(cur!)] : added[0];
            foreach (var x in set) CloseTab(x);
            w.Activate();
            w.Activate(active);
            w.UpdateGroups(); w.UpdateTabWidth();
            w.LandTabs(added);
            return true;
        }
        return false;
    }

    void RestoreSet(List<BrowserTab> set)
    {
        foreach (var x in set) if (Container(x) is { } c) { Collapse(c, false); c.RenderTransform = Transform.Identity; Panel.SetZIndex(c, 0); }
    }

    /// <summary>Jaunās cilnes "nosēžas": vieta starp cilnēm gludi atveras, cilne nolaižas no augšas</summary>
    internal void LandTabs(List<BrowserTab> tabs)
    {
        if (!Animations) return;
        TabStrip.UpdateLayout();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        foreach (var t in tabs)
        {
            if (Container(t) is not { } c) continue;
            var st = new ScaleTransform(0, 1);
            c.LayoutTransform = st;
            st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            var tt = new TranslateTransform(0, -10);
            c.RenderTransform = tt;
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } });
            c.Opacity = 0;
            c.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        }
    }

    void MoveSetToNewWindow(List<BrowserTab> set, TabGroup? g, Point at)
    {
        if (g != null)
        {
            var w = App.NewWindow(set[0].Incognito, null, at);
            w.PendingGroup = (g.Name, g.Color, set.Select(x => x.Url).ToList());
            foreach (var x in set) CloseTab(x);
        }
        else MoveToNewWindow(set[0], at);
    }

    void ToggleGroup(TabGroup g)
    {
        g.Collapsed = !g.Collapsed;
        // Sakļaujot aktīvo cilni, pārslēdzas uz cilni ārpus grupas
        if (g.Collapsed && cur?.Group == g)
        {
            var other = Tabs.FirstOrDefault(x => x.Group != g);
            if (other != null) Activate(other);
            else g.Collapsed = false;
        }
        foreach (var x in Tabs.Where(x => x.Group == g)) x.Group = g; // atjauno Hidden
        UpdateTabWidth();
    }
}

/// <summary>Izvilktās cilnes attēls, kas seko pelei (caurspīdīgs klikšķiem, neaktivizējas)</summary>
sealed class TabGhost : Window
{
    readonly Image preview = new() { Stretch = Stretch.UniformToFill, Height = 0 };
    readonly Border card;
    readonly bool animate;

    public TabGhost(BitmapSource? tab, double w, double h, Brush bar, bool animate)
    {
        this.animate = animate;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; Topmost = true; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight;
        IsHitTestVisible = false;
        var width = Math.Max(w, 220);
        var stack = new StackPanel { Width = width };
        if (tab != null) stack.Children.Add(new Image { Source = tab, Width = w, Height = h, HorizontalAlignment = HorizontalAlignment.Left });
        stack.Children.Add(new Border { Child = preview, ClipToBounds = true, CornerRadius = new CornerRadius(0, 6, 6, 6) });
        card = new Border
        {
            Child = stack, Background = bar, CornerRadius = new CornerRadius(8), Margin = new Thickness(12), Opacity = 0.94,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45 },
            RenderTransformOrigin = new Point(0.15, 0.1),
            RenderTransform = new ScaleTransform(animate ? 0.92 : 1, animate ? 0.92 : 1),
        };
        Content = card;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x20 | 0x80 | 0x08000000); // TRANSPARENT | TOOLWINDOW | NOACTIVATE
        };
        Loaded += (_, _) =>
        {
            if (!animate) return;
            var st = (ScaleTransform)card.RenderTransform;
            var a = new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        };
    }

    internal async Task LoadPreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2 cw)
    {
        try
        {
            using var ms = new System.IO.MemoryStream();
            await cw.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
            ms.Position = 0;
            var bi = new BitmapImage();
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 440; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
            if (!IsVisible) return;
            preview.Source = bi;
            var target = Math.Round(((StackPanel)((Border)Content).Child).Width * bi.PixelHeight / Math.Max(1, bi.PixelWidth));
            target = Math.Min(target, 170);
            if (animate) preview.BeginAnimation(HeightProperty, new DoubleAnimation(0, target, TimeSpan.FromMilliseconds(180)));
            else preview.Height = target;
        }
        catch { }
    }

    /// <summary>Atlaižot – attēls īsi saraujas un izgaist</summary>
    internal void Land()
    {
        if (!animate) { Close(); return; }
        var st = (ScaleTransform)card.RenderTransform;
        var d = TimeSpan.FromMilliseconds(140);
        st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.85, d));
        st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.85, d));
        var fade = new DoubleAnimation(0, d);
        fade.Completed += (_, _) => Close();
        card.BeginAnimation(OpacityProperty, fade);
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
}
