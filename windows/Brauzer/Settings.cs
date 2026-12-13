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
    /// <summary>0 = Google, 1 = DuckDuckGo, 2 = Bing</summary>
    public int Engine { get; set; }
    public bool SavePasswords { get; set; } = true;
    /// <summary>Paplašinājumi: iebūvētie (adblock, cookies, popups, passwords, media) un lietotāja pievienotie</summary>
    public Dictionary<string, ExtPref> Exts { get; set; } = new();
    public bool SetupDone { get; set; }
    public bool RestoreTabs { get; set; } = true;

    // Izskats un cilnes
    public bool TwoRows { get; set; }
    public bool ShowPerf { get; set; }
    public bool BookmarksBar { get; set; } = true;
    public bool BookmarksIconsOnly { get; set; }
    public List<string> MutedSites { get; set; } = new();

    // Taupīšana un veiktspēja
    /// <summary>0 = izslēgts, 1 = līdzsvarots (iemidzina fona cilnes pēc SleepMinutes), 2 = maksimālais (arī mazāk atmiņas)</summary>
    public int Saver { get; set; } = 1;
    public int SleepMinutes { get; set; } = 30;
    public bool HeavyWarn { get; set; } = true;

    // Lejupielādes
    public string DownloadDir { get; set; } = "";
    public bool AskWhereToSave { get; set; }

    public ExtPref Ext(string id) => Exts.TryGetValue(id, out var e) ? e : Exts[id] = new ExtPref();
    /// <summary>Vai paplašinājums ieslēgts režīmā (katram režīmam savs slēdzis; paroles inkognito režīmā nedarbojas nekad)</summary>
    public bool ExtOn(string id, bool incognito) { var e = Ext(id); return incognito ? e.Incognito && id != "passwords" : e.Normal; }

    public string Downloads => Directory.Exists(DownloadDir) ? DownloadDir : KnownDownloads();
    static string KnownDownloads()
    {
        try { if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0) return p; } catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SHGetKnownFolderPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out string path);
    public bool UpdateCheck { get; set; } = true;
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
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new();
        }
        catch { }
        return new();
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

    public string SearchUrl(string q) => Engine switch
    {
        1 => "https://duckduckgo.com/?q=" + Uri.EscapeDataString(q),
        2 => "https://www.bing.com/search?q=" + Uri.EscapeDataString(q),
        _ => "https://www.google.com/search?q=" + Uri.EscapeDataString(q),
    };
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
