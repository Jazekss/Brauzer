using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>Viena lejupielāde (aktīvā vai no vēstures)</summary>
public class DlEntry : INotifyPropertyChanged
{
    public long Id { get; set; }
    public string Url { get; set; } = "";
    string path = "";
    public string Path { get => path; set { path = value; On(); On(nameof(FileName)); } }
    public string FileName => System.IO.Path.GetFileName(path);
    public long Total { get; set; }
    public long Received { get; set; }
    /// <summary>0 = notiek, 1 = pabeigta, 2 = neizdevās, 3 = atcelta</summary>
    int state;
    public int State { get => state; set { state = value; On(); On(nameof(Running)); On(nameof(Done)); On(nameof(IsExt)); } }
    public bool Running => state == 0;
    public bool Done => state == 1;
    bool paused;
    public bool Paused { get => paused; set { paused = value; On(); On(nameof(PauseGlyph)); } }
    public string PauseGlyph => paused ? "" : "";
    public long Started { get; set; }
    public long Ended { get; set; }
    public CoreWebView2DownloadOperation? Op { get; set; }
    /// <summary>Paša Brauzer lejupielāde (HLS straume) – atcelšanai</summary>
    public System.Threading.CancellationTokenSource? Cancel { get; set; }
    long lastBytes; DateTime lastAt = DateTime.Now; double speed;

    ImageSource? icon;
    public ImageSource? Icon { get => icon ??= Downloads.IconFor(this); set { icon = value; On(); } }

    /// <summary>Lejupielādētais fails ir paplašinājums (.zip/.crx ar manifest.json)</summary>
    ExtFile.Info? ext;
    public ExtFile.Info? Ext { get => ext; set { ext = value; On(); On(nameof(IsExt)); On(nameof(ExtAction)); } }
    public bool IsExt => ext != null && state == 1;
    public string ExtAction => L.T("Pievienot kā paplašinājumu");

    /// <summary>Teksts apstrādes laikā (piem., "Pārveido par MP3…") lejupielādes progresa vietā</summary>
    public string? Label { get; set; }
    public double Progress => Total > 0 ? Math.Min(100, Received * 100.0 / Total) : 0;
    public bool Indeterminate => Total <= 0;

    public string Sub
    {
        get
        {
            if (state == 0)
            {
                if (Label != null) return Label;
                if (paused) return L.T("Apturēts") + " · " + Fmt.Size(Received) + (Total > 0 ? " / " + Fmt.Size(Total) : "");
                var s = Fmt.Size(Received) + (Total > 0 ? " / " + Fmt.Size(Total) : "");
                if (speed > 1) s += " · " + Fmt.Size((long)speed) + "/s";
                if (speed > 1 && Total > Received) s += " · " + L.T("atlicis {0}", Fmt.Duration(TimeSpan.FromSeconds((Total - Received) / speed)));
                return s;
            }
            if (state == 2) return L.T("Neizdevās");
            if (state == 3) return L.T("Atcelta");
            if (!File.Exists(path)) return L.T("Fails ir dzēsts vai pārvietots");
            var when = DateTimeOffset.FromUnixTimeMilliseconds(Started).LocalDateTime;
            var took = Ended > Started ? TimeSpan.FromMilliseconds(Ended - Started) : TimeSpan.Zero;
            return Fmt.Size(Total) + " · " + Fmt.When(when) + " · " + L.T("ilga {0}", Fmt.Duration(took)) + " · " + HostOf(Url);
        }
    }

    static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : "";

    public void Tick()
    {
        var now = DateTime.Now;
        var dt = (now - lastAt).TotalSeconds;
        if (dt >= 0.8)
        {
            var inst = (Received - lastBytes) / dt;
            speed = speed <= 0 ? inst : speed * 0.6 + inst * 0.4;
            lastBytes = Received; lastAt = now;
        }
        On(nameof(Progress)); On(nameof(Sub)); On(nameof(Indeterminate));
    }

    public void Refresh() { On(nameof(Sub)); icon = null; On(nameof(Icon)); }

