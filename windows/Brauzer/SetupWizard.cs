using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace Brauzer;

/// <summary>
/// Pirmās palaišanas ceļvedis: pārbauda sistēmu, piedāvā valodu (pēc noklusējuma – kā datorā), tēmu, meklētāju,
/// lejupielāžu mapi, aizsardzību un taupīšanu. Vēlāk to var palaist no iestatījumiem.
/// </summary>
public class SetupWizard : Window
{
    Settings S => App.S;
    int step;
    readonly string[] stepIds;
    /// <summary>Citi pārlūki datorā – solis «Imports» tiek rādīts tikai, ja tādi ir</summary>
    readonly List<Importer.Source> sources = SafeFind();
    readonly HashSet<string> pick = new();
    bool impBm = true, impHist = true, impPw = true, impQl = true, importShown;
    /// <summary>Ceļvedī izvēlētais imports – izpildās, kad atvēries galvenais logs</summary>
    public static (List<Importer.Source> Src, bool Bm, bool Hist, bool Pw, bool Ql)? Pending;
    static List<Importer.Source> SafeFind() { try { return Importer.Find(); } catch { return new(); } }
    readonly Grid root = new();
    readonly (long TotalRam, int Cores, string Os, string WebView) sys;

    public SetupWizard()
    {
        Width = 820; Height = 580; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 44, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });
        SetResourceReference(BackgroundProperty, "Bg");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;
        Title = "Brauzer";
        Content = root;
        sys = CheckSystem();
        stepIds = sources.Count > 0
            ? new[] { "system", "language", "import", "look", "search", "downloads", "protect", "done" }
            : new[] { "system", "language", "look", "search", "downloads", "protect", "done" };
        if (sources.Count > 0) pick.Add(sources[0].Profile);
        // Ieteikums pēc datora jaudas
        if (S.Saver == 1 && sys.TotalRam > 0 && sys.TotalRam < 8L * 1024 * 1024 * 1024) S.Saver = 2;
        Build();
    }

    static (long, int, string, string) CheckSystem()
    {
        long ram = 0;
        try { var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() }; if (GlobalMemoryStatusEx(ref m)) ram = (long)m.ullTotalPhys; } catch { }
        string wv;
        try { wv = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString() ?? ""; } catch { wv = ""; }
        var os = Environment.OSVersion.Version;
        return (ram, Environment.ProcessorCount, (os.Build >= 22000 ? "Windows 11" : "Windows 10") + $" ({os.Build})", wv);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    string[] StepNames => stepIds.Select(id => id switch
    {
        "system" => L.T("Sistēma"), "language" => L.T("Valoda"), "import" => L.T("Imports"), "look" => L.T("Izskats"), "search" => L.T("Meklētājs"),
        "downloads" => L.T("Lejupielādes"), "protect" => L.T("Aizsardzība"), _ => L.T("Gatavs"),
    }).ToArray();

    void Build()
    {
        root.Children.Clear();
        root.ColumnDefinitions.Clear();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        root.ColumnDefinitions.Add(new ColumnDefinition());

        // Kreisā puse: logo un soļi
        var left = new Border { Padding = new Thickness(22, 26, 16, 20) };
        left.SetResourceReference(Border.BackgroundProperty, "Bar");
        var lp = new StackPanel();
        var logo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 30) };
        logo.Children.Add(new Image { Source = (ImageSource)FindResource("Logo"), Width = 30, Height = 30 });
        logo.Children.Add(UI.Text("Brauzer", 20, "Text", FontWeights.SemiBold, margin: new Thickness(10, 0, 0, 0)));
        ((TextBlock)logo.Children[1]).VerticalAlignment = VerticalAlignment.Center;
        lp.Children.Add(logo);
        var names = StepNames;
        for (int i = 0; i < names.Length; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            var dot = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5) };
            var num = new TextBlock { Text = i < step ? "" : (i + 1).ToString(), FontSize = i < step ? 11 : 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (i < step) num.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
            if (i <= step) { dot.SetResourceReference(Border.BackgroundProperty, "Accent"); dot.SetResourceReference(Border.BorderBrushProperty, "Accent"); num.SetResourceReference(TextBlock.ForegroundProperty, "AccentFg"); }
            else { dot.SetResourceReference(Border.BorderBrushProperty, "Divider"); num.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); }
            dot.Child = num;
            row.Children.Add(dot);
            var t = UI.Text(names[i], 13.5, i == step ? "Text" : "Dim", i == step ? FontWeights.SemiBold : FontWeights.Normal, margin: new Thickness(12, 0, 0, 0));
            t.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(t);
            lp.Children.Add(row);
        }
        left.Child = lp;
        root.Children.Add(left);

        // Labā puse: saturs + pogas
        var right = new Grid { Margin = new Thickness(36, 22, 28, 22) };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition());
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var close = UI.IconButton("", Finish, L.T("Aizvērt"), 10);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        right.Children.Add(close);
        var body = StepContent();
        Grid.SetRow(body, 1);
        right.Children.Add(body);
        var nav = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
        var next = UI.Button(step == stepIds.Length - 1 ? L.T("Sākt pārlūkot") : L.T("Tālāk"), () => { if (step == stepIds.Length - 1) Finish(); else { step++; Build(); } }, "AccentBtn");
        next.Padding = new Thickness(22, 8, 22, 8);
        DockPanel.SetDock(next, Dock.Right);
        nav.Children.Add(next);
        if (step > 0)
        {
            var back = UI.Button(L.T("Atpakaļ"), () => { step--; Build(); });
            back.Padding = new Thickness(18, 8, 18, 8);
            back.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(back, Dock.Right);
            nav.Children.Add(back);
        }
        var skip = UI.Button(L.T("Izlaist – izmantot ieteiktos"), Finish, "LinkBtn");
        if (step < stepIds.Length - 1) nav.Children.Add(skip);
        Grid.SetRow(nav, 2);
        right.Children.Add(nav);
        Grid.SetColumn(right, 1);
        root.Children.Add(right);
    }

    static StackPanel Title2(string title, string desc)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
        sp.Children.Add(UI.Text(title, 24, "Text", FontWeights.SemiBold));
        sp.Children.Add(UI.Text(desc, 13, "Dim", wrap: true, margin: new Thickness(0, 6, 0, 0)));
        return sp;
    }

    UIElement StepContent()
    {
        var sp = new StackPanel();
        switch (stepIds[step])
        {
            case "system":
            {
                sp.Children.Add(Title2(L.T("Sveiks! Pārbaudīju datoru"), L.T("Dažos soļos iestatīsim Brauzer. Visu vēlāk var mainīt iestatījumos.")));
                var ramGb = sys.TotalRam / 1024.0 / 1024 / 1024;
                var low = sys.TotalRam > 0 && ramGb < 8;
                sp.Children.Add(UI.Card(
                    UI.Row(L.T("Operētājsistēma"), sys.Os, Ok(true), ""),
                    UI.Row("WebView2", sys.WebView.Length > 0 ? L.T("Versija {0}", sys.WebView) : L.T("Nav uzstādīts – lejupielādē no microsoft.com"), Ok(sys.WebView.Length > 0), ""),
                    UI.Row(L.T("Atmiņa (RAM)"), sys.TotalRam > 0 ? $"{ramGb:0.#} GB" + (low ? " – " + L.T("ieteicu maksimālo taupības režīmu") : "") : "?", Ok(!low), ""),
                    UI.Row(L.T("Procesora kodoli"), sys.Cores.ToString(), Ok(true), "")));
                break;
            }
            case "language":
            {
                var sys = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                var sysName = L.Langs.FirstOrDefault(l => l.Code == (sys is "no" or "nn" ? "nb" : sys)).Name ?? "English";
                sp.Children.Add(Title2(L.T("Valoda"), L.T("Pēc noklusējuma – tāda pati kā datorā.")));
                var items = new List<string> { L.T("Kā datorā ({0})", sysName) };
                items.AddRange(L.Langs.Select(l => l.Name));
                var codes = new List<string> { "" }; codes.AddRange(L.Langs.Select(l => l.Code));
                sp.Children.Add(UI.Chips(items.ToArray(), Math.Max(0, codes.IndexOf(S.Lang)), i => { S.Lang = codes[i]; L.Init(S.Lang); Dispatcher.BeginInvoke(Build); }));
                break;
            }
            case "import":
            {
                importShown = true;
                sp.Children.Add(Title2(L.T("Dati no cita pārlūka"), L.T("Pārnes grāmatzīmes, vēsturi, paroles un ātrās saites no pārlūka, ko lietoji līdz šim. To var izdarīt arī vēlāk iestatījumos.")));
                sp.Children.Add(UI.Card(sources.Select(s => (UIElement)UI.Row(s.Name, "", UI.Switch(pick.Contains(s.Profile), v => { if (v) pick.Add(s.Profile); else pick.Remove(s.Profile); }), "")).ToArray()));
                sp.Children.Add(new Border { Height = 10 });
                sp.Children.Add(UI.Card(
                    UI.Row(L.T("Grāmatzīmes"), "", UI.Switch(impBm, v => impBm = v), ""),
                    UI.Row(L.T("Vēsture"), L.T("Pēdējās 30 dienas – ieteikumiem adreses joslā"), UI.Switch(impHist, v => impHist = v), ""),
                    UI.Row(L.T("Paroles"), L.T("No izvēlētajiem pārlūkiem; ja kādas nevarēs nolasīt, Brauzer parādīs, kā tās pārnest"), UI.Switch(impPw, v => impPw = v), ""),
                    UI.Row(L.T("Ātrās saites"), L.T("Jaunās cilnes flīzes no pirmā izvēlētā pārlūka"), UI.Switch(impQl, v => impQl = v), "")));
                break;
            }
            case "look":
            {
                sp.Children.Add(Title2(L.T("Izskats"), L.T("Izvēlies tēmu un to, kā rādīt cilnes un grāmatzīmes.")));
                sp.Children.Add(UI.Chips(new[] { L.T("Sistēma"), L.T("Gaišā"), L.T("Tumšā") }, S.Theme, i => { S.Theme = i; Theme.Apply(i); }));
                sp.Children.Add(new Border { Height = 10 });
                sp.Children.Add(UI.Card(
                    UI.Row(L.T("Grāmatzīmju josla"), L.T("Josla zem adreses joslas"), UI.Switch(S.BookmarksBar, v => S.BookmarksBar = v)),
                    UI.Row(L.T("Ciļņu rindas"), L.T("Kad ciļņu ir daudz, tās sakārtojas vairākās rindās"), UI.Combo(new[] { L.T("Viena rinda"), L.T("Līdz 2 rindām"), L.T("Līdz 3 rindām"), L.T("Līdz 4 rindām") }, Math.Clamp(S.TabRows, 1, 4) - 1, i => S.TabRows = i + 1, 160)),
                    UI.Row(L.T("Rādīt CPU un RAM"), L.T("Ciļņu joslā rāda Brauzer noslodzi"), UI.Switch(S.ShowPerf, v => S.ShowPerf = v))));
                break;
            }
            case "search":
                sp.Children.Add(Title2(L.T("Meklētājs"), L.T("Ko izmantot, ja adreses joslā ieraksta vārdus, nevis adresi.")));
                sp.Children.Add(UI.Chips(new[] { "Google", "DuckDuckGo", "Bing" }, S.Engine, i => S.Engine = i));
                break;
            case "downloads":
            {
                sp.Children.Add(Title2(L.T("Lejupielādes"), L.T("Kur saglabāt lejupielādētos failus?")));
                var path = UI.Text(S.Downloads, 13, "Text", FontWeights.SemiBold, wrap: true);
                sp.Children.Add(UI.Card(
                    UI.Row(L.T("Mape"), S.Downloads, UI.Button(L.T("Mainīt…"), () =>
                    {
                        var d = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = S.Downloads };
                        if (d.ShowDialog(this) == true) { S.DownloadDir = d.FolderName; Build(); }
                    }), ""),
                    UI.Row(L.T("Vienmēr jautāt, kur saglabāt"), L.T("Pirms katras lejupielādes atver saglabāšanas logu"), UI.Switch(S.AskWhereToSave, v => S.AskWhereToSave = v), "")));
                break;
            }
            case "protect":
                sp.Children.Add(Title2(L.T("Aizsardzība un taupīšana"), L.T("Ieteiktie iestatījumi jau ieslēgti.")));
                sp.Children.Add(UI.Card(
                    UI.Row(L.T("Reklāmu un izsekotāju bloķētājs"), "", UI.Switch(S.ExtOn("adblock", false), v => S.Ext("adblock").Normal = v), ""),
                    UI.Row(L.T("Sīkdatņu logu apstiprinātājs"), "", UI.Switch(S.ExtOn("cookies", false), v => S.Ext("cookies").Normal = v), ""),
                    UI.Row(L.T("Uznirstošo logu aizvērējs"), "", UI.Switch(S.ExtOn("popups", false), v => S.Ext("popups").Normal = v), ""),
                    UI.Row(L.T("Piedāvāt saglabāt paroles"), "", UI.Switch(S.SavePasswords, v => S.SavePasswords = v), ""),
                    UI.Row(L.T("Taupības režīms"), sys.TotalRam > 0 && sys.TotalRam < 8L << 30 ? L.T("Ieteicams: maksimālais") : L.T("Ieteicams: līdzsvarots"),
                        UI.Chips(new[] { L.T("Izslēgts"), L.T("Līdzsvarots"), L.T("Maksimālais") }, S.Saver, i => S.Saver = i), "")));
                break;
            default:
                sp.Children.Add(Title2(L.T("Viss gatavs!"), L.T("Dažas noderīgas lietas:")));
                foreach (var (g, t) in new[]
                {
                    ("", L.T("Inkognito cilne – poga blakus «+» vai Ctrl+Shift+N")),
                    ("", L.T("Ar peles labo pogu uz cilnes: grupas, sadalītais ekrāns, piespraušana, skaņa")),
                    ("", L.T("Logo izvēlnē: lasīšana, uzdevumu pārvaldnieks, sekošana lapām, taupīšana")),
                    ("", L.T("Iestatījumi, grāmatzīmes, vēsture un lejupielādes – Ctrl+,")),
                })
                {
                    var r = UI.HStack(14, UI.Icon(g, 18, "Accent"), UI.Text(t, 13.5, "Text", wrap: true));
                    r.Margin = new Thickness(4, 0, 0, 14);
                    sp.Children.Add(r);
                }
                break;
        }
        return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    static UIElement Ok(bool ok)
    {
        var t = UI.Icon(ok ? "" : "", 15, ok ? "Accent" : "Danger");
        return t;
    }

    void Finish()
    {
        // «Izlaist» pirms importa soļa – nekas netiek importēts bez lietotāja ziņas
        if (importShown && pick.Count > 0 && (impBm || impHist || impPw || impQl))
            Pending = (sources.Where(s => pick.Contains(s.Profile)).ToList(), impBm, impHist, impPw, impQl);
        S.SetupDone = true;
        S.Save();
        Close();
    }
}
