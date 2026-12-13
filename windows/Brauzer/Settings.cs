using System.IO;
using System.Text.Json;

namespace Brauzer;

/// <summary>Iestatījumi un saglabātās cilnes: %LOCALAPPDATA%\JKapps\Brauzer\settings.json</summary>
public class Settings
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JKapps", "Brauzer");
    static string FilePath => Path.Combine(Root, "settings.json");

    public string Lang { get; set; } = "";
    /// <summary>0 = sistēma, 1 = gaišā, 2 = tumšā</summary>
    public int Theme { get; set; }
    /// <summary>0 = Google, 1 = DuckDuckGo, 2 = Bing</summary>
    public int Engine { get; set; }
    public bool AdBlock { get; set; } = true;
    public bool ClosePopups { get; set; } = true;
    public bool SavePasswords { get; set; } = true;
    public bool UpdateCheck { get; set; } = true;
    public List<SavedTab> Tabs { get; set; } = new();
    public int CurrentTab { get; set; }
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 1280;
    public double Height { get; set; } = 820;
    public bool Maximized { get; set; }
    public DateTime FiltersUpdated { get; set; }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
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
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, true);
        }
        catch { }
    }

    public string SearchUrl(string q) => Engine switch
    {
        1 => "https://duckduckgo.com/?q=" + Uri.EscapeDataString(q),
        2 => "https://www.bing.com/search?q=" + Uri.EscapeDataString(q),
        _ => "https://www.google.com/search?q=" + Uri.EscapeDataString(q),
    };
}

public class SavedTab
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
}