    public event PropertyChangedEventHandler? PropertyChanged;
    void On([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public static class Fmt
{
    public static string Size(long b)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double v = b; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return (i == 0 ? v.ToString("0") : v.ToString(v < 10 ? "0.0" : "0")) + " " + u[i];
    }

    public static string Duration(TimeSpan t) =>
        t.TotalSeconds < 1 ? "<1 s" : t.TotalSeconds < 60 ? $"{(int)t.TotalSeconds} s" : t.TotalMinutes < 60 ? $"{(int)t.TotalMinutes} min {t.Seconds} s" : $"{(int)t.TotalHours} h {t.Minutes} min";

    public static string When(DateTime t)
    {
        var d = (DateTime.Today - t.Date).Days;
        return d == 0 ? L.T("šodien") + " " + t.ToString("HH:mm") : d == 1 ? L.T("vakar") + " " + t.ToString("HH:mm") : t.ToString("d.MM.yyyy HH:mm");
    }
}

/// <summary>Lejupielāžu pārvaldnieks – kopīgs visiem logiem.</summary>
public static class Downloads
{
    public static ObservableCollection<DlEntry> Items { get; } = new();
    public static event Action? Changed;
    public static void RaiseChanged() => Changed?.Invoke();
    /// <summary>Ir pabeigta lejupielāde, ko lietotājs vēl nav apskatījis</summary>
    public static bool Unseen { get; set; }
    static bool loaded;
    static Settings S => App.S;

    public static void Load()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            foreach (var d in Store.Downloads(limit: 300))
                Items.Add(new DlEntry { Id = d.Id, Url = d.Url, Path = d.Path, Total = d.Size, Received = d.Size, State = d.State == 0 ? 2 : d.State, Started = d.Started, Ended = d.Ended });
        }
        catch { }
        // agrāk lejupielādētie paplašinājumi (zip/crx) – poga "Pievienot kā paplašinājumu"
        var probe = Items.Where(i => i.State == 1 && System.IO.Path.GetExtension(i.Path).ToLowerInvariant() is ".zip" or ".crx").Take(40).ToList();
        if (probe.Count > 0) _ = Task.Run(() =>
        {
            foreach (var i in probe) if (ExtFile.Probe(i.Path) is { } inf) Application.Current.Dispatcher.BeginInvoke(() => i.Ext = inf);
        });
    }

    public static void Hook(MainWindow w, CoreWebView2 cw)
    {
        cw.DownloadStarting += (_, e) =>
        {
            Load();
            e.Handled = true; // savs lejupielāžu logs WebView2 noklusētā vietā
            var name = System.IO.Path.GetFileName(e.ResultFilePath);
            if (S.AskWhereToSave)
            {
                var def = e.GetDeferral();
                w.Dispatcher.BeginInvoke(() =>
                {
                    var d = new Microsoft.Win32.SaveFileDialog { FileName = name, InitialDirectory = S.Downloads, Title = L.T("Kur saglabāt?") };
                    if (d.ShowDialog(w) == true) { e.ResultFilePath = d.FileName; Start(w, e); }
                    else e.Cancel = true;
                    def.Complete();
                });
                return;
            }
            Directory.CreateDirectory(S.Downloads);
            e.ResultFilePath = Unique(System.IO.Path.Combine(S.Downloads, name));
            Start(w, e);
        };
    }

