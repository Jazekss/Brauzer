using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    public ObservableCollection<BrowserTab> Tabs { get; } = new();
    BrowserTab? cur;
    internal BrowserTab? Current => cur;
    CoreWebView2Environment? env;
    /// <summary>Aizvērtās cilnes – kopīgas visiem logiem</summary>
    static readonly Stack<SavedTab> closed = new();
    Settings S => App.S;
    /// <summary>Atvērt šīs adreses (komandrinda vai "Atvērt jaunā logā")</summary>
    public List<string> StartupUrls { get; } = new();
    /// <summary>Jaunas cilnes šajā logā – inkognito</summary>
    public bool IncognitoWindow { get; init; }
    /// <summary>Atjaunot iepriekšējās sesijas cilnes (tikai pirmajam logam)</summary>
    public bool Restore { get; init; }

    double tabWidth = 220;
    public double TabWidth { get => tabWidth; set { if (Math.Abs(tabWidth - value) < 0.5) return; tabWidth = value; On(); } }

    public MainWindow()
    {
        InitializeComponent();
        HoldForIncognito(NewTabBtn);
        TabStrip.ItemsSource = Tabs;
        Icon = RenderLogo(64);
        StateChanged += (_, _) => OnStateChanged();
        TabArea.SizeChanged += (_, _) => UpdateTabWidth();
        Tabs.CollectionChanged += (_, _) => { UpdateGroups(); UpdateTabWidth(); };
        PreviewKeyDown += OnKey;
        Closing += (_, _) => OnClosing();
        Loaded += async (_, _) => await StartAsync();
        Activated += (_, _) => App.LastActive = this;
        ApplyTexts();
        ApplyTabRows();
        OnStateChanged();
        RefreshBookmarksBar();
        PerfBox.Visibility = S.ShowPerf ? Visibility.Visible : Visibility.Collapsed;
    }

    public void PlaceFromSettings()
    {
        if (!double.IsNaN(S.Left) && S.Width > 300 && S.Height > 200 && OnScreen(S.Left, S.Top))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = S.Left; Top = S.Top; Width = S.Width; Height = S.Height;
        }
        if (S.Maximized) WindowState = WindowState.Maximized;
    }

    static bool OnScreen(double l, double t) =>
        l > SystemParameters.VirtualScreenLeft - 50 && t > SystemParameters.VirtualScreenTop - 50 &&
        l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
        t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100;

    async Task StartAsync()
    {
        try { env = await App.EnvAsync(); }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(L.T("Nav atrasts Microsoft Edge WebView2 Runtime. Uzstādi to no microsoft.com un palaid Brauzer vēlreiz."), "Brauzer");
            Close();
            return;
        }
        if (Restore && S.RestoreTabs)
        {
            var groups = S.Groups.Select(g => new TabGroup { Name = g.Name, Color = TabGroup.Colors.Contains(g.Color) ? g.Color : TabGroup.Colors[0], Collapsed = g.Collapsed }).ToList();
            var saved = S.Tabs.Where(t => !string.IsNullOrWhiteSpace(t.Url)).ToList();
            foreach (var st in saved)
            {
                var t = OpenTab(st.Url, activate: false, title: st.Title);
                t.Pinned = st.Pinned;
                if (st.Group >= 0 && st.Group < groups.Count) t.Group = groups[st.Group];
            }
            UpdateGroups(); UpdateTabWidth();
            if (StartupUrls.Count == 0 && saved.Count > 0) Activate(Tabs[Math.Clamp(S.CurrentTab, 0, Tabs.Count - 1)]);
        }
        foreach (var u in StartupUrls) OpenTab(u, IncognitoWindow);
        if (PendingGroup is { } pg)
        {
            var g = new TabGroup { Name = pg.Name, Color = pg.Color };
            foreach (var u in pg.Urls) OpenTab(u, IncognitoWindow, activate: false, group: g);
            if (Tabs.Count > 0) Activate(Tabs[0]);
        }
        if (Tabs.Count == 0) OpenTab("", IncognitoWindow);
        else if (cur == null) Activate(Tabs[^1]);
        if (Restore) _ = Task.Run(async () => await AdBlock.UpdateAsync(S, force: false));
        StartMonitors();
    }

    // ================================================================
    //  Cilnes
    // ================================================================

    public BrowserTab OpenTab(string url, bool incognito = false, bool activate = true, string title = "", int index = -1, TabGroup? group = null)
    {
        var t = new BrowserTab(incognito, url, title);
        t.Frame.Visibility = Visibility.Collapsed;
        Grid.SetColumnSpan(t.Frame, 3);
        Pages.Children.Add(t.Frame);
        if (InternalPages.IsInternal(url)) InternalPages.Show(this, t, url);
        // Piespraustās cilnes vienmēr sākumā
        var firstFree = Tabs.TakeWhile(x => x.Pinned).Count();
        if (index < 0 || index > Tabs.Count) index = Tabs.Count;
        index = Math.Max(index, firstFree);
        t.Group = group;
        Tabs.Insert(index, t);
        HookTab(t);
        if (activate) Activate(t);
        return t;
    }

    void HookTab(BrowserTab t)
    {
        t.Web.GotFocus += (_, _) => { if (t != cur && t.Frame.IsVisible) Activate(t, focus: false); };
        t.Frame.PreviewMouseDown += (_, _) => { if (t != cur && t.IsInternal) Activate(t, focus: false); };
        t.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(BrowserTab.Pinned) or nameof(BrowserTab.Hidden)) UpdateTabWidth(); };
    }

    internal async Task InitTabAsync(BrowserTab t)
    {
        if (env == null || t.Web.CoreWebView2 != null || t.IsInternal || !initializing.Add(t)) return;
        var o = env.CreateCoreWebView2ControllerOptions();
        o.ProfileName = t.Incognito ? "Incognito" : "Default";
        o.IsInPrivateModeEnabled = t.Incognito;
        try { await t.Web.EnsureCoreWebView2Async(env, o); }
        catch { initializing.Remove(t); return; }
        initializing.Remove(t);
        var cw = t.Web.CoreWebView2;
        if (cw == null) return;

        cw.Settings.IsStatusBarEnabled = true;
        cw.Settings.IsPasswordAutosaveEnabled = false; // paroles glabā pats Brauzer (sinhronizācijai ar telefonu)
        cw.Settings.IsGeneralAutofillEnabled = !t.Incognito;
        try { await Extensions.SyncProfileAsync(cw.Profile, t.Incognito); } catch { }

        cw.SourceChanged += (_, e) =>
        {
            if (t.ReaderUrl.Length > 0 && cw.Source != "about:blank") t.ReaderUrl = "";
            if (!e.IsNewDocument) RecordVisit(t); // lapas iekšēja pāreja (history.pushState)
            if (e.IsNewDocument) t.Media.Clear();
            ApplySiteMute(t);
            if (t == cur) { UpdateAddress(); UpdateMedia(); }
        };
        cw.NavigationStarting += (_, e) =>
        {
            t.Loading = true;
            t.Sleeping = false;
            if (e.IsUserInitiated || !e.IsRedirected) { t.Blocked = 0; }
            if (t == cur) { StartProgress(); UpdateBlocked(); }
        };
        cw.NavigationCompleted += (_, e) =>
        {
            t.Loading = false;
            if (e.IsSuccess) RecordVisit(t);
            if (t == cur) { EndProgress(); UpdateNav(); UpdateAddress(); }
        };
        cw.DocumentTitleChanged += (_, _) => { if (t.ReaderUrl.Length == 0) t.Title = cw.DocumentTitle; RecordTitle(t); if (t == cur) UpdateAddress(); };
        cw.FaviconChanged += async (_, _) => await t.LoadFaviconAsync();
        cw.HistoryChanged += (_, _) => { if (t == cur) UpdateNav(); };
        cw.IsDocumentPlayingAudioChanged += (_, _) => t.Audible = cw.IsDocumentPlayingAudio;
        cw.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            var i = Tabs.IndexOf(t) + 1;
            // jaunā cilne paliek tās pašas grupas sastāvā
            OpenTab(e.Uri, t.Incognito, activate: true, index: i, group: t.Group);
        };
        cw.ContainsFullScreenElementChanged += (_, _) => SetFullScreen(cw.ContainsFullScreenElement);
        cw.WindowCloseRequested += (_, _) => CloseTab(t);
        Downloads.Hook(this, cw);

        // Reklāmu bloķētājs
        cw.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        cw.WebResourceRequested += (_, e) =>
        {
            if (!S.ExtOn("adblock", t.Incognito) || e.ResourceContext == CoreWebView2WebResourceContext.Document) return;
            if (!AdBlock.ShouldBlock(e.Request.Uri, t.Host)) return;
            e.Response = env.CreateWebResourceResponse(null, 403, "Blocked", "");
            t.Blocked++;
            if (t == cur) UpdateBlocked();
        };

        // Iebūvētie skripti (sīkdatnes, uznirstošie logi, paroles, mediji – tie paši, ko Android versijā)
        await AddScriptsAsync(t, cw);
        ApplySiteMute(t);

        var url = t.PendingUrl;
        if (string.IsNullOrWhiteSpace(url) || InternalPages.IsInternal(url)) cw.Navigate("about:blank");
        else cw.Navigate(url);
    }
    readonly HashSet<BrowserTab> initializing = new();

    static string? cookieScript, mediaScript;
    static string? CookieScript => cookieScript ??= LoadScript("cookies.js", "lv.brauzer.cookies");
    static string? MediaScript => mediaScript ??= LoadScript("media.js", "lv.brauzer.media", early: true);

    /// <summary>Ietin Android paplašinājuma content.js: palaiž pēc DOMContentLoaded, brauzer.send → chrome.webview.postMessage</summary>
    static string? LoadScript(string file, string id, bool early = false)
    {
        var f = Path.Combine(AppContext.BaseDirectory, "scripts", file);
        if (!File.Exists(f)) return null;
        var js = File.ReadAllText(f);
        return "(function(){if(!/^https?:/.test(location.href))return;" +
               "var brauzer={id:'" + id + "',send:function(t,d){try{window.chrome.webview.postMessage(JSON.stringify({ext:this.id,t:t,d:d}))}catch(e){}}};" +
               "function __run(){try{" + js + "\n}catch(err){console.error('[" + id + "]',err)}}" +
               (early ? "__run();})();" : "if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',__run);else __run();})();");
    }

    public void Toast(string text)
    {
        var tb = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 13, Margin = new Thickness(16, 8, 16, 8), TextWrapping = TextWrapping.Wrap, MaxWidth = 560 };
        var b = new Border
        {
            Child = tb, CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x30, 0x30, 0x38)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 28),
            IsHitTestVisible = false,
        };
        // WebView2 ir HWND – WPF elementi virs tā neredzas, tāpēc paziņojumu rāda atsevišķā caurspīdīgā logā
        var pop = new System.Windows.Controls.Primitives.Popup
        {
            Child = b, PlacementTarget = Pages, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            AllowsTransparency = true, IsHitTestVisible = false, StaysOpen = true,
        };
        b.Loaded += (_, _) =>
        {
            pop.HorizontalOffset = (Pages.ActualWidth - b.ActualWidth) / 2;
            pop.VerticalOffset = -b.ActualHeight - 28;
        };
        pop.IsOpen = true;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
        timer.Tick += (_, _) => { timer.Stop(); pop.IsOpen = false; };
        timer.Start();
    }

    public void Activate(BrowserTab t, bool focus = true)
    {
        if (cur == t) return;
        if (cur != null) cur.Active = false;
        cur = t;
        t.Active = true;
        if (t.Sleeping) Wake(t);
        if (t.Group?.Collapsed == true) { t.Group.Collapsed = false; UpdateTabWidth(); }
        LayoutPages();
        if (!t.IsInternal && t.Web.CoreWebView2 == null) _ = InitTabAsync(t);
        UpdateAddress(); UpdateNav(); UpdateBlocked(); UpdateMedia();
        if (t.Loading) StartProgress(); else EndProgress(instant: true);
        if (!focus) return;
        if (IsBlank(t.Url) && !t.IsInternal) FocusAddress();
        else Dispatcher.BeginInvoke(() => { if (cur == t) { if (t.IsInternal) t.Page?.Focus(); else { Keyboard.Focus(t.Web); t.Web.Focus(); } } }, System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Parāda aktīvo cilni (un sadalītajā ekrānā – tās pāri).</summary>
    internal void LayoutPages()
    {
        var partner = cur?.SplitWith;
        if (partner != null && !Tabs.Contains(partner)) { cur!.SplitWith = null; partner = null; }
        foreach (var x in Tabs)
            if (x != cur && x != partner)
            {
                x.Frame.Visibility = Visibility.Collapsed;
                // WebView2 vadīkla seko tikai savai Visibility – bez šī fona lapa "redzama" un to nevar iemidzināt
                x.Web.Visibility = Visibility.Collapsed;
            }
        if (cur == null) return;
        var cols = Pages.ColumnDefinitions;
        if (partner == null)
        {
            cols[1].Width = new GridLength(0); cols[2].Width = new GridLength(0);
            SplitBar.Visibility = Visibility.Collapsed;
            Place(cur, 0, 3, false, false);
            return;
        }
        if (cols[2].Width.Value == 0) { cols[0].Width = new GridLength(1, GridUnitType.Star); cols[2].Width = new GridLength(1, GridUnitType.Star); }
        cols[1].Width = new GridLength(4);
        SplitBar.Visibility = Visibility.Visible;
        var leftFirst = Tabs.IndexOf(cur) < Tabs.IndexOf(partner);
        Place(cur, leftFirst ? 0 : 2, 1, true, true);
        Place(partner, leftFirst ? 2 : 0, 1, true, false);
        if (partner.Sleeping) Wake(partner);
        if (!partner.IsInternal && partner.Web.CoreWebView2 == null) _ = InitTabAsync(partner);
    }

    void Place(BrowserTab t, int col, int span, bool framed, bool active)
    {
        Grid.SetColumn(t.Frame, col);
        Grid.SetColumnSpan(t.Frame, span);
        t.Frame.BorderThickness = new Thickness(framed ? 2 : 0);
        t.Frame.Margin = new Thickness(framed ? 3 : 0);
        if (framed) t.Frame.SetResourceReference(Border.BorderBrushProperty, active ? "Accent" : "Divider");
        t.Frame.Visibility = Visibility.Visible;
        t.Web.Visibility = Visibility.Visible;
    }

    public void CloseTab(BrowserTab t)
    {
        var i = Tabs.IndexOf(t);
        if (i < 0) return;
        if (!t.Incognito && !IsBlank(t.Url))
            closed.Push(new SavedTab { Url = t.Url, Title = t.Title });
        var partner = t.SplitWith;
        if (partner != null) { partner.SplitWith = null; t.SplitWith = null; }
        Tabs.RemoveAt(i);
        Pages.Children.Remove(t.Frame);
        (t.Page as IDisposable)?.Dispose();
        t.Web.Dispose();
        if (Tabs.Count == 0)
        {
            cur = null;
            if (App.Windows.Count > 1) { Close(); return; }
            OpenTab("", IncognitoWindow); return;
        }
        if (cur == t)
        {
            cur = null;
            Activate(partner != null && Tabs.Contains(partner) ? partner : Tabs[Math.Min(i, Tabs.Count - 1)]);
        }
        else LayoutPages();
    }

    internal static bool CanReopen => closed.Count > 0;

    internal void ReopenClosed()
    {
        if (closed.Count == 0) return;
        var s = closed.Pop();
        OpenTab(s.Url, title: s.Title);
    }

    // ---------- Ciļņu platums, rindas, grupas ----------

    internal void UpdateGroups()
    {
        for (int i = 0; i < Tabs.Count; i++)
        {
            var t = Tabs[i];
            t.GroupStart = t.Group != null && (i == 0 || Tabs[i - 1].Group != t.Group);
        }
    }

    internal void UpdateTabWidth()
    {
        if (TabArea.ActualWidth == 0) return;
        var avail = TabArea.ActualWidth - NewTabBtns.ActualWidth - 12;
        var visible = Tabs.Count(t => !t.Pinned && !t.Hidden);
        var pinnedW = Tabs.Count(t => t.Pinned) * 44.0;
        var chips = Tabs.Count(t => t.GroupStart) * 46.0;
        if (visible == 0) return;
        var one = (avail - pinnedW - chips) / visible - 2;
        if (S.TwoRows && one < 110)
        {
            // Otrā rinda: cilnes sadala divās rindās (WrapPanel), lai tās nekļūst šauras
            TabStrip.MaxWidth = Math.Max(100, avail);
            var perRow = Math.Ceiling(visible / 2.0);
            TabWidth = Math.Clamp((avail - (pinnedW + chips) / 2) / perRow - 4, 70, 230);
        }
        else
        {
            TabStrip.MaxWidth = double.PositiveInfinity;
            TabWidth = Math.Clamp(one, 40, 230);
        }
    }

    internal void ApplyTabRows()
    {
        var f = new FrameworkElementFactory(S.TwoRows ? typeof(WrapPanel) : typeof(StackPanel));
        f.SetValue(S.TwoRows ? WrapPanel.OrientationProperty : StackPanel.OrientationProperty, Orientation.Horizontal);
        TabStrip.ItemsPanel = new ItemsPanelTemplate(f);
        UpdateTabWidth();
    }

    // ---------- Ciļņu pārvilkšana (gluda pārvietošana, kā Opera) ----------

    BrowserTab? pressTab; Point pressAt; double grabX; bool dragging;

    FrameworkElement? Container(BrowserTab t) => TabStrip.ItemContainerGenerator.ContainerFromItem(t) as FrameworkElement;

    void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not BrowserTab t) return;
        if (e.ChangedButton == MouseButton.Middle) { CloseTab(t); e.Handled = true; return; }
        if (e.ChangedButton == MouseButton.Right) { ShowTabMenu(t); e.Handled = true; return; }
        if (e.ChangedButton != MouseButton.Left) return;
        pressTab = t; pressAt = e.GetPosition(TabStrip); dragging = false;
        var c = Container(t);
        grabX = c != null ? e.GetPosition(c).X : 0;
        Activate(t);
        ((UIElement)sender).CaptureMouse();
        e.Handled = true;
    }

    void Tab_MouseMove(object sender, MouseEventArgs e)
    {
        if (pressTab == null || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(TabStrip);
        if (!dragging && Math.Abs(p.X - pressAt.X) < 6 && Math.Abs(p.Y - pressAt.Y) < 12) return;
        dragging = true;
        var me = Container(pressTab);
        if (me == null) return;
        Panel.SetZIndex(me, 10);
        // Mērķa vieta: cilne, kuras viduspunktam kursors ir pārvilkts pāri
        var from = Tabs.IndexOf(pressTab);
        var target = from;
        for (int i = 0; i < Tabs.Count; i++)
        {
            var o = Tabs[i];
            if (o == pressTab || o.Pinned != pressTab.Pinned || o.Hidden) continue;
            if (Container(o) is not { } c) continue;
            var pos = c.TranslatePoint(new Point(0, 0), TabStrip);
            if (c.RenderTransform is TranslateTransform tt) pos.X -= tt.X;
            if (p.Y < pos.Y - 4 || p.Y > pos.Y + c.ActualHeight + 4) continue;
            var mid = pos.X + c.ActualWidth / 2;
            if (i > from && p.X > mid) target = i;
            if (i < from && p.X < mid && target == from) target = i;
        }
        if (target != from) MoveAnimated(from, target);
        var mp = me.TranslatePoint(new Point(0, 0), TabStrip);
        var cur0 = me.RenderTransform is TranslateTransform t0 ? t0.X : 0;
        me.RenderTransform = new TranslateTransform(p.X - grabX - (mp.X - cur0), 0);
    }

    void MoveAnimated(int from, int to)
    {
        var before = new Dictionary<BrowserTab, double>();
        foreach (var o in Tabs)
            if (o != pressTab && Container(o) is { } c)
                before[o] = c.TranslatePoint(new Point(0, 0), TabStrip).X - (c.RenderTransform is TranslateTransform ct ? ct.X : 0);
        Tabs.Move(from, to);
        TabStrip.UpdateLayout();
        foreach (var (o, oldX) in before)
        {
            if (Container(o) is not { } c) continue;
            var cx = c.RenderTransform is TranslateTransform ct ? ct.X : 0;
            var nowX = c.TranslatePoint(new Point(0, 0), TabStrip).X - cx;
            var dx = oldX - nowX + cx;
            if (Math.Abs(oldX - nowX) < 1) continue;
            var tt = new TranslateTransform(dx, 0);
            c.RenderTransform = tt;
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }
    }

    void Tab_MouseUp(object sender, MouseButtonEventArgs e)
    {
        ((UIElement)sender).ReleaseMouseCapture();
        var t = pressTab;
        pressTab = null;
        if (t == null || !dragging) { dragging = false; return; }
        dragging = false;
        if (Container(t) is { } me)
        {
            Panel.SetZIndex(me, 0);
            var x = me.RenderTransform is TranslateTransform tt ? tt.X : 0;
            var nt = new TranslateTransform(x, 0);
            me.RenderTransform = nt;
            nt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }
        // Grupas: ievilkta starp vienas grupas cilnēm – pievienojas; izvilkta ārā – atstāj grupu
        var i = Tabs.IndexOf(t);
        var left = i > 0 ? Tabs[i - 1] : null;
        var right = i < Tabs.Count - 1 ? Tabs[i + 1] : null;
        if (left?.Group != null && left.Group == right?.Group) t.Group = left.Group;
        else if (t.Group != null && left?.Group != t.Group && right?.Group != t.Group) t.Group = null;
        UpdateGroups();
        UpdateTabWidth();
        LayoutPages();
        // Izvilkta ārpus loga – atver jaunā logā
        var pt = e.GetPosition(this);
        if (Tabs.Count > 1 && (pt.Y > ActualHeight + 30 || pt.Y < -60 || pt.X < -60 || pt.X > ActualWidth + 60))
        {
            var s = PointToScreen(pt);
            var dpi = VisualTreeHelper.GetDpi(this);
            MoveToNewWindow(t, new Point(s.X / dpi.DpiScaleX - 120, s.Y / dpi.DpiScaleY - 20));
        }
    }

    void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is BrowserTab t) CloseTab(t);
    }

    void TabAudio_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is BrowserTab t) SetMuted(t, !t.Muted);
    }

    void NewTab_Click(object sender, RoutedEventArgs e) => OpenTab("", IncognitoWindow);
    void NewIncognito_Click(object sender, RoutedEventArgs e) => OpenTab("", incognito: true);

    // ================================================================
    //  Adreses josla un navigācija
    // ================================================================

    internal static bool IsBlank(string u) => string.IsNullOrWhiteSpace(u) || u == "about:blank";

    internal void UpdateAddress()
    {
        var t = cur;
        if (t == null) return;
        var u = t.Url;
        if (!Address.IsKeyboardFocusWithin) Address.Text = IsBlank(u) ? "" : u;
        AddressHint.Visibility = Address.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        (SiteIcon.Text, SiteIcon.Foreground) =
            t.IsInternal ? (t.Glyph, (Brush)FindResource("Accent")) :
            t.Incognito ? ("", (Brush)FindResource("Incognito")) :
            IsBlank(u) ? ("", (Brush)FindResource("Dim")) :
            u.StartsWith("https:") ? ("", (Brush)FindResource("Dim")) :
            ("", (Brush)FindResource("Dim"));
        IncognitoChip.Visibility = t.Incognito ? Visibility.Visible : Visibility.Collapsed;
        Title = IsBlank(u) ? "Brauzer" : t.Title + " – Brauzer";
        ReaderBtn.Visibility = !t.IsInternal && (t.ReaderUrl.Length > 0 || u.StartsWith("http")) ? Visibility.Visible : Visibility.Collapsed;
        ReaderBtn.Foreground = (Brush)FindResource(t.ReaderUrl.Length > 0 ? "Accent" : "Text");
        UpdateStar();
    }

    void UpdateNav()
    {
        var cw = cur?.Web.CoreWebView2;
        BackBtn.IsEnabled = cur?.ReaderUrl.Length > 0 || cw?.CanGoBack == true;
        FwdBtn.IsEnabled = cw?.CanGoForward == true;
    }

    void UpdateBlocked()
    {
        var n = cur?.Blocked ?? 0;
        BlockedBadge.Visibility = n > 0 && cur != null && S.ExtOn("adblock", cur.Incognito) ? Visibility.Visible : Visibility.Collapsed;
        BlockedText.Text = n.ToString();
        BlockedBadge.ToolTip = L.T("Šajā lapā bloķēti: {0}", n);
    }

    static readonly Regex Scheme = new(@"^[a-zA-Z][a-zA-Z0-9+.\-]*:", RegexOptions.Compiled);

    string ToUrl(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return "";
        if (InternalPages.IsInternal(s)) return s;
        if (s.StartsWith("localhost") || Regex.IsMatch(s, @"^\d{1,3}(\.\d{1,3}){3}(:\d+)?(/.*)?$")) return "http://" + s;
        if (Scheme.IsMatch(s) && (s.Contains("://") || s.StartsWith("about:") || s.StartsWith("data:"))) return s;
        if (!s.Contains(' ') && Regex.IsMatch(s, @"^[^\s/]+\.[a-zA-Z]{2,}(:\d+)?(/.*)?$")) return "https://" + s;
        return S.SearchUrl(s);
    }

    void Go(string input) => Navigate(ToUrl(input));

    internal void Navigate(string url)
    {
        if (url.Length == 0 || cur == null) return;
        var t = cur;
        if (InternalPages.IsInternal(url)) { InternalPages.Show(this, t, url); LayoutPages(); UpdateAddress(); return; }
        if (t.IsInternal) { (t.Page as IDisposable)?.Dispose(); t.Page = null; t.InternalUrl = ""; t.Title = ""; LayoutPages(); }
        t.ReaderUrl = "";
        var cw = t.Web.CoreWebView2;
        if (cw == null) { t.PendingUrl = url; _ = InitTabAsync(t); }
        else cw.Navigate(url);
        t.Web.Focus();
    }

    void Address_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Suggest.IsOpen = false;
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) OpenTab(ToUrl(Address.Text), cur?.Incognito == true); else Go(Address.Text);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape) { Address.Text = IsBlank(cur?.Url ?? "") ? "" : cur!.Url; Address.SelectAll(); e.Handled = true; }
    }

    void Address_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        Address.SelectAll();
        AddressHint.Visibility = Visibility.Collapsed;
    }
    void Address_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!Address.IsKeyboardFocusWithin) { Address.Focus(); e.Handled = true; Address.SelectAll(); }
    }
    void Address_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => UpdateAddress();

    void FocusAddress()
    {
        Dispatcher.BeginInvoke(() => { Address.Focus(); Address.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    void Back_Click(object sender, RoutedEventArgs e)
    {
        if (cur?.ReaderUrl.Length > 0) { ExitReader(cur); return; }
        if (cur?.Web.CoreWebView2?.CanGoBack == true) cur.Web.CoreWebView2.GoBack();
    }
    void Fwd_Click(object sender, RoutedEventArgs e) { if (cur?.Web.CoreWebView2?.CanGoForward == true) cur.Web.CoreWebView2.GoForward(); }
    void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (cur?.IsInternal == true) { InternalPages.Show(this, cur, cur.InternalUrl); LayoutPages(); return; }
        var cw = cur?.Web.CoreWebView2;
        if (cw == null) return;
        if (cur!.Loading) cw.Stop(); else cw.Reload();
    }

    // Ielādes josliņa
    void StartProgress()
    {
        ReloadBtn.Content = "";
        var a = new DoubleAnimation(Math.Max(Progress.ActualWidth, 0), Pages.ActualWidth * 0.85, TimeSpan.FromSeconds(4))
        { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        Progress.Opacity = 1;
        Progress.BeginAnimation(WidthProperty, a);
    }

    void EndProgress(bool instant = false)
    {
        ReloadBtn.Content = "";
        if (instant) { Progress.BeginAnimation(WidthProperty, null); Progress.Width = 0; return; }
        var a = new DoubleAnimation(Pages.ActualWidth, TimeSpan.FromMilliseconds(180));
        a.Completed += (_, _) =>
        {
            if (cur?.Loading == true) return;
            var f = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
            f.Completed += (_, _) => { if (cur?.Loading != true) { Progress.BeginAnimation(WidthProperty, null); Progress.Width = 0; Progress.Opacity = 1; } };
            Progress.BeginAnimation(OpacityProperty, f);
        };
        Progress.BeginAnimation(WidthProperty, a);
    }

    // ================================================================
    //  Iestatījumi un teksti
    // ================================================================

    internal void OpenSettings(string section = "")
    {
        var url = "brauzer://settings" + (section.Length > 0 ? "/" + section : "");
        var existing = Tabs.FirstOrDefault(t => t.IsInternal && t.InternalUrl.StartsWith("brauzer://settings"));
        if (existing != null)
        {
            if (existing.InternalUrl != url) InternalPages.Show(this, existing, url);
            Activate(existing);
            LayoutPages(); UpdateAddress();
            return;
        }
        if (cur != null && IsBlank(cur.Url) && !cur.IsInternal && !cur.Incognito) { Navigate(url); return; }
        OpenTab(url, index: cur != null ? Tabs.IndexOf(cur) + 1 : -1);
    }

    /// <summary>Pēc iestatījumu maiņas: valoda, tēma, josla u.c. visos logos</summary>
    internal static void SettingsChanged(bool language = false)
    {
        App.S.Save();
        if (language) L.Init(App.S.Lang);
        foreach (var w in App.Windows.ToList())
        {
            if (language) { w.ApplyTexts(); foreach (var t in w.Tabs) t.Title = t.Title; }
            w.ApplyTabRows();
            w.RefreshBookmarksBar();
            w.UpdateBlocked();
            w.UpdateAddress();
            w.PerfBox.Visibility = App.S.ShowPerf ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    internal void ApplyTexts()
    {
        AddressHint.Text = L.T("Meklē vai ieraksti adresi");
        BackBtn.ToolTip = L.T("Atpakaļ") + " (Alt+←)";
        FwdBtn.ToolTip = L.T("Uz priekšu") + " (Alt+→)";
        ReloadBtn.ToolTip = L.T("Pārlādēt") + " (F5)";
        NewTabBtn.ToolTip = L.T("Jauna cilne") + " (Ctrl+T)";
        IncognitoBtn.ToolTip = L.T("Jauna inkognito cilne") + " (Ctrl+Shift+N)";
        IncognitoChipText.Text = L.T("Inkognito");
        DownloadsBtn.ToolTip = L.T("Lejupielādes") + " (Ctrl+J)";
        ExtensionsBtn.ToolTip = L.T("Paplašinājumi");
        MenuBtn.ToolTip = L.T("Izvēlne");
        LogoBtn.ToolTip = L.T("Brauzer funkcijas");
        ReaderBtn.ToolTip = L.T("Lasīšanas režīms");
        MediaBtn.ToolTip = L.T("Lapā atrastie mediji");
        PerfBox.ToolTip = L.T("Brauzer procesora un atmiņas noslodze. Klikšķis – uzdevumu pārvaldnieks");
        MinBtn.ToolTip = L.T("Minimizēt");
        CloseBtn.ToolTip = L.T("Aizvērt");
        OnStateChanged();
        // Ikonu pogām nosaukums ekrāna lasītājiem un UI Automation = paskaidre
        foreach (var b in new[] { BackBtn, FwdBtn, ReloadBtn, NewTabBtn, IncognitoBtn, DownloadsBtn, ExtensionsBtn, MenuBtn, LogoBtn, MinBtn, MaxBtn, CloseBtn, ReaderBtn, MediaBtn })
            System.Windows.Automation.AutomationProperties.SetName(b, (b.ToolTip as string ?? "").Split(" (")[0]);
    }

    // ================================================================
    //  Tastatūra
    // ================================================================

    void OnKey(object sender, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        bool H(Action a) { a(); e.Handled = true; return true; }

        if (ctrl && !shift && k == Key.T) H(() => OpenTab("", IncognitoWindow));
        else if (ctrl && shift && k == Key.N) H(() => OpenTab("", incognito: true));
        else if (ctrl && !shift && k == Key.N) H(() => App.NewWindow());
        else if (ctrl && shift && k == Key.T) H(ReopenClosed);
        else if (ctrl && (k == Key.W || k == Key.F4)) H(() => { if (cur != null) CloseTab(cur); });
        else if (ctrl && (k == Key.L || k == Key.E) || alt && k == Key.D || k == Key.F6) H(FocusAddress);
        else if (ctrl && k == Key.Tab) H(() => Cycle(shift ? -1 : 1));
        else if (ctrl && k == Key.PageDown) H(() => Cycle(1));
        else if (ctrl && k == Key.PageUp) H(() => Cycle(-1));
        else if (ctrl && k >= Key.D1 && k <= Key.D9) H(() =>
        {
            var i = k == Key.D9 ? Tabs.Count - 1 : k - Key.D1;
            if (i < Tabs.Count) Activate(Tabs[i]);
        });
        else if (ctrl && k == Key.H) H(() => TogglePanel("history"));
        else if (ctrl && shift && k == Key.O) H(() => OpenSettings("bookmarks"));
        else if (ctrl && shift && k == Key.B) H(() => { S.BookmarksBar = !S.BookmarksBar; SettingsChanged(); });
        else if (ctrl && k == Key.D) H(ToggleBookmark);
        else if (ctrl && k == Key.J) H(ShowDownloads);
        else if (ctrl && k == Key.OemComma) H(() => OpenSettings());
        else if (shift && k == Key.Escape) H(OpenTaskManager);
        else if (k == Key.F11) H(() => SetFullScreen(!fullScreen));
        else if (k == Key.Escape && fullScreen && cur?.Web.CoreWebView2?.ContainsFullScreenElement != true) H(() => SetFullScreen(false));
        else if (alt && k == Key.Left) H(() => Back_Click(this, new RoutedEventArgs()));
        else if (alt && k == Key.Right) H(() => Fwd_Click(this, new RoutedEventArgs()));
        else if (k == Key.F5 || ctrl && k == Key.R) H(() => Reload_Click(this, new RoutedEventArgs()));
    }

    void Cycle(int d)
    {
        if (cur == null || Tabs.Count < 2) return;
        var i = (Tabs.IndexOf(cur) + d + Tabs.Count) % Tabs.Count;
        Activate(Tabs[i]);
    }

    // ================================================================
    //  Logs
    // ================================================================

    bool fullScreen;
    WindowState stateBeforeFull;

    internal void SetFullScreen(bool on)
    {
        if (on == fullScreen) return;
        fullScreen = on;
        TopBar.Visibility = NavBar.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        BookmarksBarBox.Visibility = on || !S.BookmarksBar ? Visibility.Collapsed : Visibility.Visible;
        var g = (Grid)RootBorder.Child;
        g.RowDefinitions[0].MinHeight = on ? 0 : 40;
        g.RowDefinitions[3].Height = new GridLength(on ? 0 : 2);
        if (on)
        {
            stateBeforeFull = WindowState;
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal; // lai pārklātu uzdevumjoslu
            WindowState = WindowState.Maximized;
            RootBorder.Padding = new Thickness(0);
            ResizeMode = ResizeMode.NoResize;
        }
        else
        {
            ResizeMode = ResizeMode.CanResize;
            WindowState = stateBeforeFull;
            OnStateChanged();
        }
    }
    internal bool IsFullScreen => fullScreen;

    void OnStateChanged()
    {
        var max = WindowState == WindowState.Maximized;
        if (!fullScreen) RootBorder.Padding = max ? new Thickness(7) : new Thickness(0);
        MaxBtn.Content = max ? "" : "";
        MaxBtn.ToolTip = max ? L.T("Atjaunot") : L.T("Maksimizēt");
        System.Windows.Automation.AutomationProperties.SetName(MaxBtn, (string)MaxBtn.ToolTip);
    }

    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void OnClosing()
    {
        // Sesiju saglabā pēdējais aizvērtais parastais logs (citu logu cilnes pazūd, kā Chrome)
        if (!IncognitoWindow && !App.Windows.Any(w => w != this && !w.IncognitoWindow)) SaveSession();
        StopMonitors();
        App.Windows.Remove(this);
        foreach (var t in Tabs) (t.Page as IDisposable)?.Dispose();
    }

    void SaveSession()
    {
        var normal = Tabs.Where(t => !t.Incognito && !IsBlank(t.Url)).ToList();
        var groups = normal.Select(t => t.Group).Where(g => g != null).Distinct().ToList();
        S.Groups = groups.Select(g => new SavedGroup { Name = g!.Name, Color = g.Color, Collapsed = g.Collapsed }).ToList();
        S.Tabs = normal.Select(t => new SavedTab { Url = t.Url, Title = t.Title, Pinned = t.Pinned, Group = t.Group == null ? -1 : groups.IndexOf(t.Group) }).ToList();
        S.CurrentTab = cur != null && normal.Contains(cur) ? normal.IndexOf(cur) : 0;
        S.Maximized = WindowState == WindowState.Maximized;
        var b = RestoreBounds;
        if (!b.IsEmpty) { S.Left = b.Left; S.Top = b.Top; S.Width = b.Width; S.Height = b.Height; }
        S.Save();
    }

    internal void MoveToNewWindow(BrowserTab t, Point? at = null)
    {
        var url = t.Url;
        var w = App.NewWindow(t.Incognito, IsBlank(url) ? null : url, at);
        CloseTab(t);
        w.Activate();
    }

    static BitmapSource RenderLogo(int size)
    {
        var img = (DrawingImage)Application.Current.FindResource("Logo");
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) dc.DrawImage(img, new Rect(0, 0, size, size));
        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        bmp.Freeze();
        return bmp;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void On([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
