using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Grāmatzīmju mapju krāsas (blāvas, lai neizceļas pārāk spilgti) un ikonas</summary>
public static class BookmarkColors
{
    public static readonly string[] Colors = { "#8AA4C8", "#8FBF9F", "#D9B77E", "#D69A9A", "#B6A0D6", "#7FBFC4", "#C9A48A", "#A3A8B0", "#D6C27A", "#9DB88A" };
    /// <summary>Mapju ikonas pa kategorijām (Segoe Fluent / MDL2 – ir katrā Windows 10/11)</summary>
    public static readonly (string Category, string[] Glyphs)[] GlyphGroups =
    {
        ("Pamata", new[] { "\uE8B7", "\uE8F1", "\uE7C3", "\uE825", "\uE7F4", "\uE80F", "\uE713", "\uE790", "\uE714", "\uE7F6", "\uE8EC", "\uEB51", "\uE7BE", "\uE95E", "\uEC7A", "\uE8A1", "\uE7EE", "\uE8FD", "\uE718", "\uEA80", "\uE945", "\uE708", "\uE734", "\uE774" }),
        ("Darbs un mācības", new[] { "\uE8A5", "\uE82D", "\uE787", "\uE823", "\uE81C", "\uE8EF", "\uE9D2", "\uE9D9", "\uE73E", "\uE728", "\uE70F", "\uE749", "\uE8C8", "\uE723" }),
        ("Mediji un izklaide", new[] { "\uE8D6", "\uEC4F", "\uE720", "\uE767", "\uE8B2", "\uE722", "\uE91B", "\uE8B9", "\uE771", "\uE7FC" }),
        ("Saziņa un cilvēki", new[] { "\uE715", "\uE717", "\uE8BD", "\uE8F2", "\uE716", "\uE77B", "\uE779", "\uE8E1", "\uEB52" }),
        ("Iepirkšanās un nauda", new[] { "\uE719", "\uE7BF", "\uE8C7", "\uE7B8", "\uE896", "\uE898" }),
        ("Ceļojumi un vietas", new[] { "\uE707", "\uE81D", "\uE909", "\uE709", "\uE804", "\uE806", "\uE7C0", "\uE706", "\uE753" }),
        ("Tehnika", new[] { "\uE943", "\uE756", "\uE7EF", "\uE90F", "\uEA86", "\uE7E8", "\uE7F8", "\uE8EA", "\uE772", "\uE701", "\uE702", "\uE721", "\uE71B" }),
        ("Zīmes", new[] { "\uE735", "\uE7C1", "\uEA18", "\uE72E", "\uE785", "\uE8D7", "\uE946", "\uE897", "\uE7BA" }),
    };
    public static readonly string[] Glyphs = GlyphGroups.SelectMany(g => g.Glyphs).ToArray();
    public static Brush Brush(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
}

/// <summary>
/// Iestatījumu lapa kā Opera GX: augšā cilnes (Iestatījumi, Grāmatzīmes, Paplašinājumi, Vēsture, Lejupielādes),
/// iestatījumos – sānu izvēlne ar sadaļām un meklēšana. Atveras kā cilne, tāpēc logu var brīvi pārvietot.
/// </summary>
public partial class SettingsPage : Grid, IDisposable
{
    readonly MainWindow win;
    Settings S => App.S;
    public string Top { get; private set; } = "settings";
    readonly Dictionary<string, RadioButton> tops = new();
    readonly Border body = new();

    static readonly string[] TopIds = { "settings", "bookmarks", "passwords", "blocked", "extensions", "history", "downloads" };

    public string CurrentTitle => Top switch
    {
        "bookmarks" => L.T("Grāmatzīmes"), "passwords" => L.T("Paroles"), "blocked" => L.T("Bloķētie elementi"), "extensions" => L.T("Paplašinājumi"), "history" => L.T("Vēsture"), "downloads" => L.T("Lejupielādes"),
        _ => L.T("Iestatījumi"),
    };
    public string CurrentGlyph => Top switch { "passwords" => "\uE8D7", "blocked" => "\uEA18", "bookmarks" => "", "extensions" => "", "history" => "", "downloads" => "", _ => "" };

    public SettingsPage(MainWindow w, string section)
    {
        win = w;
        Focusable = true;
        SetResourceReference(BackgroundProperty, "Bg");
        TextElement_Font(this);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        // Augšējās cilnes
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        string[] names = { L.T("Iestatījumi"), L.T("Grāmatzīmes"), L.T("Paroles"), L.T("Bloķētie elementi"), L.T("Paplašinājumi"), L.T("Vēsture"), L.T("Lejupielādes") };
        for (int i = 0; i < TopIds.Length; i++)
        {
            var id = TopIds[i];
            var r = new RadioButton { Content = names[i].ToUpper(), GroupName = "top" + GetHashCode() };
            r.SetResourceReference(StyleProperty, "TopTab");
            r.Checked += (_, _) => { if (Top != id || body.Child == null) Show(id); };
            tops[id] = r;
            bar.Children.Add(r);
        }
        Children.Add(bar);
        var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom };
        line.SetResourceReference(Border.BackgroundProperty, "Divider");
        Children.Add(line);
        SetRow(body, 1);
        Children.Add(body);
        Show(section);
    }

    static void TextElement_Font(FrameworkElement e)
    {
        System.Windows.Documents.TextElement.SetFontFamily(e, new FontFamily("Segoe UI Variable Text, Segoe UI"));
        System.Windows.Documents.TextElement.SetFontSize(e, 13);
    }

    /// <summary>Atver sadaļu: augšējā cilne vai iestatījumu apakšsadaļa (appearance, language, …, about)</summary>
    public void Show(string section)
    {
        var top = TopIds.Contains(section) ? section : "settings";
        var sub = TopIds.Contains(section) ? "" : section;
        Top = top;
        if (tops[top].IsChecked != true) tops[top].IsChecked = true;
        foreach (var (id, r) in tops) r.FontSize = id == top ? 19 : 14;
        try
        {
            body.Child = top switch
            {
                "bookmarks" => BuildBookmarks(),
                "passwords" => BuildPasswords(),
                "blocked" => BuildBlocked(),
                "extensions" => BuildExtensions(),
                "history" => BuildHistory(),
                "downloads" => BuildDownloads(),
                _ => BuildSettings(sub),
            };
        }
        catch (Exception ex)
        {
            App.Log(ex);
            body.Child = UI.Text(L.T("Neizdevās atvērt šo sadaļu") + "\n" + ex.Message, 13, "Dim", wrap: true, margin: new Thickness(40));
        }
        // cilnes virsraksts un adrese
        var tab = win.Tabs.FirstOrDefault(t => t.Page == this);
        if (tab != null)
        {
            tab.Title = CurrentTitle; tab.Glyph = CurrentGlyph;
            tab.InternalUrl = "brauzer://settings" + (top == "settings" ? "" : "/" + top);
            if (tab == win.Current) win.UpdateAddress();
        }
    }

