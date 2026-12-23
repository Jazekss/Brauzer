using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Izkārtojuma izmēri: ciļņu forma, rīkjoslas blīvums, adreses joslas stils.</summary>
public sealed class ThemeMetrics
{
    public string TabShape = "tab";      // tab | card | pill | cut (aktīvā cilne iegriezta loga augšmalā, TabNotch.cs)
    /// <summary>Visi stūri noapaļoti, cilne atdalīta no rīkjoslas</summary>
    public bool Round => TabShape != "tab";
    public double TabRadius = 7, TabHeight = 30, TabGap = 1, TabLift = 0, TabTop = 5;
    public string ActiveLine = "none";   // none | top | bottom
    public double ToolbarPad = 5, AddressHeight = 30, AddressRadius = 15, AddressBorder = 0;
    public double ButtonWidth = 34, ButtonHeight = 32, ButtonRadius = 6;
}

/// <summary>Tēmas pakete – viens JSON fails (Themes/Packs/*.json vai datu mapes themes\*.json; vēlāk arī no veikala).</summary>
public sealed class ThemePack
{
    public string Id = "classic";
    public int Order = 100;
    public Dictionary<string, string> Name = new(), Desc = new();
    public ThemeMetrics Metrics = new();
    public Dictionary<string, string> Light = new(), Dark = new();
    public bool BuiltIn;

    public string Title => Pick(Name);
    public string Description => Pick(Desc);
    public Dictionary<string, string> Colors(bool dark) => dark ? Dark : Light;

    /// <summary>Iebūvētajām – latviešu teksts caur L.T; veikala tēmām – teksts pašreizējā valodā (vai angliski / latviski)</summary>
    static string Pick(Dictionary<string, string> d)
    {
        if (d.TryGetValue(L.Code, out var s) && L.Code != "lv") return s;
        if (d.TryGetValue("lv", out var lv)) return L.T(lv);
        return d.GetValueOrDefault("en") ?? d.Values.FirstOrDefault() ?? "";
    }
}

public static class ThemePacks
{
    public const string DefaultId = "classic";
    public static string UserDir => Path.Combine(Settings.Root, "themes");
    static List<ThemePack>? all;

    public static IReadOnlyList<ThemePack> All => all ??= Load();
    public static void Reload() => all = null;

    public static ThemePack Current => Find(App.S.ThemePack) ?? Find(DefaultId) ?? new ThemePack { BuiltIn = true, Name = { ["lv"] = "Klasisks" } };
    public static ThemePack? Find(string? id) => All.FirstOrDefault(p => p.Id == id);

