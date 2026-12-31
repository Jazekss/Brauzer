using System.IO;
using System.Text.Json;

namespace Brauzer;

/// <summary>Iestatījumi un saglabātās cilnes: %LOCALAPPDATA%\JKapps\Brauzer\settings.json</summary>
public class Settings
{
    /// <summary>Datu mape; BRAUZER_DATA ļauj testam izmantot atsevišķu mapi</summary>
    public static readonly string Root = Environment.GetEnvironmentVariable("BRAUZER_DATA") is { Length: > 0 } d ? d : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JKapps", "Brauzer");
    static string FilePath => Path.Combine(Root, "settings.json");

    public string Lang { get; set; } = "";
    /// <summary>0 = sistēma, 1 = gaišā, 2 = tumšā</summary>
    public int Theme { get; set; }
    /// <summary>Tēmas pakete (izkārtojums un krāsas): classic, rounded, fluent, cards, bold, minimal vai lietotāja/veikala tēmas id</summary>
    public string ThemePack { get; set; } = "classic";
    /// <summary>0 = Google, 1 = DuckDuckGo, 2 = Bing</summary>
    public int Engine { get; set; }
    public bool SavePasswords { get; set; } = true;
    /// <summary>Vietņu atļaujas: vietne → veids (geo, cam, mic…) → atļauts / bloķēts</summary>
    public Dictionary<string, Dictionary<string, bool>> SitePerms { get; set; } = new();
    /// <summary>Paplašinājumi: iebūvētie (adblock, cookies, popups, passwords, media) un lietotāja pievienotie</summary>
    public Dictionary<string, ExtPref> Exts { get; set; } = new();
    public bool SetupDone { get; set; }
    public bool RestoreTabs { get; set; } = true;

    // Izskats un cilnes
    /// <summary>Vecais iestatījums (pirms TabRows) – tikai nolasīšanai no vecāka settings.json</summary>
    public bool TwoRows { get; set; }
    /// <summary>Ciļņu rindu skaits: 1 = viena rinda, 2–4 = vairākas (jauna rinda parādās, kad cilnes saspiestas līdz 65 %)</summary>
    public int TabRows { get; set; }
    /// <summary>Uzbraucot ar peli uz cilnes, rāda arī tās CPU un RAM</summary>
    public bool TabStats { get; set; } = true;
    public bool ShowPerf { get; set; }
    /// <summary>Piespraustie paplašinājumi (ikonas blakus paplašinājumu pogai)</summary>
    public List<string> PinnedExts { get; set; } = new();
    /// <summary>Jaunās cilnes lapa (izslēgta – tukša cilne)</summary>
    public bool StartOn { get; set; } = true;
    /// <summary>Vietnes, ko lietotājs noņēmis no biežāk lietotajām</summary>
    public List<string> StartHidden { get; set; } = new();
    /// <summary>Jaunās cilnes piespraustās saites</summary>
    public List<QuickLink> QuickLinks { get; set; } = new();
    public bool QuickLinksOn { get; set; } = true;
    /// <summary>Imports no citiem pārlūkiem (sinhronizēšanai)</summary>
    public List<BrowserImport> Imports { get; set; } = new();
    public bool ImportAutoSync { get; set; }

    // Krāsas (brauzer://debug): 0 = standarta, citas – gatavas shēmas; CustomColors pārraksta atsevišķas krāsas
    public int ColorPreset { get; set; }
    public Dictionary<string, string> CustomColors { get; set; } = new();
    /// <summary>Krāsaina līnija loga augšmalā (0 = nav), pikseļos</summary>
    public double AccentLine { get; set; }

