using System.IO;
using System.IO.Compression;
using System.Windows;

namespace Brauzer;

/// <summary>
/// Lejupielādēts .zip / .crx, kurā ir manifest.json, ir paplašinājums: Brauzer piedāvā to pievienot.
/// Nekas netiek uzstādīts bez lietotāja apstiprinājuma; ja tāds paplašinājums jau ir, to aizstāj (nevis dublē).
/// </summary>
public static class ExtFile
{
    public record Info(string Name, string Version, string Desc);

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
                return n.Length == 0 ? null : new Info(n, v, d);
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
        catch { return null; }
    }

    /// <summary>Jautā "Pievienot paplašinājumu «X»?" un uzstāda. Avots tiek parādīts; ja tas nav jkdizains.lv – brīdinājums.</summary>
    public static async Task OfferAsync(Window owner, string path, string sourceUrl, Info? info = null)
    {
        info ??= Probe(path);
        if (info == null) { (owner as MainWindow)?.Toast(L.T("Tas nav paplašinājums: nav atrasts manifest.json")); return; }
        var host = Uri.TryCreate(sourceUrl, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? u.Host : "";
        var trusted = host is "jkdizains.lv" or "www.jkdizains.lv" || (host == "github.com" && u!.AbsolutePath.StartsWith("/Jazekss/", StringComparison.OrdinalIgnoreCase));
        var existing = App.S.Exts.FirstOrDefault(x => (x.Key.StartsWith("user:") || x.Key.StartsWith(ExtStore.Prefix)) && x.Value.Path.Length > 0 && x.Value.Name == info.Name).Key;
        var msg = (existing != null ? L.T("Aizstāt paplašinājumu «{0}» ar versiju {1}?", info.Name, info.Version) : L.T("Pievienot paplašinājumu «{0}» {1}?", info.Name, info.Version))
                  + (info.Desc.Length > 0 ? "\n\n" + info.Desc : "")
                  + "\n\n" + L.T("Fails: {0}", Path.GetFileName(path))
                  + (host.Length > 0 ? "\n" + L.T("Avots: {0}", host) : "");
        if (!trusted) msg += "\n\n" + L.T("Šis paplašinājums nav no Brauzer paplašinājumu veikala. Pievieno tikai tad, ja uzticies avotam – paplašinājums var redzēt un mainīt lapas, kuras atver.");
        if (MessageBox.Show(owner, msg, "Brauzer", MessageBoxButton.YesNo, trusted ? MessageBoxImage.Question : MessageBoxImage.Warning, trusted ? MessageBoxResult.Yes : MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var err = await Extensions.InstallAsync(path, existing);
        if (err != null) { MessageBox.Show(owner, err, "Brauzer", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        (owner as MainWindow)?.Toast(existing != null ? L.T("Atjaunināts: {0}", info.Name) : L.T("Uzstādīts: {0}", info.Name));
    }
}
