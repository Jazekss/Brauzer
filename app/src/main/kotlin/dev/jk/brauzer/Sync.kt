package dev.jk.brauzer

import android.content.Context
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.security.KeyStore
import java.security.MessageDigest
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.Mac
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/**
 * Sinhronizācija ar datoru (un citiem telefoniem) caur Brauzer serveri. Protokols – sync/PROTOCOL.md, tas pats, kas Windows Sync.cs.
 * Viss šifrēts telefonā (AES-256-GCM); serveris redz tikai nejaušus id un nesalasāmus datus.
 * Kolekcijas: bm (grāmatzīmes), pw / s.pw (paroles pa režīmiem), rule (paslēptie elementi), tabs (atvērtās cilnes), inbox (sūtījumi).
 */
object Sync {
    const val DEFAULT_ENDPOINT = "https://brauzer-sync.urlguard-relay.workers.dev"
    const val PLATFORM = "android"

    data class Device(val id: String, val name: String, val platform: String, val time: Long, val tabs: List<Pair<String, String>>, val cur: Pair<String, String>? = null)
    /** Atsūtīta saite (no datora): glabājas, līdz to atver vai noņem – bez paziņojumiem */
    data class Recv(val key: String, val title: String, val url: String, val from: String, val time: Long, var seen: Boolean)

    private class Item(val t: Long, val h: String, val d: Boolean, val v: JSONObject?)
    private class State(var k: String = "", var endpoint: String = DEFAULT_ENDPOINT, var device: String = "", var name: String = "",
                        var seq: Long = 0, var last: Long = 0, var lastError: String = "", val items: HashMap<String, Item> = HashMap(),
                        val received: ArrayList<Recv> = ArrayList(),
                        /** citu ierīču pēdējais ciļņu ieraksts – lai pēc palaišanas tie redzami uzreiz */
                        val others: HashMap<String, JSONObject> = HashMap(),
                        /** 1 = vecāku versiju saņemtā (nelietotā) vēsture jau ielikta lokāli */
                        var hv: Int = 0)

    @Volatile private var st: State? = null
    private val lock = Any()
    @Volatile private var running = false
    private var lastKick = 0L
    val otherTabs = ArrayList<Device>()

    private fun file(ctx: Context) = File(ctx.filesDir, "sync.dat")

    // ---------- Stāvoklis (šifrēts ar Android Keystore) ----------
    private fun ksKey(): SecretKey {
        val ks = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (ks.getKey("brauzer_sync", null) as? SecretKey)?.let { return it }
        val gen = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore")
        gen.init(KeyGenParameterSpec.Builder("brauzer_sync", KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).setKeySize(256).build())
        return gen.generateKey()
    }

    private fun load(ctx: Context): State? {
        st?.let { return if (it.k.isNotEmpty()) it else null }
        synchronized(lock) {
            val s = State()
            runCatching {
                val f = file(ctx)
                if (f.exists()) {
                    val all = f.readBytes()
                    val c = Cipher.getInstance("AES/GCM/NoPadding")
                    c.init(Cipher.DECRYPT_MODE, ksKey(), GCMParameterSpec(128, all, 0, 12))
                    val j = JSONObject(String(c.doFinal(all, 12, all.size - 12), Charsets.UTF_8))
                    s.k = j.optString("k"); s.endpoint = j.optString("endpoint", DEFAULT_ENDPOINT); s.device = j.optString("device")
                    s.name = j.optString("name"); s.seq = j.optLong("seq"); s.last = j.optLong("last"); s.lastError = j.optString("lastError"); s.hv = j.optInt("hv")
                    j.optJSONArray("received")?.let { arr -> for (i in 0 until arr.length()) arr.optJSONObject(i)?.let { o ->
                        s.received += Recv(o.optString("k"), o.optString("t"), o.optString("u"), o.optString("f"), o.optLong("time"), o.optBoolean("seen")) } }
                    // vecāka versija citu ierīču cilnes neglabāja – vienreiz nolasa visu no sākuma, lai tās iegūtu
                    if (!j.has("others") && s.k.isNotEmpty()) s.seq = 0
                    j.optJSONObject("others")?.let { o -> for (d in o.keys()) o.optJSONObject(d)?.let { s.others[d] = it } }
                    synchronized(otherTabs) { otherTabs.clear(); for ((d, v) in s.others) otherTabs += toDevice(d, v) }
                    val it = j.optJSONObject("items") ?: JSONObject()
                    for (key in it.keys()) {
                        val o = it.getJSONObject(key)
                        s.items[key] = Item(o.optLong("t"), o.optString("h"), o.optBoolean("d"), o.optJSONObject("v"))
                    }
                }
            }
            st = s
            return if (s.k.isNotEmpty()) s else null
        }
    }

