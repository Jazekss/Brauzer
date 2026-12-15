using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>
/// brauzer://debug – eksperimentālie rīki (nekur nav saites uz šo lapu): datora parametru aizstāšana,
/// smago ciļņu pārbaude, krāsu shēmas un katras krāsas maiņa.
/// </summary>
public class DebugPage : ScrollViewer
{
    readonly MainWindow win;
    static Settings S => App.S;

    public DebugPage(MainWindow w)
    {
        win = w;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        SetResourceReference(BackgroundProperty, "Bg");
        Build();
    }

    void Build()
    {
        var sp = new StackPanel { Margin = new Thickness(40, 28, 40, 40), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(UI.Text(L.T("Testēšanas rīki"), 26, "Text", FontWeights.SemiBold));
        sp.Children.Add(UI.Text(L.T("Eksperimentāli iestatījumi pārlūka pārbaudei. Katru var atgriezt uz īsto vērtību."), 12.5, "Dim", wrap: true, margin: new Thickness(0, 4, 0, 16)));

        // --- Datora parametri ---
        Head(sp, L.T("Datora parametri"));
        var realGb = Math.Round(Hw.RealRam / (double)(1L << 30));
        double[] gbs = { 0, 2, 4, 8, 16, 32 };
        int[] cores = { 0, 2, 4, 8, 16 };
        sp.Children.Add(UI.Card(
            UI.Row(L.T("Operatīvā atmiņa (RAM)"), L.T("Mazāka atmiņa – cilnes ātrāk kļūst \"smagas\", ieteiktais taupības režīms stingrāks"),
                UI.Combo(gbs.Select(g => g == 0 ? L.T("Īstā ({0} GB)", realGb) : g + " GB"), Math.Max(0, Array.IndexOf(gbs, S.HwRamGb)),
                    i => { S.HwRamGb = gbs[i]; Changed(); }, 180), ""),
            UI.Row(L.T("Procesora kodoli"), L.T("Mazāk kodolu – tā pati slodze izskatās lielāka"),
                UI.Combo(cores.Select(c => c == 0 ? L.T("Īstie ({0})", Hw.RealCores) : c.ToString()), Math.Max(0, Array.IndexOf(cores, S.HwCores)),
                    i => { S.HwCores = cores[i]; Changed(); }, 180), ""),
            UI.Row(L.T("Video karte"), L.T("Vāja – mazāk grafikas paātrinājuma; bez paātrinājuma – viss tiek zīmēts ar procesoru. Darbojas pēc Brauzer restarta."),
                UI.Combo(new[] { L.T("Īstā"), L.T("Vāja"), L.T("Bez paātrinājuma") }, Math.Clamp(S.HwGpu, 0, 2), i => { S.HwGpu = i; Changed(); win.Toast(L.T("Darbosies pēc Brauzer restarta")); }, 180), ""),
            UI.Row(L.T("Atgriezt īstos parametrus"), Hw.Overridden ? L.T("Šobrīd daži parametri ir aizstāti") : L.T("Visi parametri ir īstie"),
                UI.Button(L.T("Atgriezt"), () => { S.HwRamGb = 0; S.HwCores = 0; S.HwGpu = 0; Changed(); Rebuild(); }), "")));

        // --- Smagās cilnes ---
        Head(sp, L.T("Smagās cilnes"));
        sp.Children.Add(UI.Card(
            UI.Row(L.T("Rādīt visas cilnes kā smagas"), L.T("Lai redzētu sārto gradientu cilnēs, nemeklējot smagu vietni"),
                UI.Switch(S.DebugHeavyAll, v => { S.DebugHeavyAll = v; Changed(); _ = PerfMonitor.SampleAsync(); }), ""),
            UI.Row(L.T("Slodzes testa cilne"), L.T("Atver cilni, kas noslogo vairākus procesora kodolus un aizņem ~0,5 GB atmiņas (aizver to, kad pietiek)"),
                UI.Button(L.T("Atvērt"), OpenStress), ""),
            UI.Row(L.T("Smagas vietnes pārbaudei"), "WebGL Aquarium · three.js · Speedometer",
                UI.HStack(6,
                    UI.Button("Aquarium", () => win.OpenTab("https://webglsamples.org/aquarium/aquarium.html")),
                    UI.Button("three.js", () => win.OpenTab("https://threejs.org/examples/#webgl_animation_keyframes")),
                    UI.Button("Speedometer", () => win.OpenTab("https://browserbench.org/Speedometer3.1/"))), ""),
            UI.Row(L.T("Brīdinājums par lielu slodzi"), L.T("Parāda brīdinājuma joslu, kā tad, ja cilne ilgi noslogo datoru"),
                UI.Button(L.T("Parādīt"), () => win.ShowBar("", L.T("Cilne stipri noslogo datoru"), "Test · CPU 87 % · RAM 1,9 GB",
                    (L.T("Iemidzināt"), false, () => { }), (L.T("Aizvērt cilni"), true, () => { }))), "")));

        // --- Krāsas ---
        Head(sp, L.T("Krāsas"));
        var presetNames = Theme.Presets.Select(p => L.T(p.Name)).ToArray();
        var rows = new List<UIElement>
        {
            UI.Row(L.T("Krāsu shēma"), L.T("Gatavas tumšās shēmas; atsevišķas krāsas var mainīt zemāk"),
                UI.Chips(presetNames, Math.Clamp(S.ColorPreset, 0, presetNames.Length - 1), i => { S.ColorPreset = i; S.CustomColors.Clear(); ApplyColors(); Rebuild(); }), ""),
            UI.Row(L.T("Līnija loga augšmalā"), L.T("Krāsaina (akcenta krāsā) josla loga augšā, kā Opera GX"),
                UI.Combo(new[] { L.T("Nav"), "1 px", "2 px", "3 px" }, (int)Math.Clamp(S.AccentLine, 0, 3), i => { S.AccentLine = i; ApplyColors(); }, 120), ""),
        };
        foreach (var k in Theme.Keys) rows.Add(ColorRow(k));
        rows.Add(UI.Row(L.T("Atiestatīt krāsas"), L.T("Atgriež standarta tēmas krāsas"),
            UI.Button(L.T("Atiestatīt"), () => { S.ColorPreset = 0; S.CustomColors.Clear(); S.AccentLine = 0; ApplyColors(); Rebuild(); }), ""));
        sp.Children.Add(UI.Card(rows.ToArray()));

        // --- Cits ---
        Head(sp, L.T("Cits"));
        var log = Path.Combine(Settings.Root, "errors.log");
        sp.Children.Add(UI.Card(
            UI.Row(L.T("Kļūdu žurnāls"), File.Exists(log) ? L.T("{0} · mainīts {1}", Fmt.Size(new FileInfo(log).Length), File.GetLastWriteTime(log).ToString("g")) : L.T("Kļūdu nav"),
                UI.Button(L.T("Atvērt"), () => Open(log)), ""),
            UI.Row(L.T("Datu mape"), Settings.Root, UI.Button(L.T("Atvērt"), () => Open(Settings.Root)), ""),
            UI.Row(L.T("Iestatīšanas ceļvedis nākamajā palaišanā"), L.T("Kā pirmajā reizē"),
                UI.Button(L.T("Ieslēgt"), () => { S.SetupDone = false; S.Save(); win.Toast(L.T("Ceļvedis parādīsies nākamajā palaišanā")); }), "")));

        Content = sp;
    }

    void Rebuild() => Build();

    static void Head(Panel p, string text) => p.Children.Add(UI.Text(text, 15, "Text", FontWeights.SemiBold, margin: new Thickness(2, 18, 0, 8)));

    void Changed() { S.Save(); _ = PerfMonitor.SampleAsync(); }

    static void ApplyColors() { S.Save(); Theme.Apply(S.Theme); }

    /// <summary>Krāsas rinda: paraugs + HEX lauks (Enter – pielietot)</summary>
    UIElement ColorRow(string key)
    {
        var c = Theme.Current.GetValueOrDefault(key, Colors.Gray);
        var swatch = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Background = new SolidColorBrush(c), Margin = new Thickness(0, 0, 8, 0) };
        swatch.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var input = UI.Input(Theme.Hex(c), 110);
        void Apply()
        {
            if (!Theme.TryParse(input.Text, out var nc)) { input.Text = Theme.Hex(Theme.Current.GetValueOrDefault(key, c)); return; }
            S.CustomColors[key] = Theme.Hex(nc);
            swatch.Background = new SolidColorBrush(nc);
            ApplyColors();
        }
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) Apply(); };
        input.LostKeyboardFocus += (_, _) => { if (input.Text != Theme.Hex(Theme.Current.GetValueOrDefault(key, c))) Apply(); };
        var reset = UI.IconButton("", () => { S.CustomColors.Remove(key); ApplyColors(); Rebuild(); }, L.T("Atiestatīt"), 12);
        reset.Visibility = S.CustomColors.ContainsKey(key) ? Visibility.Visible : Visibility.Hidden;
        var names = new Dictionary<string, string>
        {
            ["Bg"] = L.T("Lapas fons"), ["Bar"] = L.T("Ciļņu josla"), ["TabActive"] = L.T("Aktīvā cilne"), ["Toolbar"] = L.T("Rīkjosla"), ["Hover"] = L.T("Uzbraucot ar peli"),
            ["Field"] = L.T("Ievades lauki"), ["Text"] = L.T("Teksts"), ["Dim"] = L.T("Blāvs teksts"), ["Divider"] = L.T("Līnijas"), ["Accent"] = L.T("Akcenta krāsa"),
            ["Popup"] = L.T("Izvēlnes"), ["Selected"] = L.T("Atlasīts"), ["Incognito"] = L.T("Inkognito"), ["Danger"] = L.T("Brīdinājumi"), ["Icon"] = L.T("Ikonas (iekšējās lapas, ķeksīši izvēlnēs)"),
        };
        return UI.Row(names.GetValueOrDefault(key, key), key, UI.HStack(0, swatch, input, reset));
    }

    void OpenStress()
    {
        const string html = "<!doctype html><meta charset=utf-8><title>Slodzes tests</title><body style='font:16px sans-serif;background:#16111c;color:#eee;padding:40px'>" +
            "<h2>Slodzes tests</h2><p id=s>…</p><p style='color:#999'>Aizver šo cilni, lai apturētu.</p><script>" +
            "var src='onmessage=function(){var e=performance.now()+1e9;while(performance.now()<e){Math.sqrt(Math.random())}}';" +
            "for(var i=0;i<3;i++){var w=new Worker(URL.createObjectURL(new Blob([src])));w.postMessage(0)}" +
            "var keep=[];function grow(){if(keep.length<60)keep.push(new Float64Array(1000000).fill(Math.random()));" +
            "document.getElementById('s').textContent='3 procesora kodoli noslogoti · atmiņā ~'+(keep.length*8)+' MB';setTimeout(grow,150)}grow()</script>";
        win.OpenTab("data:text/html;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(html)));
    }

    static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }
}
