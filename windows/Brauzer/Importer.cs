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

    /// <summary>Avota pārlūka grāmatzīme vai mape (Url == null – mape)</summary>
    public record Node(string Guid, string Title, string? Url, List<Node> Children);

    /// <summary>Importa / sinhronizācijas rezultāts</summary>
    public class Result
    {
        public string Browser = "";
        public string Key = "";
        public List<string> Added = new();
        /// <summary>Avotā izdzēsti ieraksti, kas Brauzer vēl ir (jautā lietotājam, vai noņemt)</summary>
        public List<Store.MapEntry> Gone = new();
        public int History;
        public bool First;
    }

    /// <summary>
    /// Importē vai sinhronizē. Pirmo reizi – viss tiek pievienots (mapē vai joslā, pēc izvēles).
    /// Vēlāk – Brauzer sakārtojums netiek aiztikts: pievieno tikai jaunos ierakstus, atjauno avotā pārdēvētos
    /// (ja Brauzer nosaukums nav mainīts), un atgriež avotā izdzēstos, lai lietotājs izlemj.
    /// </summary>
    public static Result Run(Source src, bool bookmarks, bool history, string mode)
    {
        var S = App.S;
        var imp = S.Imports.FirstOrDefault(i => i.Profile.Equals(src.Profile, StringComparison.OrdinalIgnoreCase));
        var key = src.Profile.ToLowerInvariant();
        var res = new Result { Browser = src.Name, Key = key, First = imp == null };
        Store.Batch(() =>
        {
            if (bookmarks)
            {
                var roots = src.Firefox ? FirefoxTree(src.Profile) : ChromiumTree(src.Profile);
                var map = Store.ImportMap(key);
                long root;
                if (mode == "bar") root = 0;
                else if (map.TryGetValue("__root__", out var rm) && long.TryParse(rm.Local, out var rid) && Store.FolderExists(rid)) root = rid;
                else if (imp != null && imp.Folder > 0 && Store.FolderExists(imp.Folder)) root = imp.Folder;
                else if (imp != null || map.Count > 0)
                {
                    // Lietotājs izdzēsa importa mapi (saturs pārgāja uz joslu) – jaunu mapi neveido, turpmāk viss joslā
                    root = 0; mode = "bar"; Store.DeleteMap(key, "__root__");
                }
                else root = Store.AddFolder(src.Name);
                if (mode != "bar") Store.SetMap(key, new Store.MapEntry("__root__", "folder", root.ToString(), src.Name));
                if (imp != null) imp.Folder = root;
                var seen = new HashSet<string> { "__root__" };
                var quiet = map.Count == 0; // pirmā reize – nav ko paziņot pa vienam
                foreach (var n in roots) Apply(key, n, root, map, seen, res, quiet);
                foreach (var m in map.Values)
                {
                    if (seen.Contains(m.Guid)) continue;
                    var exists = m.Kind == "folder" ? long.TryParse(m.Local, out var fid) && Store.FolderExists(fid) : Store.IsBookmarked(m.Local);
                    if (exists) res.Gone.Add(m); else Store.DeleteMap(key, m.Guid);
                }
                if (res.First) res.Added.Clear();
            }
            if (history) res.History = src.Firefox ? FirefoxHistory(src.Profile) : ChromiumHistory(src.Profile);
        });
        if (imp == null) S.Imports.Add(imp = new BrowserImport { Browser = src.Name, Profile = src.Profile });
        imp.History = history; imp.Bookmarks = bookmarks; imp.Mode = mode; imp.Last = DateTime.Now;
        if (mode == "bar") imp.Folder = 0;
        else if (Store.ImportMap(key).TryGetValue("__root__", out var r2) && long.TryParse(r2.Local, out var rf)) imp.Folder = rf;
        S.Save();
        return res;
    }

    static void Apply(string key, Node n, long parent, Dictionary<string, Store.MapEntry> map, HashSet<string> seen, Result res, bool quiet)
    {
        seen.Add(n.Guid);
        if (n.Url == null)
        {
            long id;
            if (map.TryGetValue(n.Guid, out var m))
            {
                // lietotājs mapi izdzēsa – neatjauno
                if (!long.TryParse(m.Local, out id) || Store.GetFolder(id) is not { } f) { foreach (var c in Flatten(n)) seen.Add(c.Guid); return; }
                if (n.Title != m.Title && (f.Name == m.Title || f.Name.Length == 0 && f.Orig == m.Title)) Store.UpdateFolder(id, n.Title, f.Glyph, f.Color);
            }
            else
            {
                // agrāk importēta (bez sasaistes) vai lietotāja mape ar tādu pašu nosaukumu – izmanto to
                id = Store.FindFolder(parent, n.Title) is { } ex && !map.Values.Any(x => x.Kind == "folder" && x.Local == ex.ToString()) ? ex : Store.AddFolder(n.Title, parent);
            }
            Store.SetMap(key, new Store.MapEntry(n.Guid, "folder", id.ToString(), n.Title));
            map[n.Guid] = new Store.MapEntry(n.Guid, "folder", id.ToString(), n.Title);
            foreach (var c in n.Children) Apply(key, c, id, map, seen, res, quiet);
            return;
        }
        var url = n.Url;
        if (map.TryGetValue(n.Guid, out var bm))
        {
            var local = Store.GetBookmark(bm.Local);
            if (local == null) return; // lietotājs izdzēsa – neatjauno
            if (bm.Local != url && !Store.IsBookmarked(url)) { Store.SetBookmarkUrl(bm.Local, url); local = Store.GetBookmark(url) ?? local; }
            if (n.Title != bm.Title && local.Title == bm.Title) Store.RenameBookmark(local.Url, n.Title);
            Store.SetMap(key, new Store.MapEntry(n.Guid, "bm", local.Url, n.Title));
            return;
        }
        if (!Store.IsBookmarked(url))
        {
            Store.AddBookmark(url, n.Title, null, parent);
            if (!quiet) res.Added.Add(n.Title.Length > 0 ? n.Title : url);
        }
        Store.SetMap(key, new Store.MapEntry(n.Guid, "bm", url, n.Title));
    }

    static IEnumerable<Node> Flatten(Node n) => new[] { n }.Concat(n.Children.SelectMany(Flatten));

    /// <summary>Lietotājs piekrita: noņem avotā izdzēstos</summary>
    public static void RemoveGone(Result r)
    {
        foreach (var m in r.Gone)
        {
            if (m.Kind == "bm") Store.DeleteBookmark(m.Local);
            else if (long.TryParse(m.Local, out var id)) Store.DeleteFolder(id);
            Store.DeleteMap(r.Key, m.Guid);
        }
    }

    /// <summary>Lietotājs atteicās: Brauzer tos patur kā savus (vairs nejautās)</summary>
    public static void KeepGone(Result r) { foreach (var m in r.Gone) Store.DeleteMap(r.Key, m.Guid); }

    /// <summary>Sinhronizē visus iepriekš importētos pārlūkus</summary>
    public static List<Result> SyncAll()
    {
        var list = new List<Result>();
        var sources = Find();
        foreach (var imp in App.S.Imports.ToList())
        {
            var src = sources.FirstOrDefault(s => s.Profile.Equals(imp.Profile, StringComparison.OrdinalIgnoreCase));
            if (src == null) continue;
            try { list.Add(Run(src, imp.Bookmarks, imp.History, imp.Mode)); } catch (Exception ex) { App.Log(ex); }
        }
        return list;
    }

    static bool Usable(string url) => url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || url.StartsWith("file:", StringComparison.OrdinalIgnoreCase);

    // ---------- Chromium ----------

    static List<Node> ChromiumTree(string profile)
    {
        var f = Path.Combine(profile, "Bookmarks");
        var res = new List<Node>();
        if (!File.Exists(f)) return res;
        using var doc = JsonDocument.Parse(File.ReadAllText(f));
        Node? Conv(JsonElement e, string path)
        {
            if (e.ValueKind != JsonValueKind.Object) return null;
            var type = e.TryGetProperty("type", out var t) ? t.GetString() : null;
            var name = e.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
            var guid = e.TryGetProperty("guid", out var g) && g.GetString() is { Length: > 0 } gs ? gs : e.TryGetProperty("id", out var id) ? "id:" + id.GetString() : path + "/" + name;
            if (type == "url")
            {
                var url = e.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                return Usable(url) ? new Node(guid, name, url, new()) : null;
            }
            if (type != "folder" || !e.TryGetProperty("children", out var ch)) return null;
            if (name.Contains("Trash", StringComparison.OrdinalIgnoreCase) || name.Equals("trash", StringComparison.OrdinalIgnoreCase)) return null;
            var kids = ch.EnumerateArray().Select((c, i) => Conv(c, path + "/" + name)).Where(x => x != null).Cast<Node>().ToList();
            return new Node(guid, name.Length > 0 ? name : "…", null, kids);
        }
        var roots = doc.RootElement.GetProperty("roots");
        foreach (var r in roots.EnumerateObject())
        {
            if (r.Name is "sync_transaction_version" or "trash") continue;
            var v = r.Value;
            if (r.Name == "bookmark_bar")
            {
                // joslas saturs – tieši importa vietā
                if (v.TryGetProperty("children", out var bar))
                    res.AddRange(bar.EnumerateArray().Select(c => Conv(c, "bar")).Where(x => x != null).Cast<Node>());
            }
            else if (v.TryGetProperty("type", out _))
            {
                if (Conv(v, "") is { } n && n.Children.Count > 0) res.Add(n);
            }
            else if (v.ValueKind == JsonValueKind.Object) // Opera: custom_root
                foreach (var x in v.EnumerateObject())
                    if (!x.Name.Contains("trash", StringComparison.OrdinalIgnoreCase) && Conv(x.Value, x.Name) is { } n && (n.Url != null || n.Children.Count > 0)) res.Add(n);
        }
        return res;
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

    // ---------- Ātrās saites ----------

    /// <summary>Jaunās cilnes saites no Chromium pārlūka: lietotāja paša pievienotās (Preferences → custom_links),
    /// citādi biežāk apmeklētās (Top Sites), kā pārlūks tās rāda jaunā cilnē.</summary>
    public static List<QuickLink> ChromiumQuickLinks(string profile, int max = 12)
    {
        var list = new List<QuickLink>();
        void Add(string? url, string? title)
        {
            if (string.IsNullOrWhiteSpace(url) || !(url.StartsWith("http://") || url.StartsWith("https://"))) return;
            if (list.Any(q => q.Url == url) || list.Count >= max) return;
            list.Add(new QuickLink { Url = url, Title = (title ?? "").Trim() });
        }
        try
        {
            var pf = Path.Combine(profile, "Preferences");
            if (File.Exists(pf))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(pf));
                if (doc.RootElement.TryGetProperty("custom_links", out var cl) && cl.ValueKind == JsonValueKind.Object
                    && cl.TryGetProperty("list", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    foreach (var x in arr.EnumerateArray())
                        Add(x.TryGetProperty("url", out var u) ? u.GetString() : null, x.TryGetProperty("title", out var t) ? t.GetString() : null);
            }
        }
        catch (Exception ex) { App.Log(ex); }
        if (list.Count > 0) return list;
        var copy = CopyDb(Path.Combine(profile, "Top Sites"));
        if (copy == null) return list;
        try
        {
            using var c = new SqliteConnection("Data Source=" + copy + ";Mode=ReadOnly;Pooling=False");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT url, title FROM top_sites ORDER BY url_rank";
            using var r = cmd.ExecuteReader();
            while (r.Read()) Add(r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1));
        }
        catch (Exception ex) { App.Log(ex); }
        finally { Cleanup(copy); }
        return list;
    }

    /// <summary>Pievieno ātrās saites (bez dublikātiem); atgriež pievienoto skaitu</summary>
    public static int AddQuickLinks(IEnumerable<QuickLink> links)
    {
        var n = 0;
        foreach (var q in links)
            if (!App.S.QuickLinks.Any(x => x.Url.TrimEnd('/').Equals(q.Url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))) { App.S.QuickLinks.Add(q); n++; }
        if (n > 0) StartPage.PinsChanged(false);
        return n;
    }

    // ---------- Paroles ----------

    /// <summary>Paroļu importa rezultāts. Locked – Chrome jaunā "app-bound" šifrēšana (v20), ko cita programma nevar atšifrēt.</summary>
    public record PwResult(int Added, int Same, int Locked);

    /// <summary>Paroles no Chromium pārlūka (Opera, Edge, Brave, Vivaldi, Yandex; Chrome – tikai vecākās).
    /// Atslēga glabājas "Local State" un ir šifrēta ar tā paša Windows lietotāja DPAPI, tāpēc atšifrēt var tikai šis lietotājs.</summary>
    public static PwResult ChromiumPasswords(string profile, bool secret)
    {
        byte[]? key = null;
        foreach (var ls in new[] { Path.Combine(profile, "Local State"), Path.Combine(Path.GetDirectoryName(profile) ?? profile, "Local State") })
        {
            if (!File.Exists(ls)) continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(ls));
                var enc = Convert.FromBase64String(doc.RootElement.GetProperty("os_crypt").GetProperty("encrypted_key").GetString()!);
                key = System.Security.Cryptography.ProtectedData.Unprotect(enc[5..], null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
                break;
            }
            catch { }
        }
        var copy = CopyDb(Path.Combine(profile, "Login Data"));
        if (copy == null) return new(0, 0, 0);
        int added = 0, same = 0, locked = 0;
        try
        {
            using var c = new SqliteConnection("Data Source=" + copy + ";Mode=ReadOnly;Pooling=False");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT origin_url, username_value, password_value FROM logins WHERE blacklisted_by_user = 0";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                if (r.IsDBNull(2)) continue;
                var blob = (byte[])r[2];
                string? pass = null;
                try
                {
                    if (blob.Length > 3 + 12 + 16 && blob[0] == 'v' && (blob[1] == '1') && key != null)
                    {
                        var nonce = blob[3..15]; var tag = blob[^16..]; var ct = blob[15..^16];
                        var plain = new byte[ct.Length];
                        using var gcm = new System.Security.Cryptography.AesGcm(key, 16);
                        gcm.Decrypt(nonce, ct, tag, plain);
                        pass = System.Text.Encoding.UTF8.GetString(plain);
                    }
                    else if (blob.Length > 3 && blob[0] == 'v' && blob[1] == '2') { locked++; continue; }
                    else pass = System.Text.Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(blob, null, System.Security.Cryptography.DataProtectionScope.CurrentUser));
                }
                catch { locked++; continue; }
                if (AddPassword(r.IsDBNull(0) ? "" : r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), pass, secret)) added++; else same++;
            }
        }
        finally { Cleanup(copy); }
        return new(added, same, locked);
    }

    /// <summary>Paroles no CSV (Chrome/Edge/Opera/Firefox/Bitwarden u.c. eksports): kolonnas url, username, password.</summary>
    public static PwResult CsvPasswords(string file, bool secret)
    {
        var rows = ParseCsv(File.ReadAllText(file));
        if (rows.Count < 2) return new(0, 0, 0);
        var head = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Col(params string[] names) { foreach (var n in names) { var i = head.IndexOf(n); if (i >= 0) return i; } return -1; }
        int cu = Col("url", "origin", "login_uri", "website", "web site"), cn = Col("username", "login_username", "login", "user", "user name", "email"), cp = Col("password", "login_password");
        if (cu < 0 || cp < 0) throw new InvalidDataException(L.T("Failā nav kolonnu «url» un «password»"));
        int added = 0, same = 0;
        foreach (var row in rows.Skip(1))
        {
            string Get(int i) => i >= 0 && i < row.Count ? row[i] : "";
            if (Get(cp).Length == 0) continue;
            if (AddPassword(Get(cu), Get(cn), Get(cp), secret)) added++; else same++;
        }
        return new(added, same, 0);
    }

    /// <summary>Pievieno, ja tādas vēl nav. Esošu (tās pašas vietnes un lietotāja) neaizstāj – Brauzer saglabātā ir jaunāka.</summary>
    static bool AddPassword(string url, string user, string pass, bool secret)
    {
        if (pass.Length == 0 || pass.Length > 500) return false;
        if (!url.Contains("://")) url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http") || u.Host.Length == 0) return false;
        if (user.Length > 200) user = user[..200];
        if (Store.PasswordsFor(u.Host, secret).Any(c => c.User == user)) return false;
        Store.SavePassword(u.Host, user, pass, secret);
        return true;
    }

    static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>(); var row = new List<string>(); var f = new System.Text.StringBuilder(); var q = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (q)
            {
                if (ch == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { f.Append('"'); i++; } else q = false; }
                else f.Append(ch);
            }
            else if (ch == '"') q = true;
            else if (ch == ',') { row.Add(f.ToString()); f.Clear(); }
            else if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(f.ToString()); f.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = new List<string>();
            }
            else if (ch != '\uFEFF') f.Append(ch);
        }
        if (f.Length > 0 || row.Count > 0) { row.Add(f.ToString()); rows.Add(row); }
        return rows;
    }

    // ---------- Firefox ----------

    static List<Node> FirefoxTree(string profile)
    {
        var copy = CopyDb(Path.Combine(profile, "places.sqlite"));
        var res = new List<Node>();
        if (copy == null) return res;
        try
        {
            using var c = new SqliteConnection("Data Source=" + copy + ";Mode=ReadOnly;Pooling=False");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT b.id, b.type, b.parent, COALESCE(b.title, ''), COALESCE(p.url, ''), COALESCE(b.guid, '') FROM moz_bookmarks b LEFT JOIN moz_places p ON p.id = b.fk ORDER BY b.parent, b.position";
            var items = new List<(long Id, int Type, long Parent, string Title, string Url, string Guid)>();
            using (var r = cmd.ExecuteReader()) while (r.Read()) items.Add((r.GetInt64(0), r.GetInt32(1), r.GetInt64(2), r.GetString(3), r.GetString(4), r.GetString(5)));
            var byParent = items.ToLookup(i => i.Parent);
            List<Node> Kids(long parent) => byParent[parent].Select(i =>
                i.Type == 1 ? (Usable(i.Url) ? new Node(i.Guid.Length > 0 ? i.Guid : "ff:" + i.Id, i.Title, i.Url, new()) : null)
                : i.Type == 2 ? new Node(i.Guid.Length > 0 ? i.Guid : "ff:" + i.Id, i.Title.Length > 0 ? i.Title : "…", null, Kids(i.Id)) : null)
                .Where(n => n != null).Cast<Node>().ToList();
            // Firefox saknes: rīkjosla – tieši importa vietā; izvēlne, citas, mobilās – kā mapes
            foreach (var root in byParent[1])
            {
                var kids = Kids(root.Id);
                if (root.Title == "toolbar" || root.Guid == "toolbar_____") res.AddRange(kids);
                else if (kids.Count > 0)
                {
                    var name = root.Guid switch { "menu________" => "Bookmarks Menu", "unfiled_____" => "Other Bookmarks", "mobile______" => "Mobile Bookmarks", _ => root.Title };
                    res.Add(new Node(root.Guid.Length > 0 ? root.Guid : "ff:" + root.Id, name, null, kids));
                }
            }
        }
        finally { Cleanup(copy); }
        return res;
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