    private fun save(ctx: Context) {
        val s = st ?: return
        runCatching {
            val items = JSONObject()
            for ((k, v) in s.items) items.put(k, JSONObject().put("t", v.t).put("h", v.h).put("d", v.d).apply { v.v?.let { put("v", it) } })
            val j = JSONObject().put("k", s.k).put("endpoint", s.endpoint).put("device", s.device).put("name", s.name)
                .put("seq", s.seq).put("last", s.last).put("lastError", s.lastError).put("hv", s.hv).put("items", items)
                .put("others", JSONObject().apply { s.others.forEach { (d, v) -> put(d, v) } })
                .put("received", JSONArray().apply { s.received.forEach { r -> put(JSONObject().put("k", r.key).put("t", r.title).put("u", r.url).put("f", r.from).put("time", r.time).put("seen", r.seen)) } })
            val c = Cipher.getInstance("AES/GCM/NoPadding")
            c.init(Cipher.ENCRYPT_MODE, ksKey())
            val ct = c.doFinal(j.toString().toByteArray(Charsets.UTF_8))
            val tmp = File(ctx.filesDir, "sync.dat.tmp")
            tmp.writeBytes(c.iv + ct)
            tmp.renameTo(file(ctx))
        }
    }

    private fun toDevice(dev: String, v: JSONObject): Device {
        val list = ArrayList<Pair<String, String>>()
        v.optJSONArray("tabs")?.let { for (i in 0 until it.length()) it.optJSONObject(i)?.let { o -> if (o.optString("u").startsWith("http")) list += o.optString("u") to o.optString("t") } }
        val c = v.optJSONObject("cur")?.let { o -> o.optString("u") to o.optString("t") }?.takeIf { it.first.startsWith("http") }
        return Device(dev, v.optString("name", "?"), v.optString("platform"), v.optLong("time"), list, c)
    }

    fun on(ctx: Context) = load(ctx) != null
    fun deviceId(ctx: Context) = load(ctx)?.device ?: ""
    fun received(ctx: Context): List<Recv> = load(ctx)?.received?.toList() ?: emptyList()
    fun unseen(ctx: Context) = load(ctx)?.received?.count { !it.seen } ?: 0
    fun markSeen(ctx: Context) { val s = load(ctx) ?: return; if (s.received.any { !it.seen }) { s.received.forEach { it.seen = true }; save(ctx) } }
    fun removeReceived(ctx: Context, key: String?) { val s = load(ctx) ?: return; if (key == null) s.received.clear() else s.received.removeAll { it.key == key }; save(ctx) }
    /** Pēc kādas darbības ar saitēm (citās ierīcēs, kas tikko sinhronizētas) – UI atjauno sevi */
    var onChanged: (() -> Unit)? = null

    private var lastTouch = 0L
    /** Lapa atvērta: pēc brīža nosūta savas cilnes, lai otrā ierīcē "pēdējā atvērtā" ir aktuāla (ne biežāk kā 15 s) */
    fun touch(a: BrowserActivity) {
        if (!on(a)) return
        val now = System.currentTimeMillis()
        if (now - lastTouch < 15_000) return
        lastTouch = now
        Handler(Looper.getMainLooper()).postDelayed({ lastKick = System.currentTimeMillis(); now(a) }, 4000)
    }
    private val soonUi = Handler(Looper.getMainLooper())
    /** Pēc lietotāja izmaiņas (jaunās cilnes saites): sinhronizē pēc 3 s, vairākas izmaiņas – vienā reizē */
    fun touchSoon(a: BrowserActivity) {
        if (!on(a)) return
        soonUi.removeCallbacksAndMessages(null)
        soonUi.postDelayed({ lastKick = System.currentTimeMillis(); now(a) }, 3000)
    }
    fun lastSync(ctx: Context) = load(ctx)?.last ?: 0L
    fun lastError(ctx: Context) = load(ctx)?.lastError ?: ""
    fun endpoint(ctx: Context) = load(ctx)?.endpoint ?: DEFAULT_ENDPOINT

