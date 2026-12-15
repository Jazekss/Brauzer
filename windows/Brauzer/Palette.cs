using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Brauzer;

/// <summary>Tēma: gaišā / tumšā, gatavās krāsu shēmas un lietotāja krāsas (brauzer://debug).</summary>
public static class Theme
{
    public static bool IsDark { get; private set; } = true;

    /// <summary>Krāsas, ko var mainīt (nosaukums iestatījumos → paskaidrojums)</summary>
    public static readonly string[] Keys = { "Bg", "Bar", "TabActive", "Toolbar", "Hover", "Field", "Text", "Dim", "Divider", "Accent", "Popup", "Selected", "Incognito", "Danger", "Icon" };

    public static bool SystemDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return true; }
    }

    static readonly Dictionary<string, string> Dark = new()
    {
        ["Bg"] = "#1C1C20", ["Bar"] = "#232328", ["TabActive"] = "#303037", ["Hover"] = "#2E2E35", ["Field"] = "#2B2B31", ["Text"] = "#E8E8EE",
        ["Dim"] = "#9A9AA6", ["Divider"] = "#36363E", ["Accent"] = "#1A8CFF", ["Popup"] = "#26262C", ["Selected"] = "#331A8CFF", ["ScrollThumb"] = "#50FFFFFF",
        ["Incognito"] = "#8E6BD8", ["Danger"] = "#E5484D", ["Icon"] = "#C9C9D2", ["AccentFg"] = "#FFFFFF",
    };
    static readonly Dictionary<string, string> Light = new()
    {
        ["Bg"] = "#F3F3F6", ["Bar"] = "#E6E6EC", ["TabActive"] = "#FFFFFF", ["Hover"] = "#D8D8E0", ["Field"] = "#FFFFFF", ["Text"] = "#1D1D22",
        ["Dim"] = "#61616E", ["Divider"] = "#D2D2DA", ["Accent"] = "#0C64F0", ["Popup"] = "#F7F7FA", ["Selected"] = "#260C64F0", ["ScrollThumb"] = "#40000000",
        ["Incognito"] = "#7C4DD6", ["Danger"] = "#D93036", ["Icon"] = "#55555F", ["AccentFg"] = "#FFFFFF",
    };

    /// <summary>Brauzer pamata krāsas (tēmu paketes tās papildina / pārraksta)</summary>
    public static Dictionary<string, string> BaseColors(bool dark) => new(dark ? Dark : Light);

    /// <summary>Gatavās krāsu shēmas (tumšas; izvēloties shēmu, tā aizstāj tēmas krāsas)</summary>
    public static readonly (string Name, Dictionary<string, string> Colors)[] Presets =
    {
        ("Standarta", new()),
        ("Neons", new() { ["Bg"] = "#0E0B14", ["Bar"] = "#15101E", ["TabActive"] = "#241A33", ["Hover"] = "#2A1F3B", ["Field"] = "#1E1629", ["Text"] = "#F2ECFA",
            ["Dim"] = "#A091B8", ["Divider"] = "#3A2C50", ["Accent"] = "#FA1E4E", ["Popup"] = "#1A1324", ["Selected"] = "#40FA1E4E", ["Incognito"] = "#B36BF2" }),
        ("Okeāns", new() { ["Bg"] = "#0D1620", ["Bar"] = "#122030", ["TabActive"] = "#1A2E44", ["Hover"] = "#1E3550", ["Field"] = "#162839", ["Text"] = "#E6F1FA",
            ["Dim"] = "#8FA6BC", ["Divider"] = "#26405A", ["Accent"] = "#2EC5CE", ["Popup"] = "#132436", ["Selected"] = "#402EC5CE" }),
        ("Mežs", new() { ["Bg"] = "#10160F", ["Bar"] = "#172015", ["TabActive"] = "#22301F", ["Hover"] = "#283826", ["Field"] = "#1D2A1A", ["Text"] = "#EAF3E6",
            ["Dim"] = "#98AE90", ["Divider"] = "#2F432A", ["Accent"] = "#3FBF7F", ["Popup"] = "#182316", ["Selected"] = "#403FBF7F" }),
        ("Saulriets", new() { ["Bg"] = "#1A1110", ["Bar"] = "#241716", ["TabActive"] = "#35211E", ["Hover"] = "#3C2622", ["Field"] = "#2C1C1A", ["Text"] = "#FAEDE8",
            ["Dim"] = "#BC9C93", ["Divider"] = "#4A2F2A", ["Accent"] = "#F2A93B", ["Popup"] = "#221614", ["Selected"] = "#40F2A93B" }),
    };

    /// <summary>Pašreizējās krāsas (pēc tēmas, shēmas un lietotāja izmaiņām)</summary>
    public static Dictionary<string, Color> Current { get; } = new();

    public static void Apply(int mode)
    {
        IsDark = mode switch { 1 => false, 2 => true, _ => SystemDark() };
        var s = App.S;
        // Tēmas pakete (izkārtojums + krāsas gaišajai/tumšajai), virsū – shēma un lietotāja krāsas (brauzer://debug)
        var pack = ThemePacks.Current;
        var map = new Dictionary<string, string>(IsDark ? Dark : Light);
        foreach (var (k, v) in pack.Colors(IsDark)) map[k] = v;
        if (!pack.Colors(IsDark).ContainsKey("Toolbar")) map["Toolbar"] = map["TabActive"];
        if (s.ColorPreset > 0 && s.ColorPreset < Presets.Length)
        {
            if (!IsDark) map = new Dictionary<string, string>(Dark); // shēmas ir tumšas
            foreach (var (k, v) in Presets[s.ColorPreset].Colors) map[k] = v;
            if (!Presets[s.ColorPreset].Colors.ContainsKey("Toolbar")) map["Toolbar"] = map["TabActive"];
            IsDark = true;
        }
        ThemePacks.ApplyMetrics(pack.Metrics);
        foreach (var (k, v) in s.CustomColors) map[k] = v;
        var r = Application.Current.Resources;
        foreach (var (k, v) in map)
        {
            if (!TryParse(v, out var c)) continue;
            Current[k] = c;
            r[k] = new SolidColorBrush(c);
        }
        var inc = Current.GetValueOrDefault("Incognito", Color.FromRgb(0x8E, 0x6B, 0xD8));
        r["IncognitoTint"] = new SolidColorBrush(Color.FromArgb(0x2E, inc.R, inc.G, inc.B));
        r["IncognitoTintActive"] = new SolidColorBrush(Color.FromArgb(0x55, inc.R, inc.G, inc.B));
        foreach (var w in App.Windows) w.ApplyWindowPalette(animate: false);
    }

    public static bool TryParse(string s, out Color c)
    {
        try { c = (Color)ColorConverter.ConvertFromString(s.Trim()); return true; }
        catch { c = default; return false; }
    }

    public static string Hex(Color c) => c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
}

