using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Brauzer;

/// <summary>
/// Grāmatzīmju un vēstures imports no citiem pārlūkiem (Chromium pārlūki: Opera GX, Opera, Chrome, Edge, Brave, Vivaldi, Yandex; un Firefox).
/// Importētās grāmatzīmes nonāk mapē ar pārlūka nosaukumu; "Sinhronizēt" šo mapi pārbūvē no jauna (izmaiņas citā pārlūkā parādās šeit).
/// </summary>
public static class Importer
{
    public record Source(string Name, string Browser, string Profile, bool Firefox);

    public static List<Source> Find()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var list = new List<Source>();
        (string Name, string Dir)[] chromium =
        {
            ("Opera GX", Path.Combine(roam, "Opera Software", "Opera GX Stable")),
            ("Opera", Path.Combine(roam, "Opera Software", "Opera Stable")),
            ("Chrome", Path.Combine(local, "Google", "Chrome", "User Data")),
            ("Edge", Path.Combine(local, "Microsoft", "Edge", "User Data")),
            ("Brave", Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data")),
            ("Vivaldi", Path.Combine(local, "Vivaldi", "User Data")),
            ("Yandex", Path.Combine(local, "Yandex", "YandexBrowser", "User Data")),
        };
        foreach (var (name, dir) in chromium)
        {
            if (!Directory.Exists(dir)) continue;
            var names = ProfileNames(dir);
            var dirs = new List<string> { dir };
            try { dirs.AddRange(Directory.GetDirectories(dir).Where(d => Path.GetFileName(d) is "Default" || Path.GetFileName(d).StartsWith("Profile "))); } catch { }
            foreach (var d in dirs)
            {
                if (!File.Exists(Path.Combine(d, "Bookmarks")) && !File.Exists(Path.Combine(d, "History"))) continue;
                var key = Path.GetFileName(d);
                var shown = d == dir || key == "Default" ? name : name + " – " + names.GetValueOrDefault(key, key);
                if (list.Any(x => x.Name == shown)) continue;
                list.Add(new Source(shown, name, d, false));
            }
        }
        var ff = Path.Combine(roam, "Mozilla", "Firefox", "Profiles");
        if (Directory.Exists(ff))
            foreach (var d in Directory.GetDirectories(ff).Where(d => File.Exists(Path.Combine(d, "places.sqlite"))))
            {
                var n = Path.GetFileName(d);
                list.Add(new Source(n.Contains("default-release") ? "Firefox" : "Firefox – " + n[(n.IndexOf('.') + 1)..], "Firefox", d, true));
            }
        return list;
    }