    // ---------- Atslēgas ----------
    private fun hmac(key: ByteArray, s: String): ByteArray = Mac.getInstance("HmacSHA256").run { init(SecretKeySpec(key, "HmacSHA256")); doFinal(s.toByteArray(Charsets.UTF_8)) }
    private fun hex(b: ByteArray, n: Int) = b.joinToString("") { "%02x".format(it) }.take(n)
    private fun keyBytes(s: State) = Base64.decode(s.k, Base64.NO_WRAP)
    private fun acct(k: ByteArray) = hex(MessageDigest.getInstance("SHA-256").digest("bzsync-acct".toByteArray() + k), 32)
    private fun token(k: ByteArray) = hex(hmac(k, "bzsync-auth"), 64)
    private fun encKey(k: ByteArray) = hmac(k, "bzsync-enc")
    private fun macKey(k: ByteArray) = hmac(k, "bzsync-id")
    private fun collId(mk: ByteArray, c: String) = hex(hmac(mk, "c:$c"), 16)
    private fun recId(mk: ByteArray, c: String, key: String) = hex(hmac(mk, "r:$c\n$key"), 32)
    private fun rnd(n: Int) = ByteArray(n).also { SecureRandom().nextBytes(it) }

    private fun encrypt(ek: ByteArray, id: String, json: String): String {
        val nonce = rnd(12)
        val c = Cipher.getInstance("AES/GCM/NoPadding")
        c.init(Cipher.ENCRYPT_MODE, SecretKeySpec(ek, "AES"), GCMParameterSpec(128, nonce))
        c.updateAAD(id.toByteArray())
        return Base64.encodeToString(nonce + c.doFinal(json.toByteArray(Charsets.UTF_8)), Base64.NO_WRAP)
    }

    private fun decrypt(ek: ByteArray, id: String, data: String): String? = runCatching {
        val b = Base64.decode(data, Base64.DEFAULT)
        val c = Cipher.getInstance("AES/GCM/NoPadding")
        c.init(Cipher.DECRYPT_MODE, SecretKeySpec(ek, "AES"), GCMParameterSpec(128, b, 0, 12))
        c.updateAAD(id.toByteArray())
        String(c.doFinal(b, 12, b.size - 12), Charsets.UTF_8)
    }.getOrNull()

    // ---------- Sapārošana ----------
    fun isPairCode(s: String) = s.trim().startsWith("BZSYNC1|")
    fun pairCode(ctx: Context): String {
        val s = load(ctx) ?: return ""
        return "BZSYNC1|" + Base64.encodeToString(keyBytes(s), Base64.URL_SAFE or Base64.NO_WRAP or Base64.NO_PADDING) + "|" + s.endpoint
    }

    /** null = izdevās, citādi kļūdas teksts */
    fun enable(ctx: Context, code: String?): String? {
        load(ctx)
        var ep = DEFAULT_ENDPOINT
        val k: ByteArray
        if (code != null) {
            val p = code.trim().split('|')
            if (p.size < 3 || p[0] != "BZSYNC1") return tr("Nederīgs sinhronizācijas kods")
            k = runCatching { Base64.decode(p[1], Base64.URL_SAFE) }.getOrNull() ?: return tr("Nederīgs sinhronizācijas kods")
            if (k.size != 32) return tr("Nederīgs sinhronizācijas kods")
            ep = p[2].trimEnd('/')
        } else k = rnd(32)
        st = State(k = Base64.encodeToString(k, Base64.NO_WRAP), endpoint = ep, device = hex(rnd(16), 32),
            name = (Build.MANUFACTURER.replaceFirstChar { it.uppercase() } + " " + Build.MODEL).trim())
        vaultRev = 0; vaultHealed = false
        save(ctx)
        return null
    }

    fun disable(ctx: Context) {
        st = State(); file(ctx).delete(); synchronized(otherTabs) { otherTabs.clear() }
    }

    // ---------- HTTP ----------
    private fun http(method: String, url: String, tok: String, body: String? = null): Pair<Int, String> {
        val c = URL(url).openConnection() as HttpURLConnection
        c.requestMethod = method; c.connectTimeout = 15000; c.readTimeout = 30000
        c.setRequestProperty("Authorization", "Bearer $tok")
        st?.device?.takeIf { it.isNotEmpty() }?.let { c.setRequestProperty("X-Device", it) }
        if (body != null) {
            c.doOutput = true; c.setRequestProperty("Content-Type", "application/json")
            c.outputStream.use { it.write(body.toByteArray(Charsets.UTF_8)) }
        }
        val code = c.responseCode
        val txt = runCatching { (if (code < 400) c.inputStream else c.errorStream)?.bufferedReader()?.readText() ?: "" }.getOrDefault("")
        c.disconnect()
        return code to txt
    }

