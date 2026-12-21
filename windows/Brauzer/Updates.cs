using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Brauzer;

/// <summary>
/// Atjauninājumu pārbaude: GitHub releases/latest (Jazekss/Brauzer) 15 s pēc starta, tad ik 12 h.
/// Vienā laidienā ir gan Android APK, gan Windows exe – Windows versiju nolasa no faila nosaukuma Brauzer_&lt;ver&gt;_windows….exe.
/// Par jaunu versiju paziņo vienreiz (logs), pēc tam tikai pulsējoša ikona rīkjoslā.
/// </summary>
public static class Updates
{
    const string Repo = "Jazekss/Brauzer";
    public const string Page = "https://github.com/" + Repo + "/releases/latest";
    static Settings S => App.S;
    public record Release(string Version, string Page, string? Exe, string? ExeName, string Notes);
    public static Release? Available { get; private set; }
    public static event Action? Changed;
    static DispatcherTimer? timer;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Uzstādīts ar instalētāju (Program Files\JKapps\Brauzer vai reģistrā norādītā mape), nevis portatīvais exe</summary>
    public static bool Installed { get; } = DetectInstalled();
    static bool DetectInstalled()
    {
        try
        {
            var dir = Path.GetDirectoryName(Environment.ProcessPath) ?? "";
            foreach (var root in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
                if (root.OpenSubKey(@"Software\JKapps\Brauzer")?.GetValue("InstallPath") is string p &&
                    string.Equals(Path.GetFullPath(p).TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true;
        }
        catch { }
        return false;
    }

    public static string Current => System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    static bool Newer(string a, string b)
    {
        int[] P(string s) => s.Split('.', '-').Select(x => int.TryParse(x, out var n) ? n : 0).ToArray();
        var x = P(a); var y = P(b);
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var d = (i < x.Length ? x[i] : 0) - (i < y.Length ? y[i] : 0);
            if (d != 0) return d > 0;
        }
        return false;
    }

    public static void Start()
    {
        if (timer != null) return;
        // portatīvā atjaunināšana: vecā exe kopija paliek blakus līdz nākamajai palaišanai
        try { foreach (var f in Directory.GetFiles(Path.GetDirectoryName(Environment.ProcessPath)!, "*.bz-old")) File.Delete(f); } catch { }
        Application.Current.Exit += (_, _) => ApplyPending();
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timer.Tick += async (_, _) =>
        {
            timer.Interval = TimeSpan.FromHours(12);
            if (S.UpdateCheck) { await CheckAsync(manual: false); await UrlGuard.UpdateAsync(); }
        };
        timer.Start();
    }

    public static async Task<Release?> FetchAsync()
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases/latest");
            req.Headers.UserAgent.ParseAdd("Brauzer");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var r = await Http.SendAsync(req);
            if (!r.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            var o = doc.RootElement;
            // laidienā var būt gan instalētājs (…_windows-setup_….exe), gan portatīvais exe: instalētai versijai ņem instalētāju
            string? exe = null, name = null, ver = null; bool best = false;
            if (o.TryGetProperty("assets", out var assets))
                foreach (var a in assets.EnumerateArray())
                {
                    var n = a.GetProperty("name").GetString() ?? "";
                    var m = Regex.Match(n, @"^Brauzer_(\d+(?:\.\d+)+)_windows.*\.exe$", RegexOptions.IgnoreCase);
                    if (!m.Success || best) continue;
                    best = n.Contains("setup", StringComparison.OrdinalIgnoreCase) == Installed;
                    if (exe == null || best) { exe = a.GetProperty("browser_download_url").GetString(); name = n; ver = m.Groups[1].Value; }
                }
            if (ver == null) return null; // šajā laidienā nav Windows versijas
            return new Release(ver, o.TryGetProperty("html_url", out var h) ? h.GetString() ?? Page : Page, exe, name,
                o.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "");
        }
        catch { return null; }
    }

    /// <summary>manual = poga "Pārbaudīt tagad": paziņo arī, ja jaunākas versijas nav</summary>
    public static async Task CheckAsync(bool manual)
    {
        var rel = await FetchAsync();
        var w = App.LastActive ?? App.Windows.LastOrDefault();
        if (rel == null) { if (manual) w?.Toast(L.T("Neizdevās pārbaudīt atjauninājumus")); return; }
        if (!Newer(rel.Version, Current))
        {
            Available = null; Changed?.Invoke();
            if (manual) w?.Toast(L.T("Tev ir jaunākā versija ({0})", Current));
            return;
        }
        Available = rel;
        Changed?.Invoke();
        if (manual || S.UpdateSeen != rel.Version)
        {
            // jau bija paziņots par citu (vecāku) jaunu versiju, kas netika uzstādīta → "vēl viena versija"
            var skipped = !manual && S.UpdateSeen.Length > 0 && S.UpdateSeen != rel.Version && Newer(S.UpdateSeen, Current);
            S.UpdateSeen = rel.Version; S.Save();
            if (w != null) await w.Dispatcher.InvokeAsync(() => ShowBubble(w, skipped));
        }
    }

    /// <summary>Pulsējoša ikona rīkjoslā, kamēr ir pieejama jauna versija</summary>
    public static void Bind(MainWindow w, Button btn)
    {
        Action? run = null; // pašreizējā pulsa ieslēgšana/apturēšana (loga aktivizēšanai)
        w.Activated += (_, _) => run?.Invoke(); w.Deactivated += (_, _) => run?.Invoke(); w.StateChanged += (_, _) => run?.Invoke();
        void Upd()
        {
            run = null;
            btn.Visibility = Available != null ? Visibility.Visible : Visibility.Collapsed;
            btn.ToolTip = Available != null ? L.T("Pieejama jauna versija {0}", Available.Version) : null;
            if (Available != null)
            {
                // Pamanāms, bet ne kaitinošs: zaļa bultiņa ar maigu zaļu spīdumu, kas lēni "elpo" (nevis mirgo ar caurspīdīgumu)
                var green = Color.FromRgb(0x22, 0xC5, 0x5E);
                btn.Foreground = new SolidColorBrush(green);
                // Statisks spīdums (animēts DropShadowEffect lika visam logam pārzīmēties 60×/s – vecos datoros raustījās video).
                // "Elpo" tikai fons, 10 kadri/s, 3 reizes – kad poga parādās vai logu aktivizē; pēc tam nekustīgs (video vecos datoros neraustās).
                btn.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = green, ShadowDepth = 0, BlurRadius = 10, Opacity = 0.7 };
                var halo = new SolidColorBrush(Color.FromArgb(0x18, 0x22, 0xC5, 0x5E)); // maigs zaļš fons, kas "elpo"
                btn.Background = halo;
                var pulse = new ColorAnimation(Color.FromArgb(0x14, 0x22, 0xC5, 0x5E), Color.FromArgb(0x40, 0x22, 0xC5, 0x5E), TimeSpan.FromSeconds(1.6))
                { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), FillBehavior = FillBehavior.Stop, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                Timeline.SetDesiredFrameRate(pulse, 10);
                var last = DateTime.MinValue;
                run = () =>
                {
                    if (!w.IsActive || w.WindowState == WindowState.Minimized) { halo.BeginAnimation(SolidColorBrush.ColorProperty, null); return; }
                    if ((DateTime.Now - last).TotalMinutes < 5) return; // ne biežāk kā reizi 5 min
                    last = DateTime.Now; halo.BeginAnimation(SolidColorBrush.ColorProperty, pulse);
                };
                run();
            }
            else { btn.Effect = null; btn.ClearValue(Control.BackgroundProperty); btn.ClearValue(Control.ForegroundProperty); }
        }
        buttons[w] = btn;
        w.Closed += (_, _) => buttons.Remove(w);
        Changed += () => w.Dispatcher.BeginInvoke(Upd);
        btn.Click += async (_, _) =>
        {
            // svaigs laidiens, lai burbulis rādītu (un uzstādītu) jaunāko versiju
            if (await FetchAsync() is { } l && Available != null && Newer(l.Version, Available.Version)) { Available = l; Changed?.Invoke(); }
            ShowBubble(w);
        };
        Upd();
    }

