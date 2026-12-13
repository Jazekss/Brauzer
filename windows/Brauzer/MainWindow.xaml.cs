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
    CoreWebView2Environment? env;
    readonly Stack<SavedTab> closed = new();
    Settings S => App.S;
    public List<string> StartupUrls { get; } = new();

    double tabWidth = 220;
    public double TabWidth { get => tabWidth; set { if (Math.Abs(tabWidth - value) < 0.5) return; tabWidth = value; On(); } }

    public MainWindow()
    {
        InitializeComponent();
        TabStrip.ItemsSource = Tabs;
        Icon = RenderLogo(64);
        if (!double.IsNaN(S.Left) && S.Width > 300 && S.Height > 200 && OnScreen(S.Left, S.Top))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = S.Left; Top = S.Top; Width = S.Width; Height = S.Height;
        }
        if (S.Maximized) WindowState = WindowState.Maximized;
        StateChanged += (_, _) => OnStateChanged();
        TabArea.SizeChanged += (_, _) => UpdateTabWidth();
        Tabs.CollectionChanged += (_, _) => UpdateTabWidth();
        PreviewKeyDown += OnKey;
        Closing += (_, _) => SaveSession();
        Loaded += async (_, _) => await StartAsync();
        ApplyTexts();
        OnStateChanged();
    }

    static bool OnScreen(double l, double t) =>
        l > SystemParameters.VirtualScreenLeft - 50 && t > SystemParameters.VirtualScreenTop - 50 &&
        l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
        t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100;

    async Task StartAsync()
    {
        try
        {
            env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.Root, "web"));
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(L.T("Nav atrasts Microsoft Edge WebView2 Runtime. Uzstādi to no microsoft.com un palaid Brauzer vēlreiz."), "Brauzer");
            Close();
            return;
        }
        var saved = S.Tabs.Where(t => !string.IsNullOrWhiteSpace(t.Url)).ToList();
        foreach (var t in saved) OpenTab(t.Url, activate: false, title: t.Title);
        if (StartupUrls.Count > 0) foreach (var u in StartupUrls) OpenTab(u);
        else if (saved.Count > 0) Activate(Tabs[Math.Clamp(S.CurrentTab, 0, Tabs.Count - 1)]);
        else OpenTab("");
        _ = Task.Run(async () =>
        {
            await AdBlock.UpdateAsync(S, force: false);
        });
    }

    // ================================================================
    //  Cilnes
    // ================================================================

    public BrowserTab OpenTab(string url, bool incognito = false, bool activate = true, string title = "", int index = -1)
    {
        var t = new BrowserTab(incognito, url, title);
        t.Web.Visibility = Visibility.Collapsed;
        Pages.Children.Add(t.Web);
        if (index < 0 || index > Tabs.Count) Tabs.Add(t); else Tabs.Insert(index, t);
        if (activate) Activate(t);
        return t;
    }

    async Task InitTabAsync(BrowserTab t)
    {
        if (env == null || t.Web.CoreWebView2 != null) return;
        var o = env.CreateCoreWebView2ControllerOptions();
        o.ProfileName = t.Incognito ? "Incognito" : "Default";
        o.IsInPrivateModeEnabled = t.Incognito;
        try { await t.Web.EnsureCoreWebView2Async(env, o); }
        catch { return; }
        var cw = t.Web.CoreWebView2;
        if (cw == null) return;

        cw.Settings.IsStatusBarEnabled = true;
        cw.Settings.IsPasswordAutosaveEnabled = false; // paroles glabā pats Brauzer (sinhronizācijai ar telefonu)
        cw.Settings.IsGeneralAutofillEnabled = !t.Incognito;

        cw.SourceChanged += (_, e) =>
        {
            if (!e.IsNewDocument) RecordVisit(t); // lapas iekšēja pāreja (history.pushState)
            if (t == cur) UpdateAddress();
        };
        cw.NavigationStarting += (_, e) =>
        {
            t.Loading = true;
            if (e.IsUserInitiated || !e.IsRedirected) { t.Blocked = 0; }
            if (t == cur) { StartProgress(); UpdateBlocked(); }
        };
        cw.NavigationCompleted += (_, e) =>
        {
            t.Loading = false;
            if (e.IsSuccess) RecordVisit(t);
            if (t == cur) { EndProgress(); UpdateNav(); UpdateAddress(); }
        };
        cw.DocumentTitleChanged += (_, _) => { t.Title = cw.DocumentTitle; RecordTitle(t); if (t == cur) UpdateAddress(); };
        cw.FaviconChanged += async (_, _) => await t.LoadFaviconAsync();
        cw.HistoryChanged += (_, _) => { if (t == cur) UpdateNav(); };
        cw.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            var i = Tabs.IndexOf(t) + 1;
            OpenTab(e.Uri, t.Incognito, activate: true, index: i);
        };
        cw.ContainsFullScreenElementChanged += (_, _) => SetFullScreen(cw.ContainsFullScreenElement);
        cw.WindowCloseRequested += (_, _) => CloseTab(t);

        // Reklāmu bloķētājs
        cw.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        cw.WebResourceRequested += (_, e) =>
        {
            if (!S.AdBlock || e.ResourceContext == CoreWebView2WebResourceContext.Document) return;
            if (!AdBlock.ShouldBlock(e.Request.Uri, t.Host)) return;
            e.Response = env.CreateWebResourceResponse(null, 403, "Blocked", "");
            t.Blocked++;
            if (t == cur) UpdateBlocked();
        };

        // Iebūvētie skripti (sīkdatnes un paroles – tie paši, ko Android versijā)
        await AddScriptsAsync(t, cw);

        var url = t.PendingUrl;
        if (string.IsNullOrWhiteSpace(url)) cw.Navigate("about:blank");
        else cw.Navigate(url);
    }

    static string? cookieScript;
    static string? CookieScript => cookieScript ??= LoadScript("cookies.js", "lv.brauzer.cookies");

    /// <summary>Ietin Android paplašinājuma content.js: palaiž pēc DOMContentLoaded, brauzer.send → chrome.webview.postMessage</summary>
    static string? LoadScript(string file, string id)
    {
        var f = Path.Combine(AppContext.BaseDirectory, "scripts", file);
        if (!File.Exists(f)) return null;
        var js = File.ReadAllText(f);
        return "(function(){if(!/^https?:/.test(location.href))return;" +
               "var brauzer={id:'" + id + "',send:function(t,d){try{window.chrome.webview.postMessage(JSON.stringify({ext:this.id,t:t,d:d}))}catch(e){}}};" +
               "function __run(){try{" + js + "\n}catch(err){console.error('[" + id + "]',err)}}" +
               "if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',__run);else __run();})();";
    }

    void Toast(string text)
    {
        var tb = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 13, Margin = new Thickness(16, 8, 16, 8) };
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
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        timer.Tick += (_, _) => { timer.Stop(); pop.IsOpen = false; };
        timer.Start();
    }

    public void Activate(BrowserTab t)
    {
        if (cur == t) return;
        if (cur != null) { cur.Active = false; cur.Web.Visibility = Visibility.Collapsed; }
        cur = t;
        t.Active = true;
        t.Web.Visibility = Visibility.Visible;
        if (t.Web.CoreWebView2 == null) _ = InitTabAsync(t);
        UpdateAddress(); UpdateNav(); UpdateBlocked();
        if (t.Loading) StartProgress(); else EndProgress(instant: true);
        if (IsBlank(t.Url)) FocusAddress();
        else Dispatcher.BeginInvoke(() => { if (cur == t) { Keyboard.Focus(t.Web); t.Web.Focus(); } }, System.Windows.Threading.DispatcherPriority.Input);
    }

    void CloseTab(BrowserTab t)
    {
        var i = Tabs.IndexOf(t);
        if (i < 0) return;
        if (!t.Incognito && !string.IsNullOrWhiteSpace(t.Url) && t.Url != "about:blank")
            closed.Push(new SavedTab { Url = t.Url, Title = t.Title });
        Tabs.RemoveAt(i);
        Pages.Children.Remove(t.Web);
        t.Web.Dispose();
        if (Tabs.Count == 0) { cur = null; OpenTab(""); return; }
        if (cur == t) { cur = null; Activate(Tabs[Math.Min(i, Tabs.Count - 1)]); }
    }

    void ReopenClosed()
    {
        if (closed.Count == 0) return;
        var s = closed.Pop();
        OpenTab(s.Url, title: s.Title);
    }

    void UpdateTabWidth()
    {
        var avail = TabArea.ActualWidth - NewTabBtn.ActualWidth - 12;
        if (avail <= 0 || Tabs.Count == 0) return;
        TabWidth = Math.Clamp(avail / Tabs.Count - 2, 44, 230);
    }

    // Ciļņu pārvilkšana / klikšķi
    BrowserTab? pressTab; Point pressAt; bool dragging;

    void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not BrowserTab t) return;
        if (e.ChangedButton == MouseButton.Middle) { CloseTab(t); e.Handled = true; return; }
        if (e.ChangedButton != MouseButton.Left) return;
        pressTab = t; pressAt = e.GetPosition(TabStrip); dragging = false;
        Activate(t);
        ((UIElement)sender).CaptureMouse();
        e.Handled = true;
    }

    void Tab_MouseMove(object sender, MouseEventArgs e)
    {
        if (pressTab == null || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(TabStrip);
        if (!dragging && Math.Abs(p.X - pressAt.X) < 8) return;
        dragging = true;
        var target = Math.Clamp((int)(p.X / (TabWidth + 2)), 0, Tabs.Count - 1);
        var from = Tabs.IndexOf(pressTab);
        if (from >= 0 && target != from) Tabs.Move(from, target);
    }

    void Tab_MouseUp(object sender, MouseButtonEventArgs e)
    {
        ((UIElement)sender).ReleaseMouseCapture();
        pressTab = null; dragging = false;
    }

    void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is BrowserTab t) CloseTab(t);
    }

    void NewTab_Click(object sender, RoutedEventArgs e) => OpenTab("");

    // ================================================================
    //  Adreses josla un navigācija
    // ================================================================

    static bool IsBlank(string u) => string.IsNullOrWhiteSpace(u) || u == "about:blank";

    void UpdateAddress()
    {
        var t = cur;
        if (t == null) return;
        var u = t.Url;
        if (!Address.IsKeyboardFocusWithin) Address.Text = IsBlank(u) ? "" : u;
        AddressHint.Visibility = Address.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        (SiteIcon.Text, SiteIcon.Foreground) =
            t.Incognito ? ("", (Brush)FindResource("Incognito")) :
            IsBlank(u) ? ("", (Brush)FindResource("Dim")) :
            u.StartsWith("https:") ? ("", (Brush)FindResource("Dim")) :
            ("", (Brush)FindResource("Dim"));
        Title = IsBlank(u) ? "Brauzer" : t.Title + " – Brauzer";
        UpdateStar();
    }

    void UpdateNav()
    {
        var cw = cur?.Web.CoreWebView2;
        BackBtn.IsEnabled = cw?.CanGoBack == true;
        FwdBtn.IsEnabled = cw?.CanGoForward == true;
    }

    void UpdateBlocked()
    {
        var n = cur?.Blocked ?? 0;
        BlockedBadge.Visibility = n > 0 && S.AdBlock ? Visibility.Visible : Visibility.Collapsed;
        BlockedText.Text = n.ToString();
        BlockedBadge.ToolTip = L.T("Šajā lapā bloķēti: {0}", n);
    }

    static readonly Regex Scheme = new(@"^[a-zA-Z][a-zA-Z0-9+.\-]*:", RegexOptions.Compiled);

    string ToUrl(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return "";
        if (s.StartsWith("localhost") || Regex.IsMatch(s, @"^\d{1,3}(\.\d{1,3}){3}(:\d+)?(/.*)?$")) return "http://" + s;
        if (Scheme.IsMatch(s) && (s.Contains("://") || s.StartsWith("about:") || s.StartsWith("data:"))) return s;
        if (!s.Contains(' ') && Regex.IsMatch(s, @"^[^\s/]+\.[a-zA-Z]{2,}(:\d+)?(/.*)?$")) return "https://" + s;
        return S.SearchUrl(s);
    }

    void Go(string input)
    {
        var url = ToUrl(input);
        if (url.Length == 0 || cur == null) return;
        var cw = cur.Web.CoreWebView2;
        if (cw == null) cur.PendingUrl = url; else cw.Navigate(url);
        cur.Web.Focus();
    }

    void Address_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { Suggest.IsOpen = false; Go(Address.Text); e.Handled = true; }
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

    void Back_Click(object sender, RoutedEventArgs e) { if (cur?.Web.CoreWebView2?.CanGoBack == true) cur.Web.CoreWebView2.GoBack(); }
    void Fwd_Click(object sender, RoutedEventArgs e) { if (cur?.Web.CoreWebView2?.CanGoForward == true) cur.Web.CoreWebView2.GoForward(); }
    void Reload_Click(object sender, RoutedEventArgs e)
    {
        var cw = cur?.Web.CoreWebView2;
        if (cw == null) return;
        if (cur!.Loading) cw.Stop(); else cw.Reload();
    }
    void Downloads_Click(object sender, RoutedEventArgs e) => cur?.Web.CoreWebView2?.OpenDefaultDownloadDialog();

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
    //  Izvēlne
    // ================================================================

    void Menu_Click(object sender, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        MenuItem Item(string text, string icon, string keys, Action a, bool enabled = true)
        {
            var mi = new MenuItem { Header = text, Tag = icon, InputGestureText = keys, IsEnabled = enabled };
            mi.Click += (_, _) => a();
            m.Items.Add(mi);
            return mi;
        }
        var hasPage = cur?.Web.CoreWebView2 != null && !IsBlank(cur.Url);
        Item(L.T("Jauna cilne"), "", "Ctrl+T", () => OpenTab(""));
        Item(L.T("Jauna inkognito cilne"), "", "Ctrl+Shift+N", () => OpenTab("", incognito: true));
        Item(L.T("Atvērt aizvērto cilni"), "", "Ctrl+Shift+T", ReopenClosed, closed.Count > 0);
        m.Items.Add(new Separator());
        Item(L.T("Vēsture"), "\uE81C", "Ctrl+H", () => TogglePanel("history"));
        Item(L.T("Grāmatzīmes"), "\uE728", "Ctrl+Shift+O", () => TogglePanel("bookmarks"));
        Item(L.T("Saglabātās paroles"), "\uE8D7", "", () => TogglePanel("passwords"));
        Item(Store.IsBookmarked(cur?.Url ?? "") ? L.T("Noņemt no grāmatzīmēm") : L.T("Pievienot grāmatzīmēm"), "\uE734", "Ctrl+D", ToggleBookmark, hasPage);
        m.Items.Add(new Separator());
        Item(L.T("Lejupielādes"), "", "Ctrl+J", () => cur?.Web.CoreWebView2?.OpenDefaultDownloadDialog(), cur?.Web.CoreWebView2 != null);
        Item(L.T("Drukāt…"), "", "Ctrl+P", () => cur?.Web.CoreWebView2?.ShowPrintUI(), hasPage);
        Item(L.T("Pilnekrāns"), "", "F11", () => SetFullScreen(!fullScreen));
        m.Items.Add(new Separator());
        Item(L.T("Iestatījumi"), "", "", OpenSettings);
        Item(L.T("Par Brauzer"), "", "", () => MessageBox.Show(this,
            "Brauzer " + System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) + "\n" +
            L.T("Izstrādāja {0}", "Jazekss · JKapps") + "\nhttps://github.com/Jazekss/Brauzer", "Brauzer"));
        m.IsOpen = true;
    }

    void OpenSettings()
    {
        var w = new SettingsWindow { Owner = this };
        w.ShowDialog();
        if (w.LanguageChanged) { L.Init(S.Lang); ApplyTexts(); foreach (var t in Tabs) t.Title = t.Title; }
        if (w.ThemeChanged) Theme.Apply(S.Theme);
        UpdateBlocked();
        UpdateAddress();
        S.Save();
    }

    void ApplyTexts()
    {
        AddressHint.Text = L.T("Meklē vai ieraksti adresi");
        BackBtn.ToolTip = L.T("Atpakaļ") + " (Alt+←)";
        FwdBtn.ToolTip = L.T("Uz priekšu") + " (Alt+→)";
        ReloadBtn.ToolTip = L.T("Pārlādēt") + " (F5)";
        NewTabBtn.ToolTip = L.T("Jauna cilne") + " (Ctrl+T)";
        DownloadsBtn.ToolTip = L.T("Lejupielādes") + " (Ctrl+J)";
        MenuBtn.ToolTip = L.T("Izvēlne");
        LogoBtn.ToolTip = "Brauzer";
        MinBtn.ToolTip = L.T("Minimizēt");
        CloseBtn.ToolTip = L.T("Aizvērt");
        OnStateChanged();
        // Ikonu pogām nosaukums ekrāna lasītājiem un UI Automation = paskaidre
        foreach (var b in new[] { BackBtn, FwdBtn, ReloadBtn, NewTabBtn, DownloadsBtn, MenuBtn, LogoBtn, MinBtn, MaxBtn, CloseBtn })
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

        if (ctrl && !shift && k == Key.T) H(() => OpenTab(""));
        else if (ctrl && shift && k == Key.N) H(() => OpenTab("", incognito: true));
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
        else if (ctrl && shift && k == Key.O) H(() => TogglePanel("bookmarks"));
        else if (ctrl && k == Key.D) H(ToggleBookmark);
        else if (ctrl && k == Key.J) H(() => cur?.Web.CoreWebView2?.OpenDefaultDownloadDialog());
        else if (k == Key.F11) H(() => SetFullScreen(!fullScreen));
        else if (k == Key.Escape && fullScreen && cur?.Web.CoreWebView2?.ContainsFullScreenElement != true) H(() => SetFullScreen(false));
        else if (alt && k == Key.Left) H(() => Back_Click(this, new RoutedEventArgs()));
        else if (alt && k == Key.Right) H(() => Fwd_Click(this, new RoutedEventArgs()));
        else if (k == Key.F5 || ctrl && k == Key.R) H(() => cur?.Web.CoreWebView2?.Reload());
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

    void SetFullScreen(bool on)
    {
        if (on == fullScreen) return;
        fullScreen = on;
        var g = (Grid)RootBorder.Child;
        g.RowDefinitions[0].Height = new GridLength(on ? 0 : 40);
        g.RowDefinitions[1].Height = on ? new GridLength(0) : GridLength.Auto;
        g.RowDefinitions[2].Height = new GridLength(on ? 0 : 2);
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

    void SaveSession()
    {
        S.Tabs = Tabs.Where(t => !t.Incognito && !IsBlank(t.Url)).Select(t => new SavedTab { Url = t.Url, Title = t.Title }).ToList();
        var normal = Tabs.Where(t => !t.Incognito && !IsBlank(t.Url)).ToList();
        S.CurrentTab = cur != null && normal.Contains(cur) ? normal.IndexOf(cur) : 0;
        S.Maximized = WindowState == WindowState.Maximized;
        var b = RestoreBounds;
        if (!b.IsEmpty) { S.Left = b.Left; S.Top = b.Top; S.Width = b.Width; S.Height = b.Height; }
        S.Save();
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