    private class Rec(val id: String, val coll: String, val data: String)

    private fun makeRec(k: ByteArray, coll: String, key: String, payload: JSONObject): Rec {
        val mk = macKey(k); val id = recId(mk, coll, key)
        return Rec(id, collId(mk, coll), encrypt(encKey(k), id, payload.toString()))
    }

    private fun push(s: State, k: ByteArray, recs: List<Rec>): Boolean {
        for (part in recs.chunked(200)) {
            val arr = JSONArray()
            part.forEach { arr.put(JSONObject().put("id", it.id).put("coll", it.coll).put("data", it.data)) }
            val (code, txt) = http("POST", s.endpoint + "/v1/" + acct(k) + "/push", token(k), JSONObject().put("records", arr).toString())
            if (code !in 200..299) { s.lastError = "push HTTP $code $txt"; return false }
        }
        return true
    }

    // ---------- Hash ----------
    private fun canon(v: Any?): String = when (v) {
        is JSONObject -> v.keys().asSequence().sorted().joinToString(",", "{", "}") { JSONObject.quote(it) + ":" + canon(v.opt(it)) }
        is JSONArray -> (0 until v.length()).joinToString(",", "[", "]") { canon(v.opt(it)) }
        is String -> JSONObject.quote(v)
        null, JSONObject.NULL -> "null"
        else -> v.toString()
    }
    private fun hash(v: JSONObject) = hex(MessageDigest.getInstance("SHA-256").digest(canon(v).toByteArray()), 24)
    private fun merge(local: JSONObject, prev: JSONObject?): JSONObject {
        val r = JSONObject(local.toString())
        prev?.keys()?.forEach { if (!r.has(it)) r.put(it, prev.get(it)) }
        return r
    }

    // ---------- Kolekcijas ----------
    /** lean – stāvoklī glabā tikai {last, dev} (vēsture: tūkstošiem ierakstu) */
    private class Coll(val name: String, val snap: () -> Map<String, JSONObject>, val apply: (String, JSONObject?) -> Unit, val lean: Boolean = false,
        /** tikai pievieno un maina: ja ieraksts te pazudis, to nevis dzēš citur, bet paņem atpakaļ no servera */
        val append: Boolean = false)
    private var vaultRev = 0L
    private var vaultHealed = false
    private const val HIST_DAYS = 30L
    private fun histCut() = System.currentTimeMillis() - HIST_DAYS * 86_400_000L
    private fun leanV(c: Coll?, v: JSONObject?): JSONObject? = if (v == null || c?.lean != true) v else JSONObject().put("last", v.optLong("last"))

    private fun bmMeta(n: Store, url: String, v: JSONObject) =
        n.setBookmarkMeta(url, if (v.has("folder")) v.optString("folder") else null, if (v.has("pos")) v.optLong("pos") else null, v.optInt("imp") == 1)