    /// <summary>Pārzīmē lapu, bet paliek tajā pašā ritinājuma vietā (piem., pēc "Sinhronizēt tagad")</summary>
    public void Refresh()
    {
        var offs = Scrolls(body).Select(x => x.VerticalOffset).ToList();
        Show(Top);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
        {
            var now = Scrolls(body).ToList();
            for (int i = 0; i < Math.Min(now.Count, offs.Count); i++) now[i].ScrollToVerticalOffset(offs[i]);
        });
    }

    static IEnumerable<ScrollViewer> Scrolls(DependencyObject d)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var c = VisualTreeHelper.GetChild(d, i);
            if (c is ScrollViewer sv) yield return sv;
            foreach (var x in Scrolls(c)) yield return x;
        }
    }

    public void Dispose() { }

    static ScrollViewer Scroll(UIElement content) => new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };

    static TextBlock H2(string s) => UI.Text(s, 15, "Text", FontWeights.SemiBold, margin: new Thickness(4, 6, 0, 10));

    // ================================================================
    //  Iestatījumi
    // ================================================================

    record Section(string Id, string Title, string Glyph, List<(string Title, string Desc, UIElement Row)> Rows);

    UIElement BuildSettings(string sub)
    {
        var sections = new List<Section>();
        Section Sec(string id, string title, string glyph) { var s = new Section(id, title, glyph, new()); sections.Add(s); return s; }
        void Add(Section s, string title, string desc, UIElement? control, string? glyph = null) => s.Rows.Add((title, desc, UI.Row(title, desc, control, glyph)));

        // --- Izskats ---
        var a = Sec("appearance", L.T("Izskats"), "");
        Add(a, L.T("Tēma"), L.T("Sistēmas tēma seko Windows iestatījumiem"),
            UI.Chips(new[] { L.T("Sistēma"), L.T("Gaišā"), L.T("Tumšā") }, S.Theme, i => { S.Theme = i; Theme.Apply(i); MainWindow.SettingsChanged(); }));
        Add(a, L.T("Lapu tumšais režīms"), L.T("«Vietnes dizains» – vietnes, kurām ir savs tumšais izskats, rāda to. «Visas lapas» – arī gaišās lapas kļūst tumšas (bildes un video paliek kā ir); izņēmumus var likt lapas izvēlnē. Atvērtajām lapām – pēc pārlādes."),
            UI.Chips(new[] { L.T("Kā Windows"), L.T("Vietnes dizains"), L.T("Visas lapas") }, S.PageDark, i =>
            {
                S.PageDark = i; S.Save();
                foreach (var w in App.Windows) foreach (var x in w.Tabs) _ = w.UpdateOffScriptAsync(x);
            }));
        // Tēmas pakete: pazīstams izkārtojums tiem, kas nāk no cita pārlūka (krāsas, ciļņu forma, rīkjoslas blīvums, adreses josla)
        var lookTitle = L.T("Izkārtojums");
        var lookDesc = L.T("Pazīstams izskats, ja nāc no cita pārlūka – ciļņu forma, rīkjoslas blīvums un krāsas. Katram ir gaišā un tumšā versija.");
        ThemeEditor? editor = null;
        var gallery = new ContentControl { Focusable = false };
        void Gallery() => gallery.Content = ThemePacks.Gallery(() => { MainWindow.SettingsChanged(); editor?.Sync(); });
        Gallery();
        a.Rows.Add((lookTitle, lookDesc, new StackPanel { Children = { UI.Row(lookTitle, lookDesc, null, ""), gallery } }));
        // Krāsu redaktors: pārlūka modelis ar «stīgām» uz krāsu lodziņiem
        var colTitle = L.T("Tēmas krāsas");
        var colDesc = L.T("Klikšķis uz krāsas lodziņa – izvēlies savu. Izmaiņas redzamas uzreiz.");
        editor = new ThemeEditor(() => MainWindow.SettingsChanged(), Gallery);
        a.Rows.Add((colTitle, colDesc, new StackPanel { Children = { UI.Row(colTitle, colDesc, null, "\uE790"), editor } }));
        Add(a, L.T("Savas tēmas"), L.T("Tēmas ir mazi JSON faili. Ieliec tos šajā mapē un atver iestatījumus no jauna."),
            UI.Button(L.T("Atvērt mapi"), () =>
            {
                try { System.IO.Directory.CreateDirectory(ThemePacks.UserDir); System.Diagnostics.Process.Start("explorer.exe", ThemePacks.UserDir); } catch { }
                ThemePacks.Reload();
            }));
        Add(a, L.T("Katram logam sava ikona uzdevumjoslā"), L.T("Izslēgts – visi Brauzer logi ir zem vienas ikonas, kā citiem pārlūkiem"),
            UI.Switch(S.TaskbarSeparate, v => { S.TaskbarSeparate = v; S.Save(); TaskbarId.ApplyAll(); }));
        Add(a, L.T("Ciļņu rindas"), L.T("Kad ciļņu ir daudz, tās vispirms saspiežas līdz 65 % platuma, tad sāk jaunu rindu (pirmā rinda – parastā, pārējās – papildu)"),
            UI.Combo(new[] { L.T("Viena rinda"), L.T("Līdz 2 rindām"), L.T("Līdz 3 rindām"), L.T("Līdz 4 rindām") }, Math.Clamp(S.TabRows, 1, 4) - 1,
                i => { S.TabRows = i + 1; MainWindow.SettingsChanged(); }, 180));
        Add(a, L.T("Cilnes noslodze, uzbraucot ar peli"), L.T("Cilnes paskaidrē zem nosaukuma rāda, cik tā noslogo procesoru un atmiņu"),
            UI.Switch(S.TabStats, v => { S.TabStats = v; MainWindow.SettingsChanged(); }));
        Add(a, L.T("Grāmatzīmju josla"), L.T("Josla zem adreses joslas (Ctrl+Shift+B)"), UI.Switch(S.BookmarksBar, v => { S.BookmarksBar = v; MainWindow.SettingsChanged(); }));
        Add(a, L.T("Jaunās cilnes lapa"), L.T("Sveiciens, saites, uzdevumi, jaunumi un citi bloki. Ko rādīt, izvēlas pašā cilnē apakšējā stūrī. Izslēgts – tukša cilne."),
            UI.Switch(S.StartOn, v => { S.StartOn = v; MainWindow.SettingsChanged(); }));
        Add(a, L.T("Grāmatzīmju ikonas"), L.T("Krāsainas – kā vietnē; pelēkas – vienā tonī, labi saskatāmas gan tumšā, gan gaišā tēmā"),
            UI.Combo(new[] { L.T("Krāsainas ikonas"), L.T("Pelēkas ikonas") }, S.BookmarksMono ? 1 : 0, i => { S.BookmarksMono = i == 1; MainWindow.SettingsChanged(); }, 200));
        Add(a, L.T("Grāmatzīmes atvērt jaunā cilnē"), L.T("Klikšķis uz grāmatzīmes atver to jaunā cilnē, nevis pašreizējā. Ripulīša klikšķis vienmēr atver jaunā cilnē fonā."),
            UI.Switch(S.BookmarksNewTab, v => { S.BookmarksNewTab = v; S.Save(); }));
        Add(a, L.T("Vidējais klikšķis atver fonā"), L.T("Saite, uz kuras uzklikšķina ar ripulīti vai turot Ctrl, atveras fonā, un tu paliec tajā pašā lapā. Ar Shift – uzreiz pārslēdzas."),
            UI.Switch(S.MiddleBackground, v => { S.MiddleBackground = v; S.Save(); }));
        Add(a, L.T("Grāmatzīmju joslā tikai ikonas"), L.T("Kompakti: nosaukums redzams, uzbraucot ar peli. Mapēm nosaukums paliek."), UI.Switch(S.BookmarksIconsOnly, v => { S.BookmarksIconsOnly = v; MainWindow.SettingsChanged(); }));
        Add(a, L.T("Pelēkas grāmatzīmju ikonas"), L.T("Mierīgāks izskats – lapu ikonas bez krāsām"), UI.Switch(S.BookmarksMono, v => { S.BookmarksMono = v; MainWindow.SettingsChanged(); }));
        Add(a, L.T("Rādīt CPU un RAM"), L.T("Blakus paplašinājumu pogai rāda, cik procentu procesora un atmiņas izmanto Brauzer; smagās cilnes iekrāsojas sārtas"), UI.Switch(S.ShowPerf, v => { S.ShowPerf = v; MainWindow.SettingsChanged(); }));

        // --- Valoda ---
        var lang = Sec("language", L.T("Valoda"), "");
        var codes = new List<string> { "" }; codes.AddRange(L.Langs.Select(l => l.Code));
        var names = new List<string> { L.T("Pēc sistēmas") }; names.AddRange(L.Langs.Select(l => l.Name));
        Add(lang, L.T("Brauzer valoda"), L.T("Pēc sistēmas – tāda pati kā Windows"), UI.Combo(names, Math.Max(0, codes.IndexOf(S.Lang)), i =>
        {
            S.Lang = codes[i];
            MainWindow.SettingsChanged(language: true);
            Dispatcher.BeginInvoke(() => Show("language"));
        }));

        // --- Meklētājs ---
        var se = Sec("search", L.T("Meklētājs"), "");
        Add(se, L.T("Meklētājs adreses joslā"), L.T("Ko izmantot, ja adreses joslā ieraksta nevis adresi, bet vārdus"),
            UI.Combo(S.AllEngines.Select(e => e.Name), Math.Clamp(S.Engine, 0, S.AllEngines.Count() - 1), i => { S.Engine = i; S.Save(); }));
        Add(se, L.T("Saīsnes"), L.T("Adreses joslā ieraksti saīsni un atstarpi, piem. «w Rīga» meklē Vikipēdijā: ") +
            string.Join(", ", S.AllEngines.Where(e => e.Keyword.Length > 0).Select(e => e.Keyword + " – " + e.Name)), null);
        for (int ci = 0; ci < S.CustomEngines.Count; ci++)
        {
            var ce = S.CustomEngines[ci];
            Add(se, "   " + ce.Name + (ce.Keyword.Length > 0 ? "  (" + ce.Keyword + ")" : ""), ce.Url, UI.Button(L.T("Dzēst"), () =>
            {
                var idx = S.BuiltinEnginesCount + S.CustomEngines.IndexOf(ce);
                if (S.Engine == idx) S.Engine = 0; else if (S.Engine > idx) S.Engine--;
                S.CustomEngines.Remove(ce); S.Save(); Refresh();
            }));
        }
        {
            var nName = UI.Input("", 130); var nUrl = UI.Input("", 260); var nKey = UI.Input("", 50);
            nName.ToolTip = L.T("Nosaukums"); nUrl.ToolTip = L.T("Adrese ar %s vaicājuma vietā"); nKey.ToolTip = L.T("Saīsne");
            var addRow = new StackPanel();
            addRow.Children.Add(UI.HStack(8, UI.Text(L.T("Nosaukums"), 12, "Dim"), nName, UI.Text(L.T("Saīsne"), 12, "Dim"), nKey));
            var r2 = UI.HStack(8, UI.Text(L.T("Adrese"), 12, "Dim"), nUrl, UI.Button(L.T("Pievienot"), () =>
            {
                var url = nUrl.Text.Trim(); var name = nName.Text.Trim();
                if (name.Length == 0 || !Uri.TryCreate(url.Replace("%s", "x"), UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http"))
                { MessageBox.Show(win, L.T("Ieraksti nosaukumu un adresi, piem. https://example.com/search?q=%s"), "Brauzer"); return; }
                if (!url.Contains("%s")) url += "%s";
                S.CustomEngines.Add(new SearchEngine { Name = name, Url = url, Keyword = nKey.Text.Trim() }); S.Save(); Refresh();
            }, glyph: "\uE710"));
            r2.Margin = new Thickness(0, 6, 0, 0);
            addRow.Children.Add(r2);
            Add(se, L.T("Pievienot meklētāju"), L.T("Atver meklētāja lapu, meklē «test» un iekopē adresi, aizstājot test ar %s"), addRow);
        }

        // --- Sākums ---
        var st = Sec("startup", L.T("Palaižot"), "");
        Add(st, L.T("Atjaunot iepriekšējās cilnes"), L.T("Palaižot Brauzer, atver cilnes, kas bija atvērtas aizverot (inkognito cilnes – nekad)"),
            UI.Switch(S.RestoreTabs, v => { S.RestoreTabs = v; S.Save(); }));
        Add(st, L.T("Iestatīšanas ceļvedis"), L.T("Vēlreiz iziet sākuma iestatīšanu: valoda, tēma, lejupielāžu mape, aizsardzība"),
            UI.Button(L.T("Palaist"), () => { new SetupWizard { Owner = win }.ShowDialog(); MainWindow.SettingsChanged(language: true); Theme.Apply(S.Theme); Refresh(); }));

        // --- Imports ---
        var im = Sec("import", L.T("Imports no citiem pārlūkiem"), "\uE8B5");
        var sources = Importer.Find();
        if (sources.Count == 0) Add(im, L.T("Citi pārlūki nav atrasti"), L.T("Atbalstīti: Opera GX, Opera, Chrome, Edge, Brave, Vivaldi, Yandex, Firefox"), null);
        foreach (var src in sources)
        {
            var done = S.Imports.FirstOrDefault(i => i.Profile.Equals(src.Profile, StringComparison.OrdinalIgnoreCase));
            var desc = done == null ? L.T("Grāmatzīmes un vēsture – izvēlēsies, ko un kur importēt")
                : L.T("Importēts {0}. Sinhronizējot pievienojas jaunās grāmatzīmes, tavs sakārtojums paliek; par dzēstajām pajautās.", done.Last.ToString("g"));
            Add(im, src.Name, desc, done == null
                ? UI.Button(L.T("Importēt…"), () => win.ImportDialog(src, Refresh), "AccentBtn")
                : UI.HStack(8, UI.Button(L.T("Iestatīt…"), () => win.ImportDialog(src, Refresh)),
                    UI.Button(L.T("Sinhronizēt"), () => win.SyncImports(new[] { done }, Refresh))));
        }
        if (S.Imports.Count > 0)
        {
            Add(im, L.T("Sinhronizēt automātiski"), L.T("Palaižot Brauzer, pievieno jaunās grāmatzīmes no citiem pārlūkiem"),
                UI.Switch(S.ImportAutoSync, v => { S.ImportAutoSync = v; S.Save(); }));
            Add(im, L.T("Sinhronizēt visu tagad"), L.T("Jaunās grāmatzīmes citos pārlūkos parādās šeit; par tur izdzēstajām pajautās"),
                UI.Button(L.T("Sinhronizēt"), () => win.SyncImports(S.Imports.ToList(), Refresh)));
        }
        Add(im, L.T("Google un citu vietņu sesijas"), L.T("Pieslēdzoties vietnei (arī Google), sesija saglabājas un nākamreiz nav jāpieslēdzas."), null);

        // --- Privātums ---
        var pr = Sec("privacy", L.T("Privātums un drošība"), "");
        Add(pr, L.T("Reklāmu un izsekotāju bloķētājs"), L.T("Noteikumi: {0} · atjaunināts: ", AdBlock.RuleCount.ToString("N0")) +
            (S.FiltersUpdated == default ? L.T("vēl nav") : S.FiltersUpdated.ToLocalTime().ToString("g")),
            UI.HStack(10, UI.Button(L.T("Atjaunināt sarakstus"), async () => { await AdBlock.UpdateAsync(S, force: true); Refresh(); }),
                UI.Switch(S.ExtOn("adblock", false), v => Extensions.Set("adblock", false, v))));
        Add(pr, L.T("Sīkdatņu logu apstiprinātājs"), L.T("Sīkdatņu paziņojumos izvēlas «Apstiprināt visu»"), UI.Switch(S.ExtOn("cookies", false), v => Extensions.Set("cookies", false, v)));
        Add(pr, L.T("Apstiprināt, nevis noraidīt"), L.T("Daudzas lapas bez piekrišanas nestrādā pareizi. Izslēgts – pārlūks paziņojumus tikai noraida."),
            UI.Switch(S.ConsentAccept, v => { S.ConsentAccept = v; S.Save(); foreach (var w in App.Windows) foreach (var x in w.Tabs) _ = w.UpdateOffScriptAsync(x); }));
        Add(pr, L.T("Vietnes"), L.T("Bloķētās reklāmas, sīkdatņu un uznirstošie logi katrā vietnē; izņēmumi, kur bloķētāju vai logu aizvēršanu izslēgt. Ātri: ikonas adreses joslā."),
            UI.Button(L.T("Atvērt ({0})", SiteStats.All.Keys.Concat(S.AdAllow).Concat(S.ConsentAllow).Distinct().Count()), () => { win.ShowSitesWindow(); Refresh(); }));
        Add(pr, L.T("Tīras saites"), L.T("Pirms lapas atvēršanas no adreses izņem izsekošanas parametrus (utm_, fbclid, gclid, YouTube si u.c.). Lapa atveras tāpat."),
            UI.Switch(S.CleanLinks, v => { S.CleanLinks = v; S.Save(); }));
        Add(pr, L.T("Uznirstošo logu aizvērējs"), L.T("Aizver logus, kas aizsedz lapu"), UI.Switch(S.ExtOn("popups", false), v => Extensions.Set("popups", false, v)));
        Add(pr, L.T("Notīrīt pārlūkošanas datus"), L.T("Dzēš sīkdatnes, kešatmiņu un vietņu datus parastajā režīmā (vēsture, grāmatzīmes un paroles paliek)"),
            UI.HoldButton(L.T("Notīrīt"), ClearData));
        Add(pr, L.T("Bloķētie elementi"), S.HideRules.Count == 0
                ? L.T("Lapā: izvēlne vai labais klikšķis → «Bloķēt elementu»")
                : L.T("Vietnes ar paslēptiem elementiem: {0}", S.HideRules.Count), UI.Button(L.T("Atvērt"), () => Show("blocked")));

        // --- Paroles ---
        // --- Sinhronizācija ---
        var sy = Sec("sync", L.T("Sinhronizācija"), "\uE895");
        if (!Sync.On)
        {
            Add(sy, L.T("Sinhronizēt ar telefonu un citiem datoriem"), L.T("Grāmatzīmes, paroles, paslēptie elementi un atvērtās cilnes. Viss tiek šifrēts šajā datorā – serveris redz tikai nesalasāmus datus."),
                UI.Button(L.T("Ieslēgt"), () => { var err = Sync.Enable(); if (err != null) win.Toast(err); Refresh(); }, "AccentBtn"));
            Add(sy, L.T("Pievienoties esošai sinhronizācijai"), L.T("Ielīmē kodu no citas ierīces (Iestatījumi → Sinhronizācija → Kopēt kodu)"),
                UI.Button(L.T("Ielīmēt kodu…"), () =>
                {
                    var code = win.Prompt(L.T("Sinhronizācijas kods"), "", L.T("Sākas ar BZSYNC1|"));
                    if (string.IsNullOrWhiteSpace(code)) return;
                    var err = Sync.Enable(code); if (err != null) win.Toast(err); Refresh();
                }));
        }
        else
        {
            var last = Sync.LastSync > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(Sync.LastSync).LocalDateTime.ToString("dd.MM. HH:mm") : "—";
            Add(sy, L.T("Sinhronizācija ieslēgta"), L.T("Pēdējo reizi: {0}", last) + (Sync.LastError.Length > 0 ? "  ·  ⚠ " + Sync.LastError : "") + "\n" + Sync.Endpoint,
                UI.Button(L.T("Sinhronizēt tagad"), async () => { var e = await Sync.NowAsync(); win.Toast(e == null ? L.T("Sinhronizēts") : L.T("Neizdevās: {0}", e)); Refresh(); }, glyph: "\uE895"));
            Add(sy, L.T("Sinhronizēt vēsturi"), L.T("Pēdējo 30 dienu apmeklētās lapas redzamas visās ierīcēs; vēstures lapā var atlasīt pēc ierīces. Slepenā režīma un inkognito vēsture netiek sūtīta."),
                UI.Switch(S.SyncHistory, v => { S.SyncHistory = v; S.Save(); if (v) _ = Sync.NowAsync(); }));
            // ierīču pārvaldnieks: nosaukums/platforma/cilnes (šifrēti, no ierīcēm) + kad pievienota, redzēta un aptuvenā vieta (no servera)
            var devs = new StackPanel();
            static string When(long ms) => ms > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime.ToString("dd.MM.yyyy HH:mm") : "—";
            void Dev(string glyph, string title, string sub, string? revokeId)
            {
                var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var g = UI.Text(glyph, 16, "Text", margin: new Thickness(0, 2, 10, 0));
                g.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"); g.VerticalAlignment = VerticalAlignment.Top;
                row.Children.Add(g);
                var col = new StackPanel();
                col.Children.Add(UI.Text(title, 13, "Text", FontWeights.SemiBold));
                col.Children.Add(UI.Text(sub, 11.5, "Dim", wrap: true));
                Grid.SetColumn(col, 1); row.Children.Add(col);
                if (revokeId != null)
                {
                    var btn = UI.HoldButton(L.T("Atslēgt"), async () =>
                    {
                        var e = await Sync.RevokeAsync(revokeId); win.Toast(e == null ? L.T("Ierīce atslēgta") : L.T("Neizdevās: {0}", e)); Refresh();
                    }, glyph: "\uE711");
                    btn.VerticalAlignment = VerticalAlignment.Center; btn.Margin = new Thickness(8, 0, 0, 0);
                    Grid.SetColumn(btn, 2); row.Children.Add(btn);
                }
                devs.Children.Add(row);
            }
            void FillDevs(List<Sync.DevInfo>? info)
            {
                devs.Children.Clear();
                string Place(Sync.DevInfo? i) => i == null ? "" : string.Join(", ", new[] { i.City, i.Country }.Where(x => x.Length > 0));
                string Sub(Sync.DevInfo? i, long seen, int tabs)
                {
                    var parts = new List<string>();
                    if (i != null) parts.Add(L.T("pievienota {0}", When(i.First)));
                    parts.Add(L.T("redzēta {0}", When(Math.Max(seen, i?.Last ?? 0))));
                    var pl = Place(i); if (pl.Length > 0) parts.Add(pl);
                    if (tabs >= 0) parts.Add(L.T("cilnes: {0}", tabs));
                    return string.Join("  ·  ", parts);
                }
                var me = Sync.DeviceId;
                var mine = info?.FirstOrDefault(i => i.Dev == me);
                Dev("\uE7F8", Sync.DeviceName + "  (" + L.T("šī ierīce") + ")", Sub(mine, Sync.LastSync, -1), null);
                var shown = new HashSet<string> { me };
                foreach (var d in Sync.OtherTabs.OrderByDescending(x => x.Time))
                {
                    shown.Add(d.Device);
                    var i = info?.FirstOrDefault(x => x.Dev == d.Device);
                    if (i?.Revoked == true) continue;
                    Dev(d.Platform == "android" ? "\uE8EA" : "\uE7F8", d.Name, Sub(i, d.Time, d.Tabs.Count), d.Device);
                }
                // serverim zināmas, bet vēl bez ciļņu ieraksta (piem., tikko pievienotas)
                foreach (var i in info?.Where(x => !shown.Contains(x.Dev) && !x.Revoked) ?? Enumerable.Empty<Sync.DevInfo>())
                    Dev("\uE8B7", L.T("Nezināma ierīce"), Sub(i, 0, -1), i.Dev);
            }
            FillDevs(null);
            _ = Sync.DevicesAsync().ContinueWith(t => Dispatcher.BeginInvoke(() => { if (t.Result != null) FillDevs(t.Result); }));
            Add(sy, L.T("Ierīces ({0})", Sync.OtherTabs.Count + 1), L.T("Vieta ir aptuvena (pēc IP adreses, ko nosaka Cloudflare); pati IP adrese netiek glabāta"), devs);
            var qr = new Image { Width = 280, Height = 280, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
            RenderOptions.SetBitmapScalingMode(qr, BitmapScalingMode.NearestNeighbor);
            var pair = new StackPanel();
            pair.Children.Add(UI.HStack(8,
                UI.Button(L.T("Rādīt QR"), async () =>
                {
                    if (qr.Visibility == Visibility.Visible) { qr.Visibility = Visibility.Collapsed; return; }
                    if (!await Verify.UserAsync(win, L.T("Apstiprini, ka tas esi tu, lai pievienotu jaunu ierīci"))) return;
                    qr.Source = MainWindow.Qr(Sync.PairCode(), quiet: true); qr.Visibility = Visibility.Visible;
                }, glyph: "\uED14"),
                UI.Button(L.T("Kopēt kodu"), async () =>
                {
                    if (!await Verify.UserAsync(win, L.T("Apstiprini, ka tas esi tu, lai pievienotu jaunu ierīci"))) return;
                    try { Clipboard.SetText(Sync.PairCode()); win.Toast(L.T("Kods nokopēts – ielīmē to otrā datorā")); } catch { }
                }, glyph: "\uE8C8")));
            pair.Children.Add(qr);
            Add(sy, L.T("Pievienot ierīci"), L.T("Telefonā: Brauzer izvēlne → Iestatījumi → Sinhronizācija → Skenēt QR. Kods dod pilnu piekļuvi tavām parolēm – nerādi to citiem."), pair);
            Add(sy, L.T("Izslēgt šajā datorā"), L.T("Dati paliek gan šeit, gan citās ierīcēs"), UI.Button(L.T("Izslēgt"), () => { Sync.Disable(); Refresh(); }));
            Add(sy, L.T("Dzēst visu no servera"), L.T("Izdzēš sinhronizētos datus no servera visām ierīcēm (šajās ierīcēs dati paliek)"), UI.HoldButton(L.T("Dzēst"), async () =>
            {
                var e = await Sync.WipeServerAsync(); win.Toast(e == null ? L.T("Dati no servera izdzēsti") : L.T("Neizdevās: {0}", e)); Refresh();
            }, glyph: "\uE74D"));
        }

        var pw = Sec("passwords", L.T("Paroles"), "");
        Add(pw, L.T("Piedāvāt saglabāt paroles"), L.T("Pēc pieteikšanās jautā, vai saglabāt paroli. Paroles šifrē Windows (DPAPI)."),
            UI.Switch(S.SavePasswords, v => { S.SavePasswords = v; S.Save(); }));
        Add(pw, L.T("Paroles inkognito režīmā"), L.T("Inkognito logā piedāvā saglabātās paroles, bet jaunas nesaglabā."),
            UI.Switch(S.Ext("passwords").Incognito, v => { S.Ext("passwords").Incognito = v; S.Save(); foreach (var w in App.Windows) foreach (var x in w.Tabs) _ = w.UpdateOffScriptAsync(x); }));
        int count = 0; try { count = Store.AllPasswords().Count; } catch { }
        Add(pw, L.T("Saglabātās paroles"), L.T("Saglabātas: {0}", count), UI.Button(L.T("Atvērt"), () => Show("passwords")));
        Add(pw, L.T("Importēt paroles no CSV"), L.T("Opera, Edge un Brave paroles var importēt tieši (Importēt no citiem pārlūkiem). Chrome un Firefox – vispirms tur eksportē paroles CSV failā."),
            UI.Button(L.T("Izvēlēties failu…"), () => win.ImportPasswordsCsv(Refresh)));

        // --- Lejupielādes ---
        var dl = Sec("downloadsettings", L.T("Lejupielādes"), "");
        var dir = UI.Text(S.Downloads, 12, "Dim");
        Add(dl, L.T("Lejupielāžu mape"), S.Downloads, UI.Button(L.T("Mainīt…"), () =>
        {
            var d = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = S.Downloads, Title = L.T("Kur saglabāt lejupielādes?") };
            if (d.ShowDialog(win) == true) { S.DownloadDir = d.FolderName; S.Save(); Refresh(); }
        }));
        Add(dl, L.T("Vienmēr jautāt, kur saglabāt"), L.T("Pirms katras lejupielādes atver saglabāšanas logu"), UI.Switch(S.AskWhereToSave, v => { S.AskWhereToSave = v; S.Save(); }));
        var cons = new[] { 1, 4, 8 };
        Add(dl, L.T("Ātrāka lejupielāde pa daļām"), L.T("Failus no 10 MB lādē ar vairākiem savienojumiem reizē. No tāliem serveriem tas ir ātrāk; ja serveris to neatļauj, lejupielādē kā parasti."),
            UI.Combo(new[] { L.T("Izslēgta"), L.T("4 savienojumi (ieteicams)"), L.T("8 savienojumi") }, Math.Max(0, Array.IndexOf(cons, S.DlConnections)), i => { S.DlConnections = cons[i]; S.Save(); }));
        {
            var all = VideoGrab.All(S);
            var curId = S.VideoService.Contains('{') ? "c:" + S.VideoService : S.VideoService;
            var cb = UI.Combo(all.Select(x => x.Name), Math.Max(0, all.FindIndex(x => x.Id == curId)), i =>
            {
                var x = all[i]; S.VideoService = x.Id.StartsWith("c:") ? x.Template : x.Id; S.Save();
            });
            Add(dl, L.T("Video lejupielādes serviss"), L.T("YouTube un citu vietņu video, ko nevar lejupielādēt tieši, atver šajā servisā (lejupielādes poga adreses joslā)"), cb);
            var bad = S.VideoBad.Where(b => b != "cobalt|youtube.com").ToList();
            Add(dl, L.T("Savi video servisi"), L.T("Adrese, kur {url} – video lapas adrese, {id} – YouTube video ID. Servisu, kas nestrādā, var atzīmēt ar 👎 adreses joslā."),
                UI.HStack(8,
                    UI.Button(L.T("Pievienot…"), () =>
                    {
                        var v = win.Prompt(L.T("Video lejupielādes serviss"), "https://example.com/?u={url}", L.T("Adrese, kur {url} – video lapas adrese, {id} – YouTube video ID"))?.Trim();
                        if (v == null) return;
                        if (!VideoGrab.ValidTemplate(v)) { win.Toast(L.T("Adresē jābūt {url} vai {id}")); return; }
                        if (!S.VideoCustom.Contains(v)) S.VideoCustom.Add(v);
                        S.VideoBad.RemoveAll(b => b.StartsWith("c:" + v + "|"));
                        S.VideoService = v; S.Save(); Refresh();
                    }),
                    UI.Button(L.T("Atjaunot paslēptos ({0})", bad.Count), () => { S.VideoBad.RemoveAll(b => b != "cobalt|youtube.com"); S.Save(); Refresh(); })));
            foreach (var x in all.Where(x => x.Id.StartsWith("c:")))
                Add(dl, x.Name, x.Template, UI.Button(L.T("Noņemt"), () => { S.VideoCustom.Remove(x.Template); S.Save(); Refresh(); }));
        }

        // --- Taupīšana ---
        var sv = Sec("saver", L.T("Taupīšana un veiktspēja"), "");
        Add(sv, L.T("Taupības režīms"), L.T("Līdzsvarots – iemidzina cilnes, kas nav lietotas noteiktu laiku. Maksimālais – iemidzina pēc 5 min, samazina fona ciļņu atmiņu un izslēdz ciļņu animācijas."),
            UI.Chips(new[] { L.T("Izslēgts"), L.T("Līdzsvarots"), L.T("Maksimālais") }, S.Saver, i => { S.Saver = i; S.Save(); foreach (var x in App.Windows) x.ApplySaver(); }));
        int[] mins = { 5, 15, 30, 60, 120 };
        Add(sv, L.T("Iemidzināt cilnes pēc"), L.T("Līdzsvarotajā režīmā"),
            UI.Combo(mins.Select(m => L.T("{0} min", m)), Math.Max(0, Array.IndexOf(mins, S.SleepMinutes)), i => { S.SleepMinutes = mins[i]; S.Save(); }, 140));
        Add(sv, L.T("Brīdināt par lielu slodzi"), L.T("Ja cilne ilgstoši noslogo procesoru vai aizņem daudz atmiņas, piedāvā to iemidzināt vai aizvērt"),
            UI.Switch(S.HeavyWarn, v => { S.HeavyWarn = v; S.Save(); }));
        Add(sv, L.T("Ātrā atgriešanās atpakaļ"), L.T("Pamesto lapu kādu brīdi patur atmiņā, lai poga «Atpakaļ» to parādītu uzreiz. Izslēdzot – mazāk RAM, bet atgriežoties lapa ielādējas no jauna. Pati atpakaļ soļu vēsture (līdz 50 soļiem) aizņem tikai dažus KB. Darbojas pēc Brauzer restarta."),
            UI.Switch(S.BackCache, v => { S.BackCache = v; S.Save(); }));
        Add(sv, L.T("Video bez raustīšanās"), L.T("Tiešsaistes video atskaņotāji uzkrāj līdz 2 minūtēm uz priekšu (parasti ~30 s), tāpēc īss interneta palēninājums neaptur video. Kvalitāte netiek mainīta. Darbojas jaunām cilnēm."),
            UI.Switch(S.VideoBuffer, v => { S.VideoBuffer = v; S.Save(); }));
        Add(sv, L.T("YouTube vecākiem datoriem (H.264)"), L.T("YouTube rāda video H.264 formātā, ko atšifrē videokarte, nevis procesors – vecākos datoros video vairs neraustās. Augstākā kvalitāte parasti 1080p. Darbojas jaunām cilnēm."),
            UI.Switch(S.YtH264, v => { S.YtH264 = v; S.Save(); }));
        Add(sv, L.T("Uzdevumu pārvaldnieks"), L.T("Katras cilnes procesora un atmiņas noslodze (Shift+Esc)"), UI.Button(L.T("Atvērt"), win.OpenTaskManager));

        // --- Par ---
        var ab = Sec("about", L.T("Par Brauzer"), "");
        var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);
        Add(ab, "Brauzer " + ver, L.T("Privāts pārlūks bez reklāmām. Izstrādāja {0}", "Jazekss · JKapps"),
            UI.HStack(8, UI.Button(L.T("Mājaslapa"), () => win.OpenTab("https://jkdizains.lv/apps/"), glyph: "\uE774"), UI.Button("GitHub", () => win.OpenTab("https://github.com/Jazekss"), glyph: ""),
                UI.Button(L.T("Uzsauc kafiju"), () => win.OpenTab("https://buymeacoffee.com/jazeknom"), "AccentBtn", "")));
        Add(ab, L.T("Pārbaudīt atjauninājumus"), L.T("15 sekundes pēc palaišanas un ik 12 stundas (GitHub)"),
            UI.HStack(8, UI.Button(L.T("Pārbaudīt tagad"), async () => await Updates.CheckAsync(manual: true)), UI.Switch(S.UpdateCheck, v => { S.UpdateCheck = v; S.Save(); })));
        Add(ab, "WebView2", Environment.OSVersion.VersionString + " · WebView2 " + SafeVersion(), null);

        // --- Izkārtojums: sānu izvēlne + saturs ---
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        AdaptiveSidebar(root, 250);
        var nav = new StackPanel { Margin = new Thickness(16, 20, 12, 16) };
        root.Children.Add(Scroll(nav));
        var right = new DockPanel { Margin = new Thickness(8, 16, 0, 0) };
        Grid.SetColumn(right, 1);
        root.Children.Add(right);
        var content = new StackPanel { Margin = new Thickness(16, 6, 40, 40), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };
        var scroll = Scroll(content);
        var cards = new Dictionary<string, (TextBlock H, Border Card, List<(string T, string D, UIElement R)> Rows)>();
        var (search, input) = UI.Search(L.T("Meklēt iestatījumos"), q => Filter(q), 860);
        search.HorizontalAlignment = HorizontalAlignment.Left;
        search.Margin = new Thickness(16, 0, 40, 6);
        DockPanel.SetDock(search, Dock.Top);
        right.Children.Add(search);
        right.Children.Add(scroll);

        var headers = new Dictionary<string, FrameworkElement>();
        var navItems = new Dictionary<string, RadioButton>();
        var group = "nav" + GetHashCode();
        foreach (var s in sections)
        {
            var h = H2(s.Title);
            var card = UI.Card(s.Rows.Select(r => r.Row).ToArray());
            content.Children.Add(h);
            content.Children.Add(card);
            headers[s.Id] = h;
            cards[s.Id] = (h, card, s.Rows);
            var r = new RadioButton { GroupName = group, Content = UI.HStack(12, UI.Icon(s.Glyph, 15, "Dim"), UI.Text(s.Title, 13.5)) };
            r.SetResourceReference(StyleProperty, "NavItem");
            var id = s.Id;
            r.Click += (_, _) => ScrollTo(id);
            navItems[s.Id] = r;
            nav.Children.Add(r);
        }

        string? forced = null;
        void ScrollTo(string id)
        {
            if (!headers.TryGetValue(id, out var h)) return;
            content.UpdateLayout();
            var y = h.TranslatePoint(new Point(0, 0), content).Y;
            scroll.ScrollToVerticalOffset(y - 4);
            navItems[id].IsChecked = true;
            forced = id; // lapas beigās sadaļa var nenonākt augšā – paliek izvēlētā, līdz lietotājs pats ritina
        }
        scroll.PreviewMouseWheel += (_, _) => forced = null;
        scroll.PreviewMouseLeftButtonDown += (_, _) => forced = null;
        scroll.ScrollChanged += (_, _) =>
        {
            if (input.Text.Length > 0 || forced != null) return;
            string? best = null;
            foreach (var (id, h) in headers)
                if (h.IsVisible && h.TranslatePoint(new Point(0, 0), scroll).Y <= 60) best = id;
            best ??= sections[0].Id;
            if (navItems[best].IsChecked != true) navItems[best].IsChecked = true;
        };

        void Filter(string q)
        {
            foreach (var (id, (h, card, rows)) in cards)
            {
                var any = false;
                var sp = (StackPanel)card.Child;
                // rindas un atdalītāji: rinda i atrodas pozīcijā 2*i
                for (int i = 0; i < rows.Count; i++)
                {
                    var match = q.Length == 0 || rows[i].T.Contains(q, StringComparison.OrdinalIgnoreCase) || rows[i].D.Contains(q, StringComparison.OrdinalIgnoreCase)
                                || sections.First(s => s.Id == id).Title.Contains(q, StringComparison.OrdinalIgnoreCase);
                    rows[i].R.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                    if (i > 0) sp.Children[2 * i - 1].Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                    any |= match;
                }
                h.Visibility = card.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        var start = sub switch { "downloads" => "downloadsettings", _ => sub };
        navItems[navItems.ContainsKey(start) ? start : sections[0].Id].IsChecked = true;
        if (navItems.ContainsKey(start) && start != sections[0].Id) Dispatcher.BeginInvoke(() => ScrollTo(start), System.Windows.Threading.DispatcherPriority.Loaded);
        return root;
    }

    static string SafeVersion() { try { return Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString(); } catch { return "?"; } }

    static void Open(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

    async void ClearData()
    {
        var t = App.Windows.SelectMany(w => w.Tabs).FirstOrDefault(x => !x.Incognito && x.Web.CoreWebView2 != null);
        if (t == null) { win.Toast(L.T("Vispirms atver kādu lapu parastajā režīmā")); return; }
        try
        {
            await t.Web.CoreWebView2.Profile.ClearBrowsingDataAsync(
                Microsoft.Web.WebView2.Core.CoreWebView2BrowsingDataKinds.AllSite | Microsoft.Web.WebView2.Core.CoreWebView2BrowsingDataKinds.DiskCache);
            win.Toast(L.T("Pārlūkošanas dati notīrīti"));
        }
        catch (Exception ex) { win.Toast(ex.Message); }
    }

    /// <summary>Lapas galvene: liels virsraksts, apraksts un darbības pogas</summary>
    static DockPanel Header(string title, string desc, params UIElement[] actions)
    {
        var d = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
        foreach (var a in actions) { if (a is FrameworkElement fe) fe.Margin = new Thickness(8, 0, 0, 0); acts.Children.Add(a); }
        DockPanel.SetDock(acts, Dock.Right);
        d.Children.Add(acts);
        var sp = new StackPanel();
        sp.Children.Add(UI.Text(title, 24, "Text", FontWeights.SemiBold));
        if (desc.Length > 0) sp.Children.Add(UI.Text(desc, 12.5, "Dim", wrap: true, margin: new Thickness(0, 4, 0, 0)));
        d.Children.Add(sp);
        // šaurā logā pogas pārceļas zem apraksta, lai teksts netiek saspiests šaurā kolonnā
        d.SizeChanged += (_, e) =>
        {
            var narrow = actions.Length > 0 && e.NewSize.Width < 300 + acts.DesiredSize.Width;
            var dock = narrow ? Dock.Bottom : Dock.Right;
            if (DockPanel.GetDock(acts) == dock) return;
            DockPanel.SetDock(acts, dock);
            acts.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
            acts.Margin = narrow ? new Thickness(-8, 10, 0, 0) : new Thickness(0);
        };
        return d;
    }

    static Grid Page(UIElement header, UIElement? toolbar, UIElement content)
    {
        var g = new Grid { Margin = new Thickness(40, 24, 40, 0), MaxWidth = 1100 };
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition());
        g.Children.Add(header);
        if (toolbar != null) { SetRow(toolbar, 1); g.Children.Add(toolbar); }
        SetRow(content, 2); g.Children.Add(content);
        return g;
    }

    // ================================================================
    //  Paplašinājumi
    // ================================================================

    int extTab = -1;

    UIElement BuildExtensions()
    {
        var list = new StackPanel();
        var allExt = Extensions.All(false, win.SecretMode);
        var nInst = allExt.Count(x => !x.BuiltIn);
        if (extTab < 0) extTab = nInst > 0 ? 0 : 1;
        if (nInst == 0) extTab = 1;
        foreach (var x in allExt.Where(x => x.BuiltIn == (extTab == 1)))
        {
            var g = new Grid { Margin = new Thickness(16, 14, 16, 14) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Background = x.Tint, VerticalAlignment = VerticalAlignment.Top };
            var gt = new TextBlock { Text = x.Glyph, FontFamily = (FontFamily)FindResource("Icons"), FontSize = 20, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (x.Plain) { ic.SetResourceReference(Border.BackgroundProperty, "Field"); gt.SetResourceReference(TextBlock.ForegroundProperty, "Text"); }
            ic.Child = x.Image != null ? new Image { Source = x.Image, Width = 30, Height = 30 } : gt;
            g.Children.Add(ic);
            var info = new StackPanel { Margin = new Thickness(16, 0, 16, 0) };
            var title = new TextBlock();
            title.Inlines.Add(new System.Windows.Documents.Run(x.Name) { FontWeight = FontWeights.SemiBold, FontSize = 14.5 });
            title.Inlines.Add(new System.Windows.Documents.Run(x.Badge) { FontSize = 11.5 });
            title.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            info.Children.Add(title);
            info.Children.Add(UI.Text(x.Long, 12.5, "Dim", wrap: true, margin: new Thickness(0, 4, 0, 8)));
            // Katram režīmam savs slēdzis
            var modes = new WrapPanel();
            if (x.Vault) modes.Children.Add(UI.Switch(x.On, v => Extensions.Set(x.Id, false, v)));
            else
            {
            var swN = UI.Switch(x.OnNormal, v => Extensions.Set(x.Id, false, v));
            var swI = UI.Switch(x.OnIncognito, v => Extensions.Set(x.Id, true, v));
            swI.IsEnabled = !x.NoIncognito;
            modes.Children.Add(UI.HStack(8, swN, UI.Text(L.T("Parastajā režīmā"), 12.5)));
            var inc = UI.HStack(8, swI, UI.Text(x.NoIncognito ? L.T("Inkognito režīmā (nav pieejams)") : L.T("Inkognito režīmā"), 12.5, "Text"));
            inc.Margin = new Thickness(24, 0, 0, 0);
            modes.Children.Add(inc);
            }
            info.Children.Add(modes);
            Grid.SetColumn(info, 1); g.Children.Add(info);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(acts, 2); g.Children.Add(acts);
            if (x.Pinnable)
            {
                var pin = UI.Button(x.Pinned ? L.T("Atspraust") : L.T("Piespraust"), () =>
                {
                    if (!S.PinnedExts.Remove(x.Id)) S.PinnedExts.Add(x.Id);
                    S.Save();
                    foreach (var w in App.Windows) w.RefreshPinnedExts();
                    Refresh();
                }, glyph: x.PinGlyph);
                pin.Margin = new Thickness(0, 0, 8, 0);
                acts.Children.Add(pin);
            }
            if (x.Removable)
            {
                var rm = UI.HoldButton(L.T("Noņemt"), async () =>
                {
                    await Extensions.RemoveAsync(x.Id); Refresh();
                }, glyph: "");
                acts.Children.Add(rm);
            }
            list.Children.Add(g);
            var sep = new Border { Height = 1, Margin = new Thickness(16, 0, 16, 0) };
            sep.SetResourceReference(Border.BackgroundProperty, "Divider");
            list.Children.Add(sep);
        }
        if (list.Children.Count > 0) list.Children.RemoveAt(list.Children.Count - 1);
        var card = new Border { Child = list };
        card.SetResourceReference(StyleProperty, "Card");
        var note = UI.Text(L.T("Var pievienot Chrome paplašinājumus (.crx, .zip vai mape ar manifest.json). Tie darbojas lapās, bet to rīkjoslas pogas un uznirstošie logi WebView2 vēl netiek atbalstīti."),
            12, "Dim", wrap: true, margin: new Thickness(4, 0, 0, 30));
        var content = new StackPanel();
        var look = new Border { Margin = new Thickness(0, 0, 0, 12), Child = UI.Row(L.T("Krāsainas paplašinājumu ikonas"),
            L.T("Izslēgts – vienkāršas ikonas tāpat kā pārējā rīkjoslā; ieslēgts – krāsainās ikonas, kā tās zīmējis autors."),
            UI.Switch(S.ExtIconsColor, v => { S.ExtIconsColor = v; S.Save(); foreach (var w in App.Windows) w.ExtensionsChanged(); Refresh(); }), "\uE790") };
        look.SetResourceReference(StyleProperty, "Card");
        content.Children.Add(look);
        if (nInst > 0)
        {
            var chips = UI.Chips(new[] { L.T("Instalētie") + " (" + nInst + ")", L.T("Iebūvētie") }, extTab, i => { extTab = i; Refresh(); });
            chips.Margin = new Thickness(0, 0, 0, 12);
            content.Children.Add(chips);
        }
        if (list.Children.Count == 0) list.Children.Add(UI.Text(L.T("Nav neviena"), 13, "Dim", margin: new Thickness(16)));
        content.Children.Add(card);
        content.Children.Add(note);
        return Page(Header(L.T("Paplašinājumi"), L.T("Ieslēdz vai izslēdz katru paplašinājumu atsevišķi parastajā un inkognito režīmā."),
                UI.Button(L.T("No .crx vai .zip faila…"), async () => { await Extensions.AddInteractiveAsync(win, false); Refresh(); }, glyph: ""),
                UI.Button(L.T("No mapes…"), async () => { await Extensions.AddInteractiveAsync(win, true); Refresh(); }, glyph: "")),
            null, Scroll(content));
    }

    // ================================================================
    //  Vēsture
    // ================================================================

    string histQuery = "";
    int histRange;
    string? histDev; // null – visas ierīces, "" – šī ierīce, citādi ierīces id
    readonly HashSet<string> histSel = new();

    UIElement BuildHistory()
    {
        histSel.Clear();
        var list = new StackPanel();
        var selectAll = new CheckBox { Content = L.T("Atlasīt visu") };
        var delSel = UI.Button(L.T("Dzēst atlasītos"), () => { }, glyph: "");
        delSel.IsEnabled = false;
        string[] ranges = { L.T("Visas dienas"), L.T("Šodien"), L.T("Vakar"), L.T("Pēdējās 7 dienas"), L.T("Pēdējās 30 dienas") };
        var shown = new List<HistoryItem>();

        void Load()
        {
            list.Children.Clear();
            var today = new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds();
            var (from, to) = histRange switch
            {
                1 => (today, long.MaxValue),
                2 => (today - 86_400_000L, today),
                3 => (today - 6 * 86_400_000L, long.MaxValue),
                4 => (today - 29 * 86_400_000L, long.MaxValue),
                _ => (0L, long.MaxValue),
            };
            shown = Store.HistoryRange(histQuery, from, to, 2000, win.SecretMode);
            if (histDev != null) shown = shown.Where(h => h.Dev == histDev).ToList();
            string? day = null;
            StackPanel? box = null;
            foreach (var h in shown)
            {
                var t = DateTimeOffset.FromUnixTimeMilliseconds(h.Last).LocalDateTime;
                var d = DayName(t);
                if (d != day)
                {
                    day = d;
                    list.Children.Add(H2(d));
                    box = new StackPanel();
                    var c = new Border { Child = box };
                    c.SetResourceReference(StyleProperty, "Card");
                    list.Children.Add(c);
                }
                box!.Children.Add(HistoryRow(h, t));
            }
            if (shown.Count == 0) list.Children.Add(UI.Text(histQuery.Length > 0 ? L.T("Nekas netika atrasts") : L.T("Vēsture ir tukša. Tā tiek glabāta 30 dienas."), 13, "Dim", margin: new Thickness(4, 10, 0, 0)));
            selectAll.IsChecked = false;
            UpdateSel();
        }

        void UpdateSel()
        {
            delSel.IsEnabled = histSel.Count > 0;
            ((delSel.Content as StackPanel)!.Children[1] as TextBlock)!.Text = histSel.Count > 0 ? L.T("Dzēst atlasītos ({0})", histSel.Count) : L.T("Dzēst atlasītos");
        }

        UIElement HistoryRow(HistoryItem h, DateTime t)
        {
            var g = new Grid { Margin = new Thickness(4, 0, 4, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var cb = new CheckBox { IsChecked = histSel.Contains(h.Url), Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            cb.Click += (_, _) => { if (cb.IsChecked == true) histSel.Add(h.Url); else histSel.Remove(h.Url); UpdateSel(); };
            g.Children.Add(cb);
            var time = UI.Text(t.ToString("HH:mm"), 12.5, "Dim"); time.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(time, 1); g.Children.Add(time);
            var sp = new StackPanel { Margin = new Thickness(0, 8, 8, 8) };
            sp.Children.Add(UI.Text(h.Title.Length > 0 ? h.Title : h.Url, 13.5));
            sp.Children.Add(UI.Text(HostOf(h.Url) + (h.Visits > 1 ? " · " + L.T("apmeklēta {0}×", h.Visits) : "") + (h.Dev.Length > 0 ? " · " + (h.DevName.Length > 0 ? h.DevName : L.T("cita ierīce")) : ""), 12, "Dim"));
            Grid.SetColumn(sp, 2); g.Children.Add(sp);
            var del = UI.IconButton("", () => { Store.DeleteHistory(h.Url, win.SecretMode); histSel.Remove(h.Url); Load(); }, L.T("Dzēst"), 10);
            del.Opacity = 0; del.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(del, 3); g.Children.Add(del);
            var b = new Border { Child = g, CornerRadius = new CornerRadius(6) };
            b.MouseEnter += (_, _) => { b.SetResourceReference(Border.BackgroundProperty, "Hover"); del.Opacity = 1; };
            b.MouseLeave += (_, _) => { b.Background = Brushes.Transparent; del.Opacity = 0; };
            b.MouseLeftButtonUp += (_, e) =>
            {
                if (Downloads.FindParent<ButtonBase>(e.OriginalSource as DependencyObject) != null) return;
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) win.OpenTab(h.Url, activate: false); else win.OpenTab(h.Url);
            };
            b.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                var m = new ContextMenu();
                MainWindow.MI(m, L.T("Atvērt jaunā cilnē"), "", () => win.OpenTab(h.Url));
                if (!win.SecretMode) MainWindow.MI(m, L.T("Atvērt inkognito cilnē"), "", () => win.OpenTab(h.Url, incognito: true));
                MainWindow.MI(m, L.T("Kopēt saiti"), "", () => { try { Clipboard.SetText(h.Url); } catch { } });
                MainWindow.MI(m, L.T("Pievienot grāmatzīmēm"), "", () => Store.AddBookmark(h.Url, h.Title), !Store.IsBookmarked(h.Url));
                MainWindow.Sep(m);
                MainWindow.MI(m, L.T("Dzēst visu no {0}", HostOf(h.Url)), "", () =>
                {
                    var host = HostOf(h.Url);
                    foreach (var x in Store.History(host, 5000, win.SecretMode).Where(x => HostOf(x.Url) == host)) Store.DeleteHistory(x.Url, win.SecretMode);
                    Load();
                });
                MainWindow.MI(m, L.T("Dzēst"), "", () => { Store.DeleteHistory(h.Url, win.SecretMode); Load(); });
                m.IsOpen = true;
            };
            return b;
        }

        selectAll.Click += (_, _) =>
        {
            histSel.Clear();
            if (selectAll.IsChecked == true) foreach (var h in shown) histSel.Add(h.Url);
            foreach (var cb in FindAll<CheckBox>(list)) cb.IsChecked = selectAll.IsChecked == true;
            UpdateSel();
        };
        delSel.Click += (_, _) =>
        {
            if (histSel.Count == 0) return;
            foreach (var u in histSel) Store.DeleteHistory(u, win.SecretMode);
            histSel.Clear();
            Load();
        };
        var (search, _) = UI.Search(L.T("Meklēt vēsturē (nosaukums vai adrese)"), q => { histQuery = q; Load(); }, 360);
        var range = UI.Combo(ranges, histRange, i => { histRange = i; Load(); }, 200);
        // ierīču filtrs – tikai, ja vēsturē ir ieraksti no citām ierīcēm
        var devs = win.SecretMode ? new() : Store.HistorySince(0).Where(h => h.Dev.Length > 0).GroupBy(h => h.Dev)
            .Select(g => (Id: g.Key, Name: g.Select(x => x.DevName).FirstOrDefault(n => n.Length > 0) ?? L.T("cita ierīce"))).OrderBy(x => x.Name).ToList();
        var devIds = new List<string?> { null, "" }; devIds.AddRange(devs.Select(d => (string?)d.Id));
        var devNames = new List<string> { L.T("Visas ierīces"), L.T("Šī ierīce") }; devNames.AddRange(devs.Select(d => d.Name));
        if (histDev != null && !devIds.Contains(histDev)) histDev = null;
        var devBox = UI.Combo(devNames, Math.Max(0, devIds.IndexOf(histDev)), i => { histDev = devIds[i]; Load(); }, 170);
        devBox.Visibility = devs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var right = UI.HStack(14, selectAll, delSel);
        right.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(right, Dock.Right);
        toolbar.Children.Add(right);
        toolbar.Children.Add(UI.HStack(10, search, range, devBox));
        Load();
        return Page(Header(L.T("Vēsture"), L.T("Apmeklētās lapas pēdējās 30 dienās. Inkognito režīmā vēsture netiek saglabāta."),
                UI.HoldButton(L.T("Notīrīt visu vēsturi"), () =>
                {
                    Store.ClearHistory(win.SecretMode); Load();
                }, glyph: "")),
            toolbar, Scroll(new Border { Child = list, Padding = new Thickness(0, 0, 0, 30) }));
    }

    static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : url;

    static string DayName(DateTime t)
    {
        var d = (DateTime.Today - t.Date).Days;
        var ci = System.Globalization.CultureInfo.GetCultureInfo(L.Code == "nb" ? "nb-NO" : L.Code);
        return d == 0 ? L.T("Šodien") : d == 1 ? L.T("Vakar") : t.ToString("dddd, d. MMMM", ci);
    }

    static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var x in FindAll<T>(c)) yield return x;
        }
    }

    // ================================================================
    //  Lejupielādes
    // ================================================================

    UIElement BuildDownloads()
    {
        Downloads.Load();
        var list = new ItemsControl { ItemTemplate = (DataTemplate)FindResource("DlRow"), Margin = new Thickness(6) };
        Downloads.WireList(list, win, () => Dispatcher.BeginInvoke(() => Fill("")));
        string q = "";
        void Fill(string query)
        {
            q = query;
            list.ItemsSource = Downloads.For(win).Where(d => q.Length == 0 || d.FileName.Contains(q, StringComparison.OrdinalIgnoreCase) || d.Url.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        Fill("");
        var card = new Border { Child = list };
        card.SetResourceReference(StyleProperty, "Card");
        var empty = UI.Text(L.T("Lejupielāžu vēl nav."), 13, "Dim", margin: new Thickness(4, 6, 0, 0));
        var content = new StackPanel();
        if (!Downloads.For(win).Any()) content.Children.Add(empty); else content.Children.Add(card);

        var (search, _) = UI.Search(L.T("Meklēt lejupielādēs"), Fill, 360);
        var folderRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var change = UI.Button(L.T("Mainīt mapi…"), () =>
        {
            var d = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = S.Downloads, Title = L.T("Kur saglabāt lejupielādes?") };
            if (d.ShowDialog(win) == true) { S.DownloadDir = d.FolderName; S.Save(); Refresh(); }
        }, glyph: "");
        var ask = UI.HStack(8, UI.Switch(S.AskWhereToSave, v => { S.AskWhereToSave = v; S.Save(); }), UI.Text(L.T("Vienmēr jautāt, kur saglabāt"), 12.5));
        ask.VerticalAlignment = VerticalAlignment.Center;
        var right = UI.HStack(16, ask, change);
        DockPanel.SetDock(right, Dock.Right);
        folderRow.Children.Add(right);
        folderRow.Children.Add(search);
        var info = UI.Text(L.T("Saglabā mapē: {0}", S.Downloads), 12.5, "Dim", margin: new Thickness(0, 0, 0, 10));
        var tb = new StackPanel();
        tb.Children.Add(info);
        tb.Children.Add(folderRow);
        return Page(Header(L.T("Lejupielādes"), "",
                UI.Button(L.T("Atvērt mapi"), () => Open(S.Downloads), glyph: ""),
                UI.Button(L.T("Notīrīt sarakstu"), () => { Downloads.ClearFinished(); Refresh(); }, glyph: "")),
            tb, Scroll(new Border { Child = content, Padding = new Thickness(0, 0, 0, 30) }));
    }

    // ================================================================
    //  Grāmatzīmes
    // ================================================================

    long bmFolder;
    string bmQuery = "";
    /// <summary>Iezīmētie ieraksti ("f:id" / "b:url")</summary>
    readonly HashSet<string> bmSel = new();
    string? bmAnchor;
    static string Key(object o) => o is BmFolder f ? "f:" + f.Id : "b:" + ((Bookmark)o).Url;

    /// <summary>Šaurā logā sānu josla sašaurinās (līdz 170 px), lai saturam paliek vieta; saturam minimālais platums – tālāk ritina horizontāli</summary>
    static void AdaptiveSidebar(Grid root, double max)
    {
        root.SizeChanged += (_, e) =>
        {
            var w = Math.Clamp(e.NewSize.Width * 0.26, 170, max);
            if (Math.Abs(root.ColumnDefinitions[0].Width.Value - w) > 1) root.ColumnDefinitions[0].Width = new GridLength(w);
        };
    }

    UIElement BuildBookmarks()
    {
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        AdaptiveSidebar(root, 260);
        var tree = new StackPanel { Margin = new Thickness(16, 20, 12, 16) };
        root.Children.Add(Scroll(tree));
        var items = new StackPanel();
        var title = UI.Text("", 24, "Text", FontWeights.SemiBold);

        void Reload()
        {
            // Mapju koks
            tree.Children.Clear();
            var group = "bm" + GetHashCode();
            void AddFolder(long id, string name, string glyph, string color, int depth)
            {
                var icon = BmIcons.Element(glyph.Length > 0 ? glyph : "", 15, "Dim", color.Length > 0 ? BookmarkColors.Brush(color) : null);
                var r = new RadioButton { GroupName = group, IsChecked = bmFolder == id && bmQuery.Length == 0, Content = UI.HStack(10, icon, UI.Text(name, 13.5)), AllowDrop = true, Tag = id };
                r.SetResourceReference(StyleProperty, "NavItem");
                r.Margin = new Thickness(depth * 16, 0, 0, 0);
                r.Click += (_, _) => { bmFolder = id; bmQuery = ""; Reload(); };
                r.DragOver += (_, e) => { e.Effects = DragDropEffects.Move; e.Handled = true; };
                r.Drop += (_, e) => { DropInto(e.Data.GetData(typeof(object)) ?? e.Data.GetData(e.Data.GetFormats()[0]), id); Reload(); };
                if (id != 0)
                    r.MouseRightButtonUp += (_, e) => { e.Handled = true; FolderMenu(win, Store.AllFolders().First(f => f.Id == id), Reload, this).IsOpen = true; };
                tree.Children.Add(r);
                foreach (var f in Store.Folders(id)) AddFolder(f.Id, f.Label, f.Glyph, f.Color, depth + 1);
            }
            AddFolder(0, L.T("Visas grāmatzīmes"), "", "", 0);

            // Saturs
            items.Children.Clear();
            List<object> entries;
            if (bmQuery.Length > 0)
            {
                entries = Store.Bookmarks(bmQuery).Cast<object>().ToList();
                title.Text = L.T("Meklēšanas rezultāti");
            }
            else
            {
                entries = Store.Folders(bmFolder).Cast<object>().Concat(Store.BookmarksIn(bmFolder)).ToList();
                entries.Sort((x, y) => PosOf(x).CompareTo(PosOf(y)));
                title.Text = bmFolder == 0 ? L.T("Grāmatzīmes") : Store.AllFolders().FirstOrDefault(f => f.Id == bmFolder)?.Name ?? "";
            }
            bmSel.RemoveWhere(k => !entries.Any(x => Key(x) == k));
            if (bmSel.Count > 0)
            {
                var chosen = entries.Where(x => bmSel.Contains(Key(x))).ToList();
                var mv = UI.Button(L.T("Pārvietot uz…"), () => { }, glyph: "\uE8DE");
                mv.Click += (_, _) =>
                {
                    var m = new ContextMenu { PlacementTarget = mv, Placement = PlacementMode.Bottom };
                    MainWindow.MI(m, L.T("Visas grāmatzīmes"), "\uE8A4", () => { DropInto(chosen, 0); bmSel.Clear(); Reload(); }, bmFolder != 0);
                    foreach (var f in Store.AllFolders())
                        MainWindow.MI(m, f.Label, f.Glyph.Length > 0 ? f.Glyph : "\uE8B7", () => { DropInto(chosen, f.Id); bmSel.Clear(); Reload(); }, f.Id != bmFolder && !chosen.Any(c => c is BmFolder cf && cf.Id == f.Id));
                    m.IsOpen = true;
                };
                var parent = bmFolder != 0 ? Store.GetFolder(bmFolder)?.Parent : null;
                var bar = UI.HStack(8, UI.Text(L.T("Iezīmēti: {0}", bmSel.Count), 13, "Text", FontWeights.SemiBold), mv);
                if (parent != null) bar.Children.Add(UI.Button(L.T("Izņemt no mapes"), () => { DropInto(chosen, parent.Value); bmSel.Clear(); Reload(); }, glyph: "\uE8CB"));
                bar.Children.Add(UI.Button(L.T("Dzēst"), () =>
                {
                    foreach (var c in chosen) { if (c is Bookmark cb) Store.DeleteBookmark(cb.Url); else if (c is BmFolder cf) Store.DeleteFolder(cf.Id); }
                    bmSel.Clear(); Reload(); MainWindow.SettingsChanged();
                }, glyph: "\uE74D"));
                bar.Children.Add(UI.Button(L.T("Atcelt iezīmi"), () => { bmSel.Clear(); Reload(); }));
                bar.Margin = new Thickness(12, 10, 12, 10);
                items.Children.Add(bar);
            }
            foreach (var e in entries) items.Children.Add(EntryRow(e, entries, Reload));
            if (entries.Count == 0)
                items.Children.Add(UI.Text(bmQuery.Length > 0 ? L.T("Nekas netika atrasts") : L.T("Šajā mapē nav grāmatzīmju. Pievieno lapu ar ☆ adreses joslā vai Ctrl+D."), 13, "Dim", wrap: true, margin: new Thickness(16)));
        }

        var card = new Border { Child = items };
        card.SetResourceReference(StyleProperty, "Card");
        var (search, _) = UI.Search(L.T("Meklēt grāmatzīmēs"), q => { bmQuery = q; Reload(); }, 280);
        search.Margin = new Thickness(0, 0, 16, 8);
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        UIElement Opt(UIElement sw, string text) { var t = UI.Text(text, 12.5); t.VerticalAlignment = VerticalAlignment.Center; return UI.HStack(8, sw, t); }
        toolbar.Children.Add(search);
        foreach (var o in new[]
        {
            Opt(UI.Switch(S.BookmarksBar, v => { S.BookmarksBar = v; MainWindow.SettingsChanged(); }), L.T("Grāmatzīmju josla")),
            Opt(UI.Switch(S.BookmarksIconsOnly, v => { S.BookmarksIconsOnly = v; MainWindow.SettingsChanged(); }), L.T("Tikai ikonas")),
            UI.Combo(new[] { L.T("Krāsainas ikonas"), L.T("Pelēkas ikonas") }, S.BookmarksMono ? 1 : 0, i => { S.BookmarksMono = i == 1; MainWindow.SettingsChanged(); }, 160),
        })
        {
            var fe = (FrameworkElement)o; fe.VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(0, 0, 16, 8);
            toolbar.Children.Add(fe);
        }
        var header = Header("", L.T("Velc ierakstus, lai mainītu secību, vai ievelc tos mapē. Mapēm var izvēlēties ikonu un krāsu (labais klikšķis)."),
            UI.Button(L.T("Jauna mape"), () =>
            {
                var n = win.Prompt(L.T("Mapes nosaukums"), L.T("Jauna mape"));
                if (!string.IsNullOrEmpty(n)) { Store.AddFolder(n, bmFolder); Reload(); MainWindow.SettingsChanged(); }
            }, glyph: ""),
            UI.Button(L.T("Pievienot grāmatzīmi"), () =>
            {
                var url = win.Prompt(L.T("Adrese"), "https://");
                if (url == null || url.Length < 10) return;
                var name = win.Prompt(L.T("Nosaukums"), HostOf(url)) is { Length: > 0 } nn ? nn : HostOf(url);
                Store.AddBookmark(url, name, null, bmFolder); Reload(); MainWindow.SettingsChanged();
            }, glyph: ""));
        ((StackPanel)((DockPanel)header).Children.OfType<StackPanel>().Last()).Children.Insert(0, title);
        ((StackPanel)((DockPanel)header).Children.OfType<StackPanel>().Last()).Children.RemoveAt(1);
        var page = Page(header, toolbar, Scroll(new Border { Child = card, Padding = new Thickness(0, 0, 0, 30), VerticalAlignment = VerticalAlignment.Top }));
        page.Margin = new Thickness(16, 24, 40, 0);
        page.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(page, 1);
        root.Children.Add(page);
        Reload();
        return root;
    }

    static double PosOf(object o) => o is BmFolder f ? f.Pos : o is Bookmark b ? b.Pos : 0;

    /// <summary>Grāmatzīme vai mape sarakstā (ar pārvilkšanu)</summary>
    UIElement EntryRow(object e, List<object> siblings, Action reload)
    {
        var g = new Grid { Margin = new Thickness(4, 0, 4, 0), Background = Brushes.Transparent };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        UIElement icon;
        string name, sub;
        if (e is BmFolder f)
        {
            icon = BmIcons.Element(f.Glyph.Length > 0 ? f.Glyph : "", 18, "Dim", f.Color.Length > 0 ? BookmarkColors.Brush(f.Color) : null); name = f.Label;
            sub = L.T("Mape · {0} ieraksti", Store.BookmarksIn(f.Id).Count + Store.Folders(f.Id).Count);
        }
        else
        {
            var b = (Bookmark)e;
            icon = win.BookmarkIcon(b, 20);
            name = b.Name;
            sub = b.Title.Length == 0 && b.Orig.Length > 0 ? L.T("Joslā tikai ikona") + " · " + b.Url : b.Url;
        }
        if (icon is FrameworkElement ife) { ife.HorizontalAlignment = HorizontalAlignment.Center; ife.VerticalAlignment = VerticalAlignment.Center; }
        g.Children.Add(icon);
        var sp = new StackPanel { Margin = new Thickness(4, 9, 8, 9) };
        var noName = e is Bookmark nb ? nb.Title.Length == 0 && nb.Orig.Length > 0 : e is BmFolder nf && nf.Name.Length == 0;
        if (noName)
        {
            // Nosaukums izdzēsts (joslā tikai ikona): sākotnējais nosaukums pelēks, slīprakstā un ar atkāpi
            var nt = UI.Text(L.T("(bez nosaukuma)") + "   " + name, 13.5, "Dim", e is BmFolder ? FontWeights.SemiBold : FontWeights.Normal);
            nt.FontStyle = FontStyles.Italic; nt.Margin = new Thickness(14, 0, 0, 0);
            sp.Children.Add(nt);
        }
        else sp.Children.Add(UI.Text(name, 13.5, "Text", e is BmFolder ? FontWeights.SemiBold : FontWeights.Normal));
        sp.Children.Add(UI.Text(sub, 12, "Dim"));
        Grid.SetColumn(sp, 1); g.Children.Add(sp);
        var more = UI.IconButton("", () => { }, L.T("Vairāk"), 13);
        more.Opacity = 0; more.Margin = new Thickness(0, 0, 6, 0);
        Grid.SetColumn(more, 2); g.Children.Add(more);
        var row = new Border { Child = g, CornerRadius = new CornerRadius(6), AllowDrop = true, BorderThickness = new Thickness(0, 2, 0, 0), BorderBrush = Brushes.Transparent, Cursor = Cursors.Hand };
        var selected = bmSel.Contains(Key(e));
        void Idle() { if (selected) row.SetResourceReference(Border.BackgroundProperty, "Selected"); else row.Background = Brushes.Transparent; }
        Idle();
        row.MouseEnter += (_, _) => { if (!selected) row.SetResourceReference(Border.BackgroundProperty, "Hover"); more.Opacity = 1; };
        row.MouseLeave += (_, _) => { Idle(); more.Opacity = 0; };

        ContextMenu Menu() => e is BmFolder fo ? FolderMenu(win, fo, reload, this) : BookmarkMenu((Bookmark)e, reload);
        more.Click += (_, _) => { var m = Menu(); m.PlacementTarget = more; m.Placement = PlacementMode.Bottom; m.IsOpen = true; };
        row.MouseRightButtonUp += (_, ev) => { ev.Handled = true; Menu().IsOpen = true; };
        row.MouseUp += (_, ev) => { if (ev.ChangedButton == MouseButton.Middle && e is Bookmark mb) { ev.Handled = true; win.OpenTab(mb.Url, activate: false); } };

        // Klikšķis un pārvilkšana
        Point down = default; bool pressed = false;
        row.PreviewMouseLeftButtonDown += (_, ev) =>
        {
            if (Downloads.FindParent<ButtonBase>(ev.OriginalSource as DependencyObject) != null) return;
            var mods = Keyboard.Modifiers;
            // Ctrl – iezīmē / noņem iezīmi; Shift – iezīmē diapazonu
            if ((mods & ModifierKeys.Control) != 0)
            {
                if (!bmSel.Remove(Key(e))) bmSel.Add(Key(e));
                bmAnchor = Key(e); ev.Handled = true; reload(); return;
            }
            if ((mods & ModifierKeys.Shift) != 0)
            {
                var a = siblings.FindIndex(x => Key(x) == bmAnchor);
                var b = siblings.FindIndex(x => Same(x, e));
                if (a < 0) a = b;
                for (int k = Math.Min(a, b); k <= Math.Max(a, b); k++) bmSel.Add(Key(siblings[k]));
                ev.Handled = true; reload(); return;
            }
            down = ev.GetPosition(row); pressed = true;
        };
        row.PreviewMouseMove += (_, ev) =>
        {
            if (!pressed || ev.LeftButton != MouseButtonState.Pressed) return;
            var p = ev.GetPosition(row);
            if (Math.Abs(p.Y - down.Y) < 5 && Math.Abs(p.X - down.X) < 5) return;
            pressed = false;
            // velkot iezīmētu ierakstu – velk visus iezīmētos
            object data = selected && bmSel.Count > 1 ? siblings.Where(x => bmSel.Contains(Key(x))).ToList() : e;
            DragDrop.DoDragDrop(row, new DataObject(typeof(object), data), DragDropEffects.Move);
        };
        row.MouseLeftButtonUp += (_, ev) =>
        {
            if (!pressed) return;
            pressed = false;
            if (Downloads.FindParent<ButtonBase>(ev.OriginalSource as DependencyObject) != null) return;
            bmAnchor = Key(e);
            if (bmSel.Count > 0) { bmSel.Clear(); reload(); if (e is Bookmark) return; }
            if (e is BmFolder fo) { bmFolder = fo.Id; bmQuery = ""; reload(); }
            else win.OpenTab(((Bookmark)e).Url);
        };
        row.DragOver += (_, ev) =>
        {
            ev.Effects = DragDropEffects.Move; ev.Handled = true;
            var into = e is BmFolder && ev.GetPosition(row).Y > row.ActualHeight * 0.3 && ev.GetPosition(row).Y < row.ActualHeight * 0.75;
            if (into) { row.BorderBrush = Brushes.Transparent; row.SetResourceReference(Border.BackgroundProperty, "Selected"); }
            else { row.Background = Brushes.Transparent; row.SetResourceReference(Border.BorderBrushProperty, "Accent"); }
        };
        row.DragLeave += (_, _) => { row.BorderBrush = Brushes.Transparent; row.Background = Brushes.Transparent; };
        row.Drop += (_, ev) =>
        {
            row.BorderBrush = Brushes.Transparent; row.Background = Brushes.Transparent;
            var dragged = ev.Data.GetData(typeof(object));
            if (dragged == null || Same(dragged, e)) return;
            var many = dragged as List<object>;
            if (many != null && many.Any(x => Same(x, e))) return;
            var into = e is BmFolder fo2 && ev.GetPosition(row).Y > row.ActualHeight * 0.3 && ev.GetPosition(row).Y < row.ActualHeight * 0.75;
            if (into) DropInto(dragged, ((BmFolder)e).Id);
            else if (bmQuery.Length == 0)
            {
                // ieliek pirms šī ieraksta
                var moving = many ?? new List<object> { dragged };
                var list = siblings.Where(x => !moving.Any(m => Same(m, x))).ToList();
                var idx = list.FindIndex(x => Same(x, e));
                list.InsertRange(Math.Max(0, idx), moving);
                Store.Reorder(bmFolder, list);
            }
            reload();
            MainWindow.SettingsChanged();
        };
        return row;
    }

    static bool Same(object a, object b) => a is BmFolder fa && b is BmFolder fb ? fa.Id == fb.Id : a is Bookmark ba && b is Bookmark bb && ba.Url == bb.Url;

    void DropInto(object? dragged, long folder)
    {
        if (dragged is IEnumerable<object> many) { foreach (var x in many.ToList()) DropInto(x, folder); return; }
        if (dragged is Bookmark b) Store.MoveBookmark(b.Url, folder);
        else if (dragged is BmFolder f) Store.MoveFolder(f.Id, folder);
        MainWindow.SettingsChanged();
    }

    ContextMenu BookmarkMenu(Bookmark b, Action reload)
    {
        var m = new ContextMenu();
        MainWindow.MI(m, L.T("Atvērt jaunā cilnē"), "", () => win.OpenTab(b.Url));
        if (!win.SecretMode) MainWindow.MI(m, L.T("Atvērt inkognito cilnē"), "", () => win.OpenTab(b.Url, incognito: true));
        MainWindow.MI(m, L.T("Kopēt saiti"), "", () => { try { Clipboard.SetText(b.Url); } catch { } });
        MainWindow.Sep(m);
        MainWindow.BookmarkIconItems(m, win, b, reload);
        MainWindow.MI(m, L.T("Pārdēvēt"), "", () => { var n = win.Prompt(L.T("Nosaukums"), b.Title, L.T("Atstāj tukšu – joslā būs tikai ikona, sākotnējais nosaukums saglabāsies")); if (n != null) { Store.RenameBookmark(b.Url, n); reload(); MainWindow.SettingsChanged(); } });
        var mv = MainWindow.Sub(m, L.T("Pārvietot uz"), "");
        MainWindow.MI(mv, L.T("Visas grāmatzīmes"), "", () => { Store.MoveBookmark(b.Url, 0); reload(); MainWindow.SettingsChanged(); }, b.Folder != 0);
        foreach (var f in Store.AllFolders())
            MainWindow.MI(mv, f.Label, f.Glyph.Length > 0 ? f.Glyph : "", () => { Store.MoveBookmark(b.Url, f.Id); reload(); MainWindow.SettingsChanged(); }, b.Folder != f.Id);
        MainWindow.Sep(m);
        MainWindow.MI(m, L.T("Dzēst"), "", () => { Store.DeleteBookmark(b.Url); reload(); MainWindow.SettingsChanged(); foreach (var w in App.Windows) w.UpdateAddress(); });
        return m;
    }

    /// <summary>Mapes izvēlne (iestatījumu lapā un grāmatzīmju joslā)</summary>
    internal static ContextMenu FolderMenu(MainWindow win, BmFolder f, Action reload, SettingsPage? page = null)
    {
        var m = new ContextMenu();
        MainWindow.MI(m, L.T("Atvērt visas cilnēs"), "", () => { foreach (var b in Store.BookmarksIn(f.Id)) win.OpenTab(b.Url, activate: false); });
        MainWindow.MI(m, L.T("Pārdēvēt"), "", () => { var n = win.Prompt(L.T("Mapes nosaukums"), f.Name, L.T("Atstāj tukšu – joslā būs tikai ikona, sākotnējais nosaukums saglabāsies")); if (n != null) { Store.UpdateFolder(f.Id, n, f.Glyph, f.Color); reload(); MainWindow.SettingsChanged(); } });
        // Ikona
        var ic = MainWindow.Sub(m, L.T("Ikona"), f.Glyph.Length > 0 ? f.Glyph : "");
        MainWindow.MI(ic, L.T("Vairāk ikonu… (SVG, simpleicons.org)"), "\uE8B9", () =>
        {
            m.IsOpen = false;
            if (IconPicker.Show(win, f.Glyph) is { } g) { Store.UpdateFolder(f.Id, f.Name, g, f.Color); reload(); MainWindow.SettingsChanged(); }
        });
        MainWindow.Sep(ic);
        var groups = new StackPanel { Width = 8 * 36 + 6 };
        foreach (var (cat, glyphs) in BookmarkColors.GlyphGroups)
        {
            groups.Children.Add(UI.Text(L.T(cat), 11.5, "Dim", margin: new Thickness(6, groups.Children.Count == 0 ? 2 : 8, 0, 2)));
            var grid = new WrapPanel();
            foreach (var gl in glyphs)
            {
                var btn = UI.IconButton(gl, () => { Store.UpdateFolder(f.Id, f.Name, gl, f.Color); m.IsOpen = false; reload(); MainWindow.SettingsChanged(); }, "", 15);
                if (gl == f.Glyph) btn.SetResourceReference(Control.BackgroundProperty, "Selected");
                grid.Children.Add(btn);
            }
            groups.Children.Add(grid);
        }
        var scroll = new ScrollViewer { Content = groups, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        ic.Items.Add(new MenuItem { Header = scroll, StaysOpenOnClick = true, Template = PlainItem() });
        // Krāsa
        var col = MainWindow.Sub(m, L.T("Krāsa"), "");
        var cw = new WrapPanel { Width = 5 * 36 };
        foreach (var c in BookmarkColors.Colors.Prepend(""))
        {
            var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(7), Cursor = Cursors.Hand, BorderThickness = new Thickness(c == f.Color ? 2 : 1) };
            if (c.Length > 0) dot.Background = BookmarkColors.Brush(c); else dot.SetResourceReference(Border.BackgroundProperty, "Field");
            dot.SetResourceReference(Border.BorderBrushProperty, c == f.Color ? "Text" : "Divider");
            dot.ToolTip = c.Length == 0 ? L.T("Bez krāsas") : null;
            dot.MouseLeftButtonUp += (_, _) => { Store.UpdateFolder(f.Id, f.Name, f.Glyph, c); m.IsOpen = false; reload(); MainWindow.SettingsChanged(); };
            cw.Children.Add(dot);
        }
        col.Items.Add(new MenuItem { Header = cw, StaysOpenOnClick = true, Template = PlainItem() });
        MainWindow.Sep(m);
        MainWindow.MI(m, L.T("Dzēst mapi (saturs paliek)"), "", () =>
        {
            Store.DeleteFolder(f.Id);
            if (page != null && page.bmFolder == f.Id) page.bmFolder = f.Parent;
            reload(); MainWindow.SettingsChanged();
        });
        // sarkanā – mape ar visu saturu (ar apstiprinājumu)
        var all = MainWindow.MI(m, L.T("Dzēst mapi ar visu saturu"), "\uE74D", () =>
        {
            var n = Store.CountInTree(f.Id);
            if (n > 0 && MessageBox.Show(win, L.T("Dzēst mapi «{0}» un visas tajā esošās grāmatzīmes ({1})? To nevar atsaukt.", f.Label, n), "Brauzer",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            Store.DeleteFolderAll(f.Id);
            if (page != null && Store.GetFolder(page.bmFolder) == null) page.bmFolder = f.Parent;
            reload(); MainWindow.SettingsChanged();
        });
        all.SetResourceReference(Control.ForegroundProperty, "Danger");
        return m;
    }

    /// <summary>Izvēlnes ieraksts bez fona un atstarpēm (ikonu / krāsu režģim)</summary>
    static ControlTemplate PlainItem()
    {
        var t = new ControlTemplate(typeof(MenuItem));
        var f = new FrameworkElementFactory(typeof(ContentPresenter));
        f.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        f.SetValue(MarginProperty, new Thickness(4));
        t.VisualTree = f;
        return t;
    }
}
