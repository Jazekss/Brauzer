using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Brauzer;

/// <summary>Ja failu nevar nolasīt: nosaka, kura Windows kodeka trūkst, un dod pogu uz tā lejupielādi (Microsoft Store)</summary>
static class CodecHelp
{
    public record Pack(string Name, string Package, string Product, string For);

    static readonly Pack Vp9 = new("VP9 Video Extensions", "Microsoft.VP9VideoExtension", "9N4D0MSMP0PT", "VP9, VP8 (WebM)");
    static readonly Pack Av1 = new("AV1 Video Extension", "Microsoft.AV1VideoExtension", "9MVZQVXJBQ9V", "AV1");
    static readonly Pack Hevc = new("HEVC Video Extensions", "Microsoft.HEVCVideoExtension", "9NMZLZ57R3T7", "H.265 / HEVC");
    static readonly Pack Heif = new("HEIF Image Extension", "Microsoft.HEIFImageExtension", "9PMMSR1CGPWG", "HEIC / HEIF");
    static readonly Pack Web = new("Web Media Extensions", "Microsoft.WebMediaExtensions", "9N5TDP8VCMHS", "OGG, Vorbis");
    static readonly Pack Mpeg2 = new("MPEG-2 Video Extension", "Microsoft.MPEG2VideoExtension", "9N95Q1ZZPMH4", "MPEG-2");
    static readonly Pack[] All = { Vp9, Av1, Hevc, Heif, Web, Mpeg2 };
    const string FeaturePack = "https://support.microsoft.com/en-us/windows/experience/platform-variants/media-feature-pack-list-for-windows-n-editions";

    /// <summary>Windows N izdevums bez multivides daļas</summary>
    static bool NoMedia => !File.Exists(Path.Combine(Environment.SystemDirectory, "mfplat.dll"));

    static HashSet<string> Installed()
    {
        try
        {
            var names = new Windows.Management.Deployment.PackageManager().FindPackagesForUser("").Select(p => p.Id.Name).ToList();
            return All.Where(a => names.Any(n => n.StartsWith(a.Package, StringComparison.OrdinalIgnoreCase))).Select(a => a.Package).ToHashSet();
        }
        catch (Exception ex) { App.Log(ex); return new(); }
    }

    /// <summary>Kodeki, ko fails prasa (pēc satura: MP4 fourcc, Matroska/WebM kodeka nosaukumi)</summary>
    public static (List<Pack> Need, List<string> Unsupported) Needs(string path)
    {
        var need = new HashSet<Pack>(); var no = new HashSet<string>();
        var ext = Path.GetExtension(path).ToLowerInvariant();
        string s;
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            // galvene un beigas (MP4 apraksts bieži ir faila beigās)
            var head = new byte[Math.Min(f.Length, 1 << 20)]; f.ReadExactly(head);
            var tail = new byte[Math.Min(f.Length - head.Length, 4 << 20)]; f.Position = f.Length - tail.Length; f.ReadExactly(tail);
            s = Encoding.Latin1.GetString(head) + Encoding.Latin1.GetString(tail);
        }
        bool Has(params string[] a) => a.Any(x => s.Contains(x, StringComparison.Ordinal));
        if (ext is ".heic" or ".heif") { need.Add(Heif); need.Add(Hevc); }
        else if (ext is ".webm" or ".mkv")
        {
            if (Has("V_VP9", "V_VP8")) need.Add(Vp9);
            if (Has("V_AV1")) need.Add(Av1);
            if (Has("V_MPEGH/ISO/HEVC")) need.Add(Hevc);
            if (Has("V_MPEG2")) need.Add(Mpeg2);
            if (Has("A_VORBIS")) need.Add(Web);
            if (Has("A_AC3", "A_EAC3", "A_TRUEHD")) no.Add("Dolby");
            if (Has("A_DTS")) no.Add("DTS");
        }
        else if (ext is ".ogg" or ".oga" or ".opus") need.Add(Web);
        else if (ext is ".mp4" or ".m4v" or ".mov" or ".3gp")
        {
            if (Has("hvc1", "hev1", "dvh1", "dvhe")) need.Add(Hevc);
            if (Has("av01")) need.Add(Av1);
            if (Has("vp09", "vp08")) need.Add(Vp9);
            if (Has("ac-3", "ec-3")) no.Add("Dolby");
        }
        return (need.ToList(), no.ToList());
    }

    static void Get(MainWindow w, string product)
    {
        // Microsoft Store lietotne; ja tās nav – lapa pārlūkā
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-windows-store://pdp/?ProductId=" + product) { UseShellExecute = true }); }
        catch { w.OpenTab(PageUrl(product)); }
    }
    static string PageUrl(string product) => "https://apps.microsoft.com/detail/" + product;

    /// <summary>Paskaidrojums ar lejupielādes pogām</summary>
    /// <param name="retry">Mēģināt vēlreiz pēc uzstādīšanas (null – pogas nav)</param>
    public static FrameworkElement Panel(MainWindow w, IEnumerable<string> paths, Action? retry)
    {
        var p = new StackPanel { Margin = new Thickness(0, 6, 0, 8) };
        void Text(string t, string color = "Text") => p.Children.Add(UI.Text(t, 12.5, color, wrap: true, margin: new Thickness(0, 0, 0, 6)));
        var row = new WrapPanel();
        void Add(Button b) { b.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(b); }

        var have = Installed(); var need = new HashSet<Pack>(); var no = new HashSet<string>();
        foreach (var f in paths) try { var (n, u) = Needs(f); need.UnionWith(n); no.UnionWith(u); } catch { }
        var missing = need.Where(x => !have.Contains(x.Package)).ToList();
        if (NoMedia)
        {
            Text(L.T("Šajā Windows (N izdevums) nav multivides kodeku. Uzstādi Microsoft «Media Feature Pack»."));
            Add(UI.Button(L.T("Lejupielādēt: {0}", "Media Feature Pack"), () => w.OpenTab(FeaturePack), "AccentBtn"));
        }
        else if (missing.Count > 0)
        {
            Text(L.T("Failam vajag Windows kodeku, kura šajā datorā nav. Uzstādi to no Microsoft Store un mēģini vēlreiz."));
            foreach (var m in missing)
            {
                var b = UI.Button(L.T("Lejupielādēt: {0}", m.Name), () => Get(w, m.Product), "AccentBtn"); b.ToolTip = m.For + "\n" + PageUrl(m.Product); Add(b);
            }
            if (missing.Contains(Hevc)) Text(L.T("HEVC paplašinājumam Microsoft var prasīt nelielu samaksu."), "Dim");
        }
        else if (no.Count > 0) Text(L.T("Windows neatbalsta šo kodeku: {0}", string.Join(", ", no)));
        else Text(L.T("Fails ir bojāts, tukšs vai ar nezināmu kodeku."));

        var all = UI.Button(L.T("Visi kodeki…"), () => { });
        all.Click += (_, _) =>
        {
            var m = new ContextMenu { PlacementTarget = all, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            var now = Installed();
            foreach (var x in All) MainWindow.MI(m, x.Name + "  ·  " + x.For + (now.Contains(x.Package) ? "  ·  " + L.T("ir uzstādīts") : ""), now.Contains(x.Package) ? "\uE73E" : "\uE896", () => Get(w, x.Product)).ToolTip = PageUrl(x.Product);
            m.IsOpen = true;
        };
        Add(all);
        if (retry != null) Add(UI.Button(L.T("Mēģināt vēlreiz"), retry));
        p.Children.Add(row);
        return p;
    }
}