    private fun colls(a: BrowserActivity, s0: State): List<Coll> {
        val n = a.store(Mode.NORMAL); val sec = a.store(Mode.SECRET)
        fun pwColl(name: String, s: Store) = Coll(name,
            { s.allPasswords().associate { (it.host + "\n" + it.user) to JSONObject().put("host", it.host).put("user", it.user).put("pass", it.pass) } },
            { key, v ->
                val i = key.indexOf('\n')
                if (i >= 0) { if (v == null) s.deletePassword(key.substring(0, i), key.substring(i + 1)) else s.savePassword(v.optString("host", key.substring(0, i)), v.optString("user", key.substring(i + 1)), v.optString("pass")) }
            })
        return listOf(
            // mapi, vietu un "imp" sūta tikai, ja tie zināmi – citādi merge() atstāj datora vērtības
            Coll("bm", { n.bookmarks().associate { b -> b.url to JSONObject().put("url", b.url).put("title", b.title).apply {
                b.folder?.let { put("folder", it) }; b.spos?.let { put("pos", it) }; if (b.imported) put("imp", 1) } } }, { url, v ->
                if (v == null) n.removeBookmark(url)
                else {
                    val title = v.optString("title")
                    val ex = n.bookmark(url)
                    if (ex == null) n.addBookmark(url, title) else if (ex.title != title) n.renameBookmark(ex.uuid, title)
                    bmMeta(n, url, v)
                }
            }),
            pwColl("pw", n), pwColl("s.pw", sec),
            Coll("link", { StartPage.snapLinks(a.applicationContext, n) }, { u, v -> StartPage.applyLink(a.applicationContext, n, u, v) }),
            Coll("s.link", { StartPage.snapLinks(a.applicationContext, sec) }, { u, v -> StartPage.applyLink(a.applicationContext, sec, u, v) }),
            Coll("hist", {
                val m = LinkedHashMap<String, JSONObject>()
                if (a.prefs.syncHistory) for (h in n.historyLatest(histCut())) {
                    if (h.url.length > 2000) continue
                    val mine = h.dev.isEmpty()
                    m[h.url] = JSONObject().put("url", h.url).put("title", h.title).put("last", h.ts)
                        .put("dev", if (mine) s0.device else h.dev).put("dn", if (mine) s0.name else h.devName)
                }
                m
            }, { url, v ->
                if (a.prefs.syncHistory) {
                    if (v == null) n.deleteHistoryUrl(url)
                    else {
                        val dev = v.optString("dev"); val mine = dev == s0.device
                        n.applySyncedVisit(url, v.optString("title"), v.optLong("last"), if (mine) "" else dev, if (mine) "" else v.optString("dn"))
                    }
                }
            }, lean = true),
            Coll("s.ext", { VaultExt.snap(a) }, { _, _ -> }, append = true),
            Coll("rule", { n.allRules().filter { it.selector != UNLOCK_SCROLL }.associate { (it.host + "\n" + it.selector) to JSONObject().put("host", it.host).put("sel", it.selector) } }, { key, v ->
                val i = key.indexOf('\n')
                if (i >= 0) {
                    val host = key.substring(0, i); val sel = key.substring(i + 1)
                    if (v == null) n.allRules().filter { it.host == host && it.selector == sel }.forEach { n.deleteRule(it.uuid) }
                    else n.addRule(host, sel)
                }
            }),
        )
    }

    /** Sinhronizē, ja ieslēgts un nav darīts pēdējās 30 s (onResume u.c.) */
    /** Adreses josla fokusā: sinhronizē, ja pēdējā reize bija pirms vairāk nekā 8 s */
    fun kickNow(a: BrowserActivity, done: () -> Unit) {
        if (!on(a) || System.currentTimeMillis() - lastKick < 8_000) return
        lastKick = System.currentTimeMillis()
        now(a) { e -> if (e == null) done() }
    }

    fun kick(a: BrowserActivity) {
        if (!on(a) || System.currentTimeMillis() - lastKick < 30_000) return
        lastKick = System.currentTimeMillis()
        now(a)
    }

    /** Pilns cikls fona pavedienā; done izsauc UI pavedienā ar kļūdu vai null */
    fun now(a: BrowserActivity, done: ((String?) -> Unit)? = null) {
        val s = load(a) ?: return
        if (running) { done?.invoke(null); return }
        running = true
        val ui = Handler(Looper.getMainLooper())
        // atvērtās cilnes jāsavāc UI pavedienā
        val mine = JSONArray()
        a.tabs[Mode.NORMAL]!!.filter { !it.incognito && it.url.startsWith("http") }.take(100).forEach { mine.put(JSONObject().put("u", it.url).put("t", it.title)) }
        val curTab = a.current[Mode.NORMAL]?.takeIf { !it.incognito && it.url.startsWith("http") }
        val curObj = curTab?.let { JSONObject().put("u", it.url).put("t", it.title) }
        Thread {
            val err = runCatching { cycle(a, s, mine, curObj, ui) }.getOrElse { it.message ?: it.toString() }
            s.lastError = err ?: ""
            if (err == null) s.last = System.currentTimeMillis()
            save(a)
            running = false
            ui.post { if (revoked) { revoked = false; disable(a) }; onChanged?.invoke(); done?.invoke(err) }
        }.start()
    }

