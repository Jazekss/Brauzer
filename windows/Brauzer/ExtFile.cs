using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brauzer;

/// <summary>
/// Lejupielādēts .zip / .crx, kurā ir manifest.json, ir paplašinājums: Brauzer piedāvā to pievienot.
/// Nekas netiek uzstādīts bez lietotāja apstiprinājuma; ja tāds paplašinājums jau ir, to aizstāj (nevis dublē).
/// </summary>
public static class ExtFile
{
    public record Info(string Name, string Version, string Desc, byte[]? Icon = null);

    const long MaxBytes = 60L * 1024 * 1024;

    /// <summary>Nolasa paplašinājuma nosaukumu/versiju no zip vai crx. null, ja tas nav paplašinājums.</summary>
    public static Info? Probe(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is not (".zip" or ".crx")) return null;
            var fi = new FileInfo(path);
            if (fi.Length < 30 || fi.Length > MaxBytes) return null;
            var bytes = File.ReadAllBytes(path);
            var offset = 0;
            if (bytes[0] == 'C' && bytes[1] == 'r' && bytes[2] == '2' && bytes[3] == '4')
            {
                var ver = BitConverter.ToInt32(bytes, 4);
                offset = ver == 2 ? 16 + BitConverter.ToInt32(bytes, 8) + BitConverter.ToInt32(bytes, 12) : 12 + BitConverter.ToInt32(bytes, 8);
                if (offset <= 0 || offset >= bytes.Length) return null;
            }
            using var zip = new ZipArchive(new MemoryStream(bytes, offset, bytes.Length - offset), ZipArchiveMode.Read);
            var man = zip.Entries.Where(e => e.Name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.FullName.Length).FirstOrDefault();
            if (man == null) return null;
            // manifest + _locales pagaidu mapē, lai nosaukumu (arī __MSG_name__) nolasītu tāpat kā uzstādot
            var prefix = man.FullName[..^man.Name.Length];
            var tmp = Path.Combine(Path.GetTempPath(), "Brauzer-extprobe", Guid.NewGuid().ToString("N")[..10]);
            Directory.CreateDirectory(tmp);
            try
            {
                foreach (var e in zip.Entries)
                {
                    if (!e.FullName.StartsWith(prefix)) continue;
                    var rel = e.FullName[prefix.Length..];
                    if (!(rel.Equals("manifest.json", StringComparison.OrdinalIgnoreCase) || (rel.StartsWith("_locales/") && rel.EndsWith("messages.json")))) continue;
                    if (rel.Contains("..")) continue;
                    var dest = Path.Combine(tmp, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    e.ExtractToFile(dest, true);
                }
                var (n, v, d) = Extensions.ReadManifest(tmp);
                return n.Length == 0 ? null : new Info(n, v, d, IconOf(zip, prefix, Path.Combine(tmp, "manifest.json")));
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
        catch { return null; }
    }

    /// <summary>Lielākā ikona ≤ 128 px no manifest "icons" (vai action.default_icon)</summary>
    static byte[]? IconOf(ZipArchive zip, string prefix, string manifest)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
            var r = doc.RootElement;
            JsonElement icons = default;
            if (!(r.TryGetProperty("icons", out icons) && icons.ValueKind == JsonValueKind.Object) &&
                !(r.TryGetProperty("action", out var a) && a.TryGetProperty("default_icon", out icons) && icons.ValueKind == JsonValueKind.Object)) return null;
            var best = icons.EnumerateObject().Select(p => (Size: int.TryParse(p.Name, out var n) ? n : 0, File: p.Value.GetString() ?? ""))
                .Where(x => x.File.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Size <= 128 ? -x.Size : x.Size).FirstOrDefault();
            if (best.File is not { Length: > 0 }) return null;
            var e = zip.GetEntry(prefix + best.File.TrimStart('/'));
            if (e == null || e.Length > 512 * 1024) return null;
            using var ms = new MemoryStream(); using (var st = e.Open()) st.CopyTo(ms);
            return ms.ToArray();
        }
        catch { return null; }
    }

    /// <summary>
    /// Brauzer stila apstiprinājums pie paplašinājumu pogas: ikona, nosaukums, versija, apraksts, avots un – ja nav no veikala – brīdinājums.
    /// Atgriež true tikai pēc klikšķa uz "Pievienot"; aizverot paneli (klikšķis ārpusē, Esc) – false.
    /// </summary>
    public static Task<bool> AskAsync(MainWindow w, Info info, string host, bool trusted, bool replace)
    {
        var tcs = new TaskCompletionSource<bool>();
        var root = new StackPanel { Width = 380, Margin = new Thickness(16, 14, 16, 14) };
        var head = new DockPanel();
        var tile = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true };
        tile.SetResourceReference(Border.BackgroundProperty, "Field");
        tile.Child = BrowserTab.ToImage(info.Icon) is { } img
            ? new Image { Source = img, Width = 36, Height = 36, Stretch = Stretch.Uniform }
            : UI.Icon("\uEA86", 20, "Icon");
        RenderOptions.SetBitmapScalingMode(tile, BitmapScalingMode.HighQuality);
        head.Children.Add(tile);
        var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        tx.Children.Add(UI.Text(replace ? L.T("Atjaunināt paplašinājumu?") : L.T("Pievienot paplašinājumu?"), 12, "Dim"));
        tx.Children.Add(new TextBlock { Text = info.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) });
        ((TextBlock)tx.Children[1]).SetResourceReference(TextBlock.ForegroundProperty, "Text");
        var meta = (info.Version.Length > 0 ? L.T("Versija {0}", info.Version) : "") + (host.Length > 0 ? (info.Version.Length > 0 ? " · " : "") + host : "");
        if (meta.Length > 0) tx.Children.Add(UI.Text(meta, 12, "Dim"));
        head.Children.Add(tx);
        root.Children.Add(head);
        if (info.Desc.Length > 0)
        {
            var d = new TextBlock { Text = info.Desc, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), LineHeight = 18 };
            d.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            root.Children.Add(d);
        }
        if (!trusted)
        {
            var warn = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 12, 0, 0), BorderThickness = new Thickness(1) };
            warn.SetResourceReference(Border.BorderBrushProperty, "Danger");
            warn.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xE5, 0x48, 0x4D));
            var wp = new DockPanel();
            var wi = UI.Icon("\uE7BA", 16, "Danger"); wi.Margin = new Thickness(0, 1, 8, 0); wi.VerticalAlignment = VerticalAlignment.Top;
            wp.Children.Add(wi);
            var wt = new TextBlock { Text = L.T("Šis paplašinājums nav no Brauzer paplašinājumu veikala. Pievieno tikai tad, ja uzticies avotam – paplašinājums var redzēt un mainīt lapas, kuras atver."), TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };
            wt.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            wp.Children.Add(wt);
            warn.Child = wp;
            root.Children.Add(warn);
        }
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = L.T("Atcelt"), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        cancel.SetResourceReference(FrameworkElement.StyleProperty, "Btn");
        var ok = new Button { Content = replace ? L.T("Atjaunināt") : L.T("Pievienot") };
        ok.SetResourceReference(FrameworkElement.StyleProperty, "AccentBtn");
        System.Windows.Automation.AutomationProperties.SetAutomationId(ok, "bz-ext-ok");
        System.Windows.Automation.AutomationProperties.SetAutomationId(cancel, "bz-ext-cancel");
        btns.Children.Add(cancel); btns.Children.Add(ok);
        root.Children.Add(btns);

        UIElement anchor = w.ExtensionsBtn.IsVisible ? w.ExtensionsBtn : w.AddressBox;
        var p = w.MakeFlyout(root, anchor);
        p.Closed += (_, _) => tcs.TrySetResult(false);
        ok.Click += (_, _) => { tcs.TrySetResult(true); p.IsOpen = false; };
        cancel.Click += (_, _) => { tcs.TrySetResult(false); p.IsOpen = false; };
        p.Opened += (_, _) => (trusted ? ok : cancel).Focus();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
        p.IsOpen = true;
        return tcs.Task;
    }

    /// <summary>Jautā "Pievienot paplašinājumu «X»?" un uzstāda. Avots tiek parādīts; ja tas nav jkdizains.lv – brīdinājums.</summary>
    public static async Task OfferAsync(Window owner, string path, string sourceUrl, Info? info = null)
    {
        info ??= Probe(path);
        if (info == null) { (owner as MainWindow)?.Toast(L.T("Tas nav paplašinājums: nav atrasts manifest.json")); return; }
        var host = Uri.TryCreate(sourceUrl, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? u.Host : "";
        var trusted = host is "jkdizains.lv" or "www.jkdizains.lv" || (host == "github.com" && u!.AbsolutePath.StartsWith("/Jazekss/", StringComparison.OrdinalIgnoreCase));
        var existing = App.S.Exts.FirstOrDefault(x => (x.Key.StartsWith("user:") || x.Key.StartsWith(ExtStore.Prefix)) && x.Value.Path.Length > 0 && x.Value.Name == info.Name).Key;
        var w = owner as MainWindow ?? App.LastActive;
        if (w == null || !await AskAsync(w, info, host.Length > 0 ? host : Path.GetFileName(path), trusted, existing != null)) return;
        var err = await Extensions.InstallAsync(path, existing, w.SecretMode);
        if (err != null) { w.Toast(err); return; }
        w.Toast(existing != null ? L.T("Atjaunināts: {0}", info.Name) : L.T("Uzstādīts: {0}", info.Name));
    }
}