    // Testēšana (brauzer://debug): datora parametru aizstāšana (0 = īstie)
    public double HwRamGb { get; set; }
    public int HwCores { get; set; }
    /// <summary>0 = īstā, 1 = vāja video karte (taupīgāka grafika), 2 = bez video kartes paātrinājuma (pēc restarta)</summary>
    public int HwGpu { get; set; }
    public bool DebugHeavyAll { get; set; }
    public bool BookmarksBar { get; set; } = true;
    public bool BookmarksIconsOnly { get; set; }
    /// <summary>Grāmatzīmju joslas lapu ikonas pelēkas (mierīgāks izskats)</summary>
    public bool BookmarksMono { get; set; }
    /// <summary>Grāmatzīmes kreisais klikšķis atver jaunā cilnē (nevis aktīvajā)</summary>
    public bool BookmarksNewTab { get; set; }
    /// <summary>Vidējais klikšķis (Ctrl + klikšķis) uz saites atver cilni fonā</summary>
    public bool MiddleBackground { get; set; } = true;
    public List<string> MutedSites { get; set; } = new();
    /// <summary>Vietnes, kurās sīkdatņu un uznirstošos logus NEaizver automātiski (piem., lai apstiprinātu Google)</summary>
    public List<string> ConsentAllow { get; set; } = new();
    /// <summary>Ja sīkdatņu logā nav ko noraidīt – piekrist, lai logs pazūd (kā Brave)</summary>
    public bool ConsentAccept { get; set; } = true;
    public bool ConsentAllowed(string host) => ConsentAllow.Any(h => host == h || host.EndsWith("." + h));
    /// <summary>Vietnes, kurās reklāmu bloķētājs izslēgts</summary>
    public List<string> AdAllow { get; set; } = new();
    /// <summary>Tulkotāja mērķa valoda ("" – pārlūka valoda)</summary>
    public string TranslateTo { get; set; } = "";
    public bool AdAllowed(string host) => AdAllow.Any(h => host == h || host.EndsWith("." + h));

    // Taupīšana un veiktspēja
    /// <summary>0 = izslēgts, 1 = līdzsvarots (iemidzina fona cilnes pēc SleepMinutes), 2 = maksimālais (arī mazāk atmiņas)</summary>
    public int Saver { get; set; } = 1;
    /// <summary>Atpakaļ/uz priekšu kešatmiņa (bfcache): atstātā lapa paliek atmiņā, lai "Atpakaļ" būtu acumirklīgs</summary>
    public bool BackCache { get; set; } = true;
    /// <summary>Video atskaņotājiem (hls.js) lielāks buferis uz priekšu – mazāk raustīšanās lēnā internetā</summary>
    public bool VideoBuffer { get; set; } = true;
    /// <summary>Izsekošanas parametri (utm_, fbclid…) tiek izņemti no saitēm pirms atvēršanas</summary>
    public bool CleanLinks { get; set; } = true;
    /// <summary>Pēdējā TV, uz kuru straumēts (Cast ierīces id)</summary>
    public string CastDevice { get; set; } = "";
    public bool CastFwShown { get; set; }
    /// <summary>Lapu tumšais režīms: 0 – kā Windows, 1 – vietnes tumšais dizains, 2 – arī gaišās lapas tumšas</summary>
    public int PageDark { get; set; }
    /// <summary>Vietnes, kurās piespiedu tumšais režīms izslēgts</summary>
    public List<string> DarkOff { get; set; } = new();
    /// <summary>Sinhronizēt vēsturi (pēdējās 30 dienas) ar citām ierīcēm</summary>
    public bool SyncHistory { get; set; } = true;
    /// <summary>YouTube tikai H.264 (videokarte atšifrē) – vājākiem datoriem (≤4 kodoli) ieslēgts pēc noklusējuma</summary>
    public bool YtH264 { get; set; } = Environment.ProcessorCount <= 4;
    /// <summary>Paslēptie elementi: vietne → CSS selektori (elementu bloķētājs)</summary>
    public Dictionary<string, List<string>> HideRules { get; set; } = new();
    public int SleepMinutes { get; set; } = 30;
    public bool HeavyWarn { get; set; } = true;