    private fun cycle(a: BrowserActivity, s: State, mine: JSONArray, curObj: JSONObject?, ui: Handler): String? {
        val k = keyBytes(s); val ek = encKey(k); val mk = macKey(k); val acct = acct(k); val tok = token(k)
        val cs = colls(a, s).associateBy { it.name }
        val incoming = ArrayList<Triple<String, String, JSONObject?>>()
        val inbox = ArrayList<Pair<String, JSONObject>>()
        val tabs = HashMap<String, JSONObject?>()
        val live = HashSet<String>() // ieraksti, kas līdz šim te bija (ne dzēsti)
        val hv0 = s.hv
        var seq = s.seq
        for (guard in 0 until 200) {
            val (code, body) = http("GET", s.endpoint + "/v1/" + acct + "/pull?since=" + seq + "&limit=500", tok)
            if (code == 403 && body.contains("revoked")) { revoked = true; return tr("Šī ierīce ir atslēgta no sinhronizācijas") }
            if (code !in 200..299) return "pull HTTP $code $body"
            val j = JSONObject(body)
            val arr = j.getJSONArray("records")
            for (i in 0 until arr.length()) {
                val r = arr.getJSONObject(i)
                val id = r.getString("id")
                val p = decrypt(ek, id, r.getString("data"))?.let { runCatching { JSONObject(it) }.getOrNull() } ?: continue
                val c = p.optString("c"); val key = p.optString("k"); val t = p.optLong("t"); val del = p.optInt("d") == 1
                if (recId(mk, c, key) != id) continue
                val v = if (del) null else p.optJSONObject("v")
                when (c) {
                    "inbox" -> if (v != null) inbox += key to v
                    "tabs" -> if (key != s.device) tabs[key] = v
                    else -> {
                        val sk = "$c\n$key"
                        val cur = s.items[sk]
                        if (cur != null && cur.t >= t) continue
                        if (cur != null && !cur.d) live += sk
                        s.items[sk] = Item(t, v?.let { hash(it) } ?: "", del, leanV(cs[c], v))
                        if (cs.containsKey(c)) incoming += Triple(c, key, v)
                    }
                }
            }
            seq = j.optLong("seq", seq)
            if (!j.optBoolean("more")) break
        }

        // versijas līdz 0.9.17 vēstures ierakstus glabāja stāvoklī, bet nelietoja – ieliek tos vēsturē, citādi tie izskatītos lokāli dzēsti
        if (s.hv < 1) {
            val hc = cs["hist"]!!
            for (sk in s.items.keys.filter { it.startsWith("hist\n") }) {
                val it = s.items[sk]!!
                if (it.d || it.v?.has("url") != true) continue
                runCatching { hc.apply(sk.substring(5), it.v) }
                s.items[sk] = Item(it.t, it.h, false, leanV(hc, it.v))
            }
            s.hv = 1
        }
        // līdz 0.9.23 jaunās cilnes saites no datora stāvoklī nonāca, bet netika liktas – citādi tās izskatītos dzēstas
        val touched = HashSet<String>()
        if (s.hv < 2) {
            for ((sk, it) in s.items.entries.toList()) {
                val c = sk.substringBefore('\n')
                if (c != "link" && c != "s.link" || it.d || it.v == null) continue
                runCatching { cs[c]!!.apply(sk.substringAfter('\n'), it.v) }; touched += c
            }
            s.hv = 2
        }
        // līdz 0.9.23 grāmatzīmju mapes no datora netika liktas – ieliek jau saņemtās (tikai esošajām grāmatzīmēm)
        if (s.hv < 3) {
            val n = a.store(Mode.NORMAL)
            for ((sk, it) in s.items.entries.toList()) if (sk.startsWith("bm\n") && !it.d && it.v != null) runCatching { bmMeta(n, sk.substring(3), it.v!!) }
            s.hv = 3
            ui.post { a.buildBookmarkBar() }
        }
        // lietotājs te tikko izdzēsa, bet dzēšana vēl nav nosūtīta – citas ierīces kopija to nedrīkst atjaunot (zemāk nosūtīs dzēšanu)
        // šifrēto paplašinājumu dati – visi vienā reizē. Vērtība stāvoklī paliek, līdz tā tiešām ierakstīta datubāzē
        // (arī tie, ko vecāka versija saņēma, bet nepazina)
        incoming.removeAll { it.first == "s.ext" }
        val vault = s.items.entries.filter { it.key.startsWith("s.ext\n") && it.value.v != null }.map { it.key.substring(6) to it.value.v!! }
        if (vault.isNotEmpty()) {
            VaultExt.apply(a, vault) // kļūda pārtrauc ciklu, un nākamreiz mēģina vēlreiz
            for ((k0, _) in vault) s.items["s.ext\n$k0"]?.let { s.items["s.ext\n$k0"] = Item(it.t, it.h, it.d, null) }
            vaultRev = 0
        }
        val have = HashMap<String, Set<String>?>()
        incoming.removeAll { (c, key, v) ->
            v != null && "$c\n$key" in live && !cs[c]!!.lean && (hv0 >= 2 || c != "link" && c != "s.link") &&
                have.getOrPut(c) { runCatching { cs[c]!!.snap().keys.toSet() }.getOrNull() }?.contains(key) == false
        }
        for ((c, key, v) in incoming) { runCatching { cs[c]!!.apply(key, v) }; if (c == "link" || c == "s.link") touched += c }
        if (incoming.any { it.first == "bm" }) ui.post { a.buildBookmarkBar() }
        for (c in touched) StartPage.linksApplied(a.applicationContext, a.store(if (c == "link") Mode.NORMAL else Mode.SECRET))

        synchronized(otherTabs) {
            for ((dev, v) in tabs) {
                otherTabs.removeAll { it.id == dev }
                if (v == null) { s.others.remove(dev); continue }
                s.others[dev] = v
                otherTabs += toDevice(dev, v)
            }
        }

        val pushes = ArrayList<Rec>()
        val now = System.currentTimeMillis()
        // sūtījumi šai ierīcei (no datora: cilnes)
        for ((key, v) in inbox) {
            val to = v.optString("to")
            if (v.optString("fromDevice") == s.device || (to != PLATFORM && to != s.device && to != "any")) continue
            if (v.optString("app") == "tab" && v.optString("url").startsWith("http")) {
                // bez paziņojuma: nonāk buferī "Atsūtītās saites" (punkts pie izvēlnes, adreses joslas ieteikumos)
                if (s.received.none { it.key == key }) s.received.add(0, Recv(key, v.optString("title"), v.optString("url"), v.optString("from"), now, false))
                while (s.received.size > 50) s.received.removeAt(s.received.size - 1)
                pushes += makeRec(k, "inbox", key, JSONObject().put("c", "inbox").put("k", key).put("t", now).put("d", 1))
            }
        }

        // ja nosūtīt neizdodas, ieraksti atgriežas iepriekšējā stāvoklī – nākamreiz tos sūtīs vēlreiz
        val undo = HashMap<String, Item?>()
        var vaultNow = vaultRev
        var heal = false
        for (c in cs.values) {
            if (c.append) { if (VaultExt.rev == vaultRev) continue; vaultNow = VaultExt.rev }
            val snap = runCatching { c.snap() }.getOrNull() ?: continue
            for ((key, local) in snap) {
                val sk = c.name + "\n" + key
                val prev = s.items[sk]
                // citas ierīces vēstures ierakstu atpakaļ nesūta (tikai dzēšanu)
                if (c.lean && prev != null && !prev.d && local.optString("dev") != s.device) continue
                val v = if (c.lean) local else merge(local, prev?.v)
                val h = hash(v)
                if (prev != null && !prev.d && prev.h == h) continue
                val at = maxOf(now, (prev?.t ?: 0) + 1) // arī tad, ja otras ierīces pulkstenis steidzas
                undo[sk] = prev
                s.items[sk] = Item(at, h, false, if (c.append) null else leanV(c, v))
                pushes += makeRec(k, c.name, key, JSONObject().put("c", c.name).put("k", key).put("t", at).put("d", 0).put("v", v))
            }
            for (sk in s.items.keys.filter { it.startsWith(c.name + "\n") }) {
                val it = s.items[sk]!!
                if (it.d) continue
                val key = sk.substring(c.name.length + 1)
                if (snap.containsKey(key)) continue
                if (c.append) {
                    if (!vaultHealed) { s.items.remove(sk); heal = true } // vienreiz palaišanas laikā: nākamajā ciklā nolasa visu no sākuma
                    continue
                }
                // vēsture, kas vienkārši novecojusi vai sinhronizācija izslēgta – citās ierīcēs nedzēš
                if (c.lean && (!a.prefs.syncHistory || (it.v?.optLong("last") ?: 0L) < histCut() + 3_600_000)) { s.items.remove(sk); continue }
                val at = maxOf(now, it.t + 1)
                undo[sk] = it
                s.items[sk] = Item(at, "", true, null)
                pushes += makeRec(k, c.name, key, JSONObject().put("c", c.name).put("k", key).put("t", at).put("d", 1))
            }
        }
        val th = hash(JSONObject().put("tabs", mine).put("cur", curObj ?: JSONObject()))
        val pt = s.items["tabs\n" + s.device]
        if (pt == null || pt.h != th || now - pt.t > 3_600_000) {
            s.items["tabs\n" + s.device] = Item(now, th, false, null)
            pushes += makeRec(k, "tabs", s.device, JSONObject().put("c", "tabs").put("k", s.device).put("t", now).put("d", 0)
                .put("v", JSONObject().put("name", s.name).put("platform", PLATFORM).put("time", now).put("tabs", mine).apply { curObj?.let { put("cur", it) } }))
        }
        var sent = false
        try { sent = pushes.isEmpty() || push(s, k, pushes) }
        finally { if (!sent) for ((sk, it) in undo) if (it == null) s.items.remove(sk) else s.items[sk] = it }
        if (!sent) return s.lastError
        vaultRev = vaultNow
        if (heal) { vaultHealed = true; seq = 0 }
        s.seq = seq
        return null
    }

