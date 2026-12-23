using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Brauzer;

/// <summary>
/// Tēmas krāsu redaktors: mazs pārlūka modelis vidū, no tā detaļām iet «stīgas» uz krāsu lodziņiem; klikšķis uz lodziņa atver krāsu izvēli.
/// Izmaiņas glabājas lietotāja tēmas failā (themes\*.json), iebūvētās tēmas paliek neskartas.
/// </summary>
public sealed class ThemeEditor : StackPanel
{
    const double W = 760, H = 330, PvW = 330, PvX = (W - PvW) / 2, PvY = 40;
    static readonly string[] Shapes_ = { "tab", "card", "pill", "cut" };

    readonly Action changed, galleryChanged;
    readonly Canvas canvas = new() { Width = W, Height = H };
    readonly StackPanel tools = new();

    public ThemeEditor(Action changed, Action galleryChanged)
    {
        this.changed = changed; this.galleryChanged = galleryChanged;
        Margin = new Thickness(14, 0, 14, 12);
        Children.Add(new Viewbox { Child = canvas, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
        Children.Add(tools);
        Rebuild();
    }

    static Dictionary<string, string> Side(ThemePack p) => Theme.IsDark ? p.Dark : p.Light;

    /// <summary>Tēma, ko drīkst mainīt: ja izvēlēta iebūvēta, izveido tās kopiju ar pašreiz redzamajām krāsām</summary>
    ThemePack Editable()
    {
        var cur = ThemePacks.Current;
        var overlay = App.S.ColorPreset > 0 || App.S.CustomColors.Count > 0;
        if (!cur.BuiltIn && !overlay) return cur;
        var p = cur.BuiltIn ? ThemePacks.NewUser(cur) : cur;
        // shēma un atsevišķās krāsas (brauzer://debug) kļūst par tēmas daļu – citādi tās aizsegtu izmaiņas
        var side = Side(p);
        foreach (var k in Theme.Keys.Append("AccentFg")) if (Theme.Current.TryGetValue(k, out var c)) side[k] = Theme.Hex(c);
        App.S.ColorPreset = 0; App.S.CustomColors.Clear();
        App.S.ThemePack = p.Id;
        ThemePacks.Put(p);
        App.S.Save();
        galleryChanged();
        return p;
    }

    void SetColor(string key, Color c, bool final)
    {
        var p = Editable();
        var side = Side(p);
        side[key] = Theme.Hex(c);
        if (key == "Accent")
        {
            side["AccentFg"] = Lum(c) > 0.55 ? "#15141A" : "#FFFFFF"; // teksts uz akcenta pogas paliek salasāms
            side["Selected"] = Theme.Hex(Color.FromArgb(0x40, c.R, c.G, c.B));
        }
        Draw();
        if (final) Commit(p);
    }

    void Commit(ThemePack p)
    {
        ThemePacks.Save(p);
        Theme.Apply(App.S.Theme);
        App.S.Save();
        galleryChanged();
        changed();
    }

    static double Lum(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;

    void Rebuild() { Draw(); Tools(); }

    void Draw()
    {
        canvas.Children.Clear();
        var p = ThemePacks.Current;
        var overlay = App.S.ColorPreset > 0 || App.S.CustomColors.Count > 0;
        Color Col(string k) => !overlay && Theme.TryParse(Side(p).GetValueOrDefault(k, ""), out var c) ? c
            : k == "Toolbar" && !overlay && Theme.TryParse(Side(p).GetValueOrDefault("TabActive", ""), out var ta) ? ta
            : Theme.Current.GetValueOrDefault(k, Colors.Gray);

        var shown = new ThemePack { Metrics = p.Metrics };
        foreach (var k in Theme.Keys.Append("AccentFg")) { shown.Dark[k] = Theme.Hex(Col(k)); shown.Light[k] = Theme.Hex(Col(k)); }
        var pv = ThemePacks.Preview(shown, Theme.IsDark, PvW, 0.85);
        Canvas.SetLeft(pv, PvX); Canvas.SetTop(pv, PvY);
        canvas.Children.Add(pv);

        // enkura punkti modelī (attiecībā pret tā izmēriem)
        var m = p.Metrics; const double s = 0.85;
        double barH = Math.Max(20, m.TabTop * s + m.TabHeight * s + (m.Round ? Math.Max(2, m.TabLift) * s : 0));
        double toolH = Math.Max(m.ButtonHeight, m.AddressHeight) * s + m.ToolbarPad * s * 2;
        double top = PvY, bar = top + barH / 2, tool = top + barH + toolH / 2, page = top + barH + toolH;
        double bottom = PvY + PvW * 0.58;
        var left = new (string Key, string Name, Point At)[]
        {
            ("TabActive", L.T("Aktīvā cilne"), new(PvX + 34, bar)),
            ("Icon", L.T("Ikonas"), new(PvX + 24, tool)),
            ("Toolbar", L.T("Rīkjosla"), new(PvX + 66, tool + toolH / 2 - 3)),
            ("Text", L.T("Teksts"), new(PvX + 30, page + 14)),
            ("Accent", L.T("Akcenta krāsa"), new(PvX + 30, page + 55)),
        };
        var right = new (string Key, string Name, Point At)[]
        {
            ("Bar", L.T("Ciļņu josla"), new(PvX + PvW - 24, bar)),
            ("Field", L.T("Ievades lauki"), new(PvX + PvW - 80, tool)),
            ("Divider", L.T("Līnijas"), new(PvX + PvW - 40, page)),
            ("Dim", L.T("Blāvs teksts"), new(PvX + 148, page + 28)),
            ("Bg", L.T("Lapas fons"), new(PvX + PvW - 40, bottom - 14)),
        };
        void Side_((string Key, string Name, Point At)[] items, bool isLeft)
        {
            for (int i = 0; i < items.Length; i++)
            {
                var (key, name, at) = items[i];
                var c = Col(key);
                var y = 26 + i * 60.0;
                const double sz = 34;
                var x = isLeft ? 128 : W - 128 - sz;
                var from = new Point(isLeft ? x + sz : x, y + sz / 2);
                var bend = (at.X - from.X) * 0.5;
                var fig = new PathFigure(from, new PathSegment[] { new BezierSegment(new(from.X + bend, from.Y), new(at.X - bend, at.Y), at, true) }, false);
                var geo = new PathGeometry(new[] { fig });
                // tumša apmale zem krāsainās stīgas, lai tā redzama arī tad, ja krāsa sakrīt ar fonu
                var under = new Path { Data = geo, StrokeThickness = 4, Opacity = 0.35, IsHitTestVisible = false }; under.SetResourceReference(Shape.StrokeProperty, "Dim");
                canvas.Children.Add(under);
                canvas.Children.Add(new Path { Data = geo, StrokeThickness = 2, Stroke = new SolidColorBrush(c), IsHitTestVisible = false });
                var dot = new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(c), StrokeThickness = 1.5, IsHitTestVisible = false };
                dot.SetResourceReference(Shape.StrokeProperty, "Dim");
                Canvas.SetLeft(dot, at.X - 4.5); Canvas.SetTop(dot, at.Y - 4.5); canvas.Children.Add(dot);

                var sw = new Border { Width = sz, Height = sz, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2), Background = new SolidColorBrush(c), Cursor = Cursors.Hand, ToolTip = name + " · " + Theme.Hex(c) };
                sw.SetResourceReference(Border.BorderBrushProperty, "Divider");
                System.Windows.Automation.AutomationProperties.SetName(sw, name);
                sw.MouseLeftButtonUp += (_, e) => { e.Handled = true; ColorPicker.Open(canvas, name, c, (nc, final) => SetColor(key, nc, final)); };
                Canvas.SetLeft(sw, x); Canvas.SetTop(sw, y); canvas.Children.Add(sw);

                var t = UI.Text(name, 12.5, "Text"); t.Width = 118; t.TextTrimming = TextTrimming.CharacterEllipsis;
                t.TextAlignment = isLeft ? TextAlignment.Right : TextAlignment.Left;
                Canvas.SetLeft(t, isLeft ? 0 : W - 118); Canvas.SetTop(t, y + 8); canvas.Children.Add(t);
            }
        }
        Side_(left, true); Side_(right, false);
    }

    void Tools()
    {
        tools.Children.Clear();
        var p = ThemePacks.Current;
        var shape = UI.HStack(12, UI.Text(L.T("Ciļņu forma"), 12.5, "Dim"),
            UI.Chips(new[] { L.T("Parastā"), L.T("Kartiņa"), L.T("Kapsula"), L.T("Izgriezums") }, Math.Max(0, Array.IndexOf(Shapes_, p.Metrics.TabShape)), i =>
            {
                var e = Editable(); var m = e.Metrics;
                m.TabShape = Shapes_[i];
                (m.TabRadius, m.TabGap, m.TabLift) = i switch { 1 => (6, 4, 4), 2 => (15, 4, 4), 3 => (9, 3, 4), _ => (7.0, 1.0, 0.0) };
                Commit(e); Rebuild();
            }));
        ((FrameworkElement)shape.Children[0]).VerticalAlignment = VerticalAlignment.Center;
        tools.Children.Add(shape);

        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        void Btn(FrameworkElement b) { b.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(b); }
        if (!p.BuiltIn)
        {
            var name = UI.Input(p.Title, 180);
            name.ToolTip = L.T("Tēmas nosaukums");
            name.LostKeyboardFocus += (_, _) =>
            {
                var n = name.Text.Trim();
                if (n.Length == 0 || n == p.Title) return;
                p.Name.Clear(); p.Name["lv"] = p.Name["en"] = n.Length > 40 ? n[..40] : n;
                ThemePacks.Save(p); galleryChanged();
            };
            Btn(name);
        }
        Btn(UI.Button(L.T("Importēt tēmu…"), Import));
        Btn(UI.Button(L.T("Eksportēt tēmu…"), () => Export(ThemePacks.Current, ThemePacks.Current.Id + ".json")));
        Btn(UI.Button(L.T("Sagataves fails…"), () => Export(ThemePacks.Template(), "brauzer-theme-template.json")));
        if (!p.BuiltIn) Btn(UI.HoldButton(L.T("Dzēst tēmu"), () =>
        {
            ThemePacks.Delete(p);
            App.S.ThemePack = ThemePacks.DefaultId; App.S.Save();
            Theme.Apply(App.S.Theme); galleryChanged(); changed(); Rebuild();
        }));
        tools.Children.Add(row);
        tools.Children.Add(UI.Text(p.BuiltIn
            ? L.T("Mainot krāsu, Brauzer izveido tavu tēmu – iebūvētā paliek neskarta. Gaišajai un tumšajai tēmai krāsas ir atsevišķas.")
            : L.T("Gaišajai un tumšajai tēmai krāsas ir atsevišķas – maini to, kas šobrīd redzama."), 11.5, "Dim", wrap: true));
    }

    void Import()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "JSON|*.json" };
        if (d.ShowDialog() != true) return;
        ThemePack? p = null;
        try { if (new FileInfo(d.FileName).Length < 200_000) p = ThemePacks.Parse(File.ReadAllText(d.FileName), false); } catch { }
        var win = Window.GetWindow(this) as MainWindow;
        if (p == null) { win?.Toast(L.T("Fails nav derīga Brauzer tēma")); return; }
        if (ThemePacks.Find(p.Id) != null) p.Id = ThemePacks.FreeId(p.Id); // esošu tēmu neaizstāj
        ThemePacks.Put(p); ThemePacks.Save(p);
        App.S.ColorPreset = 0; App.S.CustomColors.Clear(); App.S.ThemePack = p.Id;
        Commit(p); Rebuild();
    }

    void Export(ThemePack p, string name)
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = "JSON|*.json", FileName = name };
        if (d.ShowDialog() != true) return;
        try { File.WriteAllText(d.FileName, ThemePacks.ToJson(p)); (Window.GetWindow(this) as MainWindow)?.Toast(L.T("Saglabāts")); }
        catch (Exception ex) { (Window.GetWindow(this) as MainWindow)?.Toast(ex.Message); }
    }

    /// <summary>Tēma nomainīta galerijā – pārzīmē</summary>
    public void Sync() => Rebuild();
}