    internal static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = System.IO.Path.GetDirectoryName(path)!;
        var n = System.IO.Path.GetFileNameWithoutExtension(path);
        var ext = System.IO.Path.GetExtension(path);
        for (int i = 1; ; i++)
        {
            var p = System.IO.Path.Combine(dir, $"{n} ({i}){ext}");
            if (!File.Exists(p)) return p;
        }
    }

    static void Start(MainWindow w, CoreWebView2DownloadStartingEventArgs e)
    {
        var op = e.DownloadOperation;
        var it = new DlEntry
        {
            Url = op.Uri, Path = e.ResultFilePath, Total = (long)(op.TotalBytesToReceive ?? 0), Started = Store.Now(), Op = op, State = 0,
        };
        try { it.Id = Store.AddDownload(it.Url, it.Path, it.Total); } catch { }
        Items.Insert(0, it);
        op.BytesReceivedChanged += (_, _) =>
        {
            it.Received = op.BytesReceived;
            if (op.TotalBytesToReceive is { } tot) it.Total = (long)tot;
            it.Tick();
            Changed?.Invoke();
        };
        op.StateChanged += (_, _) =>
        {
            if (op.State == CoreWebView2DownloadState.InProgress) return;
            it.Ended = Store.Now();
            it.Path = op.ResultFilePath;
            if (op.State == CoreWebView2DownloadState.Completed) { it.State = 1; it.Total = it.Received = op.BytesReceived; Unseen = true; }
            else it.State = op.InterruptReason == CoreWebView2DownloadInterruptReason.UserCanceled ? 3 : 2;
            it.Op = null;
            try { Store.FinishDownload(it.Id, it.Path, it.Total, it.State); } catch { }
            it.Refresh();
            Changed?.Invoke();
            if (it.State != 1) return;
            var ext = System.IO.Path.GetExtension(it.Path).ToLowerInvariant();
            if (ext is ".zip" or ".crx")
            {
                // paplašinājums? – uzreiz pajautā, vai pievienot (bez apstiprinājuma nekas netiek uzstādīts)
                var path = it.Path;
                _ = Task.Run(() => ExtFile.Probe(path)).ContinueWith(t =>
                {
                    if (t.Result is { } inf) { it.Ext = inf; _ = ExtFile.OfferAsync(App.LastActive ?? w, path, it.Url, inf); }
                    else (App.LastActive ?? w).Toast(L.T("Lejupielādēts: {0}", it.FileName));
                }, TaskScheduler.FromCurrentSynchronizationContext());
                return;
            }
            (App.LastActive ?? w).Toast(L.T("Lejupielādēts: {0}", it.FileName));
        };
        Changed?.Invoke();
        w.ShowDownloads();
    }

    // ---------- Darbības ----------

    public static void Open(DlEntry d)
    {
        if (!File.Exists(d.Path)) return;
        try { Process.Start(new ProcessStartInfo(d.Path) { UseShellExecute = true }); } catch { }
    }

    public static void ShowInFolder(DlEntry d)
    {
        try
        {
            if (File.Exists(d.Path)) Process.Start("explorer.exe", "/select,\"" + d.Path + "\"");
            else Process.Start(new ProcessStartInfo(System.IO.Path.GetDirectoryName(d.Path) ?? S.Downloads) { UseShellExecute = true });
        }
        catch { }
    }

    public static void Remove(DlEntry d)
    {
        d.Op?.Cancel();
        d.Cancel?.Cancel();
        Items.Remove(d);
        try { Store.DeleteDownload(d.Id); } catch { }
        Changed?.Invoke();
    }

    public static void DeleteFile(DlEntry d)
    {
        try { if (File.Exists(d.Path)) File.Delete(d.Path); } catch { }
        Remove(d);
    }

    public static void ClearFinished()
    {
        foreach (var d in Items.Where(x => !x.Running).ToList()) Items.Remove(d);
        try { Store.ClearDownloads(); } catch { }
        Changed?.Invoke();
    }

    public static void TogglePause(DlEntry d)
    {
        if (d.Op == null) return;
        try
        {
            if (d.Paused) { d.Op.Resume(); d.Paused = false; }
            else if (d.Op.CanResume || d.Op.State == CoreWebView2DownloadState.InProgress) { d.Op.Pause(); d.Paused = true; }
        }
        catch { }
        d.Tick();
    }

    // ---------- Ikonas ----------

    static readonly Dictionary<string, ImageSource?> IconCache = new();
    static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".ico", ".tif", ".tiff" };

    public static ImageSource? IconFor(DlEntry d)
    {
        var ext = System.IO.Path.GetExtension(d.Path);
        // attēliem – sīktēls
        if (d.Done && ImageExt.Contains(ext) && File.Exists(d.Path))
        {
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = 72;
                b.UriSource = new Uri(d.Path);
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch { }
        }
        if (IconCache.TryGetValue(ext, out var c)) return c;
        return IconCache[ext] = ShellIcon(string.IsNullOrEmpty(ext) ? ".bin" : ext);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    static ImageSource? ShellIcon(string ext)
    {
        try
        {
            var info = new SHFILEINFO();
            // SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES
            SHGetFileInfo("x" + ext, 0x80, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x100 | 0x0 | 0x10);
            if (info.hIcon == IntPtr.Zero) return null;
            var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            DestroyIcon(info.hIcon);
            src.Freeze();
            return src;
        }
        catch { return null; }
    }

    /// <summary>Konteksta izvēlne lejupielādei (kopīga logam un iestatījumu lapai)</summary>
    public static ContextMenu Menu(DlEntry d, MainWindow w)
    {
        var m = new ContextMenu();
        MainWindow.MI(m, L.T("Atvērt"), "", () => Open(d), d.Done && File.Exists(d.Path));
        if (d.IsExt) MainWindow.MI(m, L.T("Pievienot kā paplašinājumu"), "\uEA86", () => _ = ExtFile.OfferAsync(w, d.Path, d.Url, d.Ext));
        MainWindow.MI(m, L.T("Rādīt mapē"), "", () => ShowInFolder(d));
        if (d.Done && File.Exists(d.Path))
        {
            MainWindow.MI(m, L.T("Kontrolsumma (SHA-256 / MD5)"), "\uE9D5", () => FileTools.Checksum(w, d.Path));
            if (Converter.On(false) && (Converter.IsImage(d.Path) || Converter.IsMedia(d.Path))) MainWindow.MI(m, L.T("Konvertēt…"), "\uE8AB", () => Converter.Run(w, c => c.Files(w, new[] { d.Path })));
            if (FileTools.CanClean(d.Path)) MainWindow.MI(m, L.T("Notīrīt metadatus"), "\uE72E", () => FileTools.Clean(w, d.Path));
        }
        MainWindow.MI(m, L.T("Kopēt saiti"), "", () => { try { Clipboard.SetText(d.Url); } catch { } });
        MainWindow.MI(m, L.T("Lejupielādēt vēlreiz"), "", () => w.Download(d.Url), !d.Running && d.Url.StartsWith("http"));
        if (d.Running) MainWindow.MI(m, L.T("Atcelt"), "", () => { d.Op?.Cancel(); d.Cancel?.Cancel(); });
        MainWindow.Sep(m);
        MainWindow.MI(m, L.T("Noņemt no saraksta"), "", () => Remove(d));
        MainWindow.MI(m, L.T("Dzēst failu"), "", () =>
        {
            if (MessageBox.Show(w, L.T("Dzēst failu {0} no diska?", d.FileName), "Brauzer", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes) DeleteFile(d);
        }, d.Done && File.Exists(d.Path));
        return m;
    }

    /// <summary>Saraksta rindu klikšķi (pogas rindā atšķir pēc Tag)</summary>
    public static void WireList(ItemsControl list, MainWindow w, Action? after = null)
    {
        list.AddHandler(Button.ClickEvent, new RoutedEventHandler((_, e) =>
        {
            if (e.OriginalSource is not Button b || b.DataContext is not DlEntry d) return;
            e.Handled = true;
            switch (b.Tag as string)
            {
                case "folder": ShowInFolder(d); break;
                case "remove": Remove(d); break;
                case "cancel": d.Op?.Cancel(); break;
                case "pause": TogglePause(d); break;
                case "addext": _ = ExtFile.OfferAsync(w, d.Path, d.Url, d.Ext); break;
            }
            after?.Invoke();
        }));
        list.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (FindParent<Button>(e.OriginalSource as DependencyObject) != null) return;
            if ((e.OriginalSource as FrameworkElement)?.DataContext is DlEntry d && d.Done) Open(d);
        }), true);
        list.AddHandler(UIElement.MouseRightButtonUpEvent, new MouseButtonEventHandler((_, e) =>
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is not DlEntry d) return;
            e.Handled = true;
            Menu(d, w).IsOpen = true;
        }), true);
    }

    public static T? FindParent<T>(DependencyObject? o) where T : DependencyObject
    {
        while (o != null && o is not T) o = o is Visual || o is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
        return o as T;
    }
}