    /// <summary>Chromium profilu nosaukumi no "Local State"</summary>
    static Dictionary<string, string> ProfileNames(string userData)
    {
        var map = new Dictionary<string, string>();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(userData, "Local State")));
            foreach (var p in doc.RootElement.GetProperty("profile").GetProperty("info_cache").EnumerateObject())
                if (p.Value.TryGetProperty("name", out var n)) map[p.Name] = n.GetString() ?? p.Name;
        }
        catch { }
        return map;
    }

    /// <summary>Importē (vai sinhronizē) avotu. Atgriež (grāmatzīmes, vēstures ieraksti).</summary>
    public static (int Bookmarks, int History) Run(Source src, bool history)
    {
        var S = App.S;
        var imp = S.Imports.FirstOrDefault(i => i.Profile.Equals(src.Profile, StringComparison.OrdinalIgnoreCase));
        long folder;
        if (imp != null && Store.FolderExists(imp.Folder)) { folder = imp.Folder; Store.ClearFolder(folder); }
        else folder = Store.AddFolder(src.Name);
        var tree = new HashSet<long> { folder };
        int bm = 0, hi = 0;
        Store.Batch(() =>
        {
            bm = src.Firefox ? FirefoxBookmarks(src.Profile, folder, tree) : ChromiumBookmarks(src.Profile, folder, tree);
            if (history) hi = src.Firefox ? FirefoxHistory(src.Profile) : ChromiumHistory(src.Profile);
        });
        if (imp == null) S.Imports.Add(imp = new BrowserImport { Browser = src.Name, Profile = src.Profile });
        imp.Folder = folder; imp.History = history; imp.Last = DateTime.Now;
        S.Save();
        return (bm, hi);
    }

    /// <summary>Sinhronizē visus iepriekš importētos pārlūkus</summary>
    public static int SyncAll()
    {
        var n = 0;
        foreach (var imp in App.S.Imports.ToList())
        {
            var src = Find().FirstOrDefault(s => s.Profile.Equals(imp.Profile, StringComparison.OrdinalIgnoreCase));
            if (src == null) continue;
            try { Run(src, imp.History); n++; } catch (Exception ex) { App.Log(ex); }
        }
        return n;
    }

    // Grāmatzīme, kas jau ir citur Brauzer grāmatzīmēs (lietotāja paša), netiek pārvietota
    static bool Add(string url, string title, long folder, HashSet<long> tree)
    {
        if (string.IsNullOrWhiteSpace(url) || !(url.StartsWith("http") || url.StartsWith("file:"))) return false;
        var at = Store.BookmarkFolder(url);
        if (at != null && !tree.Contains(at.Value)) return false;
        Store.AddBookmark(url, title, null, folder);
        return true;
    }

    // ---------- Chromium ----------

    static int ChromiumBookmarks(string profile, long folder, HashSet<long> tree)
    {
        var f = Path.Combine(profile, "Bookmarks");
        if (!File.Exists(f)) return 0;
        using var doc = JsonDocument.Parse(File.ReadAllText(f));
        var n = 0;
        void Node(JsonElement e, long parent)
        {
            if (e.ValueKind != JsonValueKind.Object) return;
            var type = e.TryGetProperty("type", out var t) ? t.GetString() : null;
            var name = e.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
            if (type == "url") { if (Add(e.GetProperty("url").GetString() ?? "", name, parent, tree)) n++; }
            else if (type == "folder" && e.TryGetProperty("children", out var ch))
            {
                if (name.Contains("Trash", StringComparison.OrdinalIgnoreCase)) return;
                var id = Store.AddFolder(name.Length > 0 ? name : "…", parent);
                tree.Add(id);
                foreach (var c in ch.EnumerateArray()) Node(c, id);
            }
        }
        var roots = doc.RootElement.GetProperty("roots");
        foreach (var r in roots.EnumerateObject())
        {
            if (r.Name is "sync_transaction_version" or "trash") continue;
            var v = r.Value;
            if (r.Name == "bookmark_bar" && v.TryGetProperty("children", out var bar)) { foreach (var c in bar.EnumerateArray()) Node(c, folder); }
            else if (v.TryGetProperty("type", out _)) { if (v.TryGetProperty("children", out var ch) && ch.GetArrayLength() > 0) Node(v, folder); }
            else if (v.ValueKind == JsonValueKind.Object) foreach (var x in v.EnumerateObject()) Node(x.Value, folder); // Opera: custom_root
        }
        return n;
    }

    /// <summary>Pārlūka datubāze var būt slēgta (pārlūks atvērts) – strādā ar kopiju</summary>
    static string? CopyDb(string file)
    {
        if (!File.Exists(file)) return null;
        var tmp = Path.Combine(Path.GetTempPath(), "brauzer_import_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        var dst = Path.Combine(tmp, Path.GetFileName(file));
        using (var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var o = File.Create(dst)) src.CopyTo(o);
        if (File.Exists(file + "-wal"))
            using (var src = new FileStream(file + "-wal", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var o = File.Create(dst + "-wal")) src.CopyTo(o);
        return dst;
    }

    static void Cleanup(string? copy) { try { if (copy != null) Directory.Delete(Path.GetDirectoryName(copy)!, true); } catch { } }

    static long Since => Store.Now() - 30L * 86400_000;

    static int ChromiumHistory(string profile)
    {
        var copy = CopyDb(Path.Combine(profile, "History"));
        if (copy == null) return 0;
        var n = 0;
        try
        {
            using var c = new SqliteConnection("Data Source=" + copy + ";Mode=ReadOnly;Pooling=False");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT url, title, visit_count, last_visit_time FROM urls WHERE hidden = 0 ORDER BY last_visit_time DESC LIMIT 5000";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var last = r.GetInt64(3) / 1000 - 11644473600000L; // mikrosekundes kopš 1601 → ms kopš 1970
                if (last < Since) break;
                Store.ImportVisit(r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), r.GetInt32(2), last);
                n++;
            }
        }
        finally { Cleanup(copy); }
        return n;
    }

    // ---------- Firefox ----------

    static int FirefoxBookmarks(string profile, long folder, HashSet<long> tree)
    {
        var copy = CopyDb(Path.Combine(profile, "places.sqlite"));
        if (copy == null) return 0;
        var n = 0;
        try
        {
            using var c = new SqliteConnection("Data Source=" + copy + ";Mode=ReadOnly;Pooling=False");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT b.id, b.type, b.parent, COALESCE(b.title, ''), COALESCE(p.url, '') FROM moz_bookmarks b LEFT JOIN moz_places p ON p.id = b.fk ORDER BY b.parent, b.position";
            var items = new List<(long Id, int Type, long Parent, string Title, string Url)>();
            using (var r = cmd.ExecuteReader()) while (r.Read()) items.Add((r.GetInt64(0), r.GetInt32(1), r.GetInt64(2), r.GetString(3), r.GetString(4)));
            var byParent = items.ToLookup(i => i.Parent);
            void Walk(long ffParent, long target)
            {
                foreach (var i in byParent[ffParent])
                {
                    if (i.Type == 1) { if (Add(i.Url, i.Title, target, tree)) n++; }
                    else if (i.Type == 2)
                    {
                        // Firefox saknes (rīkjosla, izvēlne, citas) – rīkjoslas saturs tieši importa mapē
                        var into = ffParent == 1 && i.Title == "toolbar" ? target : Store.AddFolder(i.Title.Length > 0 ? i.Title : "…", target);
                        tree.Add(into);
                        Walk(i.Id, into);
                    }
                }
            }
            Walk(1, folder);
        }
        finally { Cleanup(copy); }
        return n;
    }

    static int FirefoxHistory(string profile)
    {
        var copy = CopyDb(Path.Combine(profile, "places.sqlite"));
        if (copy == null) return 0;
        var n = 0;
        try
        {
            using var c = new SqliteConnection("Data Source=" + copy + ";Mode=ReadOnly;Pooling=False");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT url, COALESCE(title, ''), visit_count, last_visit_date FROM moz_places WHERE last_visit_date IS NOT NULL AND hidden = 0 ORDER BY last_visit_date DESC LIMIT 5000";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var last = r.GetInt64(3) / 1000;
                if (last < Since) break;
                Store.ImportVisit(r.GetString(0), r.GetString(1), r.GetInt32(2), last);
                n++;
            }
        }
        finally { Cleanup(copy); }
        return n;
    }
}
