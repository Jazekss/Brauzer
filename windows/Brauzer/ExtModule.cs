using System.IO;
using System.Runtime.Loader;
using System.Security.Cryptography;

namespace Brauzer;

/// <summary>Konvertētāja modulis (veikala paplašinājums «converter»)</summary>
public interface IConverter
{
    void Pick(MainWindow w);
    void Files(MainWindow w, IEnumerable<string> files);
    void Image(MainWindow w, BrowserTab t, string url);
    /// <summary>Video/audio elements lapā; src var būt arī atskaņotāja «blob:»</summary>
    void Element(MainWindow w, BrowserTab t, string kind, string src);
    void Media(MainWindow w, BrowserTab t, string url, string kind, string label);
}

/// <summary>
/// Veikala paplašinājums ar programmas moduli. Modulis darbojas ar pilnām Brauzer tiesībām, tāpēc tiek ielādēts TIKAI tad,
/// ja tā SHA-256 ir zemāk sarakstā – svešs vai izmainīts fails netiek palaists. Ielādē pirmajā lietošanas reizē, ne startējot.
/// </summary>
public static class Converter
{
    public const string Id = ExtStore.Prefix + "converter";
    /// <summary>Atļautie moduļi (aizpilda store-ext/converter/build.ps1)</summary>
    static readonly string[] Allowed =
    {
        "987b67f53f6db1df9b0a8a1c15470209a62de33affc5744bff461d8841a755dc", // 1.0.0
    };

    static readonly string[] Images = { ".jpg", ".jpeg", ".jfif", ".png", ".webp", ".avif", ".gif", ".bmp", ".svg", ".ico", ".heic", ".heif", ".tif", ".tiff" };
    static readonly string[] Medias = { ".mp4", ".m4v", ".mov", ".webm", ".mkv", ".avi", ".wmv", ".ts", ".3gp", ".mp3", ".m4a", ".aac", ".wav", ".flac", ".ogg", ".oga", ".opus", ".wma" };
    public static bool IsImage(string path) => Images.Contains(Path.GetExtension(path).ToLowerInvariant());
    public static bool IsMedia(string path) => Medias.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Uzstādīts un ieslēgts šajā režīmā</summary>
    public static bool On(bool incognito) => App.S.Exts.TryGetValue(Id, out var e) && e.Path.Length > 0 && (incognito ? e.Incognito : e.Normal);

    static (string Sha, IConverter Mod)? loaded;

    /// <summary>Izpilda darbību modulī; ja tas nav derīgs, pasaka, ko darīt</summary>
    public static void Run(MainWindow w, Action<IConverter> act)
    {
        try
        {
            if (!App.S.Exts.TryGetValue(Id, out var e) || e.Path.Length == 0) return;
            var data = File.ReadAllBytes(Path.Combine(e.Path, "Brauzer.Converter.dll"));
            var sha = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
            if (!Allowed.Contains(sha)) { w.Toast(L.T("Konvertētāja versija neder šim Brauzer – atjaunini to paplašinājumu veikalā")); return; }
            if (loaded?.Sha != sha)
            {
                // no atmiņas, nevis faila – lai paplašinājumu var noņemt un atjaunināt, kamēr Brauzer strādā
                var asm = new AssemblyLoadContext("converter-" + sha[..8]).LoadFromStream(new MemoryStream(data));
                var type = asm.GetTypes().First(t => typeof(IConverter).IsAssignableFrom(t) && !t.IsInterface);
                loaded = (sha, (IConverter)Activator.CreateInstance(type)!);
            }
            act(loaded!.Value.Mod);
        }
        catch (Exception ex) { App.Log(ex); w.Toast(L.T("Neizdevās: {0}", ex.Message)); }
    }
}
