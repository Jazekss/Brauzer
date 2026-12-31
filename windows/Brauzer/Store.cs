using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Brauzer;

public record HistoryItem(string Url, string Title, long Last, int Visits, string Dev = "", string DevName = "");
public record Bookmark(string Url, string Title, long Ts, long Folder = 0, double Pos = 0, byte[]? Icon = null, string Orig = "", string Glyph = "")
{
    /// <summary>Rādāmais nosaukums: pārdēvētais, ja tukšs – sākotnējais (piem. importētais), citādi adrese</summary>
    public string Name => Title.Length > 0 ? Title : Orig.Length > 0 ? Orig : Url;
}
public record BmFolder(long Id, string Name, long Parent, double Pos, string Glyph, string Color, string Orig = "")
{
    public string Label => Name.Length > 0 ? Name : Orig.Length > 0 ? Orig : "…";
}
public record DownloadItem(long Id, string Url, string Path, long Size, long Started, long Ended, int State);
public record Watch(string Url, string Title, string Hash, long Checked, bool Changed);
public record Credential(string Host, string User, string Pass, bool Secret = false);

/// <summary>
/// Vēsture, grāmatzīmes un paroles: %LOCALAPPDATA%\JKapps\Brauzer\brauzer.db (SQLite).
/// Paroles šifrētas ar Windows DPAPI (atšifrēt var tikai šis Windows lietotājs).
/// Inkognito cilnes šeit neko neraksta.
/// </summary>
public static class Store
{
    static readonly string DbPath = Path.Combine(Settings.Root, "brauzer.db");
    static readonly object Lock = new();
    static SqliteConnection? db;
    const long HistoryDays = 30;

