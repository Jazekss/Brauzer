using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Brauzer;

public record HistoryItem(string Url, string Title, long Last, int Visits);
public record Bookmark(string Url, string Title, long Ts);
public record Credential(string Host, string User, string Pass);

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
                   CREATE TABLE IF NOT EXISTS passwords(host TEXT, user TEXT, enc BLOB, ts INTEGER, PRIMARY KEY(host, user));");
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

    public static void AddVisit(string url, string title)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return;
        Exec(@"INSERT INTO history(url, title, host, visits, last) VALUES($u, $t, $h, 1, $n)
               ON CONFLICT(url) DO UPDATE SET visits = visits + 1, last = $n, title = CASE WHEN $t <> '' THEN $t ELSE title END",
            ("$u", url), ("$t", title ?? ""), ("$h", u.Host), ("$n", Now()));
    }

    public static void SetTitle(string url, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return;
        Exec("UPDATE history SET title = $t WHERE url = $u", ("$u", url), ("$t", title));
    }

    public static List<HistoryItem> History(string q = "", int limit = 500)
    {
        var like = "%" + q + "%";
        return Query("SELECT url, title, last, visits FROM history WHERE $q = '' OR url LIKE $l OR title LIKE $l ORDER BY last DESC LIMIT $n",
            r => new HistoryItem(r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), r.GetInt64(2), r.GetInt32(3)),
            ("$q", q), ("$l", like), ("$n", limit));
    }

    public static void DeleteHistory(string url) => Exec("DELETE FROM history WHERE url = $u", ("$u", url));
    public static void ClearHistory() => Exec("DELETE FROM history");

    /// <summary>Ieteikumi adreses joslā: grāmatzīmes, tad bieži apmeklētās lapas.</summary>
    public static List<(string Url, string Title, bool Bookmark)> Suggest(string q, int limit = 8)
    {
        q = q.Trim();
        if (q.Length == 0) return new();
        var like = "%" + q + "%";
        var res = Query("SELECT url, title FROM bookmarks WHERE url LIKE $l OR title LIKE $l ORDER BY ts DESC LIMIT 4",
            r => (r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), true), ("$l", like));
        var seen = res.Select(x => x.Item1).ToHashSet();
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

    public static void AddBookmark(string url, string title) =>
        Exec("INSERT OR REPLACE INTO bookmarks(url, title, ts) VALUES($u, $t, $n)", ("$u", url), ("$t", title), ("$n", Now()));

    public static void RenameBookmark(string url, string title) =>
        Exec("UPDATE bookmarks SET title = $t WHERE url = $u", ("$u", url), ("$t", title));

    public static void DeleteBookmark(string url) => Exec("DELETE FROM bookmarks WHERE url = $u", ("$u", url));

    public static List<Bookmark> Bookmarks(string q = "")
    {
        var like = "%" + q + "%";
        return Query("SELECT url, title, ts FROM bookmarks WHERE $q = '' OR url LIKE $l OR title LIKE $l ORDER BY ts DESC",
            r => new Bookmark(r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), r.GetInt64(2)), ("$q", q), ("$l", like));
    }

    // ---------- Paroles ----------

    static byte[] Enc(string s) => ProtectedData.Protect(Encoding.UTF8.GetBytes(s), Entropy, DataProtectionScope.CurrentUser);
    static string Dec(byte[] b) => Encoding.UTF8.GetString(ProtectedData.Unprotect(b, Entropy, DataProtectionScope.CurrentUser));
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("JKapps.Brauzer.pw.v1");

    public static void SavePassword(string host, string user, string pass) =>
        Exec("INSERT OR REPLACE INTO passwords(host, user, enc, ts) VALUES($h, $u, $e, $n)", ("$h", host), ("$u", user), ("$e", Enc(pass)), ("$n", Now()));

    public static List<Credential> PasswordsFor(string host) => ReadPw("WHERE host = $h", ("$h", host));
    public static List<Credential> AllPasswords(string q = "") =>
        ReadPw("WHERE $q = '' OR host LIKE $l OR user LIKE $l", ("$q", q), ("$l", "%" + q + "%"));

    static List<Credential> ReadPw(string where, params (string, object?)[] args)
    {
        var rows = Query("SELECT host, user, enc FROM passwords " + where + " ORDER BY host, ts DESC",
            r => (r.GetString(0), r.GetString(1), (byte[])r["enc"]), args);
        var list = new List<Credential>();
        foreach (var (h, u, e) in rows)
        {
            try { list.Add(new Credential(h, u, Dec(e))); } catch { /* cits lietotājs / bojāts – izlaiž */ }
        }
        return list;
    }

    public static void DeletePassword(string host, string user) =>
        Exec("DELETE FROM passwords WHERE host = $h AND user = $u", ("$h", host), ("$u", user));
}
