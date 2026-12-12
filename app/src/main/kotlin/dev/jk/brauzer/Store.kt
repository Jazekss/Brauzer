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

data class HistoryItem(val id: Long, val url: String, val title: String, val ts: Long)
data class SavedTab(val url: String, val title: String, val desktop: Boolean)
data class Credential(val host: String, val user: String, val pass: String)
data class DownloadItem(val dmId: Long, val name: String, val url: String, val ts: Long)

/**
 * Viena datubāze katram režīmam (normal.db / secret.db). Režīmi savā starpā nesaistās.
 * Paroles glabājas šifrētas ar Android Keystore atslēgu (AES-GCM), katram režīmam sava atslēga.
 */
class Store(ctx: Context, private val mode: Mode) :
    SQLiteOpenHelper(ctx, "${mode.key}.db", null, 1) {

    override fun onCreate(db: SQLiteDatabase) {
        db.execSQL("CREATE TABLE history(id INTEGER PRIMARY KEY, url TEXT NOT NULL, title TEXT, ts INTEGER NOT NULL)")
        db.execSQL("CREATE INDEX history_ts ON history(ts)")
        db.execSQL("CREATE TABLE tabs(pos INTEGER, url TEXT, title TEXT, desktop INTEGER)")
        db.execSQL("CREATE TABLE passwords(host TEXT NOT NULL, user TEXT NOT NULL, enc TEXT NOT NULL, ts INTEGER, PRIMARY KEY(host, user))")
        db.execSQL("CREATE TABLE downloads(dm_id INTEGER PRIMARY KEY, name TEXT, url TEXT, ts INTEGER)")
        db.execSQL("CREATE TABLE meta(k TEXT PRIMARY KEY, v TEXT)")
    }

    override fun onUpgrade(db: SQLiteDatabase, oldVersion: Int, newVersion: Int) {}

    // ---------- Vēsture (glabājas 30 dienas) ----------

    fun addHistory(url: String, title: String) {
        val db = writableDatabase
        val now = System.currentTimeMillis()
        // ja pēdējais ieraksts ir tas pats URL – tikai atjaunojam virsrakstu un laiku
        db.rawQuery("SELECT id, url FROM history ORDER BY ts DESC LIMIT 1", null).use { c ->
            if (c.moveToFirst() && c.getString(1) == url) {
                db.update("history", ContentValues().apply { put("title", title); put("ts", now) },
                    "id=?", arrayOf(c.getLong(0).toString()))
                return
            }
        }
        db.insert("history", null, ContentValues().apply { put("url", url); put("title", title); put("ts", now) })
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
            "SELECT id,url,title,ts FROM history WHERE url LIKE ? OR title LIKE ? ORDER BY ts DESC LIMIT $limit",
            arrayOf(q, q)).use { c -> while (c.moveToNext()) out += HistoryItem(c.getLong(0), c.getString(1), c.getString(2) ?: "", c.getLong(3)) }
        return out
    }

    /** Ieteikumi adreses joslai: unikāli URL, biežāk apmeklētie vispirms. */
    fun suggest(query: String, limit: Int = 6): List<HistoryItem> {
        val out = ArrayList<HistoryItem>()
        val q = "%${query.trim()}%"
        readableDatabase.rawQuery(
            "SELECT MAX(id),url,title,MAX(ts),COUNT(*) n FROM history WHERE url LIKE ? OR title LIKE ? GROUP BY url ORDER BY n DESC, MAX(ts) DESC LIMIT $limit",
            arrayOf(q, q)).use { c -> while (c.moveToNext()) out += HistoryItem(c.getLong(0), c.getString(1), c.getString(2) ?: "", c.getLong(3)) }
        return out
    }

    fun deleteHistory(id: Long) = writableDatabase.delete("history", "id=?", arrayOf(id.toString()))
    fun clearHistory() = writableDatabase.delete("history", null, null)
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
                })
            }
            setMeta(db, "current_tab", current.toString())
            db.setTransactionSuccessful()
        } finally { db.endTransaction() }
    }

    fun loadTabs(): Pair<List<SavedTab>, Int> {
        val out = ArrayList<SavedTab>()
        readableDatabase.rawQuery("SELECT url,title,desktop FROM tabs ORDER BY pos", null).use { c ->
            while (c.moveToNext()) out += SavedTab(c.getString(0) ?: "", c.getString(1) ?: "", c.getInt(2) == 1)
        }
        val cur = getMeta("current_tab")?.toIntOrNull() ?: 0
        return out to cur
    }

    private fun setMeta(db: SQLiteDatabase, k: String, v: String) =
        db.insertWithOnConflict("meta", null, ContentValues().apply { put("k", k); put("v", v) }, SQLiteDatabase.CONFLICT_REPLACE)

    private fun getMeta(k: String): String? =
        readableDatabase.rawQuery("SELECT v FROM meta WHERE k=?", arrayOf(k)).use { c -> if (c.moveToFirst()) c.getString(0) else null }

    // ---------- Paroles ----------

    fun savePassword(host: String, user: String, pass: String) {
        writableDatabase.insertWithOnConflict("passwords", null, ContentValues().apply {
            put("host", host); put("user", user); put("enc", encrypt(pass)); put("ts", System.currentTimeMillis())
        }, SQLiteDatabase.CONFLICT_REPLACE)
    }

    fun passwordsFor(host: String): List<Credential> = queryPw("host=?", arrayOf(host))
    fun allPasswords(): List<Credential> = queryPw(null, null)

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

    fun deletePassword(host: String, user: String) =
        writableDatabase.delete("passwords", "host=? AND user=?", arrayOf(host, user))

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