    /** Sūtījums uz datoru: app = "Note+", "AniSprite" vai "tab". Fona pavedienā; done UI pavedienā. */
    fun send(a: BrowserActivity, app: String, title: String, text: String, url: String, pageUrl: String = "", imgUrl: String = "", done: (Boolean) -> Unit) {
        val s = load(a) ?: return done(false)
        val ui = Handler(Looper.getMainLooper())
        Thread {
            val ok = runCatching {
                val k = keyBytes(s)
                val v = JSONObject().put("to", "windows").put("app", app).put("title", title).put("text", text).put("url", url)
                    .put("pageUrl", pageUrl).put("from", s.name).put("fromDevice", s.device)
                if (imgUrl.isNotEmpty()) v.put("imgUrl", imgUrl)
                val key = hex(rnd(16), 32)
                push(s, k, listOf(makeRec(k, "inbox", key, JSONObject().put("c", "inbox").put("k", key).put("t", System.currentTimeMillis()).put("d", 0).put("v", v))))
            }.getOrDefault(false)
            ui.post { done(ok) }
        }.start()
    }

    @Volatile private var revoked = false
    data class DevInfo(val dev: String, val first: Long, val last: Long, val city: String, val country: String, val revoked: Boolean)

    fun devices(a: BrowserActivity, done: (List<DevInfo>?) -> Unit) {
        val s = load(a) ?: return done(null)
        val ui = Handler(Looper.getMainLooper())
        Thread {
            val r = runCatching {
                val k = keyBytes(s)
                val (code, body) = http("GET", s.endpoint + "/v1/" + acct(k) + "/devices", token(k))
                if (code !in 200..299) null else JSONObject(body).getJSONArray("devices").let { arr ->
                    (0 until arr.length()).map { i -> arr.getJSONObject(i).let { o -> DevInfo(o.optString("dev"), o.optLong("first"), o.optLong("last"), o.optString("city"), o.optString("country"), o.optInt("revoked") != 0) } }
                }
            }.getOrNull()
            ui.post { done(r) }
        }.start()
    }

