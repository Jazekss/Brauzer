using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Brauzer;

/// <summary>
/// Slepenais režīms tajā pašā logā: turot "+" 3 sekundes, parastās cilnes "aizbrauc", atbrauc slepenās, un loga tonis nomainās.
/// Slepenajām cilnēm ir savs WebView2 profils (sīkdatnes un sesijas saglabājas), bet nekas netiek rakstīts parastajā vēsturē.
/// Ātri iziet: poga zīmē, vēlreiz turēt "+" vai nospiest vienlaikus 4+ taustiņus ("panika").
/// </summary>
public partial class MainWindow
{
    bool secret;
    public bool SecretMode => secret;
    /// <summary>Tā režīma cilnes, kas šobrīd nav redzamas</summary>
    readonly List<BrowserTab> otherTabs = new();
    BrowserTab? otherCur;
    static bool secretLoaded;
    static string SecretFile => Path.Combine(Settings.Root, "secret.dat");

    IEnumerable<BrowserTab> NormalTabs => secret ? otherTabs : Tabs;
    IEnumerable<BrowserTab> SecretTabs => secret ? Tabs : otherTabs;

    // ---------- Turēšana 3 sekundes ----------

    const double HoldSeconds = 3;

    /// <summary>Īss klikšķis – parasta darbība; turot 3 s – ieslēdz / izslēdz slepeno režīmu</summary>
    internal void HoldForSecret(FrameworkElement el)
    {
        DispatcherTimer? timer = null, hint = null;
        bool fired = false;
        void Stop() { timer?.Stop(); hint?.Stop(); timer = hint = null; el.BeginAnimation(OpacityProperty, null); }
        el.PreviewMouseLeftButtonDown += (_, _) =>
        {
            Stop(); fired = false;
            hint = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            hint.Tick += (_, _) =>
            {
                hint?.Stop();
                Toast(secret ? L.T("Turi, lai izietu no slepenā režīma") : L.T("Turi, lai atvērtu slepeno režīmu"));
                el.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.3, TimeSpan.FromSeconds(HoldSeconds - 0.6)));
            };
            hint.Start();
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(HoldSeconds) };
            timer.Tick += (_, _) =>
            {
                Stop(); fired = true;
                // Poga vairs nedrīkst "turēt" peli – citādi nākamais klikšķis jebkur nostrādātu kā šīs pogas klikšķis
                if (el.IsMouseCaptured) el.ReleaseMouseCapture();
                if (el is MenuItem mi) CloseMenus(mi);
                SetSecret(!secret, animate: true);
            };
            timer.Start();
        };
        el.PreviewMouseLeftButtonUp += (_, e) =>
        {
            Stop();
            if (fired) { e.Handled = true; fired = false; if (el.IsMouseCaptured) el.ReleaseMouseCapture(); }
        };
        el.MouseLeave += (_, _) => { if (!fired) Stop(); };
    }

    static void CloseMenus(DependencyObject d)
    {
        DependencyObject? p = d;
        while (p != null)
        {
            if (p is ContextMenu cm) { cm.IsOpen = false; return; }
            p = LogicalTreeHelper.GetParent(p) ?? VisualTreeHelper.GetParent(p);
        }
    }

    void SecretExit_Click(object sender, RoutedEventArgs e) => SetSecret(false, animate: true);

    // ---------- Pārslēgšana ----------

    bool switching;

    internal void SetSecret(bool on, bool animate)
    {
        if (on == secret || switching) return;
        if (on && IncognitoWindow) { Toast(L.T("Inkognito logā slepenais režīms nav pieejams")); return; }
        if (!animate) { Swap(on); return; }
        // Cilnes "aizbrauc" pa kreisi, atbrauc no labās puses
        switching = true;
        var tt = new TranslateTransform();
        TabArea.RenderTransform = tt;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var outX = new DoubleAnimation(0, -80, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease };
        outX.Completed += (_, _) =>
        {
            try { Swap(on); } catch (Exception ex) { App.Log(ex); }
            var inX = new DoubleAnimation(80, 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            inX.Completed += (_, _) => { switching = false; TabArea.RenderTransform = Transform.Identity; };
            tt.BeginAnimation(TranslateTransform.XProperty, inX);
            TabArea.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(230)));
        };
        tt.BeginAnimation(TranslateTransform.XProperty, outX);
        TabArea.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(170)));
    }

    void Swap(bool on)
    {
        CloseFlyouts();
        var leaving = Tabs.ToList();
        var leavingCur = cur;
        if (secret) SaveSecret(leaving);
        foreach (var t in leaving)
        {
            t.Active = false;
            t.Frame.Visibility = Visibility.Collapsed;
            t.Web.Visibility = Visibility.Collapsed;
            // Slepenās cilnes, kas paliek fonā, nedrīkst skanēt
            if (t.Secret && t.Web.CoreWebView2 != null) t.Web.CoreWebView2.IsMuted = true;
        }
        cur = null;
        Tabs.Clear();
        secret = on;
        var coming = otherTabs.ToList();
        var comingCur = otherCur;
        otherTabs.Clear(); otherTabs.AddRange(leaving); otherCur = leavingCur;
        foreach (var t in coming)
        {
            Tabs.Add(t);
            if (t.Web.CoreWebView2 != null) t.Web.CoreWebView2.IsMuted = t.Muted;
        }
        if (secret && !secretLoaded) { secretLoaded = true; if (Tabs.Count == 0) LoadSecret(); }
        if (Tabs.Count == 0) OpenTab("", IncognitoWindow);
        else Activate(comingCur != null && Tabs.Contains(comingCur) ? comingCur : Tabs[^1]);
        SecretChip.Visibility = secret ? Visibility.Visible : Visibility.Collapsed;
        try { ApplyWindowPalette(animate: true); } catch (Exception ex) { App.Log(ex); }
        UpdateGroups(); UpdateTabWidth(); UpdateAddress();
    }

    // ---------- Slepenās sesijas glabāšana (šifrēta ar Windows DPAPI) ----------

    void SaveSecret(IEnumerable<BrowserTab> tabs)
    {
        try
        {
            var list = tabs.Where(t => t.Secret && !t.Incognito && !IsBlank(t.Url) && !t.IsInternal)
                .Select(t => new SavedTab { Url = t.Url, Title = t.Title, Pinned = t.Pinned }).ToList();
            var bytes = JsonSerializer.SerializeToUtf8Bytes(list);
            Directory.CreateDirectory(Settings.Root);
            File.WriteAllBytes(SecretFile, ProtectedData.Protect(bytes, Encoding.UTF8.GetBytes("Brauzer.secret"), DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) { App.Log(ex); }
    }

    void LoadSecret()
    {
        try
        {
            if (!File.Exists(SecretFile)) return;
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(SecretFile), Encoding.UTF8.GetBytes("Brauzer.secret"), DataProtectionScope.CurrentUser);
            foreach (var st in JsonSerializer.Deserialize<List<SavedTab>>(bytes) ?? new())
            {
                var t = OpenTab(st.Url, activate: false, title: st.Title);
                t.Pinned = st.Pinned;
            }
        }
        catch (Exception ex) { App.Log(ex); }
    }

    void SaveSecretOnClose()
    {
        // Ja šajā palaišanā slepenais režīms netika atvērts, saglabāto sesiju neaiztiek
        if (secretLoaded && SecretTabs.Any()) SaveSecret(SecretTabs);
    }

    // ---------- Loga krāsas ----------

    readonly Dictionary<string, SolidColorBrush> winBrushes = new();
    DispatcherTimer? paletteTimer;

    Dictionary<string, string>? TargetPalette() => secret ? Palettes.Secret(Theme.IsDark) : IncognitoWindow ? Palettes.IncognitoWindow() : null;

    /// <summary>Slepenajā režīmā un inkognito logā – savas krāsas (ar pāreju); citādi – tēmas krāsas.
    /// WPF resursu otas var būt "sasaldētas", tāpēc pāreja – katrā kadrā jauna ota, nevis otas animācija.</summary>
    internal void ApplyWindowPalette(bool animate)
    {
        var target = TargetPalette();
        paletteTimer?.Stop();
        var plan = new List<(string Key, Color From, Color To)>();
        foreach (var k in Theme.Keys)
        {
            Color to;
            if (target != null && target.TryGetValue(k, out var hex) && Theme.TryParse(hex, out var c)) to = c;
            else if (Theme.Current.TryGetValue(k, out var bc)) to = bc;
            else continue;
            var from = winBrushes.TryGetValue(k, out var b) ? b.Color : Theme.Current.GetValueOrDefault(k, to);
            if (target == null && b == null) continue;
            plan.Add((k, from, to));
        }
        void Set(double p)
        {
            foreach (var (k, from, to) in plan)
            {
                var c = Color.FromArgb(Lerp(from.A, to.A, p), Lerp(from.R, to.R, p), Lerp(from.G, to.G, p), Lerp(from.B, to.B, p));
                var br = new SolidColorBrush(c); br.Freeze();
                winBrushes[k] = br;
                Resources[k] = br;
            }
        }
        void Done()
        {
            Set(1);
            // Atpakaļ uz tēmu – loga krāsas noņem, lai tēmas maiņa atkal darbojas
            if (TargetPalette() == null) { foreach (var k in winBrushes.Keys) Resources.Remove(k); winBrushes.Clear(); }
        }
        if (!animate || plan.Count == 0) Done();
        else
        {
            var start = DateTime.Now;
            paletteTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            paletteTimer.Tick += (_, _) =>
            {
                var t = (DateTime.Now - start).TotalMilliseconds / 420;
                if (t >= 1) { paletteTimer!.Stop(); Done(); return; }
                Set(t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2);
            };
            paletteTimer.Start();
        }
        // Krāsaina līnija loga augšmalā: slepenajā režīmā / inkognito logā vienmēr, citādi – ja ieslēgta (brauzer://debug)
        var line = S.AccentLine > 0 ? S.AccentLine : secret || IncognitoWindow ? 2 : 0;
        RootBorder.BorderThickness = new Thickness(0, line, 0, 0);
        RootBorder.SetResourceReference(Border.BorderBrushProperty, IncognitoWindow && !secret ? "Incognito" : "Accent");
    }

    static byte Lerp(byte a, byte b, double p) => (byte)Math.Round(a + (b - a) * p);

    /// <summary>Izvēlnēm un uznirstošajiem logiem – tās pašas loga krāsas</summary>
    internal static void ShareWindowPalette(FrameworkElement popupRoot)
    {
        var target = (popupRoot as ContextMenu)?.PlacementTarget;
        var w = (target != null ? Window.GetWindow(target) as MainWindow : null) ?? App.LastActive;
        if (w == null) return;
        foreach (var k in Theme.Keys) popupRoot.Resources.Remove(k);
        foreach (var (k, b) in w.winBrushes) popupRoot.Resources[k] = new SolidColorBrush(b.Color);
    }

    // ---------- Panika: 4+ taustiņi vienlaikus ----------

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    DispatcherTimer? panicTimer;
    DateTime lastPanic;

    void StartPanicWatch()
    {
        panicTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
        panicTimer.Tick += (_, _) =>
        {
            if (!IsActive || !(secret || IncognitoWindow || cur?.Incognito == true)) return;
            var n = 0;
            for (int vk = 0x08; vk <= 0xFE; vk++)
            {
                if (vk is >= 0x10 and <= 0x12 or 0x14 or >= 0x15 and <= 0x1A or 0x5B or 0x5C or 0x90 or 0x91 or >= 0xA0 and <= 0xA5) continue;
                if ((GetAsyncKeyState(vk) & 0x8000) != 0 && ++n >= 4) break;
            }
            if (n >= 4 && (DateTime.Now - lastPanic).TotalSeconds > 1.5) { lastPanic = DateTime.Now; Panic(); }
        };
        panicTimer.Start();
    }

    /// <summary>Ātri paslēpj visu privāto: slepeno režīmu, aktīvo inkognito cilni, inkognito logu</summary>
    internal void Panic()
    {
        CloseFlyouts();
        if (secret) { SetSecret(false, animate: false); return; }
        if (IncognitoWindow) { WindowState = WindowState.Minimized; return; }
        if (cur?.Incognito == true)
        {
            foreach (var t in Tabs.Where(t => t.Incognito && t.Web.CoreWebView2 != null)) t.Web.CoreWebView2.IsMuted = true;
            var n = Tabs.LastOrDefault(x => !x.Incognito);
            if (n != null) Activate(n); else OpenTab("");
        }
    }

    // ---------- Cilnes pārvilkšana uz citu logu ----------

    /// <summary>
    /// Cilne ievilkta cita Brauzer loga ciļņu joslā. Inkognito logā var ievilkt tikai inkognito cilnes;
    /// parastajā logā – jebkuru (inkognito cilne paliek inkognito). Slepenās cilnes paliek savā logā.
    /// </summary>
    bool DropOnOtherWindow(BrowserTab t, Point screen)
    {
        foreach (var w in App.Windows)
        {
            if (w == this || !w.IsVisible || w.WindowState == WindowState.Minimized) continue;
            var local = w.TopBar.PointFromScreen(screen);
            if (local.X < 0 || local.Y < 0 || local.X > w.TopBar.ActualWidth || local.Y > w.TopBar.ActualHeight + 10) continue;
            if (t.Secret || w.secret) { Toast(L.T("Slepenās cilnes nevar pārvietot uz citu logu")); return true; }
            if (w.IncognitoWindow && !t.Incognito) { Toast(L.T("Parastu cilni nevar ievietot inkognito logā")); return true; }
            var n = w.OpenTab(t.Url, t.Incognito, title: t.Title);
            n.Pinned = false;
            CloseTab(t);
            w.Activate();
            w.Activate(n);
            return true;
        }
        return false;
    }
}