public partial class MainWindow
{
    Popup? dlPopup;

    void Downloads_Click(object sender, RoutedEventArgs e) => ShowDownloads();

    internal void Download(string url)
    {
        // WebView2 nav lejupielādes API – palaiž caur lapu ar <a download>
        var t = cur?.Web.CoreWebView2 != null && !cur.IsInternal ? cur : Tabs.FirstOrDefault(x => x.Web.CoreWebView2 != null && !x.IsInternal);
        if (t?.Web.CoreWebView2 == null) { OpenTab(url); return; }
        _ = t.Web.CoreWebView2.ExecuteScriptAsync("(function(){var a=document.createElement('a');a.href=" + System.Text.Json.JsonSerializer.Serialize(url) + ";a.download='';document.body.appendChild(a);a.click();a.remove()})()");
    }

    internal void ShowDownloads()
    {
        Downloads.Load();
        Downloads.Unseen = false;
        UpdateDownloadButton();
        if (dlPopup?.IsOpen == true) return;
        var root = new StackPanel { Width = 400 };
        // Virsraksts
        var head = new DockPanel { Margin = new Thickness(14, 10, 8, 6) };
        var settings = new Button { Style = (Style)FindResource("IconBtn"), Content = "", ToolTip = L.T("Lejupielāžu iestatījumi") };
        var folder = new Button { Style = (Style)FindResource("IconBtn"), Content = "", ToolTip = L.T("Atvērt lejupielāžu mapi") };
        DockPanel.SetDock(settings, Dock.Right); DockPanel.SetDock(folder, Dock.Right);
        head.Children.Add(settings); head.Children.Add(folder);
        var title = new TextBlock { Text = L.T("Lejupielādes"), FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        head.Children.Add(title);
        root.Children.Add(head);

        var recent = Downloads.Items.Take(8).ToList();
        if (recent.Count == 0)
        {
            var empty = new TextBlock { Text = L.T("Lejupielāžu vēl nav. Faili tiks saglabāti mapē:") + "\n" + S.Downloads, Margin = new Thickness(16, 6, 16, 16), TextWrapping = TextWrapping.Wrap };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            root.Children.Add(empty);
        }
        else
        {
            var list = new ItemsControl { ItemsSource = recent, ItemTemplate = (DataTemplate)FindResource("DlRow"), Margin = new Thickness(6, 0, 6, 4) };
            Downloads.WireList(list, this);
            root.Children.Add(list);
        }
        var foot = new DockPanel { Margin = new Thickness(8, 2, 8, 8) };
        var all = new Button { Style = (Style)FindResource("LinkBtn"), Content = L.T("Visas lejupielādes") };
        var clear = new Button { Style = (Style)FindResource("LinkBtn"), Content = L.T("Notīrīt sarakstu"), IsEnabled = Downloads.Items.Any(x => !x.Running) };
        DockPanel.SetDock(clear, Dock.Right);
        foot.Children.Add(clear); foot.Children.Add(all);
        root.Children.Add(foot);

        dlPopup = MakeFlyout(root, DownloadsBtn);
        settings.Click += (_, _) => { dlPopup.IsOpen = false; OpenSettings("downloads"); };
        folder.Click += (_, _) => { dlPopup.IsOpen = false; try { Process.Start(new ProcessStartInfo(S.Downloads) { UseShellExecute = true }); } catch { } };
        all.Click += (_, _) => { dlPopup.IsOpen = false; OpenSettings("downloads"); };
        clear.Click += (_, _) => { Downloads.ClearFinished(); dlPopup.IsOpen = false; };
        dlPopup.IsOpen = true;
    }

    /// <summary>Izkrītošs logs zem pogas (atsevišķs HWND, tāpēc redzams virs lapas)</summary>
    internal Popup MakeFlyout(UIElement content, UIElement anchor)
    {
        var b = new Border { Child = content, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(10, 2, 10, 14) };
        b.SetResourceReference(Border.BackgroundProperty, "Popup");
        b.SetResourceReference(Border.BorderBrushProperty, "Divider");
        b.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.35 };
        TextElement.SetFontFamily(b, FontFamily);
        TextElement.SetFontSize(b, 13);
        // vienlaikus atvērts tikai viens uznirstošais logs
        if (openFlyout?.IsOpen == true) openFlyout.IsOpen = false;
        var p = new Popup
        {
            Child = b, PlacementTarget = anchor, Placement = PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = false,
            PopupAnimation = PopupAnimation.Fade, HorizontalOffset = -(content is FrameworkElement fe ? fe.Width : 380) + 36,
        };
        p.Opened += (_, _) => openFlyout = p;
        foreach (var (k, br) in winBrushes) b.Resources[k] = new SolidColorBrush(br.Color); // slepenā režīma / inkognito loga krāsas
        return p;
    }
    Popup? openFlyout;

