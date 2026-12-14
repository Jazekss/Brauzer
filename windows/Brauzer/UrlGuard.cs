using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Brauzer;

/// <summary>
/// URLguard (Jazekss/URLguard) – iebūvēts kā Chrome paplašinājums: brīdina par krāpnieciskām saitēm un lapām.
/// Pirmā versija nāk līdzi lietotnē (ext/URLguard_chrome.zip), jaunākās – no GitHub laidieniem (pārbauda kopā ar Brauzer atjauninājumiem).
/// Krāpnieku bāzi paplašinājums atjauno pats (parakstīta, ik 6 h).
/// </summary>
public static class UrlGuard
{
    public const string Id = "urlguard";
    const string Repo = "Jazekss/URLguard";
    static Settings S => App.S;

    /// <summary>Ja URLguard vēl nav uzstādīts (un lietotājs to nav noņēmis) – uzstāda līdzi nākušo versiju</summary>
    public static void EnsureLocal()
    {
        try
        {
            if (S.UrlguardRemoved) return;
            if (S.Exts.TryGetValue(Id, out var e) && e.Path.Length > 0 && Directory.Exists(e.Path)) return;
            var zip = Path.Combine(AppContext.BaseDirectory, "ext", "URLguard_chrome.zip");
            if (File.Exists(zip)) Install(File.ReadAllBytes(zip));
        }
        catch (Exception ex) { App.Log(ex); }
    }

    static string Install(byte[] zip)
    {
        Directory.CreateDirectory(Extensions.Dir);
        var target = Path.Combine(Extensions.Dir, "urlguard_" + DateTime.Now.Ticks.ToString()[^8..]);
        using (var ms = new MemoryStream(zip)) using (var z = new ZipArchive(ms)) z.ExtractToDirectory(target);
        var (n, v, d) = Extensions.ReadManifest(target);
        var old = S.Exts.TryGetValue(Id, out var e) ? e : null;
        S.Exts[Id] = new ExtPref { Path = target, Name = n, Version = v, Description = d, Normal = old?.Normal ?? true, Incognito = old?.Incognito ?? true, WvId = old?.WvId ?? "" };
        S.Save();
        return target;
    }

    static bool Newer(string a, string b)
    {
        int[] P(string s) => s.Split('.').Select(x => int.TryParse(x, out var n) ? n : 0).ToArray();
        var x = P(a); var y = P(b);
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var d = (i < x.Length ? x[i] : 0) - (i < y.Length ? y[i] : 0);
            if (d != 0) return d > 0;
        }
        return false;
    }

    /// <summary>Jaunāka URLguard versija GitHub laidienos → lejupielādē (pārbauda SHA-256) un nomaina</summary>
    public static async Task UpdateAsync()
    {
        try
        {
            if (S.UrlguardRemoved || !S.Exts.TryGetValue(Id, out var cur) || cur.Path.Length == 0) return;
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Brauzer");
            using var doc = JsonDocument.Parse(await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest"));
            foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                var m = Regex.Match(name, @"^URLguard_(\d+(?:\.\d+)+)_chrome.*\.zip$", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                if (!Newer(m.Groups[1].Value, cur.Version)) return;
                var bytes = await http.GetByteArrayAsync(a.GetProperty("browser_download_url").GetString());
                if (a.TryGetProperty("digest", out var dg) && dg.GetString() is { } digest && digest.StartsWith("sha256:")
                    && !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), digest[7..], StringComparison.OrdinalIgnoreCase)) return;
                var oldPath = cur.Path;
                await App.Current.Dispatcher.InvokeAsync(async () =>
                {
                    Install(bytes);
                    await Extensions.ReloadAsync(Id, oldPath);
                }).Task.Unwrap();
                return;
            }
        }
        catch (Exception ex) { App.Log(ex); }
    }
}