    static List<ThemePack> Load()
    {
        var map = new Dictionary<string, ThemePack>();
        void From(string dir, bool builtIn)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir, "*.json"))
                    if (Parse(File.ReadAllText(f), builtIn) is { } p) map[p.Id] = p; // lietotāja tēma ar to pašu id aizstāj iebūvēto
            }
            catch { }
        }
        From(Path.Combine(AppContext.BaseDirectory, "themes"), true);
        From(UserDir, false);
        if (!map.ContainsKey(DefaultId)) map[DefaultId] = new ThemePack { BuiltIn = true, Order = 0, Name = { ["lv"] = "Klasisks" } };
        return map.Values.OrderBy(p => p.Order).ThenBy(p => p.Title).ToList();
    }

    /// <summary>Nolasa tēmas JSON; nederīgu (bez id vai cita formāta) atmet</summary>
    public static ThemePack? Parse(string json, bool builtIn)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var r = doc.RootElement;
            if (r.TryGetProperty("format", out var fm) && fm.TryGetInt32(out var f) && f > 1) return null;
            var id = r.TryGetProperty("id", out var idE) ? idE.GetString() ?? "" : "";
            if (id.Length == 0 || id.Length > 40 || !id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')) return null;
            var p = new ThemePack { Id = id, BuiltIn = builtIn };
            if (r.TryGetProperty("order", out var o) && o.TryGetInt32(out var oi)) p.Order = oi;
            p.Name = Texts(r, "name"); p.Desc = Texts(r, "desc");
            if (p.Name.Count == 0) p.Name["en"] = id;
            p.Light = ColorMap(r, "light"); p.Dark = ColorMap(r, "dark");
            if (r.TryGetProperty("metrics", out var m) && m.ValueKind == JsonValueKind.Object)
            {
                var x = p.Metrics;
                double D(string k, double def, double min, double max) => m.TryGetProperty(k, out var v) && v.TryGetDouble(out var d) ? Math.Clamp(d, min, max) : def;
                string S(string k, string def, params string[] ok) => m.TryGetProperty(k, out var v) && v.GetString() is { } s && ok.Contains(s) ? s : def;
                x.TabShape = S("tabShape", x.TabShape, "tab", "card", "pill", "cut");
                x.TabRadius = D("tabRadius", x.TabRadius, 0, 20);
                x.TabHeight = D("tabHeight", x.TabHeight, 24, 40);
                x.TabGap = D("tabGap", x.TabGap, 0, 10);
                x.TabLift = D("tabLift", x.TabLift, 0, 8);
                x.TabTop = D("tabTop", x.TabTop, 0, 10);
                x.ActiveLine = S("activeLine", x.ActiveLine, "none", "top", "bottom");
                x.ToolbarPad = D("toolbarPad", x.ToolbarPad, 2, 10);
                x.AddressHeight = D("addressHeight", x.AddressHeight, 26, 40);
                x.AddressRadius = D("addressRadius", x.AddressRadius, 0, 20);
                x.AddressBorder = D("addressBorder", x.AddressBorder, 0, 2);
                x.ButtonWidth = D("buttonWidth", x.ButtonWidth, 26, 40);
                x.ButtonHeight = D("buttonHeight", x.ButtonHeight, 26, 40);
                x.ButtonRadius = D("buttonRadius", x.ButtonRadius, 0, 20);
            }
            return p;
        }
        catch { return null; }
    }

    // ---------- Lietotāja tēmas ----------

    static string FileOf(ThemePack p) => Path.Combine(UserDir, p.Id + ".json");

    public static string FreeId(string id)
    {
        var b = id.Length > 34 ? id[..34] : id;
        for (var i = 2; ; i++) if (Find($"{b}-{i}") == null) return $"{b}-{i}";
    }

    /// <summary>Jauna lietotāja tēma ar esošās izmēriem un krāsām</summary>
    public static ThemePack NewUser(ThemePack from)
    {
        var id = Find("my-theme") == null ? "my-theme" : FreeId("my-theme");
        var p = Parse(ToJson(from), false) ?? new ThemePack();
        p.Id = id; p.Order = 90;
        p.Desc.Clear(); p.Name.Clear();
        p.Name["lv"] = "Mana tēma"; p.Name["en"] = "My theme"; p.Name[L.Code] = L.T("Mana tēma") + (id == "my-theme" ? "" : " " + id[(id.LastIndexOf('-') + 1)..]);
        return p;
    }

    /// <summary>Pieliek (vai aizstāj) tēmu sarakstā; failu raksta Save</summary>
    public static void Put(ThemePack p)
    {
        var l = All.Where(x => x.Id != p.Id).Append(p).OrderBy(x => x.Order).ThenBy(x => x.Title).ToList();
        all = l;
    }

    public static void Save(ThemePack p)
    {
        if (p.BuiltIn) return;
        try
        {
            Directory.CreateDirectory(UserDir);
            var tmp = FileOf(p) + ".tmp";
            File.WriteAllText(tmp, ToJson(p));
            File.Move(tmp, FileOf(p), true);
        }
        catch { }
    }

    public static void Delete(ThemePack p)
    {
        if (p.BuiltIn) return;
        try
        {
            // fails var būt ielikts ar citu nosaukumu – meklē pēc id
            foreach (var f in Directory.GetFiles(UserDir, "*.json"))
                if (Parse(File.ReadAllText(f), false)?.Id == p.Id) File.Delete(f);
        }
        catch { }
        Reload();
    }

    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string ToJson(ThemePack p)
    {
        var m = p.Metrics;
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["format"] = 1, ["id"] = p.Id, ["order"] = p.Order, ["name"] = p.Name, ["desc"] = p.Desc,
            ["metrics"] = new Dictionary<string, object>
            {
                ["tabShape"] = m.TabShape, ["tabRadius"] = m.TabRadius, ["tabHeight"] = m.TabHeight, ["tabGap"] = m.TabGap, ["tabLift"] = m.TabLift, ["tabTop"] = m.TabTop,
                ["activeLine"] = m.ActiveLine, ["toolbarPad"] = m.ToolbarPad, ["addressHeight"] = m.AddressHeight, ["addressRadius"] = m.AddressRadius, ["addressBorder"] = m.AddressBorder,
                ["buttonWidth"] = m.ButtonWidth, ["buttonHeight"] = m.ButtonHeight, ["buttonRadius"] = m.ButtonRadius,
            },
            ["light"] = p.Light, ["dark"] = p.Dark,
        }, Pretty);
    }

    /// <summary>Sagatave ar visiem laukiem un visām krāsām – ko mainīt teksta redaktorā</summary>
    public static ThemePack Template()
    {
        var p = new ThemePack { Id = "my-template", Order = 95, Light = Theme.BaseColors(false), Dark = Theme.BaseColors(true) };
        p.Light["Toolbar"] = p.Light["TabActive"]; p.Dark["Toolbar"] = p.Dark["TabActive"];
        p.Name["lv"] = "Mana tēma"; p.Name["en"] = "My theme"; p.Desc["lv"] = "Apraksts"; p.Desc["en"] = "Description";
        return p;
    }

    static Dictionary<string, string> Texts(JsonElement r, string key)
    {
        var d = new Dictionary<string, string>();
        if (!r.TryGetProperty(key, out var e)) return d;
        if (e.ValueKind == JsonValueKind.String) d["lv"] = e.GetString() ?? "";
        else if (e.ValueKind == JsonValueKind.Object)
            foreach (var p in e.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.String) d[p.Name] = p.Value.GetString() ?? "";
        return d;
    }

    static Dictionary<string, string> ColorMap(JsonElement r, string key)
    {
        var d = new Dictionary<string, string>();
        if (r.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.Object)
            foreach (var p in e.EnumerateObject())
                if (p.Value.GetString() is { } s && Theme.TryParse(s, out _)) d[p.Name] = s;
        return d;
    }

    /// <summary>Izmēri → lietotnes resursi (MainWindow.xaml tos lieto ar DynamicResource)</summary>
    public static void ApplyMetrics(ThemeMetrics m)
    {
        var r = Application.Current.Resources;
        var rad = m.TabShape == "pill" ? Math.Min(m.TabRadius, m.TabHeight / 2) : m.TabRadius;
        var top = m.TabShape == "tab";
        r["TabCutVis"] = m.TabShape == "cut" ? Visibility.Visible : Visibility.Collapsed;
        r["TabCutOp"] = Theme.IsDark ? 1.0 : 0.45; // gaišajā tēmā ēna maigāka
        r["TabH"] = m.TabHeight;
        r["TabCorner"] = top ? new CornerRadius(rad, rad, 0, 0) : new CornerRadius(rad);
        r["TabCloseCorner"] = top ? new CornerRadius(0, rad, 0, 0) : new CornerRadius(0, rad, rad, 0);
        var cut = m.TabShape == "cut"; // aktīvā cilne kantaina, līnija visā platumā
        r["TabActiveCorner"] = cut ? new CornerRadius(0) : r["TabCorner"];
        r["TabActiveCloseCorner"] = cut ? new CornerRadius(0) : r["TabCloseCorner"];
        r["TabLineCorner"] = new CornerRadius(cut ? 0 : 1);
        r["TabMargin"] = new Thickness(0, 0, m.TabGap, top ? 0 : Math.Max(2, m.TabLift));
        r["TabOuter"] = new Thickness(0, m.TabTop, 0, 0);
        r["TabLineH"] = m.ActiveLine == "none" ? 0.0 : 2.0;
        r["TabLineAlign"] = m.ActiveLine == "bottom" ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        r["TabLineMargin"] = new Thickness(cut ? 0 : Math.Max(8, rad), 0, cut ? 0 : Math.Max(8, rad), m.ActiveLine == "bottom" && !top ? 1 : 0);
        var pad = m.ToolbarPad;
        r["NavPadL"] = new Thickness(6, pad, 4, pad);
        r["NavPadR"] = new Thickness(0, pad, 8, pad);
        r["AddrH"] = m.AddressHeight;
        r["AddrMargin"] = new Thickness(2, Math.Max(3, pad - 1), 4, Math.Max(3, pad - 1));
        r["AddrCorner"] = new CornerRadius(Math.Min(m.AddressRadius, m.AddressHeight / 2));
        r["AddrBorder"] = new Thickness(m.AddressBorder);
        r["NavBtnW"] = m.ButtonWidth;
        r["NavBtnH"] = m.ButtonHeight;
        r["BtnCorner"] = new CornerRadius(Math.Min(m.ButtonRadius, Math.Min(m.ButtonWidth, m.ButtonHeight) / 2));
        // ciļņu platumi atkarīgi no atstarpes – pārrēķina pēc izkārtojuma atjaunošanas
        Application.Current.Dispatcher.BeginInvoke(() => { foreach (var w in App.Windows) w.UpdateTabWidth(); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // ---------- Priekšskatījums iestatījumos ----------

    /// <summary>Maza loga skice ar tēmas krāsām un formām (bez citu pārlūku zīmēm)</summary>
    public static FrameworkElement Preview(ThemePack p, bool dark, double w = 208, double s = 0.55)
    {
        var baseMap = Theme.BaseColors(dark);
        var col = new Dictionary<string, string>(baseMap);
        foreach (var (k, v) in p.Colors(dark)) col[k] = v;
        if (!p.Colors(dark).ContainsKey("Toolbar")) col["Toolbar"] = col["TabActive"];
        SolidColorBrush B(string k) => new(Theme.TryParse(col.GetValueOrDefault(k, "#808080"), out var c) ? c : Colors.Gray);

        var m = p.Metrics;
        var top = m.TabShape == "tab";
        var rad = (m.TabShape == "pill" ? Math.Min(m.TabRadius, m.TabHeight / 2) : m.TabRadius) * s;
        var tabH = m.TabHeight * s;
        var lift = top ? 0 : Math.Max(2, m.TabLift) * s;

        var root = new Grid { Width = w, Height = w * 0.58, ClipToBounds = true };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());

        // Ciļņu josla
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Background = B("Bar"), Height = Math.Max(20, m.TabTop * s + tabH + lift) };
        bar.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = B("Accent"), Margin = new Thickness(7, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        FrameworkElement Tab(bool active)
        {
            var cut = active && m.TabShape == "cut";
            var t = new Border
            {
                Width = 95 * s, Height = tabH, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, Math.Max(1, m.TabGap * s), lift),
                CornerRadius = cut ? new CornerRadius(0) : top ? new CornerRadius(rad, rad, 0, 0) : new CornerRadius(rad),
                Background = active ? B("TabActive") : Brushes.Transparent,
            };
            var g = new Grid();
            g.Children.Add(new Border { Width = 30, Height = 3, CornerRadius = new CornerRadius(1.5), Background = active ? B("Text") : B("Dim"),
                Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
            if (active && m.ActiveLine != "none")
                g.Children.Add(new Border { Height = 1.5, Background = B("Accent"), Margin = new Thickness(cut ? 0 : 6, 0, cut ? 0 : 6, 0),
                    VerticalAlignment = m.ActiveLine == "bottom" ? VerticalAlignment.Bottom : VerticalAlignment.Top });
            t.Child = g;
            if (!cut) return t;
            g.Children.Add(new Border { Opacity = dark ? 1 : 0.45, Background = (Brush)Application.Current.Resources["TabCutShade"],
                BorderThickness = new Thickness(1, 1, 1, 0), BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)) });
            // Iegriezums loga augšmalā: redzams tas, kas ir aiz skices
            var hole = new Border { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, t.Margin.Right, 0), Height = Math.Max(2, bar.Height - tabH - lift) };
            hole.SetResourceReference(Border.BackgroundProperty, "Bg");
            var box = new Grid(); box.Children.Add(hole); box.Children.Add(t);
            return box;
        }
        bar.Children.Add(Tab(true)); bar.Children.Add(Tab(false));
        root.Children.Add(bar);

        // Rīkjosla ar adreses joslu
        var pad = m.ToolbarPad * s;
        var tb = new Grid { Background = B("Toolbar") };
        tb.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tb.ColumnDefinitions.Add(new ColumnDefinition());
        tb.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var btnR = Math.Min(m.ButtonRadius, Math.Min(m.ButtonWidth, m.ButtonHeight) / 2) * s;
        StackPanel Btns(int n)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, pad, 4, pad) };
            for (int i = 0; i < n; i++)
            {
                var b = new Border { Width = m.ButtonWidth * s, Height = m.ButtonHeight * s, CornerRadius = new CornerRadius(btnR), Background = i == 0 ? B("Hover") : Brushes.Transparent };
                b.Child = new System.Windows.Shapes.Ellipse { Width = 5, Height = 5, Fill = B("Icon"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(b);
            }
            return sp;
        }
        tb.Children.Add(Btns(2));
        var addrH = m.AddressHeight * s;
        var addr = new Border
        {
            Height = addrH, CornerRadius = new CornerRadius(Math.Min(m.AddressRadius, m.AddressHeight / 2) * s), Background = B("Field"),
            BorderBrush = B("Divider"), BorderThickness = new Thickness(m.AddressBorder), VerticalAlignment = VerticalAlignment.Center,
            Child = new Border { Width = 46, Height = 3, CornerRadius = new CornerRadius(1.5), Background = B("Dim"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0) },
        };
        Grid.SetColumn(addr, 1); tb.Children.Add(addr);
        var right = Btns(1); Grid.SetColumn(right, 2); tb.Children.Add(right);
        Grid.SetRow(tb, 1); root.Children.Add(tb);

        // Lapa
        var page = new StackPanel { Background = B("Bg") };
        page.Children.Add(new Border { Height = 1, Background = B("Divider") });
        page.Children.Add(new Border { Width = 70, Height = 5, CornerRadius = new CornerRadius(2.5), Background = B("Text"), Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(12, 10, 0, 0) });
        foreach (var lw in new[] { 150.0, 130, 142 })
            page.Children.Add(new Border { Width = lw, Height = 3, CornerRadius = new CornerRadius(1.5), Background = B("Dim"), Opacity = 0.55, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(12, 6, 0, 0) });
        page.Children.Add(new Border { Width = 40, Height = 11, CornerRadius = new CornerRadius(Math.Min(m.ButtonRadius * s, 5.5)), Background = B("Accent"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(12, 8, 0, 0) });
        Grid.SetRow(page, 2); root.Children.Add(page);

        return new Border { CornerRadius = new CornerRadius(6), Child = root, ClipToBounds = true, BorderBrush = B("Divider"), BorderThickness = new Thickness(1) };
    }

    /// <summary>Tēmu galerija iestatījumos: kartiņa ar priekšskatījumu (gaišā un tumšā), nosaukumu un aprakstu</summary>
    public static FrameworkElement Gallery(Action changed)
    {
        var wrap = new WrapPanel { Margin = new Thickness(10, 4, 10, 12) };
        var cards = new List<(ThemePack P, Border B)>();
        void Mark()
        {
            foreach (var (p, b) in cards)
            {
                var sel = p.Id == ThemePacks.Current.Id;
                b.SetResourceReference(Border.BorderBrushProperty, sel ? "Accent" : "Divider");
                b.BorderThickness = new Thickness(sel ? 2 : 1);
                b.Padding = new Thickness(sel ? 7 : 8);
            }
        }
        foreach (var p in All)
        {
            var sp = new StackPanel();
            var pics = new Grid { Width = 216, Height = 122 };
            // Gaišais pa kreisi, tumšais pa labi – vienā skicē pa diagonāli dalīts
            var light = Preview(p, false, 216); var dark = Preview(p, true, 216);
            dark.Clip = new PathGeometry(new[] { new PathFigure(new Point(216 * 0.62, 0), new PathSegment[] { new LineSegment(new Point(216, 0), true), new LineSegment(new Point(216, 126), true), new LineSegment(new Point(216 * 0.38, 126), true) }, true) });
            pics.Children.Add(light); pics.Children.Add(dark);
            sp.Children.Add(pics);
            sp.Children.Add(UI.Text(p.Title, 13, "Text", FontWeights.SemiBold, margin: new Thickness(2, 8, 0, 0)));
            var d = UI.Text(p.Description, 11.5, "Dim", wrap: true, margin: new Thickness(2, 2, 0, 0));
            d.Width = 214;
            sp.Children.Add(d);
            if (!p.BuiltIn) sp.Children.Add(UI.Text(L.T("Pievienota tēma"), 11, "Accent", margin: new Thickness(2, 3, 0, 0)));
            var card = new Border { Child = sp, CornerRadius = new CornerRadius(10), Margin = new Thickness(4), Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent };
            card.SetResourceReference(Border.BackgroundProperty, "Field");
            System.Windows.Automation.AutomationProperties.SetName(card, p.Title);
            card.MouseLeftButtonUp += (_, _) =>
            {
                App.S.ThemePack = p.Id;
                App.S.ColorPreset = 0; App.S.CustomColors.Clear(); // citādi aizsegtu izvēlētās tēmas krāsas
                Theme.Apply(App.S.Theme);
                Mark();
                changed();
            };
            cards.Add((p, card));
            wrap.Children.Add(card);
        }
        Mark();
        return wrap;
    }
}
