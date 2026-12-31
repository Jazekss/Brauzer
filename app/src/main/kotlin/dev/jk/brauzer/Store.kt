package dev.jk.brauzer

import android.content.ContentValues
import android.content.Context
import android.database.sqlite.SQLiteDatabase
import android.database.sqlite.SQLiteOpenHelper
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

data class HistoryItem(val id: Long, val url: String, val title: String, val ts: Long, val dev: String = "", val devName: String = "")
data class SavedTab(val url: String, val title: String, val desktop: Boolean, val uid: String? = null, val group: String? = null, val incognito: Boolean = false,
    val pinned: Boolean = false, val archived: Boolean = false)
data class Credential(val host: String, val user: String, val pass: String)
data class DownloadItem(val dmId: Long, val name: String, val url: String, val ts: Long)
/** folder – mapes ceļš "A/B" ("" – bez mapes, null – vēl nav zināms); imported – datorā importēta no cita pārlūka */
data class Bookmark(val uuid: String, val url: String, val title: String, val folder: String? = null, val spos: Long? = null, val imported: Boolean = false)
data class UserRule(val uuid: String, val host: String, val selector: String)
/** Raksts lasīšanas režīmam (saved = id, ja saglabāts "Lasīt vēlāk") */
data class Article(val url: String, val title: String, val site: String, val lang: String, val html: String,
                   val paras: List<String>, val words: Int, val saved: String? = null, val done: Boolean = false)
/** Lapas elementa izmaiņu sargs; every – minūtes starp pārbaudēm */
data class Watch(val uuid: String, val url: String, val title: String, val selector: String, val last: String?,
                 val checked: Long, val changed: Long, val unseen: Boolean, val every: Int)

/** "www.news.delfi.lv" -> [news.delfi.lv, delfi.lv] (bez www, līdz otrā līmeņa domēnam). */
fun hostChain(host: String): List<String> {
    var h = host.lowercase().removePrefix("www.")
    val out = ArrayList<String>()
    while (h.contains('.')) { out += h; h = h.substringAfter('.') }
    if (out.isEmpty() && h.isNotEmpty()) out += h  // localhost, iekšējie vārdi
    return out
}

/**
 * Viena datubāze katram režīmam (normal.db / secret.db). Režīmi savā starpā nesaistās.
 * Paroles glabājas šifrētas ar Android Keystore atslēgu (AES-GCM), katram režīmam sava atslēga.
 */
