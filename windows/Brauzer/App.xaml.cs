using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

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
            new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = true });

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
        // Kļūda vienā funkcijā nedrīkst aizvērt visu pārlūku ar visām cilnēm
        DispatcherUnhandledException += (_, a) =>
        {
            Log(a.Exception);
            a.Handled = true;
            try { (LastActive ?? Windows.LastOrDefault())?.Toast(L.T("Kļūda: {0}", a.Exception.Message)); } catch { }
        };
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
        var urls = e.Args.Where(a => a.StartsWith("http", StringComparison.OrdinalIgnoreCase) || a.StartsWith("brauzer:", StringComparison.OrdinalIgnoreCase)).ToList();
        var w = new MainWindow { Restore = true };
        w.StartupUrls.AddRange(urls);
        w.PlaceFromSettings();
        Windows.Add(w);
        MainWindow = w;
        ShutdownMode = ShutdownMode.OnLastWindowClose;
        w.Show();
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

public static class Theme
{
    public static bool IsDark { get; private set; } = true;

    public static bool SystemDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return true; }
    }

    public static void Apply(int mode)
    {
        IsDark = mode switch { 1 => false, 2 => true, _ => SystemDark() };
        var r = Application.Current.Resources;
        void Set(string k, string c) => r[k] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
        if (IsDark)
        {
            Set("Bg", "#1C1C20"); Set("Bar", "#232328"); Set("TabActive", "#303037"); Set("Hover", "#2E2E35");
            Set("Field", "#2B2B31"); Set("Text", "#E8E8EE"); Set("Dim", "#9A9AA6"); Set("Divider", "#36363E");
            Set("Accent", "#1A8CFF"); Set("Popup", "#26262C"); Set("Selected", "#331A8CFF"); Set("ScrollThumb", "#50FFFFFF");
        }
        else
        {
            Set("Bg", "#F3F3F6"); Set("Bar", "#E6E6EC"); Set("TabActive", "#FFFFFF"); Set("Hover", "#D8D8E0");
            Set("Field", "#FFFFFF"); Set("Text", "#1D1D22"); Set("Dim", "#61616E"); Set("Divider", "#D2D2DA");
            Set("Accent", "#0C64F0"); Set("Popup", "#F7F7FA"); Set("Selected", "#260C64F0"); Set("ScrollThumb", "#40000000");
        }
    }
}
