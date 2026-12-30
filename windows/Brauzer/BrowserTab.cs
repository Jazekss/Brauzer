using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Brauzer;

/// <summary>Ciļņu grupa ("sala"): nosaukums, krāsa, sakļauta vai nē.</summary>
public class TabGroup : INotifyPropertyChanged
{
    public static readonly string[] Colors = { "#4C8DFF", "#3FBF7F", "#F2A93B", "#E5484D", "#B36BF2", "#2EC5CE", "#F06BB0", "#8A8F98" };

    string name = "";
    public string Name { get => name; set { name = value; On(); On(nameof(Label)); } }
    public string Label => string.IsNullOrWhiteSpace(name) ? "•" : name;

    string color = Colors[0];
    public string Color { get => color; set { color = value; On(); On(nameof(Brush)); On(nameof(Tint)); On(nameof(Soft)); } }
    public Brush Brush => new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(color));
    /// <summary>Viegls grupas krāsas fons grupas rāmī</summary>
    public Brush Tint { get { var c = (System.Windows.Media.Color)ColorConverter.ConvertFromString(color); c.A = 0x14; return new SolidColorBrush(c); } }
    /// <summary>Grupas rāmja krāsa – daļēji caurspīdīga, lai rāmis neuzkrīt</summary>
    public Brush Soft { get { var c = (System.Windows.Media.Color)ColorConverter.ConvertFromString(color); c.A = 0x90; return new SolidColorBrush(c); } }

    bool collapsed;
    public bool Collapsed { get => collapsed; set { collapsed = value; On(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    void On([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>Viena cilne: WebView2 (vai iekšējā lapa, piem. iestatījumi) + tas, ko rāda ciļņu joslā.</summary>
public class BrowserTab : INotifyPropertyChanged
{
    public WebView2 Web { get; } = new() { DefaultBackgroundColor = System.Drawing.Color.Transparent };
    /// <summary>Rāmis ap lapu: sadalītajā ekrānā aktīvajai lapai tas ir izcelts.</summary>
    public Border Frame { get; } = new() { BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0) };
    public bool Incognito { get; }
    /// <summary>Slepenā režīma cilne: savs WebView2 profils "Secret", nekas netiek rakstīts parastajā vēsturē</summary>
    public bool Secret { get; init; }
    /// <summary>Atļaujas «tikai šoreiz»: "vietne veids"</summary>
    public readonly Dictionary<string, bool?> Perms = new();
    /// <summary>Pēdējais lapā ievadītais lietotājs (pieteikšanās divos soļos)</summary>
    public (string Site, string User, DateTime At) PwUser = ("", "", default);
    /// <summary>Paroles, par kurām atbildēts «Nē» – šajā cilnē vairs nejautā</summary>
    public readonly HashSet<string> PwNo = new();
    /// <summary>Līdz šim brīdim jaunu cilni no šīs lapas ver fonā (vidējais klikšķis uz saites)</summary>
    public DateTime BgClickUntil;
    /// <summary>Pieteikšanās lodziņš: šī lapa ir atsevišķā logā, nevis ciļņu joslā</summary>
    public Window? Popup;
    /// <summary>Lapu atvēra cita lapa un pati to aizpilda (window.open) – Brauzer tajā neko neraksta un nenavigē</summary>
    public bool Linked;
    /// <summary>Cilne, no kuras šī atvērta fonā</summary>
    public BrowserTab? OpenedFrom;
    /// <summary>Šī cilne atvērta video lejupielādes servisā: "servisa id|vietne" – adreses joslā rāda 👍/👎</summary>
    public string? SvcRate { get; set; }
    /// <summary>Neraksta vēsturē, parolēs u.c. (inkognito vai slepenā režīma cilne)</summary>
    public bool Private => Incognito || Secret;
    /// <summary>Adrese, kas jāatver, kad WebView2 ir gatavs</summary>
    public string PendingUrl { get; set; }

    public BrowserTab(bool incognito, string url, string title = "")
    {
        Incognito = incognito;
        PendingUrl = url;
        this.title = title;
        View.Children.Add(Web);
        Frame.Child = View;
        LastActive = DateTime.Now;
    }

    public Grid View { get; } = new();
    /// <summary>Jaunās cilnes lapas atslēga: ziņas pieņem tikai no lapas, ko ierakstījis pats Brauzer ("" – cita lapa)</summary>
    public string StartKey = "", StartSig = "";

    // ---------- Iekšējā lapa (brauzer://...) ----------
    FrameworkElement? page;
    public FrameworkElement? Page
    {
        get => page;
        set
        {
            page = value;
            Frame.Child = value ?? (UIElement)View;
            On(); On(nameof(IsInternal));
        }
    }
    public bool IsInternal => page != null;
    public string InternalUrl { get; set; } = "";

    /// <summary>Lasīšanas režīmā: oriģinālā raksta adrese</summary>
    public string ReaderUrl { get; set; } = "";

    string title = "";
    public string Title { get => string.IsNullOrWhiteSpace(title) ? L.T("Jauna cilne") : title; set { title = value; On(); } }

    ImageSource? icon;
    public ImageSource? Icon { get => icon; set { icon = value; On(); On(nameof(HasIcon)); } }
    public bool HasIcon => icon != null;
    /// <summary>Ikonas PNG baiti (grāmatzīmēm)</summary>
    public byte[]? IconPng { get; private set; }

    /// <summary>Ikona iekšējai lapai (Segoe Fluent simbols)</summary>
    string glyph = "";
    public string Glyph { get => glyph; set { glyph = value; On(); } }

    bool active;
    public bool Active { get => active; set { active = value; if (value) LastActive = DateTime.Now; On(); } }

    bool loading;
    public bool Loading { get => loading; set { loading = value; On(); } }

    bool pinned;
    public bool Pinned { get => pinned; set { pinned = value; On(); } }

    bool muted;
    public bool Muted { get => muted; set { muted = value; On(); On(nameof(ShowAudio)); On(nameof(AudioGlyph)); } }

    bool audible;
    public bool Audible { get => audible; set { audible = value; On(); On(nameof(ShowAudio)); } }
    public bool ShowAudio => audible || muted;
    /// <summary>Skaņa izslēgta, jo visai vietnei izslēgta skaņa</summary>
    public bool MutedBySite { get; set; }
    public string AudioGlyph => muted ? "" : "";

    bool sleeping;
    /// <summary>Taupības režīmā iemidzināta (WebView2 TrySuspend)</summary>
    public bool Sleeping { get => sleeping; set { sleeping = value; On(); } }
    public DateTime LastActive { get; set; }

    // ---------- Grupa ----------
    TabGroup? group;
    public TabGroup? Group
    {
        get => group;
        set
        {
            if (group != null) group.PropertyChanged -= GroupChanged;
            group = value;
            if (group != null) group.PropertyChanged += GroupChanged;
            On(); On(nameof(InGroup)); On(nameof(Hidden));
        }
    }
    void GroupChanged(object? s, PropertyChangedEventArgs e) => On(nameof(Hidden));
    public bool InGroup => group != null;

    bool groupStart;
    /// <summary>Pirmā grupas cilne – pirms tās rāda grupas nosaukumu</summary>
    public bool GroupStart { get => groupStart; set { if (groupStart == value) return; groupStart = value; On(); On(nameof(Hidden)); } }
    bool groupEnd;
    /// <summary>Pēdējā grupas cilne – grupas rāmja labā mala</summary>
    public bool GroupEnd { get => groupEnd; set { if (groupEnd == value) return; groupEnd = value; On(); } }

    double heavy;
    /// <summary>Cik smaga ir cilne (0..1) – no tā atkarīgs sārtais gradients cilnē</summary>
    public double Heavy { get => heavy; set { value = Math.Round(Math.Clamp(value, 0, 1), 2); if (heavy == value) return; heavy = value; On(); On(nameof(HasHeavy)); } }
    public bool HasHeavy => heavy > 0.05;

    /// <summary>Sakļautas grupas cilne (izņemot aktīvo) – joslā neredzama</summary>
    public bool Hidden => group?.Collapsed == true && !active;

    // ---------- Sadalītais ekrāns ----------
    BrowserTab? split;
    public BrowserTab? SplitWith { get => split; set { split = value; On(); On(nameof(InSplit)); } }
    public bool InSplit => split != null;

    public int Blocked { get; set; }
    /// <summary>Bloķētie domēni šajā lapā (adreses joslas panelim)</summary>
    public Dictionary<string, int> BlockedHosts { get; } = new();
    /// <summary>Sīkdatņu logs šajā lapā: "" | "rejected" | "accepted"</summary>
    public string Consent { get; set; } = "";
    public int PopupsClosed { get; set; }
    /// <summary>Media Deck: skaļums (1 = 100 %), zemie, vidējie, augstie (dB), kino režīms; skripts tikai, ja kaut kas mainīts</summary>
    public double DeckGain = 1, DeckBass, DeckMid, DeckTreble;
    public bool DeckDim;
    public string? DeckScriptId;
    /// <summary>Lapā atrastie mediju faili (Satura lejupielādētājs)</summary>
    public List<(string Url, string Kind, string Label)> Media { get; } = new();
    public HashSet<string> MediaChildren { get; } = new();
    public Dictionary<string, int> MediaDirs { get; } = new();

    public string Url => page != null ? InternalUrl : ReaderUrl.Length > 0 ? ReaderUrl : Web.CoreWebView2?.Source ?? PendingUrl;
    public string Host => Uri.TryCreate(Url, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https") ? u.Host : "";

    /// <summary>Ikona no keša (vietnes pēdējā zināmā), ja lapa vēl nav ielādēta vai savu nav devusi</summary>
    public void CachedIcon()
    {
        if (Incognito || page != null) return;
        var png = Store.IconFor(Host, Secret);
        if (png != null) { IconPng = png; Icon = ToImage(png); }
        else { Icon = null; IconPng = null; }
    }

    public async Task LoadFaviconAsync()
    {
        try
        {
            var cw = Web.CoreWebView2;
            if (cw == null || string.IsNullOrEmpty(cw.FaviconUri)) { CachedIcon(); return; }
            using var s = await cw.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (s == null || s.Length == 0) { CachedIcon(); return; }
            var ms = new MemoryStream();
            await s.CopyToAsync(ms);
            IconPng = ms.ToArray();
            Icon = ToImage(IconPng);
            if (!Incognito && Icon != null) Store.SaveIcon(Host, IconPng, Secret);
        }
        catch { CachedIcon(); }
    }

    public static BitmapImage? ToImage(byte[]? png)
    {
        if (png == null || png.Length == 0) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = new MemoryStream(png);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void On([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