    // Lejupielādes
    public string DownloadDir { get; set; } = "";
    public bool AskWhereToSave { get; set; }
    /// <summary>Savienojumi vienai lejupielādei (1 – parastā, bez dalīšanas)</summary>
    public int DlConnections { get; set; } = 4;
    /// <summary>Video lejupielādes serviss (VideoGrab.Services id vai paša adrese ar {url}/{id})</summary>
    public string VideoService { get; set; } = "cobalt";
    /// <summary>Paša pievienotie video servisi (adreses ar {url}/{id})</summary>
    public List<string> VideoCustom { get; set; } = new();
    /// <summary>Nestrādājoši servisi: "id|vietne" (vietne "*" – noņemts pavisam). cobalt.tools YouTube video vairs neapstrādā.</summary>
    public List<string> VideoBad { get; set; } = new() { "cobalt|youtube.com" };

    public ExtPref Ext(string id) => Exts.TryGetValue(id, out var e) ? e : Exts[id] = new ExtPref();
    /// <summary>Vai paplašinājums ieslēgts režīmā (katram režīmam savs slēdzis; paroles inkognito režīmā tikai aizpilda, nesaglabā)</summary>
    public bool ExtOn(string id, bool incognito) { var e = Ext(id); return incognito ? e.Incognito : e.Normal; }

    public string Downloads => Directory.Exists(DownloadDir) ? DownloadDir : KnownDownloads();
    static string KnownDownloads()
    {
        try { if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0) return p; } catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SHGetKnownFolderPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out string path);
    public bool UpdateCheck { get; set; } = true;
    /// <summary>Versija, par kuru jau parādīts atjauninājuma logs (nerādīt atkārtoti)</summary>
    public string UpdateSeen { get; set; } = "";
    /// <summary>Katram logam sava ikona uzdevumjoslā (nevis visi zem vienas)</summary>
    public bool TaskbarSeparate { get; set; }
    /// <summary>Lietotājs noņēma iebūvēto URLguard – vairs neuzstādīt</summary>
    public bool UrlguardRemoved { get; set; }
    /// <summary>Paplašinājumu ikonas krāsainās (kā autors tās zīmējis); noklusējumā vienkāršas – tāpat kā pārējās rīkjoslas ikonas</summary>
    public bool ExtIconsColor { get; set; }
    public List<SavedTab> Tabs { get; set; } = new();
    public List<SavedGroup> Groups { get; set; } = new();
    public int CurrentTab { get; set; }
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 1280;
    public double Height { get; set; } = 820;
    public bool Maximized { get; set; }
    public DateTime FiltersUpdated { get; set; }

    // NaN (loga pozīcija vēl nav zināma) standarta JSON nav atļauts
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new();
                if (s.TabRows == 0) s.TabRows = s.TwoRows ? 2 : 1;
                var m0 = s.Migrated;
                s.Migrate();
                if (s.Migrated != m0) s.Save();
                return s;
            }
        }
        catch { }
        var n = new Settings { TabRows = 1 };
        n.Migrate();
        return n;
    }

    /// <summary>Vienreizējas noklusējumu maiņas esošajiem iestatījumiem</summary>
    public int Migrated { get; set; }
    void Migrate()
    {
        if (Migrated < 1)
        {
            // Sīkdatņu logu noraidītājs daudzās vietnēs traucē (piem., Google) – pēc noklusējuma izslēgts;
            // ja to ieslēdz, Google un YouTube sīkdatņu logi tik un tā tiek rādīti (izņēmumus var noņemt iestatījumos).
            var c = Ext("cookies"); c.Normal = false; c.Incognito = false;
            Migrated = 1;
        }
        if (Migrated < 2)
        {
            // Google/YouTube izņēmumi bija vajadzīgi tikai kļūdas dēļ (Google teksts "atbilstoši vecumam" izskatījās pēc vecuma pārbaudes) – izlabots
            ConsentAllow.RemoveAll(h => h is "google.com" or "google.lv" or "youtube.com");
            Migrated = 2;
        }
        if (Migrated < 3)
        {
            // Pēc labojumiem noraidītājs atkal ieslēgts visiem (normāli un inkognito)
            var c3 = Ext("cookies"); c3.Normal = true; c3.Incognito = true;
            Migrated = 3;
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Root);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { App.Log(ex); }
    }

    /// <summary>Iebūvētie meklētāji (secība nemainās – Engine ir indekss; pēc tiem nāk lietotāja pievienotie)</summary>
    public static readonly SearchEngine[] BuiltinEngines =
    {
        new() { Name = "Google", Url = "https://www.google.com/search?q=%s", Keyword = "g" },
        new() { Name = "DuckDuckGo", Url = "https://duckduckgo.com/?q=%s", Keyword = "d" },
        new() { Name = "Bing", Url = "https://www.bing.com/search?q=%s", Keyword = "b" },
        new() { Name = "Brave Search", Url = "https://search.brave.com/search?q=%s", Keyword = "br" },
        new() { Name = "Ecosia", Url = "https://www.ecosia.org/search?q=%s", Keyword = "e" },
        new() { Name = "Startpage", Url = "https://www.startpage.com/do/search?q=%s", Keyword = "sp" },
        new() { Name = "Wikipedia", Url = "https://lv.wikipedia.org/w/index.php?search=%s", Keyword = "w" },
        new() { Name = "YouTube", Url = "https://www.youtube.com/results?search_query=%s", Keyword = "yt" },
    };
    public List<SearchEngine> CustomEngines { get; set; } = new();
    [System.Text.Json.Serialization.JsonIgnore] public int BuiltinEnginesCount => BuiltinEngines.Length;
    [System.Text.Json.Serialization.JsonIgnore] public IEnumerable<SearchEngine> AllEngines => BuiltinEngines.Concat(CustomEngines);
    [System.Text.Json.Serialization.JsonIgnore] public SearchEngine CurrentEngine => AllEngines.ElementAtOrDefault(Engine) ?? BuiltinEngines[0];

    public string SearchUrl(string q) => CurrentEngine.Make(q);

    /// <summary>"w kaķis" → meklē ar meklētāju, kura saīsne ir "w"; citādi null</summary>
    public string? KeywordSearch(string input)
    {
        var i = input.IndexOf(' ');
        if (i <= 0 || i == input.Length - 1) return null;
        var k = input[..i];
        var e = CustomEngines.Concat(BuiltinEngines).FirstOrDefault(x => x.Keyword.Length > 0 && x.Keyword.Equals(k, StringComparison.OrdinalIgnoreCase));
        return e?.Make(input[(i + 1)..].Trim());
    }
}