    internal void CloseFlyouts() { if (openFlyout?.IsOpen == true) openFlyout.IsOpen = false; Suggest.IsOpen = false; }

    System.Windows.Threading.DispatcherTimer? dlTimer, dlFlash;
    int dlPrevRunning;
    bool dlMoving;

    /// <summary>Svītriņa zem lejupielāžu pogas seko visām lejupielādēm (arī YouTube/HLS) – kamēr kāda notiek, atjauno ik 0,4 s</summary>
    void InitDownloadIndicator()
    {
        void Kick() => Dispatcher.BeginInvoke(() =>
        {
            if (dlTimer == null) { dlTimer = new() { Interval = TimeSpan.FromMilliseconds(400) }; dlTimer.Tick += (_, _) => UpdateDownloadButton(); }
            UpdateDownloadButton();
        });
        System.Collections.Specialized.NotifyCollectionChangedEventHandler onItems = (_, _) => Kick();
        Action onChanged = Kick;
        Downloads.Items.CollectionChanged += onItems;
        Downloads.Changed += onChanged;
        Closed += (_, _) => { Downloads.Items.CollectionChanged -= onItems; Downloads.Changed -= onChanged; dlTimer?.Stop(); dlFlash?.Stop(); };
    }

    void UpdateDownloadButton()
    {
        var running = Downloads.Items.Where(x => x.Running).ToList();
        const double W = 20;
        if (running.Count > 0)
        {
            dlFlash?.Stop();
            DlBar.SetResourceReference(Border.BackgroundProperty, "Accent");
            DlTrack.Visibility = Visibility.Visible;
            long tot = running.Sum(x => x.Total), rec = running.Sum(x => x.Received);
            var unknown = running.Any(x => x.Total <= 0);
            if (unknown)
            {
                // izmērs nav zināms – īss gabaliņš lēni skrien pa svītru
                DlBar.Width = 7;
                if (!dlMoving)
                {
                    dlMoving = true;
                    DlBarMove.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(-7, W, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
                }
            }
            else
            {
                if (dlMoving) { dlMoving = false; DlBarMove.BeginAnimation(TranslateTransform.XProperty, null); DlBarMove.X = 0; }
                DlBar.Width = Math.Max(2, W * rec / Math.Max(1, tot));
            }
            if (dlTimer != null && !dlTimer.IsEnabled) dlTimer.Start();
        }
        else
        {
            dlTimer?.Stop();
            if (dlMoving) { dlMoving = false; DlBarMove.BeginAnimation(TranslateTransform.XProperty, null); DlBarMove.X = 0; }
            var justDone = dlPrevRunning > 0 && Downloads.Items.Any(x => x.Done && x.Ended > Store.Now() - 5000);
            if (justDone)
            {
                // pabeigts – uz brīdi pilna zaļa svītra
                DlTrack.Visibility = Visibility.Visible;
                DlBar.Width = W;
                DlBar.Background = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
                dlFlash ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
                dlFlash.Tick -= EndFlash; dlFlash.Tick += EndFlash;
                dlFlash.Stop(); dlFlash.Start();
            }
            else if (dlFlash?.IsEnabled != true) DlTrack.Visibility = Visibility.Collapsed;
        }
        dlPrevRunning = running.Count;
        DlDot.Visibility = Downloads.Unseen && running.Count == 0 && dlFlash?.IsEnabled != true ? Visibility.Visible : Visibility.Collapsed;
    }

    void EndFlash(object? s, EventArgs e)
    {
        dlFlash?.Stop();
        DlTrack.Visibility = Visibility.Collapsed;
        DlBar.SetResourceReference(Border.BackgroundProperty, "Accent");
        DlDot.Visibility = Downloads.Unseen && !Downloads.Items.Any(x => x.Running) ? Visibility.Visible : Visibility.Collapsed;
    }
}
