using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

public partial class App : Application
{
    public static Settings S { get; private set; } = new();
    /// <summary>Visi atvērtie pārlūka logi</summary>
    public static new List<MainWindow> Windows { get; } = new();
    public static MainWindow? LastActive { get; set; }

    static Task<CoreWebView2Environment>? env;
    /// <summary>Viena WebView2 vide visiem logiem (paplašinājumi ieslēgti)</summary>
    public static Task<CoreWebView2Environment> EnvAsync() =>
        env ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.Root, "web"),
            new CoreWebView2EnvironmentOptions
            {
                AreBrowserExtensionsEnabled = true,
                // Testēšana (brauzer://debug): vāja vai nekāda video karte
                AdditionalBrowserArguments = (S.HwGpu switch { 2 => "--disable-gpu", 1 => "--disable-gpu-rasterization --disable-accelerated-video-decode", _ => "" }
                    + (S.BackCache ? "" : " --disable-features=BackForwardCache")).Trim(),
            });

    /// <summary>Kļūdu žurnāls: &lt;datu mape&gt;\\errors.log (pēdējie ~200 KB)</summary>
    public static void Log(Exception ex)
    {
        try
        {
            var f = Path.Combine(Settings.Root, "errors.log");
            if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Delete(f);
            File.AppendAllText(f, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // jau strādā – nodod saites / «jauns (inkognito) logs» esošajam Brauzer
        if (!SingleInstance.Claim(e.Args)) { Shutdown(); return; }
        // Kļūda vienā funkcijā nedrīkst aizvērt visu pārlūku ar visām cilnēm
        DispatcherUnhandledException += (_, a) =>
        {
            Log(a.Exception);
            a.Handled = true;
            try { (LastActive ?? Windows.LastOrDefault())?.Toast(L.T("Kļūda: {0}", a.Exception.Message)); } catch { }
        };
        // Izvēlnes nav loga vizuālajā kokā – lai tās būtu slepenā režīma / inkognito loga krāsās, piešķir loga krāsas
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ContextMenu), System.Windows.Controls.ContextMenu.OpenedEvent,
            new RoutedEventHandler((s, _) => Brauzer.MainWindow.ShareWindowPalette((FrameworkElement)s)));
        TaskScheduler.UnobservedTaskException += (_, a) => { Log(a.Exception); a.SetObserved(); };
        S = Settings.Load();
        L.Init(S.Lang);
        Theme.Apply(S.Theme);
        AdBlock.Load();
        if (!S.SetupDone)
        {
            // Pirmā palaišana: iestatīšanas ceļvedis
            new SetupWizard().ShowDialog();
            S.SetupDone = true;
            S.Save();
            L.Init(S.Lang);
            Theme.Apply(S.Theme);
        }
        var urls = e.Args.Where(SingleInstance.IsUrl).ToList();
        UrlGuard.EnsureLocal();
        // no uzdevumjoslas saraksta «Jauns inkognito logs», kad Brauzer vēl nestrādā – tikai inkognito logs (bez sesijas atjaunošanas)
        var w = e.Args.Contains("--incognito") ? new MainWindow { IncognitoWindow = true } : new MainWindow { Restore = true };
        Sync.Start();
        Updates.Start();
        Exit += (_, _) => Downloads.StopAll();
        w.StartupUrls.AddRange(urls);
        w.PlaceFromSettings();
        Windows.Add(w);
        MainWindow = w;
        ShutdownMode = ShutdownMode.OnLastWindowClose;
        w.Show();
        if (SetupWizard.Pending is { } imp) { SetupWizard.Pending = null; w.Dispatcher.BeginInvoke(() => w.RunSetupImport(imp.Src, imp.Bm, imp.Hist, imp.Pw, imp.Ql), System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
        SingleInstance.Listen();
        SingleInstance.ApplyJumpList();
    }

    /// <summary>Atver jaunu pārlūka logu</summary>
    public static MainWindow NewWindow(bool incognito = false, string? url = null, Point? at = null)
    {
        var w = new MainWindow { IncognitoWindow = incognito };
        if (url != null) w.StartupUrls.Add(url);
        var src = LastActive ?? Windows.LastOrDefault();
        w.Width = src?.ActualWidth > 300 ? Math.Min(src.ActualWidth, 1400) : 1200;
        w.Height = src?.ActualHeight > 200 ? Math.Min(src.ActualHeight, 900) : 800;
        if (at is { } p) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = p.X; w.Top = p.Y; }
        else if (src != null && src.WindowState == WindowState.Normal) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = src.Left + 40; w.Top = src.Top + 40; }
        Windows.Add(w);
        w.Show();
        return w;
    }
}