/// <summary>Loga krāsas slepenajam režīmam un inkognito logam (pārraksta tēmu tikai šim logam).</summary>
public static class Palettes
{
    public static Dictionary<string, string> Secret(bool dark) => dark
        ? new() { ["Bg"] = "#17111F", ["Bar"] = "#211830", ["TabActive"] = "#33264A", ["Hover"] = "#3A2B4F", ["Field"] = "#2C2140", ["Text"] = "#EDE6F7",
                  ["Dim"] = "#A898BF", ["Divider"] = "#45365C", ["Accent"] = "#B794F6", ["Popup"] = "#241A33", ["Selected"] = "#40B794F6", ["Icon"] = "#D6CCE6" }
        : new() { ["Bg"] = "#FBF8FF", ["Bar"] = "#EDE3F8", ["TabActive"] = "#FFFFFF", ["Hover"] = "#E2D4F3", ["Field"] = "#FFFFFF", ["Text"] = "#2A1B3D",
                  ["Dim"] = "#7A6890", ["Divider"] = "#D9CBEA", ["Accent"] = "#7C3AED", ["Popup"] = "#F7F2FD", ["Selected"] = "#307C3AED", ["Icon"] = "#5A4A70" };

    /// <summary>Inkognito logs: ļoti tumšs, pelēcīgi violets – uzreiz redzams, ka tas nav parastais logs</summary>
    public static Dictionary<string, string> IncognitoWindow() => new()
    {
        ["Bg"] = "#121016", ["Bar"] = "#0E0C12", ["TabActive"] = "#26212E", ["Hover"] = "#221D2A", ["Field"] = "#1C1823", ["Text"] = "#ECE8F2",
        ["Dim"] = "#9C94A8", ["Divider"] = "#332C3D", ["Accent"] = "#A78BFA", ["Popup"] = "#1A1620", ["Selected"] = "#40A78BFA", ["Icon"] = "#CFC8DA",
    };
}

/// <summary>Datora parametri – īstie vai aizstātie testēšanai (brauzer://debug).</summary>
public static class Hw
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MemStatus { public uint Len, Load; public ulong Total, Avail, TotalPage, AvailPage, TotalVirt, AvailVirt, ExtVirt; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus m);

    public static ulong RealRam
    {
        get
        {
            var m = new MemStatus { Len = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemStatus>() };
            return GlobalMemoryStatusEx(ref m) ? m.Total : 8UL << 30;
        }
    }
    public static int RealCores => Environment.ProcessorCount;

    public static double RamBytes => App.S.HwRamGb > 0 ? App.S.HwRamGb * (1L << 30) : RealRam;
    public static int Cores => App.S.HwCores > 0 ? App.S.HwCores : RealCores;
    /// <summary>Ja aizstāts ar mazāk kodolu – CPU noslodze "izskatās" lielāka</summary>
    public static double CpuScale => (double)RealCores / Cores;
    public static bool Overridden => App.S.HwRamGb > 0 || App.S.HwCores > 0 || App.S.HwGpu > 0;
}