public class ExtPref
{
    /// <summary>Ieslēgts parastajā režīmā</summary>
    public bool Normal { get; set; } = true;
    /// <summary>Ieslēgts arī inkognito režīmā</summary>
    public bool Incognito { get; set; } = true;
    /// <summary>Lietotāja paplašinājumam: mape ar manifest.json (Chrome paplašinājums)</summary>
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>WebView2 piešķirtais paplašinājuma ID</summary>
    public string WvId { get; set; } = "";
}

public class QuickLink
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Kārta sarakstā (sinhronizācijai ar telefonu)</summary>
    public int Pos { get; set; }
}

public class SavedTab
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public bool Pinned { get; set; }
    public int Group { get; set; } = -1;
}

public class SavedGroup
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "";
    public bool Collapsed { get; set; }
}

public class BrowserImport
{
    /// <summary>Pārlūka nosaukums (Opera GX, Chrome...)</summary>
    public string Browser { get; set; } = "";
    /// <summary>Profila mape</summary>
    public string Profile { get; set; } = "";
    /// <summary>Grāmatzīmju mape Brauzer (tajā ieimportē; sinhronizējot to pārbūvē)</summary>
    public long Folder { get; set; }
    public bool History { get; set; }
    public bool Bookmarks { get; set; } = true;
    /// <summary>"folder" – atsevišķā mapē; "bar" – kā oriģinālajā pārlūkā (josla + mapes)</summary>
    public string Mode { get; set; } = "folder";
    public DateTime Last { get; set; }
}

public class SearchEngine
{
    public string Name { get; set; } = "";
    /// <summary>Adrese ar %s vaicājuma vietā</summary>
    public string Url { get; set; } = "";
    public string Keyword { get; set; } = "";
    public string Make(string q) => Url.Contains("%s") ? Url.Replace("%s", Uri.EscapeDataString(q)) : Url + Uri.EscapeDataString(q);
}