class Store(ctx: Context, val mode: Mode) :
    SQLiteOpenHelper(ctx, "${mode.key}.db", null, 8) {

    override fun onCreate(db: SQLiteDatabase) {
        db.execSQL("CREATE TABLE history(id INTEGER PRIMARY KEY, url TEXT NOT NULL, title TEXT, ts INTEGER NOT NULL)")
        db.execSQL("CREATE INDEX history_ts ON history(ts)")
        db.execSQL("CREATE TABLE tabs(pos INTEGER, url TEXT, title TEXT, desktop INTEGER)")
        db.execSQL("CREATE TABLE passwords(host TEXT NOT NULL, user TEXT NOT NULL, enc TEXT NOT NULL, ts INTEGER, PRIMARY KEY(host, user))")
        db.execSQL("CREATE TABLE downloads(dm_id INTEGER PRIMARY KEY, name TEXT, url TEXT, ts INTEGER)")
        db.execSQL("CREATE TABLE meta(k TEXT PRIMARY KEY, v TEXT)")
        onUpgrade(db, 1, 8)
    }

    /**
     * v2 – gatavība sinhronizācijai: katram sinhronizējamam ierakstam ir uuid un `updated` laiks,
     * dzēstie ieraksti atstāj "kapakmeni" (tombstones), lai citas ierīces uzzinātu par dzēšanu.
     */
    override fun onUpgrade(db: SQLiteDatabase, oldVersion: Int, newVersion: Int) {
        if (oldVersion < 2) {
            db.execSQL("ALTER TABLE history ADD COLUMN uuid TEXT")
            db.execSQL("UPDATE history SET uuid=lower(hex(randomblob(16)))")
            db.execSQL("ALTER TABLE passwords ADD COLUMN uuid TEXT")
            db.execSQL("UPDATE passwords SET uuid=lower(hex(randomblob(16)))")
            db.execSQL("CREATE TABLE bookmarks(uuid TEXT PRIMARY KEY, url TEXT NOT NULL, title TEXT, pos INTEGER, updated INTEGER)")
            db.execSQL("CREATE TABLE rules(uuid TEXT PRIMARY KEY, host TEXT NOT NULL, selector TEXT NOT NULL, updated INTEGER, UNIQUE(host, selector))")
            db.execSQL("CREATE TABLE sites(host TEXT PRIMARY KEY, adblock_off INTEGER DEFAULT 0, updated INTEGER)")
            db.execSQL("CREATE TABLE tombstones(uuid TEXT PRIMARY KEY, kind TEXT, ts INTEGER)")
        }
        // v3 – ciļņu grupas, stabils ciļņu id (priekšskatījumiem), saglabātas inkognito cilnes (slepenajā režīmā)
        if (oldVersion < 3) {
            db.execSQL("ALTER TABLE tabs ADD COLUMN uid TEXT")
            db.execSQL("ALTER TABLE tabs ADD COLUMN grp TEXT")
            db.execSQL("ALTER TABLE tabs ADD COLUMN incog INTEGER DEFAULT 0")
        }
        // v4 – lasīt vēlāk (raksti bezsaistē), lapu izmaiņu sargi
        if (oldVersion < 4) {
            db.execSQL("CREATE TABLE saved(uuid TEXT PRIMARY KEY, url TEXT, title TEXT, site TEXT, lang TEXT, html TEXT, paras TEXT, words INTEGER, ts INTEGER, done INTEGER DEFAULT 0)")
            db.execSQL("CREATE TABLE watches(uuid TEXT PRIMARY KEY, url TEXT NOT NULL, title TEXT, selector TEXT NOT NULL, last TEXT, checked INTEGER, changed INTEGER, unseen INTEGER DEFAULT 0, every INTEGER DEFAULT 60)")
        }
        // v5 – vēstures ieraksts no citas ierīces (sinhronizācija): dev – ierīces id, dn – nosaukums; tukšs – šis telefons
        if (oldVersion < 5) {
            db.execSQL("ALTER TABLE history ADD COLUMN dev TEXT DEFAULT ''")
            db.execSQL("ALTER TABLE history ADD COLUMN dn TEXT DEFAULT ''")
        }
        // v6 – vietņu informācija: bloķētās reklāmas, sīkdatņu logs, aizvērtie logi, «neaizvērt logus»
        if (oldVersion < 6) {
            db.execSQL("ALTER TABLE sites ADD COLUMN blocked INTEGER DEFAULT 0")
            db.execSQL("ALTER TABLE sites ADD COLUMN consent TEXT DEFAULT ''")
            db.execSQL("ALTER TABLE sites ADD COLUMN popups INTEGER DEFAULT 0")
            db.execSQL("ALTER TABLE sites ADD COLUMN consent_off INTEGER DEFAULT 0")
        }
        // v7 – piespraustas un arhivētas cilnes
        if (oldVersion < 7) {
            db.execSQL("ALTER TABLE tabs ADD COLUMN pinned INTEGER DEFAULT 0")
            db.execSQL("ALTER TABLE tabs ADD COLUMN arch INTEGER DEFAULT 0")
        }
        // v8 – grāmatzīmju mapes un secība kā datorā
        if (oldVersion < 8) {
            db.execSQL("ALTER TABLE bookmarks ADD COLUMN folder TEXT")
            db.execSQL("ALTER TABLE bookmarks ADD COLUMN spos INTEGER")
            db.execSQL("ALTER TABLE bookmarks ADD COLUMN imp INTEGER DEFAULT 0")
        }
    }

    // ---------- Lasīt vēlāk ----------
    fun saveArticle(a: Article): String {
        val id = a.saved ?: uuid()
        writableDatabase.insertWithOnConflict("saved", null, ContentValues().apply {
            put("uuid", id); put("url", a.url); put("title", a.title); put("site", a.site); put("lang", a.lang)
            put("html", a.html); put("paras", org.json.JSONArray(a.paras).toString()); put("words", a.words)
            put("ts", System.currentTimeMillis())
        }, SQLiteDatabase.CONFLICT_REPLACE)
        return id
    }

    fun savedList(): List<Article> = readableDatabase.rawQuery(
        "SELECT uuid,url,title,site,lang,words,done FROM saved ORDER BY done, ts DESC", null).use { c ->
        List(c.count) { c.moveToNext(); Article(c.getString(1), c.getString(2) ?: "", c.getString(3) ?: "", c.getString(4) ?: "", "", emptyList(), c.getInt(5), c.getString(0), c.getInt(6) != 0) }
    }

    fun savedByUrl(url: String): String? = readableDatabase.rawQuery("SELECT uuid FROM saved WHERE url=?", arrayOf(url)).use { if (it.moveToFirst()) it.getString(0) else null }

    fun loadArticle(id: String): Article? = readableDatabase.rawQuery(
        "SELECT url,title,site,lang,html,paras,words,done FROM saved WHERE uuid=?", arrayOf(id)).use { c ->
        if (!c.moveToFirst()) return null
        val arr = org.json.JSONArray(c.getString(5) ?: "[]")
        Article(c.getString(0), c.getString(1) ?: "", c.getString(2) ?: "", c.getString(3) ?: "", c.getString(4) ?: "",
            List(arr.length()) { arr.getString(it) }, c.getInt(6), id, c.getInt(7) != 0)
    }

    fun setArticleDone(id: String, done: Boolean) {
        writableDatabase.execSQL("UPDATE saved SET done=? WHERE uuid=?", arrayOf<Any>(if (done) 1 else 0, id))
    }

    fun deleteArticle(id: String) { writableDatabase.delete("saved", "uuid=?", arrayOf(id)) }

    // ---------- Lapu izmaiņu sargi ----------
    fun watches(): List<Watch> = readableDatabase.rawQuery(
        "SELECT uuid,url,title,selector,last,checked,changed,unseen,every FROM watches ORDER BY unseen DESC, changed DESC", null).use { c ->
        List(c.count) { c.moveToNext(); Watch(c.getString(0), c.getString(1), c.getString(2) ?: "", c.getString(3), c.getString(4),
            c.getLong(5), c.getLong(6), c.getInt(7) != 0, c.getInt(8)) }
    }

    fun addWatch(url: String, title: String, selector: String, text: String, every: Int): String {
        val id = uuid(); val now = System.currentTimeMillis()
        writableDatabase.insert("watches", null, ContentValues().apply {
            put("uuid", id); put("url", url); put("title", title); put("selector", selector); put("last", text)
            put("checked", now); put("changed", now); put("every", every)
        })
        return id
    }

    fun updateWatch(id: String, text: String?, changed: Boolean) {
        val now = System.currentTimeMillis()
        writableDatabase.update("watches", ContentValues().apply {
            put("checked", now)
            if (changed) { put("last", text); put("changed", now); put("unseen", 1) }
        }, "uuid=?", arrayOf(id))
    }

    fun seenWatch(id: String) { writableDatabase.execSQL("UPDATE watches SET unseen=0 WHERE uuid=?", arrayOf(id)) }
    fun setWatchEvery(id: String, every: Int) { writableDatabase.execSQL("UPDATE watches SET every=? WHERE uuid=?", arrayOf<Any>(every, id)) }
    fun deleteWatch(id: String) { writableDatabase.delete("watches", "uuid=?", arrayOf(id)) }

    private fun uuid() = java.util.UUID.randomUUID().toString().replace("-", "")

    private fun tombstone(db: SQLiteDatabase, uuid: String?, kind: String) {
        if (uuid == null) return
        db.insertWithOnConflict("tombstones", null, ContentValues().apply {
            put("uuid", uuid); put("kind", kind); put("ts", System.currentTimeMillis())
        }, SQLiteDatabase.CONFLICT_REPLACE)
    }

    // ---------- Grāmatzīmes ----------

    fun bookmarks(): List<Bookmark> {
        val out = ArrayList<Bookmark>()
        readableDatabase.rawQuery("SELECT $BM FROM bookmarks ORDER BY spos IS NULL, spos, pos, updated", null).use { c -> while (c.moveToNext()) out += bm(c) }
        return out
    }

    private val BM = "uuid,url,title,folder,spos,imp"
    private fun bm(c: android.database.Cursor) = Bookmark(c.getString(0), c.getString(1), c.getString(2) ?: "", c.getString(3), if (c.isNull(4)) null else c.getLong(4), c.getInt(5) != 0)

    fun bookmark(url: String): Bookmark? =
        readableDatabase.rawQuery("SELECT $BM FROM bookmarks WHERE url=? LIMIT 1", arrayOf(url)).use { if (it.moveToFirst()) bm(it) else null }

    /** Pārvieto; vietu mapē noteiks dators (spos) */
    fun moveBookmark(url: String, folder: String) {
        writableDatabase.update("bookmarks", ContentValues().apply { put("folder", folder); putNull("spos"); put("updated", System.currentTimeMillis()) }, "url=?", arrayOf(url))
    }

    /** Mape, vieta un izcelsme no sinhronizācijas; null – laukā nekas nav atsūtīts, tad paliek esošais */
    fun setBookmarkMeta(url: String, folder: String?, spos: Long?, imported: Boolean) {
        writableDatabase.update("bookmarks", ContentValues().apply {
            if (folder != null) put("folder", folder)
            if (spos != null) put("spos", spos)
            put("imp", if (imported) 1 else 0)
        }, "url=?", arrayOf(url))
    }

    fun isBookmarked(url: String): Boolean =
        readableDatabase.rawQuery("SELECT 1 FROM bookmarks WHERE url=? LIMIT 1", arrayOf(url)).use { it.moveToFirst() }

    fun addBookmark(url: String, title: String) {
        if (isBookmarked(url)) return
        val db = writableDatabase
        val pos = db.rawQuery("SELECT COALESCE(MAX(pos),0)+1 FROM bookmarks", null).use { it.moveToFirst(); it.getInt(0) }
        db.insert("bookmarks", null, ContentValues().apply {
            put("uuid", uuid()); put("url", url); put("title", title); put("pos", pos); put("updated", System.currentTimeMillis())
        })
    }

    fun renameBookmark(uuid: String, title: String) {
        writableDatabase.update("bookmarks", ContentValues().apply { put("title", title); put("updated", System.currentTimeMillis()) },
            "uuid=?", arrayOf(uuid))
    }

    fun removeBookmark(url: String) {
        val db = writableDatabase
        db.rawQuery("SELECT uuid FROM bookmarks WHERE url=?", arrayOf(url)).use { c -> while (c.moveToNext()) tombstone(db, c.getString(0), "bookmark") }
        db.delete("bookmarks", "url=?", arrayOf(url))
    }

    // ---------- Elementu bloķēšanas noteikumi (lietotāja) ----------

    fun addRule(host: String, selector: String) {
        writableDatabase.insertWithOnConflict("rules", null, ContentValues().apply {
            put("uuid", uuid()); put("host", host); put("selector", selector); put("updated", System.currentTimeMillis())
        }, SQLiteDatabase.CONFLICT_IGNORE)
    }

    /** Noteikumi lapai: precīzais hosts un visi tā "vecāki" (www.delfi.lv -> delfi.lv). */
    fun rulesFor(host: String): List<String> {
        val hosts = hostChain(host)
        if (hosts.isEmpty()) return emptyList()
        val out = ArrayList<String>()
        val q = hosts.joinToString(",") { "?" }
        readableDatabase.rawQuery("SELECT selector FROM rules WHERE host IN ($q)", hosts.toTypedArray()).use { c ->
            while (c.moveToNext()) out += c.getString(0)
        }
        return out
    }

    fun allRules(): List<UserRule> {
        val out = ArrayList<UserRule>()
        readableDatabase.rawQuery("SELECT uuid,host,selector FROM rules ORDER BY host, updated", null).use { c ->
            while (c.moveToNext()) out += UserRule(c.getString(0), c.getString(1), c.getString(2))
        }
        return out
    }

    fun deleteRule(uuid: String) {
        val db = writableDatabase
        tombstone(db, uuid, "rule")
        db.delete("rules", "uuid=?", arrayOf(uuid))
    }

    // ---------- Vietņu iestatījumi ----------

    fun adblockOff(host: String): Boolean {
        val hosts = hostChain(host)
        if (hosts.isEmpty()) return false
        val q = hosts.joinToString(",") { "?" }
        return readableDatabase.rawQuery("SELECT 1 FROM sites WHERE adblock_off=1 AND host IN ($q) LIMIT 1", hosts.toTypedArray()).use { it.moveToFirst() }
    }

    fun setAdblockOff(host: String, off: Boolean) {
        val db = writableDatabase
        if (!off) { hostChain(host).forEach { db.execSQL("UPDATE sites SET adblock_off=0 WHERE host=?", arrayOf(it)) }; return }
        siteRow(host)
        db.execSQL("UPDATE sites SET adblock_off=1 WHERE host=?", arrayOf(host.removePrefix("www.")))
    }

    private fun siteRow(host: String) {
        writableDatabase.execSQL("INSERT OR IGNORE INTO sites(host, updated) VALUES(?, ?)", arrayOf(host.removePrefix("www."), System.currentTimeMillis()))
    }

    fun consentOff(host: String): Boolean {
        val hosts = hostChain(host)
        if (hosts.isEmpty()) return false
        val q = hosts.joinToString(",") { "?" }
        return readableDatabase.rawQuery("SELECT 1 FROM sites WHERE consent_off=1 AND host IN ($q) LIMIT 1", hosts.toTypedArray()).use { it.moveToFirst() }
    }

    fun setConsentOff(host: String, off: Boolean) {
        if (!off) { hostChain(host).forEach { writableDatabase.execSQL("UPDATE sites SET consent_off=0 WHERE host=?", arrayOf(it)) }; return }
        siteRow(host)
        writableDatabase.execSQL("UPDATE sites SET consent_off=1 WHERE host=?", arrayOf(host.removePrefix("www.")))
    }

    fun consentOffHosts(): List<String> =
        readableDatabase.rawQuery("SELECT host FROM sites WHERE consent_off=1", null).use { c -> buildList { while (c.moveToNext()) add(c.getString(0)) } }

    /** Pieskaita lapas skaitītājus vietnei (tikai parastajā režīmā – to pārbauda izsaucējs) */
    fun recordSite(host: String, blocked: Int, consent: String?, popups: Int) {
        if (blocked == 0 && consent == null && popups == 0) return
        siteRow(host)
        val h = host.removePrefix("www.")
        writableDatabase.execSQL("UPDATE sites SET blocked=blocked+?, popups=popups+?, updated=? WHERE host=?",
            arrayOf<Any>(blocked, popups, System.currentTimeMillis(), h))
        if (consent != null) writableDatabase.execSQL("UPDATE sites SET consent=? WHERE host=?", arrayOf(consent, h))
    }

    class SiteRow(val host: String, val blocked: Long, val consent: String, val popups: Int, val adOff: Boolean, val consentOff: Boolean)

    fun sites(): List<SiteRow> = readableDatabase.rawQuery(
        "SELECT host, blocked, consent, popups, adblock_off, consent_off FROM sites ORDER BY (adblock_off+consent_off) DESC, updated DESC", null).use { c ->
        buildList { while (c.moveToNext()) add(SiteRow(c.getString(0), c.getLong(1), c.getString(2) ?: "", c.getInt(3), c.getInt(4) == 1, c.getInt(5) == 1)) }
    }

    fun deleteSite(host: String) { writableDatabase.delete("sites", "host=?", arrayOf(host)) }
    fun clearSites() { writableDatabase.delete("sites", null, null) }

    // ---------- Vēsture (glabājas 30 dienas) ----------

    fun addHistory(url: String, title: String) {
        val db = writableDatabase
        val now = System.currentTimeMillis()
        // ja pēdējais ieraksts ir tas pats URL – tikai atjaunojam virsrakstu un laiku
        db.rawQuery("SELECT id, url FROM history ORDER BY ts DESC LIMIT 1", null).use { c ->
            if (c.moveToFirst() && c.getString(1) == url) {
                db.update("history", ContentValues().apply { put("title", title); put("ts", now); put("dev", ""); put("dn", "") },
                    "id=?", arrayOf(c.getLong(0).toString()))
                return
            }
        }
        db.insert("history", null, ContentValues().apply { put("uuid", uuid()); put("url", url); put("title", title); put("ts", now) })
    }

    fun updateHistoryTitle(url: String, title: String) {
        writableDatabase.execSQL(
            "UPDATE history SET title=? WHERE id=(SELECT id FROM history WHERE url=? ORDER BY ts DESC LIMIT 1)",
            arrayOf(title, url))
    }

    fun history(query: String = "", limit: Int = 500): List<HistoryItem> {
        val out = ArrayList<HistoryItem>()
        val q = "%${query.trim()}%"
        readableDatabase.rawQuery(
            "SELECT id,url,title,ts,dev,dn FROM history WHERE url LIKE ? OR title LIKE ? ORDER BY ts DESC LIMIT $limit",
            arrayOf(q, q)).use { c -> while (c.moveToNext()) out += HistoryItem(c.getLong(0), c.getString(1), c.getString(2) ?: "", c.getLong(3), c.getString(4) ?: "", c.getString(5) ?: "") }
        return out
    }

    /** Sinhronizācijai: katras adreses jaunākais apmeklējums kopš laika */
    fun historyLatest(since: Long): List<HistoryItem> {
        val out = LinkedHashMap<String, HistoryItem>()
        readableDatabase.rawQuery(
            "SELECT h.id,h.url,h.title,h.ts,h.dev,h.dn FROM history h JOIN (SELECT url, MAX(ts) m FROM history WHERE ts>=? GROUP BY url) x ON h.url=x.url AND h.ts=x.m",
            arrayOf(since.toString())).use { c -> while (c.moveToNext()) out.getOrPut(c.getString(1)) { HistoryItem(c.getLong(0), c.getString(1), c.getString(2) ?: "", c.getLong(3), c.getString(4) ?: "", c.getString(5) ?: "") } }
        return out.values.toList()
    }

    /** Apmeklējums no citas ierīces: pievieno, ja šai adresei nav tikpat jauna vai jaunāka ieraksta */
    fun applySyncedVisit(url: String, title: String, ts: Long, dev: String, devName: String) {
        if (!url.startsWith("http") || ts < System.currentTimeMillis() - 30 * 86_400_000L) return
        val db = writableDatabase
        db.rawQuery("SELECT 1 FROM history WHERE url=? AND ts>=? LIMIT 1", arrayOf(url, ts.toString())).use { if (it.moveToFirst()) return }
        db.insert("history", null, ContentValues().apply { put("uuid", uuid()); put("url", url); put("title", title); put("ts", ts); put("dev", dev); put("dn", devName) })
    }

    /** Dzēš visus šīs adreses apmeklējumus (dzēsts citā ierīcē) */
    fun deleteHistoryUrl(url: String) { writableDatabase.delete("history", "url=?", arrayOf(url)) }

    /** Ieteikumi adreses joslai: unikāli URL, biežāk apmeklētie vispirms. */
    /** Grāmatzīmes, kuru nosaukums vai adrese satur vaicājumu (piem., e-pasta vārds → visas Gmail/Drive saites) */
    fun suggestBookmarks(query: String, limit: Int = 6): List<Bookmark> {
        val q = query.trim(); if (q.isEmpty()) return emptyList()
        val out = ArrayList<Bookmark>()
        readableDatabase.rawQuery("SELECT uuid,url,title FROM bookmarks WHERE title LIKE ? OR url LIKE ? ORDER BY (CASE WHEN title LIKE ? THEN 0 ELSE 1 END), updated DESC LIMIT $limit",
            arrayOf("%$q%", "%$q%", "$q%")).use { c -> while (c.moveToNext()) out += Bookmark(c.getString(0), c.getString(1), c.getString(2) ?: "") }
        return out
    }

    class Visited(val url: String, val title: String, val visits: Int)
    /** Visvairāk apmeklētās lapas (jaunajai cilnei) */
    fun mostVisited(limit: Int): List<Visited> = readableDatabase.rawQuery(
        "SELECT url, title, COUNT(*) n, MAX(ts) FROM history WHERE url LIKE 'http%' GROUP BY url ORDER BY n DESC, MAX(ts) DESC LIMIT $limit", null)
        .use { c -> ArrayList<Visited>().also { while (c.moveToNext()) it += Visited(c.getString(0), c.getString(1) ?: "", c.getInt(2)) } }

    fun suggest(query: String, limit: Int = 6): List<HistoryItem> {
        val out = ArrayList<HistoryItem>()
        val q = "%${query.trim()}%"
        readableDatabase.rawQuery(
            "SELECT MAX(id),url,title,MAX(ts),COUNT(*) n FROM history WHERE url LIKE ? OR title LIKE ? GROUP BY url ORDER BY n DESC, MAX(ts) DESC LIMIT $limit",
            arrayOf(q, q)).use { c -> while (c.moveToNext()) out += HistoryItem(c.getLong(0), c.getString(1), c.getString(2) ?: "", c.getLong(3)) }
        return out
    }

    fun deleteHistory(id: Long) {
        val db = writableDatabase
        db.rawQuery("SELECT uuid FROM history WHERE id=?", arrayOf(id.toString())).use { c -> if (c.moveToFirst()) tombstone(db, c.getString(0), "history") }
        db.delete("history", "id=?", arrayOf(id.toString()))
    }
    fun clearHistory() {
        val db = writableDatabase
        tombstone(db, "history-clear-" + System.currentTimeMillis(), "history_clear")
        db.delete("history", null, null)
    }
    fun pruneHistory(days: Int = 30) {
        val cut = System.currentTimeMillis() - days * 24L * 3600_000L
        writableDatabase.delete("history", "ts<?", arrayOf(cut.toString()))
    }

    // ---------- Cilnes ----------

    fun saveTabs(tabs: List<SavedTab>, current: Int) {
        val db = writableDatabase
        db.beginTransaction()
        try {
            db.delete("tabs", null, null)
            tabs.forEachIndexed { i, t ->
                db.insert("tabs", null, ContentValues().apply {
                    put("pos", i); put("url", t.url); put("title", t.title); put("desktop", if (t.desktop) 1 else 0)
                    put("uid", t.uid); put("grp", t.group); put("incog", if (t.incognito) 1 else 0)
                    put("pinned", if (t.pinned) 1 else 0); put("arch", if (t.archived) 1 else 0)
                })
            }
            setMeta(db, "current_tab", current.toString())
            db.setTransactionSuccessful()
        } finally { db.endTransaction() }
    }

    fun loadTabs(): Pair<List<SavedTab>, Int> {
        val out = ArrayList<SavedTab>()
        readableDatabase.rawQuery("SELECT url,title,desktop,uid,grp,incog,pinned,arch FROM tabs ORDER BY pos", null).use { c ->
            while (c.moveToNext()) out += SavedTab(c.getString(0) ?: "", c.getString(1) ?: "", c.getInt(2) == 1,
                c.getString(3), c.getString(4), c.getInt(5) == 1, c.getInt(6) == 1, c.getInt(7) == 1)
        }
        val cur = getMeta("current_tab")?.toIntOrNull() ?: 0
        return out to cur
    }

    /** Slepenā režīma jaunās cilnes saites (šifrētas) */
    fun links(): String? = getMeta("links")?.let { runCatching { decrypt(it) }.getOrNull() }
    fun setLinks(json: String) { setMeta(writableDatabase, "links", encrypt(json)) }

    fun saveGroups(json: String) = setMeta(writableDatabase, "tab_groups", json)
    fun loadGroups(): String? = getMeta("tab_groups")

    private fun setMeta(db: SQLiteDatabase, k: String, v: String) =
        db.insertWithOnConflict("meta", null, ContentValues().apply { put("k", k); put("v", v) }, SQLiteDatabase.CONFLICT_REPLACE)

    private fun getMeta(k: String): String? =
        readableDatabase.rawQuery("SELECT v FROM meta WHERE k=?", arrayOf(k)).use { c -> if (c.moveToFirst()) c.getString(0) else null }

    // ---------- Paroles ----------

    fun savePassword(host: String, user: String, pass: String) {
        writableDatabase.insertWithOnConflict("passwords", null, ContentValues().apply {
            put("uuid", uuid()); put("host", host); put("user", user); put("enc", encrypt(pass)); put("ts", System.currentTimeMillis())
        }, SQLiteDatabase.CONFLICT_REPLACE)
    }

    /** Saglabā (arī ar mainītu lietotāju); ieraksts bez lietotāja ar to pašu paroli kļūst lieks */
    fun replacePassword(host: String, oldUser: String, user: String, pass: String) {
        if (oldUser != user) deletePassword(host, oldUser)
        if (user.isNotEmpty() && passwordsFor(host).any { it.user.isEmpty() && it.pass == pass }) deletePassword(host, "")
        savePassword(host, user, pass)
    }

    /** Konti pieteikšanās laukiem: šīs adreses un tās pašas vietnes citu adrešu. Bez lietotāja – tikai, ja cita nav. */
    fun loginsFor(host: String): Pair<List<Credential>, List<Credential>> {
        var exact = passwordsFor(host).filter { !isAddress(it.host, it.pass) }
        var rel = relatedPasswords(host).filter { r -> !isAddress(r.host, r.pass) && exact.none { it.user == r.user && it.pass == r.pass } }.distinctBy { it.user + "\n" + it.pass }
        if ((exact + rel).any { it.user.isNotEmpty() }) { exact = exact.filter { it.user.isNotEmpty() }; rel = rel.filter { it.user.isNotEmpty() } }
        return exact to rel
    }

    // Vietņu atļaujas: null – jautāt
    fun sitePerm(site: String, kind: String): Boolean? = getMeta("perm:$site:$kind")?.let { it == "1" }
    fun setSitePerm(site: String, kind: String, v: Boolean?) {
        if (v == null) writableDatabase.delete("meta", "k=?", arrayOf("perm:$site:$kind")) else setMeta(writableDatabase, "perm:$site:$kind", if (v) "1" else "0")
    }
    fun sitesWithPerms(): List<String> = readableDatabase.rawQuery("SELECT k FROM meta WHERE k LIKE 'perm:%'", null).use { c ->
        buildList { while (c.moveToNext()) add(c.getString(0).removePrefix("perm:").substringBeforeLast(':')) } }.distinct()
    fun clearSitePerms(site: String?) { if (site == null) writableDatabase.delete("meta", "k LIKE 'perm:%'", null) else SitePerm.entries.forEach { setSitePerm(site, it.key, null) } }

    fun passwordsFor(host: String): List<Credential> = queryPw("host=?", arrayOf(host))
    fun allPasswords(): List<Credential> = queryPw(null, null)

    /** Tās pašas vietnes citu adrešu paroles (m.facebook.com ↔ www.facebook.com) – tikai izvēlnē, ne automātiski */
    fun relatedPasswords(host: String): List<Credential> {
        val site = siteOf(host)
        if (!site.contains('.')) return emptyList()
        return queryPw("host<>? AND (host=? OR host LIKE ?)", arrayOf(host, site, "%.$site")).filter { siteOf(it.host) == site }
    }

    private fun queryPw(sel: String?, args: Array<String>?): List<Credential> {
        val out = ArrayList<Credential>()
        readableDatabase.query("passwords", arrayOf("host", "user", "enc"), sel, args, null, null, "host, ts DESC").use { c ->
            while (c.moveToNext()) {
                val p = runCatching { decrypt(c.getString(2)) }.getOrNull() ?: continue
                out += Credential(c.getString(0), c.getString(1), p)
            }
        }
        return out
    }

    fun deletePassword(host: String, user: String) {
        val db = writableDatabase
        db.rawQuery("SELECT uuid FROM passwords WHERE host=? AND user=?", arrayOf(host, user)).use { c -> if (c.moveToFirst()) tombstone(db, c.getString(0), "password") }
        db.delete("passwords", "host=? AND user=?", arrayOf(host, user))
    }

    // ---------- Lejupielādes ----------

    fun addDownload(dmId: Long, name: String, url: String) {
        writableDatabase.insertWithOnConflict("downloads", null, ContentValues().apply {
            put("dm_id", dmId); put("name", name); put("url", url); put("ts", System.currentTimeMillis())
        }, SQLiteDatabase.CONFLICT_REPLACE)
    }

    fun downloads(): List<DownloadItem> {
        val out = ArrayList<DownloadItem>()
        readableDatabase.rawQuery("SELECT dm_id,name,url,ts FROM downloads ORDER BY ts DESC LIMIT 200", null).use { c ->
            while (c.moveToNext()) out += DownloadItem(c.getLong(0), c.getString(1) ?: "", c.getString(2) ?: "", c.getLong(3))
        }
        return out
    }

    fun deleteDownload(dmId: Long) = writableDatabase.delete("downloads", "dm_id=?", arrayOf(dmId.toString()))

    // ---------- Šifrēto paplašinājumu glabātava (VaultExt) ----------
    // Ierakstu var būt tūkstoši, un Keystore ir lēns: tas šifrē tikai vienu datu atslēgu, bet ierakstus – parasts AES-GCM ar to.
    // Atslēgas vietā datubāzē ir tikai HMAC. Atslēgas pāris: paplašinājums ("" – pats kods), atslēga; vērtība – JSON teksts.

    private var vaultKey: ByteArray? = null
    private var vault: HashMap<Pair<String, String>, String>? = null

    private fun vaultKey(): ByteArray = vaultKey ?: run {
        val saved = getMeta("vault_key") // ja to nevar atšifrēt – kļūda, nevis jauna atslēga: vecie dati paliek neaiztikti
        val k = if (saved != null) Base64.decode(decrypt(saved), Base64.NO_WRAP)
        else ByteArray(32).also { java.security.SecureRandom().nextBytes(it); setMeta(writableDatabase, "vault_key", encrypt(Base64.encodeToString(it, Base64.NO_WRAP))) }
        vaultKey = k
        k
    }

    private fun vaultMap(): HashMap<Pair<String, String>, String> {
        vault?.let { return it }
        writableDatabase.execSQL("CREATE TABLE IF NOT EXISTS vault(k TEXT PRIMARY KEY, enc BLOB)")
        val key = javax.crypto.spec.SecretKeySpec(vaultKey(), "AES")
        val m = HashMap<Pair<String, String>, String>()
        val c = Cipher.getInstance("AES/GCM/NoPadding")
        readableDatabase.rawQuery("SELECT enc FROM vault", null).use { q ->
            while (q.moveToNext()) runCatching {
                val b = q.getBlob(0)
                c.init(Cipher.DECRYPT_MODE, key, GCMParameterSpec(128, b, 0, 12))
                val o = org.json.JSONObject(String(c.doFinal(b, 12, b.size - 12), Charsets.UTF_8))
                m[o.getString("E") to o.getString("K")] = o.getString("V")
            }
        }
        vault = m
        return m
    }

    private fun vaultId(ext: String, k: String): String = javax.crypto.Mac.getInstance("HmacSHA256").run {
        init(javax.crypto.spec.SecretKeySpec(vaultKey(), "HmacSHA256"))
        doFinal((ext + "\n" + k).toByteArray(Charsets.UTF_8)).joinToString("") { "%02x".format(it) }.take(32)
    }

    @Synchronized fun vaultAll(): Map<Pair<String, String>, String> = HashMap(vaultMap())

    /** Viss vai nekas: kļūdas gadījumā neviens ieraksts netiek saglabāts un izsaucējs saņem izņēmumu */
    @Synchronized fun vaultPut(ext: String, items: Map<String, String>) {
        val m = vaultMap()
        val key = javax.crypto.spec.SecretKeySpec(vaultKey(), "AES")
        val db = writableDatabase
        db.beginTransaction()
        try {
            for ((k, v) in items) {
                val c = Cipher.getInstance("AES/GCM/NoPadding").apply { init(Cipher.ENCRYPT_MODE, key) }
                val ct = c.doFinal(org.json.JSONObject().put("E", ext).put("K", k).put("V", v).toString().toByteArray(Charsets.UTF_8))
                db.insertWithOnConflict("vault", null, ContentValues().apply { put("k", vaultId(ext, k)); put("enc", c.iv + ct) }, SQLiteDatabase.CONFLICT_REPLACE)
                    .let { check(it != -1L) }
            }
            db.setTransactionSuccessful()
        } finally { db.endTransaction() }
        for ((k, v) in items) m[ext to k] = v
    }

    @Synchronized fun vaultDelete(ext: String, k: String) {
        vaultMap().remove(ext to k)
        writableDatabase.delete("vault", "k=?", arrayOf(vaultId(ext, k)))
    }

    // ---------- Šifrēšana ----------

    private val alias = "brauzer_pw_${mode.key}"

    private fun key(): SecretKey {
        val ks = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (ks.getKey(alias, null) as? SecretKey)?.let { return it }
        val gen = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore")
        gen.init(KeyGenParameterSpec.Builder(alias, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
            .setKeySize(256)
            .build())
        return gen.generateKey()
    }

    private fun encrypt(plain: String): String {
        val c = Cipher.getInstance("AES/GCM/NoPadding")
        c.init(Cipher.ENCRYPT_MODE, key())
        val ct = c.doFinal(plain.toByteArray(Charsets.UTF_8))
        return Base64.encodeToString(c.iv + ct, Base64.NO_WRAP)
    }

    private fun decrypt(enc: String): String {
        val all = Base64.decode(enc, Base64.NO_WRAP)
        val c = Cipher.getInstance("AES/GCM/NoPadding")
        c.init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, all, 0, 12))
        return String(c.doFinal(all, 12, all.size - 12), Charsets.UTF_8)
    }
}

private val SHARED_HOSTS = setOf("github.io", "blogspot.com", "herokuapp.com", "netlify.app", "vercel.app", "pages.dev", "workers.dev", "web.app",
    "firebaseapp.com", "azurewebsites.net", "wordpress.com", "appspot.com", "cloudfront.net", "wixsite.com", "weebly.com", "tumblr.com", "gitlab.io")
private val SECOND_LEVEL = setOf("co", "com", "net", "org", "gov", "edu", "ac", "or", "ne", "go", "gv")

/** Vietne (reģistrējamais domēns): www.oho.lv → oho.lv, m.bbc.co.uk → bbc.co.uk */
fun siteOf(host: String): String {
    val h = host.lowercase().trimEnd('.')
    if (h.all { it.isDigit() || it == '.' } || h.contains(':')) return h
    val p = h.split('.')
    if (p.size <= 2) return h
    var n = if (p.last().length == 2 && p[p.size - 2] in SECOND_LEVEL) 3 else 2
    if (p[p.size - 2] + "." + p.last() in SHARED_HOSTS) n = 3
    return if (p.size <= n) h else p.takeLast(n).joinToString(".")
}