    static readonly Dictionary<MainWindow, Button> buttons = new();
    static System.Windows.Controls.Primitives.Popup? bubble;

    /// <summary>
    /// Neuzbāzīgs burbulis pie atjauninājuma pogas (nevis logs, kas bloķē). skipped – iepriekšējā paziņotā versija
    /// arī netika uzstādīta. Pazūd pats pēc 15 s (ja pele nav virs tā) vai ar "Vēlāk".
    /// </summary>
    public static void ShowBubble(MainWindow owner, bool skipped = false)
    {
        var rel = Available;
        if (rel == null || !buttons.TryGetValue(owner, out var btn)) return;
        bubble?.SetValue(System.Windows.Controls.Primitives.Popup.IsOpenProperty, false);
        var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Margin = new Thickness(10), Padding = new Thickness(16, 12, 16, 12), Width = 400,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.35 } };
        card.SetResourceReference(Border.BackgroundProperty, "Popup");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        TextElement.SetFontFamily(card, owner.FontFamily);   // uznirstošais logs nav loga kokā – šriftu nemanto
        TextElement.SetFontSize(card, 13);
        var st = new StackPanel();
        st.Children.Add(UI.Text(L.T("Pieejama jauna versija {0}", rel.Version), 14, "Text", FontWeights.SemiBold));
        st.Children.Add(UI.Text(skipped
            ? L.T("Iznākusi vēl viena versija – iepriekšējais atjauninājums netika uzstādīts. Tev ir {0}.", Current)
            : L.T("Tev ir {0}. Atjauninājums lejupielādēsies un uzstādīsies pats – nekas nav jāpārinstalē, Brauzer tikai restartēsies un cilnes paliks.", Current), 12, "Dim", wrap: true, margin: new Thickness(0, 4, 0, 0)));
        var status = UI.Text("", 12, "Dim", wrap: true, margin: new Thickness(0, 6, 0, 0));
        st.Children.Add(status);
        var pop = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = btn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, HorizontalOffset = -360,
            AllowsTransparency = true, StaysOpen = true, PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade, Child = card,
        };
        var hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        hide.Tick += (_, _) => { if (!card.IsMouseOver) { hide.Stop(); pop.IsOpen = false; } };
        Button? install = null;
        var btns = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        install = UI.Button(L.T("Lejupielādēt un uzstādīt"), async () =>
        {
            hide.Stop(); install!.IsEnabled = false;
            status.Text = L.T("Lejupielādē…");
            // kopš pārbaudes (līdz 12 h) var būt iznākusi vēl jaunāka versija – uzstāda uzreiz jaunāko, nevis tikai nākamo
            if (await FetchAsync() is { } latest && latest.Exe != null && Newer(latest.Version, rel.Version)) { rel = latest; Available = latest; Changed?.Invoke(); }
            if (rel.Exe == null) { Open(rel.Page); pop.IsOpen = false; return; }
            try
            {
                var path = await DownloadAsync(rel, p => owner.Dispatcher.BeginInvoke(() => status.Text = L.T("Lejupielādē… {0}%", p)));
                // gatavs: restartēt tagad vai uzstādīt, kad Brauzer tiks aizvērts (bez pārinstalēšanas – cilnes atjaunojas)
                status.Text = L.T("Atjauninājums gatavs. Brauzer restartēsies, cilnes paliks.");
                btns.Children.Clear();
                var now = UI.Button(L.T("Restartēt tagad"), () => { pop.IsOpen = false; Apply(path, relaunch: true); }, "AccentBtn", "\uE72C");
                var later = UI.Button(L.T("Pēc aizvēršanas"), () =>
                {
                    pending = path; pop.IsOpen = false;
                    owner.Toast(L.T("Atjauninājums tiks uzstādīts, kad aizvērsi Brauzer"));
                });
                foreach (var b in new[] { now, later }) { b.Margin = new Thickness(0, 0, 6, 6); btns.Children.Add(b); }
            }
            catch (Exception ex) { App.Log(ex); status.Text = L.T("Neizdevās: {0}", ex.Message); install.IsEnabled = true; }
        }, "AccentBtn", "\uE896");
        foreach (var b in new[] { install, UI.Button(L.T("Atvērt lapu"), () => { Open(rel.Page); pop.IsOpen = false; }), UI.Button(L.T("Vēlāk"), () => pop.IsOpen = false) })
        { b.Margin = new Thickness(0, 0, 6, 6); btns.Children.Add(b); }
        st.Children.Add(btns);
        card.Child = st;
        MainWindow.ShareWindowPalette(card);
        pop.Closed += (_, _) => { hide.Stop(); if (bubble == pop) bubble = null; };
        bubble = pop;
        pop.IsOpen = true;
        hide.Start();
    }

    static string? pending;

    /// <summary>Uzstāda lejupielādēto atjauninājumu bez pārinstalēšanas: instalētājs klusi (pats palaiž Brauzer no jauna),
    /// portatīvais exe nomaina sevi tajā pašā vietā. relaunch=false – pēc aizvēršanas, nepalaižot no jauna.</summary>
    static void Apply(string path, bool relaunch)
    {
        try
        {
            if (path.Contains("setup", StringComparison.OrdinalIgnoreCase))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /SP-" + (relaunch ? "" : " /NORUN") });
            else
            {
                var me = Environment.ProcessPath!;
                var old = me + ".bz-old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(me, old);            // strādājošu exe drīkst pārdēvēt
                File.Move(path, me);
                if (relaunch) Process.Start(new ProcessStartInfo(me) { UseShellExecute = true, Arguments = "--after-update" });
            }
        }
        catch (Exception ex) { App.Log(ex); if (relaunch) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Arguments = path.Contains("setup", StringComparison.OrdinalIgnoreCase) ? "" : "--after-update" }); }
        if (!relaunch) return;
        foreach (var x in App.Windows.ToList()) x.Close();
        Application.Current.Shutdown();
    }

    /// <summary>Izsauc, kad Brauzer aizveras: uzstāda atlikto atjauninājumu</summary>
    public static void ApplyPending() { if (pending != null) { var p = pending; pending = null; Apply(p, relaunch: false); } }

    static void Open(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

    /// <summary>Lejupielādē jauno versiju (instalētāju vai portatīvo exe)</summary>
    static async Task<string> DownloadAsync(Release rel, Action<int> progress)
    {
        // instalētājs – pagaidu mapē; portatīvais exe – blakus pašreizējam (ja tur var rakstīt), citādi lejupielāžu mapē
        var dir = Path.GetDirectoryName(Environment.ProcessPath) ?? S.Downloads;
        if (rel.ExeName?.Contains("setup", StringComparison.OrdinalIgnoreCase) == true) dir = Path.Combine(Path.GetTempPath(), "Brauzer-update");
        else try { var t = Path.Combine(dir, ".bz-write-test"); File.WriteAllText(t, ""); File.Delete(t); } catch { dir = S.Downloads; }
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, rel.ExeName ?? $"Brauzer_{rel.Version}_windows.exe");
        var tmp = path + ".part";
        using var dl = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        using (var r = await dl.GetAsync(rel.Exe, HttpCompletionOption.ResponseHeadersRead))
        {
            r.EnsureSuccessStatusCode();
            var total = r.Content.Headers.ContentLength ?? 0;
            await using var src = await r.Content.ReadAsStreamAsync();
            await using var f = File.Create(tmp);
            var buf = new byte[81920]; long got = 0; int n, last = -1;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await f.WriteAsync(buf.AsMemory(0, n)); got += n;
                if (total > 0 && (int)(got * 100 / total) is var p && p != last) { last = p; progress(p); }
            }
        }
        if (File.Exists(path)) File.Delete(path);
        File.Move(tmp, path);
        return path;
    }
}