    static SqliteConnection Db
    {
        get
        {
            if (db != null) return db;
            Directory.CreateDirectory(Settings.Root);
            db = new SqliteConnection("Data Source=" + DbPath);
            db.Open();
            Exec("PRAGMA journal_mode=WAL");
            Exec(@"CREATE TABLE IF NOT EXISTS history(url TEXT PRIMARY KEY, title TEXT, host TEXT, visits INTEGER, last INTEGER);
                   CREATE INDEX IF NOT EXISTS history_last ON history(last);
                   CREATE TABLE IF NOT EXISTS bookmarks(url TEXT PRIMARY KEY, title TEXT, ts INTEGER);
                   CREATE TABLE IF NOT EXISTS passwords(host TEXT, user TEXT, enc BLOB, ts INTEGER, PRIMARY KEY(host, user));
                   CREATE TABLE IF NOT EXISTS secret_passwords(host TEXT, user TEXT, enc BLOB, ts INTEGER, PRIMARY KEY(host, user));
                   CREATE TABLE IF NOT EXISTS folders(id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT, parent INTEGER DEFAULT 0, pos REAL DEFAULT 0, glyph TEXT DEFAULT '', color TEXT DEFAULT '');
                   CREATE TABLE IF NOT EXISTS downloads(id INTEGER PRIMARY KEY AUTOINCREMENT, url TEXT, path TEXT, size INTEGER, started INTEGER, ended INTEGER, state INTEGER);
                   CREATE TABLE IF NOT EXISTS watches(url TEXT PRIMARY KEY, title TEXT, hash TEXT, checked INTEGER, changed INTEGER DEFAULT 0);");
            // Vecākai datubāzei pievieno jaunās kolonnas
            var cols = Query("PRAGMA table_info(bookmarks)", r => r.GetString(1));
            if (!cols.Contains("folder")) Exec("ALTER TABLE bookmarks ADD COLUMN folder INTEGER DEFAULT 0");
            if (!cols.Contains("pos")) Exec("ALTER TABLE bookmarks ADD COLUMN pos REAL DEFAULT 0");
            if (!cols.Contains("icon")) Exec("ALTER TABLE bookmarks ADD COLUMN icon BLOB");
            if (!cols.Contains("orig")) Exec("ALTER TABLE bookmarks ADD COLUMN orig TEXT DEFAULT ''");
            if (!cols.Contains("glyph")) Exec("ALTER TABLE bookmarks ADD COLUMN glyph TEXT DEFAULT ''"); // sava ikona (svg:<id>), tukšs – vietnes ikona
            if (!Query("PRAGMA table_info(folders)", r => r.GetString(1)).Contains("orig")) Exec("ALTER TABLE folders ADD COLUMN orig TEXT DEFAULT ''");
            // vēstures ieraksts no citas ierīces (sinhronizācija): dev – ierīces id, dn – nosaukums; tukšs – šī ierīce
            var hcols = Query("PRAGMA table_info(history)", r => r.GetString(1));
            if (!hcols.Contains("dev")) Exec("ALTER TABLE history ADD COLUMN dev TEXT DEFAULT ''");
            if (!hcols.Contains("dn")) Exec("ALTER TABLE history ADD COLUMN dn TEXT DEFAULT ''");
            Exec("CREATE TABLE IF NOT EXISTS import_map(imp TEXT, guid TEXT, kind TEXT, local TEXT, title TEXT, PRIMARY KEY(imp, guid))");
            Exec("DELETE FROM history WHERE last < $t", ("$t", Now() - HistoryDays * 86400_000L));
            return db;
        }
    }

    public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    static int Exec(string sql, params (string, object?)[] args)
    {
        lock (Lock)
        {
            using var c = Db.CreateCommand();
            c.CommandText = sql;
            foreach (var (k, v) in args) c.Parameters.AddWithValue(k, v ?? DBNull.Value);
            return c.ExecuteNonQuery();
        }
    }

    static List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string, object?)[] args)
    {
        lock (Lock)
        {
            using var c = Db.CreateCommand();
            c.CommandText = sql;
            foreach (var (k, v) in args) c.Parameters.AddWithValue(k, v ?? DBNull.Value);
            using var r = c.ExecuteReader();
            var list = new List<T>();
            while (r.Read()) list.Add(map(r));
            return list;
        }
    }

    // ---------- Vēsture ----------
    // Slepenajam režīmam sava vēsture: katrs ieraksts šifrēts (DPAPI), atslēga – adreses jaucējkods,
    // tāpēc datubāzē nav redzamas ne adreses, ne nosaukumi. Atmiņā ielādējas tikai slepenajā režīmā.

    record SecretVisit(string Url, string Title, int Visits, long Last);
    static Dictionary<string, SecretVisit>? secretHist;

    static string HashKey(string url) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("bz:" + url)))[..32];

    static Dictionary<string, SecretVisit> SecretHist
    {
        get
        {
            if (secretHist != null) return secretHist;
            Exec("CREATE TABLE IF NOT EXISTS secret_history(k TEXT PRIMARY KEY, enc BLOB, last INTEGER)");
            Exec("DELETE FROM secret_history WHERE last < $t", ("$t", Now() - HistoryDays * 86400_000L));
            var d = new Dictionary<string, SecretVisit>();
            foreach (var b in Query("SELECT enc FROM secret_history", r => (byte[])r[0]))
                try { var v = JsonSerializer.Deserialize<SecretVisit>(Dec(b)); if (v != null) d[v.Url] = v; } catch { }
            return secretHist = d;
        }
    }

    static void SaveSecretVisit(SecretVisit v)
    {
        lock (Lock) SecretHist[v.Url] = v;
        Exec("INSERT OR REPLACE INTO secret_history(k, enc, last) VALUES($k, $e, $l)", ("$k", HashKey(v.Url)), ("$e", Enc(JsonSerializer.Serialize(v))), ("$l", v.Last));
    }

    // ---------- Vietņu ikonu kešs (lai atjaunotās un vēl neielādētās cilnes rāda ikonu) ----------
    // Parastajā režīmā pēc vietnes; slepenajā – atslēga ir jaucējkods un ikona šifrēta (nekas neatklāj vietni)
    static readonly Dictionary<string, byte[]?> iconCache = new();
    static bool iconTables;
    static void IconTables()
    {
        if (iconTables) return; iconTables = true;
        Exec("CREATE TABLE IF NOT EXISTS icons(host TEXT PRIMARY KEY, png BLOB, ts INTEGER)");
        Exec("CREATE TABLE IF NOT EXISTS secret_icons(k TEXT PRIMARY KEY, enc BLOB, ts INTEGER)");
        Exec("DELETE FROM icons WHERE ts < $t", ("$t", Now() - 90 * 86400_000L));
        Exec("DELETE FROM secret_icons WHERE ts < $t", ("$t", Now() - 90 * 86400_000L));
    }
    public static void SaveIcon(string host, byte[] png, bool secret = false)
    {
        if (host.Length == 0 || png.Length == 0 || png.Length > 200_000) return;
        var key = (secret ? "s:" : "n:") + host;
        lock (Lock) { if (iconCache.TryGetValue(key, out var old) && old != null && old.AsSpan().SequenceEqual(png)) return; iconCache[key] = png; }
        try
        {
            IconTables();
            if (secret) Exec("INSERT OR REPLACE INTO secret_icons(k, enc, ts) VALUES($k, $e, $n)", ("$k", HashKey("icon:" + host)), ("$e", Enc(Convert.ToBase64String(png))), ("$n", Now()));
            else Exec("INSERT OR REPLACE INTO icons(host, png, ts) VALUES($h, $p, $n)", ("$h", host), ("$p", png), ("$n", Now()));
        }
        catch { }
    }
    public static byte[]? IconFor(string host, bool secret = false)
    {
        if (host.Length == 0) return null;
        var key = (secret ? "s:" : "n:") + host;
        lock (Lock) if (iconCache.TryGetValue(key, out var c)) return c;
        byte[]? png = null;
        try
        {
            IconTables();
            if (secret)
            {
                var e = Query("SELECT enc FROM secret_icons WHERE k = $k", r => (byte[])r[0], ("$k", HashKey("icon:" + host))).FirstOrDefault();
                if (e != null) png = Convert.FromBase64String(Dec(e));
            }
            else png = Query("SELECT png FROM icons WHERE host = $h", r => (byte[])r[0], ("$h", host)).FirstOrDefault();
            if (png == null && !secret) png = Query("SELECT icon FROM bookmarks WHERE icon IS NOT NULL AND url LIKE $u LIMIT 1", r => (byte[])r[0], ("$u", "%://" + host + "/%")).FirstOrDefault();
        }
        catch { }
        lock (Lock) iconCache[key] = png;
        return png;
    }

    static List<SecretVisit> SecretList() { lock (Lock) return SecretHist.Values.ToList(); }

    public static void AddVisit(string url, string title, bool secret = false)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return;
        if (secret)
        {
            SecretVisit? old; lock (Lock) SecretHist.TryGetValue(url, out old);
            SaveSecretVisit(new SecretVisit(url, string.IsNullOrEmpty(title) ? old?.Title ?? "" : title, (old?.Visits ?? 0) + 1, Now()));
            return;
        }
        Exec(@"INSERT INTO history(url, title, host, visits, last) VALUES($u, $t, $h, 1, $n)
               ON CONFLICT(url) DO UPDATE SET visits = visits + 1, last = $n, dev = '', dn = '', title = CASE WHEN $t <> '' THEN $t ELSE title END",
            ("$u", url), ("$t", title ?? ""), ("$h", u.Host), ("$n", Now()));
    }

    public static void SetTitle(string url, string title, bool secret = false)
    {
        if (string.IsNullOrWhiteSpace(title)) return;
        if (secret)
        {
            SecretVisit? old; lock (Lock) SecretHist.TryGetValue(url, out old);
            if (old != null && old.Title != title) SaveSecretVisit(old with { Title = title });
            return;
        }
        Exec("UPDATE history SET title = $t WHERE url = $u", ("$u", url), ("$t", title));
    }

    static bool Match(SecretVisit v, string q) => q == "" || v.Url.Contains(q, StringComparison.OrdinalIgnoreCase) || v.Title.Contains(q, StringComparison.OrdinalIgnoreCase);

    public static List<HistoryItem> History(string q = "", int limit = 500, bool secret = false)
    {
        if (secret) return SecretList().Where(v => Match(v, q)).OrderByDescending(v => v.Last).Take(limit).Select(v => new HistoryItem(v.Url, v.Title, v.Last, v.Visits)).ToList();
        var like = "%" + q + "%";
        return Query("SELECT url, title, last, visits, dev, dn FROM history WHERE $q = '' OR url LIKE $l OR title LIKE $l ORDER BY last DESC LIMIT $n",
            ReadHist,
            ("$q", q), ("$l", like), ("$n", limit));
    }

    /// <summary>Vēsture laika posmā [from, to) (ms), meklējot nosaukumā vai adresē.</summary>
    public static List<HistoryItem> HistoryRange(string q, long from, long to, int limit = 2000, bool secret = false)
    {
        if (secret) return SecretList().Where(v => v.Last >= from && v.Last < to && Match(v, q)).OrderByDescending(v => v.Last).Take(limit).Select(v => new HistoryItem(v.Url, v.Title, v.Last, v.Visits)).ToList();
        var like = "%" + q + "%";
        return Query("SELECT url, title, last, visits, dev, dn FROM history WHERE last >= $f AND last < $t AND ($q = '' OR url LIKE $l OR title LIKE $l) ORDER BY last DESC LIMIT $n",
            ReadHist,
            ("$f", from), ("$t", to), ("$q", q), ("$l", like), ("$n", limit));
    }

    static HistoryItem ReadHist(SqliteDataReader r) => new(r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), r.GetInt64(2), r.GetInt32(3),
        r.IsDBNull(4) ? "" : r.GetString(4), r.IsDBNull(5) ? "" : r.GetString(5));

    /// <summary>Sinhronizācijai: visa (parastā) vēsture kopš laika</summary>
    public static List<HistoryItem> HistorySince(long since) =>
        Query("SELECT url, title, last, visits, dev, dn FROM history WHERE last >= $f", ReadHist, ("$f", since));

    /// <summary>Apmeklējums no citas ierīces: ieraksta tikai, ja tas ir jaunāks par vietējo</summary>
    public static void ApplySyncedVisit(string url, string title, long last, string dev, string devName)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return;
        if (last < Now() - HistoryDays * 86400_000L) return;
        Exec(@"INSERT INTO history(url, title, host, visits, last, dev, dn) VALUES($u, $t, $h, 1, $n, $d, $dn)
               ON CONFLICT(url) DO UPDATE SET last = $n, dev = $d, dn = $dn, title = CASE WHEN $t <> '' THEN $t ELSE title END WHERE $n > last",
            ("$u", url), ("$t", title ?? ""), ("$h", u.Host), ("$n", last), ("$d", dev), ("$dn", devName));
    }

    /// <summary>Visvairāk apmeklētās lapas (jaunajai cilnei)</summary>
    public static List<(string Url, string Title, int Visits, long Last)> MostVisited(int limit) =>
        Query("SELECT url, title, visits, last FROM history WHERE url LIKE 'http%' ORDER BY visits DESC, last DESC LIMIT $n", r => (r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), r.GetInt32(2), r.GetInt64(3)), ("$n", limit));

    public static void DeleteHistory(string url, bool secret = false)
    {
        if (secret) { lock (Lock) SecretHist.Remove(url); Exec("DELETE FROM secret_history WHERE k = $k", ("$k", HashKey(url))); return; }
        Exec("DELETE FROM history WHERE url = $u", ("$u", url));
        StartPage.ForgetTop();
    }

    public static void ClearHistory(bool secret = false)
    {
        if (secret) { lock (Lock) SecretHist.Clear(); Exec("DELETE FROM secret_history"); return; }
        Exec("DELETE FROM history");
        MainWindow.RefreshStarts();
    }

    /// <summary>Ieteikumi adreses joslā: grāmatzīmes, tad bieži apmeklētās lapas.
    /// Slepenajā režīmā – vispirms tā paša režīma vēsture, tad parastā (otrādi nekad).</summary>
    public static List<(string Url, string Title, bool Bookmark)> Suggest(string q, int limit = 8, bool secret = false)
    {
        q = q.Trim();
        if (q.Length == 0) return new();
        var like = "%" + q + "%";
        var res = Query("SELECT url, title FROM bookmarks WHERE url LIKE $l OR title LIKE $l ORDER BY (CASE WHEN title LIKE $t THEN 0 ELSE 1 END), ts DESC LIMIT 6",
            r => (r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), true), ("$l", like), ("$t", q + "%"));
        var seen = res.Select(x => x.Item1).ToHashSet();
        bool HostStarts(string url) { try { var h = new Uri(url).Host; return h.StartsWith(q, StringComparison.OrdinalIgnoreCase) || h.StartsWith("www." + q, StringComparison.OrdinalIgnoreCase); } catch { return false; } }
        if (secret)
            foreach (var v in SecretList().Where(v => Match(v, q)).OrderBy(v => HostStarts(v.Url) ? 0 : 1).ThenByDescending(v => v.Visits).ThenByDescending(v => v.Last).Take(limit))
            {
                if (res.Count >= limit) break;
                if (seen.Add(v.Url)) res.Add((v.Url, v.Title, false));
            }
        foreach (var h in Query(
            @"SELECT url, title FROM history WHERE url LIKE $l OR title LIKE $l
              ORDER BY (CASE WHEN host LIKE $p OR host LIKE $pw THEN 0 ELSE 1 END), visits DESC, last DESC LIMIT $n",
            r => (r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), false),
            ("$l", like), ("$p", q + "%"), ("$pw", "www." + q + "%"), ("$n", limit)))
        {
            if (res.Count >= limit) break;
            if (seen.Add(h.Item1)) res.Add(h);
        }
        return res;
    }

    // ---------- Grāmatzīmes ----------

    public static bool IsBookmarked(string url) =>
        Query("SELECT 1 FROM bookmarks WHERE url = $u", r => 1, ("$u", url)).Count > 0;

    static Bookmark MapBm(SqliteDataReader r) => new(r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), r.GetInt64(2),
        r.IsDBNull(3) ? 0 : r.GetInt64(3), r.IsDBNull(4) ? 0 : r.GetDouble(4), r.IsDBNull(5) ? null : (byte[])r[5], r.IsDBNull(6) ? "" : r.GetString(6), r.IsDBNull(7) ? "" : r.GetString(7));
    const string BmCols = "url, title, ts, folder, pos, icon, orig, glyph";

    public static void AddBookmark(string url, string title, byte[]? icon = null, long folder = 0)
    {
        var pos = Query("SELECT COALESCE(MAX(pos), 0) FROM bookmarks WHERE folder = $f", r => r.GetDouble(0), ("$f", folder))[0] + 1;
        Exec("INSERT OR REPLACE INTO bookmarks(url, title, ts, folder, pos, icon, orig) VALUES($u, $t, $n, $f, $p, $i, $t)",
            ("$u", url), ("$t", title), ("$n", Now()), ("$f", folder), ("$p", pos), ("$i", icon));
    }

    /// <summary>Sava ikona grāmatzīmei ("svg:&lt;id&gt;"); tukšs – atkal vietnes ikona</summary>
    public static void SetBookmarkGlyph(string url, string glyph) => Exec("UPDATE bookmarks SET glyph = $g WHERE url = $u", ("$u", url), ("$g", glyph));

    public static void SetBookmarkIcon(string url, byte[] icon) => Exec("UPDATE bookmarks SET icon = $i WHERE url = $u", ("$u", url), ("$i", icon));

    /// <summary>Pārdēvē. Tukšs nosaukums – joslā tikai ikona, bet sākotnējais nosaukums saglabājas (orig).</summary>
    public static void RenameBookmark(string url, string title) =>
        Exec("UPDATE bookmarks SET orig = CASE WHEN orig IS NULL OR orig = '' THEN title ELSE orig END, title = $t WHERE url = $u", ("$u", url), ("$t", title));

    public static void SetBookmarkUrl(string oldUrl, string newUrl) =>
        Exec("UPDATE OR IGNORE bookmarks SET url = $n WHERE url = $o", ("$o", oldUrl), ("$n", newUrl));

    public static Bookmark? GetBookmark(string url) =>
        Query("SELECT " + BmCols + " FROM bookmarks WHERE url = $u", MapBm, ("$u", url)).FirstOrDefault();

    public static void DeleteBookmark(string url) => Exec("DELETE FROM bookmarks WHERE url = $u", ("$u", url));

    public static List<Bookmark> Bookmarks(string q = "")
    {
        var like = "%" + q + "%";
        return Query("SELECT " + BmCols + " FROM bookmarks WHERE $q = '' OR url LIKE $l OR title LIKE $l ORDER BY ts DESC",
            MapBm, ("$q", q), ("$l", like));
    }

    public static List<Bookmark> BookmarksIn(long folder) =>
        Query("SELECT " + BmCols + " FROM bookmarks WHERE folder = $f ORDER BY pos, ts", MapBm, ("$f", folder));

    public static List<BmFolder> Folders(long parent) =>
        Query("SELECT " + FCols + " FROM folders WHERE parent = $p ORDER BY pos, id", MapF, ("$p", parent));

    const string FCols = "id, name, parent, pos, glyph, color, orig";
    static BmFolder MapF(SqliteDataReader r) => new(r.GetInt64(0), r.IsDBNull(1) ? "" : r.GetString(1), r.GetInt64(2), r.GetDouble(3),
        r.IsDBNull(4) ? "" : r.GetString(4), r.IsDBNull(5) ? "" : r.GetString(5), r.IsDBNull(6) ? "" : r.GetString(6));

    public static BmFolder? GetFolder(long id) => Query("SELECT " + FCols + " FROM folders WHERE id = $i", MapF, ("$i", id)).FirstOrDefault();

    /// <summary>Apakšmape ar šādu nosaukumu (importa sasaistei ar agrāk importēto)</summary>
    public static long? FindFolder(long parent, string name) =>
        Query("SELECT id FROM folders WHERE parent = $p AND (name = $n OR orig = $n) ORDER BY id", r => r.GetInt64(0), ("$p", parent), ("$n", name)).Cast<long?>().FirstOrDefault();

    public static List<BmFolder> AllFolders() =>
        Query("SELECT " + FCols + " FROM folders ORDER BY parent, pos, id", MapF);

    public static long AddFolder(string name, long parent = 0)
    {
        var pos = Query("SELECT COALESCE(MAX(pos), 0) FROM (SELECT pos FROM folders WHERE parent = $f UNION ALL SELECT pos FROM bookmarks WHERE folder = $f)",
            r => r.GetDouble(0), ("$f", parent))[0] + 1;
        Exec("INSERT INTO folders(name, parent, pos, glyph, color, orig) VALUES($n, $p, $o, '', '', $n)", ("$n", name), ("$p", parent), ("$o", pos));
        return Query("SELECT last_insert_rowid()", r => r.GetInt64(0))[0];
    }

    public static void UpdateFolder(long id, string name, string glyph, string color) =>
        Exec("UPDATE folders SET orig = CASE WHEN orig IS NULL OR orig = '' THEN name ELSE orig END, name = $n, glyph = $g, color = $c WHERE id = $i", ("$i", id), ("$n", name), ("$g", glyph), ("$c", color));

    /// <summary>Elementi mapē tādā secībā, kā tos rāda (mapes un grāmatzīmes kopā pēc pos)</summary>
    public static List<object> Entries(long folder) =>
        Folders(folder).Cast<object>().Concat(BookmarksIn(folder)).OrderBy(x => x is BmFolder f ? f.Pos : ((Bookmark)x).Pos).ToList();

    /// <summary>Dzēš mapi; tās saturs (savā secībā) paliek vecākmapē tieši mapes vietā.</summary>
    public static void DeleteFolder(long id)
    {
        var parent = Query("SELECT parent FROM folders WHERE id = $i", r => r.GetInt64(0), ("$i", id)).FirstOrDefault();
        var inner = Entries(id);
        var list = new List<object>();
        foreach (var e in Entries(parent))
            if (e is BmFolder f && f.Id == id) list.AddRange(inner); else list.Add(e);
        Batch(() =>
        {
            Reorder(parent, list);
            Exec("DELETE FROM folders WHERE id = $i", ("$i", id));
        });
    }

    /// <summary>Dzēš mapi ar visu saturu (grāmatzīmes un apakšmapes)</summary>
    public static void DeleteFolderAll(long id)
    {
        var tree = FolderTree(id);
        Batch(() =>
        {
            foreach (var f in tree) { Exec("DELETE FROM bookmarks WHERE folder = $f", ("$f", f)); Exec("DELETE FROM folders WHERE id = $f", ("$f", f)); }
        });
    }

    /// <summary>Grāmatzīmju skaits mapē kopā ar apakšmapēm</summary>
    public static int CountInTree(long id) => FolderTree(id).Sum(f => Query("SELECT COUNT(*) FROM bookmarks WHERE folder = $f", r => r.GetInt32(0), ("$f", f))[0]);

    /// <summary>Saglabā secību mapē: elementi (mape vai grāmatzīme) tādā kārtībā, kā sarakstā.</summary>
    public static void Reorder(long folder, IEnumerable<object> items)
    {
        double p = 1;
        foreach (var it in items)
        {
            if (it is BmFolder f) Exec("UPDATE folders SET pos = $p, parent = $f WHERE id = $i", ("$p", p), ("$f", folder), ("$i", f.Id));
            else if (it is Bookmark b) Exec("UPDATE bookmarks SET pos = $p, folder = $f WHERE url = $u", ("$p", p), ("$f", folder), ("$u", b.Url));
            p++;
        }
    }

    public static void SetBookmarkPos(string url, double pos) => Exec("UPDATE bookmarks SET pos = $p WHERE url = $u", ("$p", pos), ("$u", url));

    /// <summary>Adreses, kas nākušas no citu pārlūku importa</summary>
    public static HashSet<string> ImportedUrls() => Query("SELECT DISTINCT local FROM import_map WHERE kind = 'bm'", r => r.GetString(0)).ToHashSet();

    public static void MoveBookmark(string url, long folder)
    {
        var pos = Query("SELECT COALESCE(MAX(pos), 0) FROM bookmarks WHERE folder = $f", r => r.GetDouble(0), ("$f", folder))[0] + 1;
        Exec("UPDATE bookmarks SET folder = $f, pos = $p WHERE url = $u", ("$f", folder), ("$p", pos), ("$u", url));
    }

    public static void MoveFolder(long id, long parent)
    {
        if (id == parent) return;
        // Nedrīkst ielikt mapi pašā sevī (vai tās apakšmapē)
        for (var p = parent; p != 0; p = Query("SELECT parent FROM folders WHERE id = $i", r => r.GetInt64(0), ("$i", p)).FirstOrDefault())
            if (p == id) return;
        Exec("UPDATE folders SET parent = $p, pos = 1e9 WHERE id = $i", ("$p", parent), ("$i", id));
    }

    // ---------- Imports no citiem pārlūkiem ----------

    public static bool FolderExists(long id) => Query("SELECT 1 FROM folders WHERE id = $i", r => 1, ("$i", id)).Count > 0;

    /// <summary>Mape un visas tās apakšmapes</summary>
    public static List<long> FolderTree(long id)
    {
        var all = new List<long> { id };
        for (int i = 0; i < all.Count; i++) all.AddRange(Query("SELECT id FROM folders WHERE parent = $p", r => r.GetInt64(0), ("$p", all[i])));
        return all;
    }

    /// <summary>Iztukšo mapi (grāmatzīmes un apakšmapes), pašu mapi atstāj</summary>
    public static void ClearFolder(long id)
    {
        foreach (var f in FolderTree(id))
        {
            Exec("DELETE FROM bookmarks WHERE folder = $f", ("$f", f));
            if (f != id) Exec("DELETE FROM folders WHERE id = $f", ("$f", f));
        }
    }

    /// <summary>Kurā mapē ir grāmatzīme (null – nav)</summary>
    public static long? BookmarkFolder(string url) =>
        Query("SELECT folder FROM bookmarks WHERE url = $u", r => r.GetInt64(0), ("$u", url)).Cast<long?>().FirstOrDefault();

    public static void ImportVisit(string url, string title, int visits, long last)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return;
        Exec(@"INSERT INTO history(url, title, host, visits, last) VALUES($u, $t, $h, $v, $n)
               ON CONFLICT(url) DO UPDATE SET visits = MAX(visits, $v), last = MAX(last, $n), title = CASE WHEN title IS NULL OR title = '' THEN $t ELSE title END",
            ("$u", url), ("$t", title ?? ""), ("$h", u.Host), ("$v", Math.Max(1, visits)), ("$n", last));
    }

    /// <summary>Daudz ierakstu vienā transakcijā (ātrāk)</summary>
    public static void Batch(Action a)
    {
        lock (Lock)
        {
            Exec("BEGIN");
            try { a(); Exec("COMMIT"); }
            catch { Exec("ROLLBACK"); throw; }
        }
    }

    // Importa sasaiste: avota pārlūka ieraksta guid → vietējā grāmatzīme (url) vai mape (id)
    public record MapEntry(string Guid, string Kind, string Local, string Title);

    public static Dictionary<string, MapEntry> ImportMap(string imp) =>
        Query("SELECT guid, kind, local, title FROM import_map WHERE imp = $i", r => new MapEntry(r.GetString(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? "" : r.GetString(3)), ("$i", imp))
            .ToDictionary(m => m.Guid);

    public static void SetMap(string imp, MapEntry m) =>
        Exec("INSERT OR REPLACE INTO import_map(imp, guid, kind, local, title) VALUES($i, $g, $k, $l, $t)", ("$i", imp), ("$g", m.Guid), ("$k", m.Kind), ("$l", m.Local), ("$t", m.Title));

    public static void DeleteMap(string imp, string guid) => Exec("DELETE FROM import_map WHERE imp = $i AND guid = $g", ("$i", imp), ("$g", guid));
    public static void ClearMap(string imp) => Exec("DELETE FROM import_map WHERE imp = $i", ("$i", imp));

    // ---------- Lejupielādes ----------

    public static long AddDownload(string url, string path, long size)
    {
        Exec("INSERT INTO downloads(url, path, size, started, ended, state) VALUES($u, $p, $s, $n, 0, 0)", ("$u", url), ("$p", path), ("$s", size), ("$n", Now()));
        return Query("SELECT last_insert_rowid()", r => r.GetInt64(0))[0];
    }

    public static void FinishDownload(long id, string path, long size, int state) =>
        Exec("UPDATE downloads SET path = $p, size = $s, ended = $n, state = $st WHERE id = $i", ("$i", id), ("$p", path), ("$s", size), ("$n", Now()), ("$st", state));

    public static List<DownloadItem> Downloads(string q = "", int limit = 500) =>
        Query("SELECT id, url, path, size, started, ended, state FROM downloads WHERE $q = '' OR path LIKE $l OR url LIKE $l ORDER BY started DESC LIMIT $n",
            r => new DownloadItem(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetInt64(3), r.GetInt64(4), r.GetInt64(5), r.GetInt32(6)),
            ("$q", q), ("$l", "%" + q + "%"), ("$n", limit));

    public static void DeleteDownload(long id) => Exec("DELETE FROM downloads WHERE id = $i", ("$i", id));
    public static void ClearDownloads() => Exec("DELETE FROM downloads WHERE state <> 0");

    // ---------- Sekošana izmaiņām ----------

    public static List<Watch> Watches() =>
        Query("SELECT url, title, hash, checked, changed FROM watches ORDER BY changed DESC, title",
            r => new Watch(r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2), r.IsDBNull(3) ? 0 : r.GetInt64(3), r.GetInt64(4) != 0));
    public static bool IsWatched(string url) => Query("SELECT 1 FROM watches WHERE url = $u", r => 1, ("$u", url)).Count > 0;
    public static void AddWatch(string url, string title, string hash) =>
        Exec("INSERT OR REPLACE INTO watches(url, title, hash, checked, changed) VALUES($u, $t, $h, $n, 0)", ("$u", url), ("$t", title), ("$h", hash), ("$n", Now()));
    public static void UpdateWatch(string url, string hash, bool changed) =>
        Exec("UPDATE watches SET hash = $h, checked = $n, changed = CASE WHEN $c THEN 1 ELSE changed END WHERE url = $u", ("$u", url), ("$h", hash), ("$n", Now()), ("$c", changed));
    public static void SeenWatch(string url) => Exec("UPDATE watches SET changed = 0 WHERE url = $u", ("$u", url));
    public static void DeleteWatch(string url) => Exec("DELETE FROM watches WHERE url = $u", ("$u", url));

    // ---------- Paroles ----------

    static byte[] Enc(string s) => ProtectedData.Protect(Encoding.UTF8.GetBytes(s), Entropy, DataProtectionScope.CurrentUser);
    static string Dec(byte[] b) => Encoding.UTF8.GetString(ProtectedData.Unprotect(b, Entropy, DataProtectionScope.CurrentUser));
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("JKapps.Brauzer.pw.v1");

    // Slepenajam režīmam – sava tabula (parastajā režīmā tās paroles nav redzamas)
    static string PwTable(bool secret) => secret ? "secret_passwords" : "passwords";

    public static void SavePassword(string host, string user, string pass, bool secret = false) =>
        Exec("INSERT OR REPLACE INTO " + PwTable(secret) + "(host, user, enc, ts) VALUES($h, $u, $e, $n)", ("$h", host), ("$u", user), ("$e", Enc(pass)), ("$n", Now()));

    /// <summary>Saglabā (arī ar mainītu lietotāju); ieraksts bez lietotāja ar to pašu paroli kļūst lieks</summary>
    public static void ReplacePassword(string host, string oldUser, string user, string pass, bool secret = false)
    {
        if (oldUser != user) DeletePassword(host, oldUser, secret);
        if (user.Length > 0 && PasswordsFor(host, secret).Any(c => c.User.Length == 0 && c.Pass == pass)) DeletePassword(host, "", secret);
        SavePassword(host, user, pass, secret);
    }

    /// <summary>«Parole» ir pašas vietnes adrese (gribu.lv vietnē www.gribu.lv) – to laukā ielikusi sistēmas aizpilde</summary>
    public static bool IsAddress(string host, string pass)
    {
        static string N(string s) { s = s.Trim().ToLowerInvariant(); var i = s.IndexOf("://"); if (i >= 0) s = s[(i + 3)..]; s = s.TrimEnd('/'); return s.StartsWith("www.") ? s[4..] : s; }
        var p = N(pass); var h = N(host);
        return p.Contains('.') && (p == h || p == Site(h));
    }

    // Slepenā režīma jaunās cilnes saites – šifrētas
    static List<QuickLink>? secretLinks;
    public static List<QuickLink> SecretLinks()
    {
        lock (Lock) if (secretLinks != null) return secretLinks;
        var l = new List<QuickLink>();
        try
        {
            Exec("CREATE TABLE IF NOT EXISTS secret_links(k INTEGER PRIMARY KEY, enc BLOB)");
            if (Query("SELECT enc FROM secret_links WHERE k = 1", r => (byte[])r[0]).FirstOrDefault() is { } e) l = JsonSerializer.Deserialize<List<QuickLink>>(Dec(e)) ?? l;
        }
        catch (Exception ex) { App.Log(ex); }
        lock (Lock) return secretLinks ??= l;
    }
    public static void SaveSecretLinks() => Exec("INSERT OR REPLACE INTO secret_links(k, enc) VALUES(1, $e)", ("$e", Enc(JsonSerializer.Serialize(SecretLinks()))));

    /// <summary>Konti pieteikšanās laukiem: šīs adreses un tās pašas vietnes citu adrešu. Bez lietotāja – tikai, ja cita nav.</summary>
    public static (List<Credential> Exact, List<Credential> Related) LoginsFor(string host, bool secret = false)
    {
        var exact = PasswordsFor(host, secret);
        exact.RemoveAll(c => IsAddress(c.Host, c.Pass));
        var rel = RelatedPasswords(host, secret).Where(r => !IsAddress(r.Host, r.Pass) && !exact.Any(c => c.User == r.User && c.Pass == r.Pass)).GroupBy(r => r.User + "\n" + r.Pass).Select(g => g.First()).ToList();
        if (exact.Concat(rel).Any(c => c.User.Length > 0)) { exact.RemoveAll(c => c.User.Length == 0); rel.RemoveAll(c => c.User.Length == 0); }
        return (exact, rel);
    }

    // Slepenā režīma vietņu atļaujas – šifrētas, vietnes nosaukums tikai kā kontrolsumma
    public static Dictionary<string, bool>? SecretPerms(string site)
    {
        Exec("CREATE TABLE IF NOT EXISTS secret_perms(k TEXT PRIMARY KEY, enc BLOB)");
        var e = Query("SELECT enc FROM secret_perms WHERE k = $k", r => (byte[])r[0], ("$k", HashKey("perm:" + site))).FirstOrDefault();
        try { return e == null ? null : JsonSerializer.Deserialize<Dictionary<string, bool>>(Dec(e)); } catch { return null; }
    }
    public static void SetSecretPerms(string site, Dictionary<string, bool> d)
    {
        Exec("CREATE TABLE IF NOT EXISTS secret_perms(k TEXT PRIMARY KEY, enc BLOB)");
        if (d.Count == 0) Exec("DELETE FROM secret_perms WHERE k = $k", ("$k", HashKey("perm:" + site)));
        else Exec("INSERT OR REPLACE INTO secret_perms(k, enc) VALUES($k, $e)", ("$k", HashKey("perm:" + site)), ("$e", Enc(JsonSerializer.Serialize(d))));
    }

    // Šifrēto paplašinājumu glabātava (VaultExt): e – paplašinājums ("" – pats kods), k – atslēga, v – JSON
    record VaultRow(string E, string K, string V);
    static Dictionary<(string E, string K), string>? vault;
    static Dictionary<(string E, string K), string> Vault()
    {
        if (vault != null) return vault;
        Exec("CREATE TABLE IF NOT EXISTS secret_ext(k TEXT PRIMARY KEY, enc BLOB)");
        var d = new Dictionary<(string, string), string>();
        foreach (var b in Query("SELECT enc FROM secret_ext", r => (byte[])r[0]))
            try { if (JsonSerializer.Deserialize<VaultRow>(Dec(b)) is { } v) d[(v.E, v.K)] = v.V; } catch { }
        return vault = d;
    }
    public static Dictionary<(string E, string K), string> VaultAll() { lock (Lock) return new(Vault()); }
    /// <summary>Viss vai nekas: kļūdas gadījumā neviens ieraksts netiek saglabāts un izsaucējs saņem izņēmumu</summary>
    public static void VaultPut(string ext, Dictionary<string, string> items)
    {
        lock (Lock)
        {
            var d = Vault();
            Exec("BEGIN");
            try
            {
                foreach (var (k, v) in items)
                    Exec("INSERT OR REPLACE INTO secret_ext(k, enc) VALUES($k, $e)", ("$k", HashKey("ext:" + ext + "\n" + k)), ("$e", Enc(JsonSerializer.Serialize(new VaultRow(ext, k, v)))));
                Exec("COMMIT");
            }
            catch { try { Exec("ROLLBACK"); } catch { } throw; }
            foreach (var (k, v) in items) d[(ext, k)] = v;
        }
    }
    public static void VaultDelete(string ext, string k)
    {
        lock (Lock) { Vault().Remove((ext, k)); Exec("DELETE FROM secret_ext WHERE k = $k", ("$k", HashKey("ext:" + ext + "\n" + k))); }
    }

    public static List<Credential> PasswordsFor(string host, bool secret = false) => ReadPw(secret, "WHERE host = $h", ("$h", host));

    /// <summary>Tās pašas vietnes citu adrešu paroles (m.facebook.com ↔ www.facebook.com, oho.lv ↔ www.oho.lv) –
    /// tās netiek aizpildītas pašas, tikai piedāvātas izvēlnē ar adresi (kā Chrome)</summary>
    public static List<Credential> RelatedPasswords(string host, bool secret = false)
    {
        var site = Site(host);
        if (site == host.ToLowerInvariant() && !site.Contains('.')) return new();
        return ReadPw(secret, "WHERE host <> $h AND (host = $s OR host LIKE $l)", ("$h", host), ("$s", site), ("$l", "%." + site))
            .Where(c => Site(c.Host) == site).ToList();
    }

    static readonly HashSet<string> SharedHosts = new(StringComparer.OrdinalIgnoreCase)
    { "github.io", "blogspot.com", "herokuapp.com", "netlify.app", "vercel.app", "pages.dev", "workers.dev", "web.app", "firebaseapp.com",
      "azurewebsites.net", "wordpress.com", "appspot.com", "cloudfront.net", "wixsite.com", "weebly.com", "tumblr.com", "gitlab.io" };
    static readonly HashSet<string> SecondLevel = new(StringComparer.OrdinalIgnoreCase) { "co", "com", "net", "org", "gov", "edu", "ac", "or", "ne", "go", "gv" };

    /// <summary>Vietne (reģistrējamais domēns): www.oho.lv → oho.lv, m.bbc.co.uk → bbc.co.uk</summary>
    public static string Site(string host)
    {
        var h = host.ToLowerInvariant().TrimEnd('.');
        if (System.Net.IPAddress.TryParse(h, out _)) return h;
        var p = h.Split('.');
        if (p.Length <= 2) return h;
        int n = p[^1].Length == 2 && SecondLevel.Contains(p[^2]) ? 3 : 2;
        if (SharedHosts.Contains(p[^2] + "." + p[^1])) n = 3;
        return p.Length <= n ? h : string.Join('.', p[^n..]);
    }
    public static List<Credential> AllPasswords(string q = "", bool secret = false) =>
        ReadPw(secret, "WHERE $q = '' OR host LIKE $l OR user LIKE $l", ("$q", q), ("$l", "%" + q + "%"));

    static List<Credential> ReadPw(bool secret, string where, params (string, object?)[] args)
    {
        var rows = Query("SELECT host, user, enc FROM " + PwTable(secret) + " " + where + " ORDER BY host, ts DESC",
            r => (r.GetString(0), r.GetString(1), (byte[])r["enc"]), args);
        var list = new List<Credential>();
        foreach (var (h, u, e) in rows)
        {
            try { list.Add(new Credential(h, u, Dec(e), secret)); } catch { /* cits lietotājs / bojāts – izlaiž */ }
        }
        return list;
    }

    public static void DeletePassword(string host, string user, bool secret = false) =>
        Exec("DELETE FROM " + PwTable(secret) + " WHERE host = $h AND user = $u", ("$h", host), ("$u", user));
}