    /** Atslēdz citu ierīci: serveris to vairs nelaiž, tās cilnes tiek dzēstas */
    fun revoke(a: BrowserActivity, dev: String, done: (String?) -> Unit) {
        val s = load(a) ?: return done(null)
        val ui = Handler(Looper.getMainLooper())
        Thread {
            val err = runCatching {
                val k = keyBytes(s)
                val (code, _) = http("DELETE", s.endpoint + "/v1/" + acct(k) + "/devices/" + dev, token(k))
                if (code !in 200..299) "HTTP $code" else {
                    push(s, k, listOf(makeRec(k, "tabs", dev, JSONObject().put("c", "tabs").put("k", dev).put("t", System.currentTimeMillis()).put("d", 1))))
                    synchronized(otherTabs) { otherTabs.removeAll { it.id == dev } }
                    s.others.remove(dev); save(a)
                    null
                }
            }.getOrElse { it.message }
            ui.post { done(err) }
        }.start()
    }

    fun wipeServer(a: BrowserActivity, done: (String?) -> Unit) {
        val s = load(a) ?: return done(null)
        val ui = Handler(Looper.getMainLooper())
        Thread {
            val err = runCatching {
                val k = keyBytes(s)
                val (code, _) = http("DELETE", s.endpoint + "/v1/" + acct(k), token(k))
                if (code in 200..299) null else "HTTP $code"
            }.getOrElse { it.message }
            ui.post { if (err == null) disable(a); done(err) }
        }.start()
    }
}