/// <summary>Krāsu izvēle: piesātinājuma/spilgtuma lauks, nokrāsas josla un HEX lauks</summary>
public static class ColorPicker
{
    public static void Open(FrameworkElement near, string title, Color start, Action<Color, bool> pick)
    {
        const double SW = 220, SH = 150;
        var (h, s, v) = ToHsv(start);
        var cur = start;

        var hueRect = new Rectangle { Width = SW, Height = SH, RadiusX = 6, RadiusY = 6 };
        var white = new Rectangle { Width = SW, Height = SH, RadiusX = 6, RadiusY = 6, Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) };
        var black = new Rectangle { Width = SW, Height = SH, RadiusX = 6, RadiusY = 6, Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) };
        var knob = new Ellipse { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 0, Opacity = 0.8 } };
        var field = new Canvas { Width = SW, Height = SH, Cursor = Cursors.Cross, Background = Brushes.Transparent };
        foreach (var x in new UIElement[] { hueRect, white, black, knob }) field.Children.Add(x);

        var rainbow = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
        for (int i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(FromHsv(i * 60 % 360, 1, 1), i / 6.0));
        var hueBar = new Canvas { Width = SW, Height = 16, Margin = new Thickness(0, 10, 0, 10), Cursor = Cursors.Hand, Background = Brushes.Transparent };
        hueBar.Children.Add(new Rectangle { Width = SW, Height = 12, RadiusX = 6, RadiusY = 6, Fill = rainbow });
        var hk = new Border { Width = 8, Height = 16, CornerRadius = new CornerRadius(4), Background = Brushes.White, BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), IsHitTestVisible = false };
        Canvas.SetTop(hk, -2); hueBar.Children.Add(hk);

        var now = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 8, 0) };
        var hex = UI.Input("", 100);

        void Show(bool text)
        {
            hueRect.Fill = new SolidColorBrush(FromHsv(h, 1, 1));
            Canvas.SetLeft(knob, s * SW - 7); Canvas.SetTop(knob, (1 - v) * SH - 7);
            Canvas.SetLeft(hk, h / 360 * SW - 4);
            now.Background = new SolidColorBrush(cur);
            if (text) hex.Text = Theme.Hex(cur);
        }
        void Set(bool final) { cur = FromHsv(h, s, v); Show(true); pick(cur, final); }

        void Drag(Canvas c, Action<Point> at)
        {
            c.MouseLeftButtonDown += (_, e) => { c.CaptureMouse(); at(e.GetPosition(c)); Set(false); e.Handled = true; };
            c.MouseMove += (_, e) => { if (c.IsMouseCaptured) { at(e.GetPosition(c)); Set(false); } };
            c.MouseLeftButtonUp += (_, e) => { if (!c.IsMouseCaptured) return; c.ReleaseMouseCapture(); Set(true); e.Handled = true; };
        }
        Drag(field, q => { s = Math.Clamp(q.X / SW, 0, 1); v = 1 - Math.Clamp(q.Y / SH, 0, 1); });
        Drag(hueBar, q => h = Math.Clamp(q.X / SW, 0, 0.9999) * 360);

        void FromText()
        {
            var t = hex.Text.Trim(); if (t.Length > 0 && t[0] != '#' && t.All(Uri.IsHexDigit)) t = "#" + t;
            if (!Theme.TryParse(t, out var c)) { hex.Text = Theme.Hex(cur); return; }
            if (c == cur) return;
            cur = c; (h, s, v) = ToHsv(c); Show(true); pick(cur, true);
        }
        hex.KeyDown += (_, e) => { if (e.Key == Key.Enter) { FromText(); e.Handled = true; } };
        hex.LostKeyboardFocus += (_, _) => FromText();

        var sp = new StackPanel { Margin = new Thickness(14) };
        sp.Children.Add(UI.Text(title, 13, "Text", FontWeights.SemiBold, margin: new Thickness(0, 0, 0, 10)));
        sp.Children.Add(field); sp.Children.Add(hueBar); sp.Children.Add(UI.HStack(0, now, hex));
        var box = new Border { Child = sp, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) };
        box.SetResourceReference(Border.BackgroundProperty, "Popup");
        box.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var pop = new Popup { Child = box, PlacementTarget = near, Placement = PlacementMode.MousePoint, StaysOpen = false, AllowsTransparency = true, HorizontalOffset = 12, VerticalOffset = 8 };
        Show(true);
        pop.IsOpen = true;
    }

    static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d + 6) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return (h, max == 0 ? 0 : d / max, max);
    }

    static Color FromHsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = ((int)(h / 60) % 6) switch { 0 => (c, x, 0.0), 1 => (x, c, 0.0), 2 => (0.0, c, x), 3 => (0.0, x, c), 4 => (x, 0.0, c), _ => (c, 0.0, x) };
        byte B(double q) => (byte)Math.Round((q + m) * 255);
        return Color.FromRgb(B(r), B(g), B(b));
    }
}
