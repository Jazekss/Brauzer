using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;

namespace Brauzer;

/// <summary>
/// Mapju ikonas no SVG: paša zīmētas (piem., Illustrator → SVG) vai no simpleicons.org (CC0 zīmolu ikonas).
/// Glabājas datu mapē icons\&lt;id&gt;.svg; mapes Glyph tad ir "svg:&lt;id&gt;" (citādi – ikonu fonta simbols).
/// Vienkrāsainas ikonas krāso tēmas vai mapes krāsā, daudzkrāsainas rāda oriģinālajās krāsās.
/// </summary>
public static class BmIcons
{
    public const string Prefix = "svg:";
    public static string Dir => Path.Combine(Settings.Root, "icons");
    public static bool IsSvg(string glyph) => glyph.StartsWith(Prefix, StringComparison.Ordinal);

    static readonly Dictionary<string, (DrawingGroup? Drawing, bool Mono)> cache = new();
    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };

    static string PathOf(string id) => Path.Combine(Dir, id + ".svg");

    /// <summary>Ikona kā elements: SVG vai ikonu fonta simbols</summary>
    public static FrameworkElement Element(string glyph, double size, string brushKey = "Dim", Brush? color = null)
    {
        if (!IsSvg(glyph))
        {
            var t = UI.Icon(glyph, size, brushKey);
            if (color != null) t.Foreground = color;
            return t;
        }
        var img = new Image { Width = size + 2, Height = size + 2, VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.Uniform };
        img.Source = Source(glyph[Prefix.Length..], color ?? (Application.Current.TryFindResource(brushKey) as Brush) ?? Brushes.Gray);
        return img;
    }

    /// <summary>SVG kā attēls; vienkrāsains – pārkrāsots ar brush</summary>
    public static ImageSource? Source(string id, Brush brush)
    {
        var (dg, mono) = Load(id);
        if (dg == null) return null;
        var d = dg.Clone();
        if (mono) Tint(d, brush);
        var di = new DrawingImage(d);
        di.Freeze();
        return di;
    }

    static (DrawingGroup?, bool) Load(string id)
    {
        if (cache.TryGetValue(id, out var c)) return c;
        DrawingGroup? dg = null;
        try { if (File.Exists(PathOf(id))) dg = Read(File.ReadAllText(PathOf(id))); } catch (Exception ex) { App.Log(ex); }
        var r = (dg, dg != null && IsMono(dg));
        cache[id] = r;
        return r;
    }

    static DrawingGroup? Read(string svg)
    {
        var settings = new WpfDrawingSettings { IncludeRuntime = false, TextAsGeometry = true, OptimizePath = true };
        using var reader = new FileSvgReader(settings);
        using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(svg));
        return reader.Read(ms);
    }

    static IEnumerable<GeometryDrawing> Walk(Drawing d)
    {
        if (d is GeometryDrawing g) yield return g;
        else if (d is DrawingGroup grp) foreach (var c in grp.Children) foreach (var x in Walk(c)) yield return x;
    }

    /// <summary>Viena krāsa (melnas Simple Icons, vienkrāsaini zīmējumi) → var pārkrāsot</summary>
    static bool IsMono(DrawingGroup dg)
    {
        var colors = new HashSet<Color>();
        foreach (var g in Walk(dg))
        {
            if (g.Brush is SolidColorBrush b) colors.Add(Color.FromRgb(b.Color.R, b.Color.G, b.Color.B));
            else if (g.Brush != null) return false; // gradients, attēli – atstāj kā ir
            if (g.Pen?.Brush is SolidColorBrush pb) colors.Add(Color.FromRgb(pb.Color.R, pb.Color.G, pb.Color.B));
        }
        return colors.Count <= 1;
    }

    static void Tint(DrawingGroup dg, Brush brush)
    {
        foreach (var g in Walk(dg))
        {
            if (g.Brush != null) g.Brush = brush;
            if (g.Pen != null) { var p = g.Pen.Clone(); p.Brush = brush; g.Pen = p; }
        }
    }

    /// <summary>Saglabā SVG kā ikonu; null – ja to nevar nolasīt</summary>
    public static string? Import(string svg, string id)
    {
        try
        {
            if (svg.Length > 2_000_000 || Read(svg) is not { } dg || dg.Children.Count == 0) return null;
        }
        catch { return null; }
        Directory.CreateDirectory(Dir);
        id = new string(id.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) || ch == '-' ? ch : '-').ToArray()).Trim('-');
        if (id.Length == 0) id = "icon";
        if (id.Length > 60) id = id[..60];
        File.WriteAllText(PathOf(id), svg);
        cache.Remove(id);
        return Prefix + id;
    }

    /// <summary>Paša ielādētās / izvēlētās ikonas (jaunākās vispirms)</summary>
    public static List<string> Mine() =>
        Directory.Exists(Dir)
            ? new DirectoryInfo(Dir).GetFiles("*.svg").OrderByDescending(f => f.LastWriteTimeUtc).Select(f => Prefix + Path.GetFileNameWithoutExtension(f.Name)).ToList()
            : new();

    public static void Delete(string glyph)
    {
        if (!IsSvg(glyph)) return;
        var id = glyph[Prefix.Length..];
        try { File.Delete(PathOf(id)); } catch { }
        cache.Remove(id);
    }

    // ---------------- simpleicons.org ----------------
    const string SiBase = "https://cdn.jsdelivr.net/npm/simple-icons@16/";
    public record SiIcon(string Title, string Slug, string Hex, string[] Aka);
    static List<SiIcon>? siIndex;

    /// <summary>Ikonu saraksts (~460 KB) – lejupielādē reizi nedēļā, glabā datu mapē</summary>
    static async Task<List<SiIcon>> IndexAsync()
    {
        if (siIndex != null) return siIndex;
        var f = Path.Combine(Dir, "_simple-icons.json");
        string? json = null;
        if (File.Exists(f) && DateTime.UtcNow - File.GetLastWriteTimeUtc(f) < TimeSpan.FromDays(7)) json = await File.ReadAllTextAsync(f);
        if (json == null)
        {
            try
            {
                json = await http.GetStringAsync(SiBase + "data/simple-icons.json");
                Directory.CreateDirectory(Dir);
                await File.WriteAllTextAsync(f, json);
            }
            catch when (File.Exists(f)) { json = await File.ReadAllTextAsync(f); }
        }
        using var doc = JsonDocument.Parse(json);
        var list = new List<SiIcon>();
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var aka = e.TryGetProperty("aliases", out var al) && al.TryGetProperty("aka", out var a) ? a.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : Array.Empty<string>();
            list.Add(new SiIcon(e.GetProperty("title").GetString() ?? "", e.GetProperty("slug").GetString() ?? "", e.TryGetProperty("hex", out var h) ? h.GetString() ?? "" : "", aka));
        }
        return siIndex = list;
    }

    public static async Task<List<SiIcon>> SearchAsync(string q, int limit = 60)
    {
        q = q.Trim();
        if (q.Length == 0) return new();
        var all = await IndexAsync();
        bool Has(string s) => s.Contains(q, StringComparison.OrdinalIgnoreCase);
        return all.Where(i => Has(i.Title) || Has(i.Slug) || i.Aka.Any(Has))
            .OrderBy(i => i.Title.Equals(q, StringComparison.OrdinalIgnoreCase) ? 0 : i.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 1 : 2)
            .ThenBy(i => i.Title.Length).Take(limit).ToList();
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> siSvg = new();

    public static async Task<string?> SiSvgAsync(string slug)
    {
        if (siSvg.TryGetValue(slug, out var s)) return s;
        try { s = await http.GetStringAsync(SiBase + "icons/" + Uri.EscapeDataString(slug) + ".svg"); }
        catch { return null; }
        return siSvg[slug] = s;
    }

    /// <summary>Priekšskatījums meklēšanas rezultātiem (vēl nesaglabāts)</summary>
    public static ImageSource? Preview(string svg, Brush brush)
    {
        try
        {
            if (Read(svg) is not { } dg) return null;
            if (IsMono(dg)) Tint(dg, brush);
            var di = new DrawingImage(dg); di.Freeze(); return di;
        }
        catch { return null; }
    }
}
