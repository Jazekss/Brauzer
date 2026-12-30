package dev.jk.brauzer

import android.app.Activity
import android.app.AlarmManager
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.util.Base64
import android.webkit.WebView
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.concurrent.Executors

/**
 * Jaunās cilnes lapa (assets/start/start.html, kopīga ar Windows). To ieraksta newtab.html dokumentā, tāpēc cilnes adrese nemainās.
 * Lapa ar Brauzer sarunājas ar ziņām, kurām jābūt šīs cilnes atslēgai (Tab.startKey).
 */
object StartPage {
    val io = Executors.newSingleThreadExecutor()
    private val ui = Handler(Looper.getMainLooper())
    private var html: String? = null
    private var state: String? = null
    private var stateRead = false

    // ---------- Lietotāja bloki (uzdevumi, piezīme, izlozes…) ----------
    private fun stateFile(c: Context) = File(c.filesDir, "newtab.json")

    @Synchronized private fun state(c: Context): String? {
        if (!stateRead) {
            stateRead = true
            state = runCatching { stateFile(c).readText().also { JSONObject(it) } }.getOrNull()
        }
        return state
    }

    /** Raksta uzreiz: Android procesu var beigt jebkurā brīdī */
    @Synchronized private fun save(c: Context, json: String): Boolean {
        if (json.length > 2_000_000 || json == state(c)) return false
        state = json
        val tmp = File(c.filesDir, "newtab.json.tmp")
        runCatching { tmp.writeText(json); tmp.renameTo(stateFile(c)) }
        return true
    }

    // ---------- Saites ----------
    data class Link(val url: String, val name: String, val pos: Int = 0)

    private val host = Regex("^([^@/]*@)?([\\p{L}\\p{N}._-]+|\\[[0-9a-fA-F:.]+])(:\\d{1,5})?$")
    fun webUrl(s0: String): String? {
        var s = s0.trim()
        if (s.isEmpty()) return null
        if ("://" !in s) s = "https://$s"
        val u = Uri.parse(s)
        if (u.scheme?.lowercase() !in setOf("http", "https") || ' ' in s || !host.matches(u.encodedAuthority ?: "")) return null
        return if (u.path.isNullOrEmpty() && u.query == null) "$s/" else s
    }

    fun site(url: String): String = Uri.parse(url).encodedAuthority?.substringAfter('@')?.lowercase()?.removePrefix("www.") ?: ""

    // Pašam pievienotās saites: parastajā režīmā iestatījumos, slepenajā – šifrētas tā datubāzē
    private fun sec(st: Store) = st.mode == Mode.SECRET
    @Synchronized private fun pins(c: Context, st: Store): MutableList<Link> = runCatching {
        val a = JSONArray(if (sec(st)) st.links() ?: "[]" else Prefs(c).startLinks)
        (0 until a.length()).map { a.getJSONObject(it).let { o -> Link(o.getString("u"), o.optString("n"), o.optInt("pos", it)) } }.toMutableList()
    }.getOrDefault(mutableListOf())

    @Synchronized private fun setPins(c: Context, st: Store, l: List<Link>, number: Boolean = true) {
        val s = JSONArray(l.mapIndexed { i, x -> JSONObject().put("u", x.url).put("n", x.name).put("pos", if (number) i else x.pos) }).toString()
        if (sec(st)) st.setLinks(s) else Prefs(c).startLinks = s
    }

    fun hasPins(c: Context, st: Store) = pins(c, st).isNotEmpty()

    // ---------- Sinhronizācija ar datoru ----------
    fun snapLinks(c: Context, st: Store): Map<String, JSONObject> = pins(c, st).mapIndexed { i, l -> l.url to JSONObject().put("url", l.url).put("title", l.name).put("pos", i) }.toMap()

    @Synchronized fun applyLink(c: Context, st: Store, url: String, v: JSONObject?) {
        val l = pins(c, st); val i = l.indexOfFirst { it.url == url }
        if (v == null) { if (i >= 0) l.removeAt(i) }
        else {
            if (webUrl(url) == null) return
            val n = Link(url, v.optString("title"), v.optInt("pos", l.size))
            if (i >= 0) l[i] = n else l += n
        }
        setPins(c, st, l, number = false)
    }

    /** Pēc saņemto izmaiņu ielikšanas: kārtība pēc «pos»; vienādu – pēc adreses, lai abās ierīcēs iznāk vienādi */
    fun linksApplied(c: Context, st: Store) {
        synchronized(this) { setPins(c, st, pins(c, st).sortedWith(compareBy({ it.pos }, { it.url }))) }
        refreshLinks(c, st); StartIcons.fetch(c, st)
    }

    private val skip = Regex("^(accounts|login|auth|sso|consent|id|signin)\\.")

    /** Īss nosaukums: sākumlapas virsraksts, ja tas ir īss, citādi vietnes vārds (zīmols, kā to raksta pati vietne) */
    private fun name(site: String, title: String?, titles: List<String> = emptyList()): String {
        val t = (title ?: "").replace(Regex("^\\(\\d+\\+?\\)\\s*"), "").trim()
        if (t.length in 1..18) return t
        val h = site.substringBefore(':')
        if (Regex("^[\\d.]+$").matches(h) || '.' !in h) return site
        val p = h.split('.'); val n = p.size
        val w = if (n > 2 && p[n - 2].length > 3) (if (p[0].length > 2) p[0] + "." else "") + p[n - 2]
            else if (p[n - 2].length > 3 || n == 2) p[n - 2] else p[n - 3]
        for (x in titles) Regex("\\b" + Regex.escape(w) + "\\b", RegexOption.IGNORE_CASE).find(x)?.let { if (it.value != w) return it.value }
        return w.replaceFirstChar { it.uppercase() }
    }

    /** Visbiežāk apmeklētās vietnes (vēsture glabājas 30 dienas) */
    private fun top(st: Store): List<Link> = st.mostVisited(800)
        .map { site(it.url) to it }.filter { it.first.isNotEmpty() && !skip.containsMatchIn(it.first) }
        .groupBy({ it.first }, { it.second }).entries
        .map { (s, l) -> Triple(s, l, l.sumOf { it.visits }) }.filter { it.third >= 2 }.sortedByDescending { it.third }.take(24)
        .map { (s, l, _) ->
            val u = Uri.parse(l[0].url); val home = "${u.scheme}://${u.encodedAuthority}/"
            Link(home, name(s, l.firstOrNull { it.url == home }?.title, l.map { it.title }))
        }

    private fun links(c: Context, st: Store): JSONArray {
        val p = Prefs(c); val pins = pins(c, st); val have = pins.map { site(it.url) }.toSet(); val hidden = p.startHidden
        val all = pins.map { it.copy(name = it.name.ifBlank { name(site(it.url), null) }) to true } +
            (if (sec(st)) emptyList() else top(st)).filter { site(it.url) !in have && site(it.url) !in hidden }.take((11 - pins.size).coerceAtLeast(0)).map { it to false }
        StartIcons.keep(c, st, all.map { it.first.url })
        return JSONArray(all.map { (l, pin) ->
            JSONObject().put("u", l.url).put("n", l.name).put("p", if (pin) 1 else 0)
                .put("ic", StartIcons.cached(c, st, l.url)?.let { "data:image/png;base64," + Base64.encodeToString(it, Base64.NO_WRAP) } ?: JSONObject.NULL)
        })
    }

    fun linkUrls(c: Context, st: Store): List<String> { val a = links(c, st); return (0 until a.length()).map { a.getJSONObject(it).getString("u") } }

    // ---------- Lapa ----------
    fun on(a: BrowserActivity, t: Tab) = a.prefs.startOn && a.liteLevel < 2 && a.prefs.javascript && a.msgListener
    private fun plain(t: Tab) = t.incognito || t.base == Mode.SECRET

    /** Ieraksta lapu; js pārbaude __bzS neļauj to darīt divreiz vienā dokumentā (document.close arī izsauc onPageFinished) */
    fun inject(a: BrowserActivity, t: Tab, w: WebView) {
        if (!on(a, t)) { t.startKey = ""; w.evaluateJavascript("window.__bzS||(document.body.className='')", null); return }
        w.evaluateJavascript("window.__bzS?0:(window.__bzS=1)") { r ->
            if (r != "1" || t.web !== w) return@evaluateJavascript
            val key = java.util.UUID.randomUUID().toString().replace("-", "")
            val dark = t.incognito || a.isDark()
            val bg = Palette.of(t.base, t.incognito, dark).bg
            val st = a.store(t.base)
            t.startKey = key
            io.execute {
                val page = runCatching { build(a.applicationContext, st, key, dark, if (plain(t)) bg else null, !t.incognito) }.getOrNull() ?: return@execute
                ui.post {
                    if (t.web !== w || t.startKey != key || !a.isInternal(w.url ?: "")) return@post
                    w.evaluateJavascript("window.BzStart={post:function(m){BzNew.postMessage(m)}};document.open();document.write(${JSONObject.quote(page)});document.close()", null)
                    if (!t.incognito) StartIcons.fetch(a.applicationContext, st)
                }
            }
        }
    }

    private fun build(c: Context, st: Store, key: String, dark: Boolean, plainBg: Int?, withLinks: Boolean): String {
        val src = html ?: c.assets.open("start/start.html").bufferedReader().readText().also { html = it }
        val tr = JSONObject()
        if (L.code != "lv") Regex("\\bT\\('([^']+)'").findAll(src).forEach { m -> val k = m.groupValues[1]; val v = L.t(k); if (v != k) tr.put(k, v) }
        val d = JSONObject().put("k", key).put("lang", L.code).put("theme", if (dark) "dark" else "light").put("tr", tr)
        if (plainBg != null) {
            // privātā cilne: tikai debesis un logo – ne saišu, ne pierakstu, ne pieprasījumu tīklā
            d.put("plain", true).put("logo", "logo.svg").put("bg", String.format("#%06X", plainBg and 0xFFFFFF))
            if (withLinks) d.put("links", links(c, st)) // slepenajā režīmā – savas saites (tikai pašam pievienotās)
        } else {
            state(c)?.let { d.put("s", JSONObject(it)) }
            d.put("linksOn", Prefs(c).startLinksOn).put("links", links(c, st))
            val tp = JSONObject(); val langs = JSONArray()
            for ((code, name) in L.LANGS) StartFeeds.feeds(c)[code]?.let { f ->
                tp.put(code, JSONObject().put("name", f.name).put("t", JSONArray(f.topics.keys)))
                langs.put(JSONArray(listOf(code, name)))
            }
            d.put("topics", tp).put("langs", langs)
            d.put("news", StartFeeds.lastNews(c) ?: JSONObject.NULL).put("wx", StartFeeds.lastWeather ?: JSONObject.NULL).put("mu", Music.state() ?: JSONObject.NULL)
        }
        // «<» tekstos nedrīkst aizvērt <script>
        return src.replace("/*%%DATA%%*/{}", d.toString().replace("<", "\\u003c").replace("\u2028", "\\u2028").replace("\u2029", "\\u2029"))
    }

    // ---------- Ziņas lapai ----------
    var activity: java.lang.ref.WeakReference<BrowserActivity>? = null

    fun push(o: JSONObject, except: Tab? = null, mode: Mode = Mode.NORMAL) = ui.post {
        val a = activity?.get() ?: return@post
        a.tabs[mode]!!.forEach { if (it !== except) send(a, it, o) }
    }

    private fun send(a: BrowserActivity, t: Tab, o: JSONObject) {
        val w = t.web ?: return
        if (t.startKey.isEmpty() || t.incognito || !a.isInternal(w.url ?: "")) return
        w.evaluateJavascript("window.__bz&&__bz($o)", null)
    }

    fun refreshLinks(c: Context, st: Store) = io.execute {
        runCatching { push(JSONObject().put("linksOn", Prefs(c).startLinksOn).put("links", links(c, st)), mode = st.mode) }
    }

    // ---------- Ziņas no lapas ----------
    fun onMessage(a: BrowserActivity, t: Tab, data: String) {
        val o = runCatching { JSONObject(data) }.getOrNull() ?: return
        if (t.startKey.isEmpty() || o.optString("k") != t.startKey || t.incognito || !a.isInternal(t.web?.url ?: "")) return
        val c = a.applicationContext; val p = a.prefs; val st = a.store(t.base); val sec = sec(st)
        if (sec && o.optString("a") !in setOf("open", "ladd", "ledit", "lpin", "ldel", "lmove")) return
        val u = o.optString("u")
        fun changed(l: List<Link>) { setPins(c, st, l); refreshLinks(c, st); StartIcons.fetch(c, st); Sync.touchSoon(a) }
        when (o.optString("a")) {
            "save" -> o.optJSONObject("s")?.let { s -> io.execute { if (save(c, s.toString())) push(JSONObject().put("s", s), except = t) } }
            "open" -> webUrl(u)?.let { url ->
                if (o.optBoolean("sh")) a.newTab(url, false, focus = false, parent = t, sameGroup = true)
                else if (o.optBoolean("bg")) a.openInBackground(t, url)
                else a.load(t, url)
            }
            "ladd", "ledit" -> {
                val nu = webUrl(u) ?: return a.toast(tr("Nederīga adrese"))
                val l = pins(c, st); val old = o.optString("old")
                val i = l.indexOfFirst { it.url == old }.takeIf { it >= 0 } ?: l.indexOfFirst { it.url == nu }
                val n = Link(nu, o.optString("n").take(60))
                if (i >= 0) l[i] = n else l += n
                if (!sec) p.startHidden = p.startHidden - site(nu)
                changed(l)
            }
            "lpin" -> changed(pins(c, st).apply { removeAll { it.url == u }; if (o.optBoolean("on")) webUrl(u)?.let { add(Link(u, o.optString("n").take(60))) } })
            "ldel" -> { site(u).takeIf { it.isNotEmpty() && !sec }?.let { p.startHidden = p.startHidden + it }; changed(pins(c, st).apply { removeAll { it.url == u } }) }
            "lmove" -> {
                val l = pins(c, st); val i = l.indexOfFirst { it.url == u }; val j = i + if (o.optInt("by") < 0) -1 else 1
                if (i >= 0 && j in l.indices) { val x = l[i]; l[i] = l[j]; l[j] = x; changed(l) }
            }
            "linkson" -> { p.startLinksOn = o.optBoolean("on"); refreshLinks(c, st) }
            "news" -> {
                val tp = o.optJSONArray("topics") ?: JSONArray()
                StartFeeds.news(c, o.optString("key"), o.optString("lang"), (0 until tp.length()).map { tp.optString(it) }, o.optBoolean("img") && !a.liteActive)
            }
            "wx" -> o.optJSONObject("city")?.let { StartFeeds.weather(it.optDouble("lat"), it.optDouble("lon")) }
            "city" -> StartFeeds.findCity(o.optString("q")) { r -> ui.post { send(a, t, JSONObject().put("cities", r)) } }
            "timer" -> StartTimer.set(a, o.optLong("end"))
            "mname" -> StartFeeds.playlistName(o.optString("s"), o.optString("id"))
            "mplay" -> Music.play(a, o.optString("s"), o.optString("id"), o.optString("n"))
            "mtoggle" -> Music.toggle()
            "mshow" -> Music.show(a)
            "mstop" -> Music.stop()
        }
    }
}

/** Taimeris: atskan arī citā lapā vai ar izslēgtu ekrānu (sistēmas modinātājs, tāpēc pats Brauzer pa to laiku neko netērē) */
object StartTimer {
    private const val CH = "timer"
    private const val ID = 4311
    private var end = 0L

    private fun intent(c: Context) = PendingIntent.getBroadcast(c, 4311, Intent(c, StartTimerReceiver::class.java), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)

    fun set(a: BrowserActivity, at: Long) {
        val am = a.getSystemService(AlarmManager::class.java); val left = at - System.currentTimeMillis()
        if (at == 0L || left <= 0 || left > 86_400_000) { if (at == 0L) { end = 0; am.cancel(intent(a)); a.getSystemService(NotificationManager::class.java).cancel(ID) }; return }
        val fresh = at != end
        end = at
        val exact = Build.VERSION.SDK_INT < 31 || am.canScheduleExactAlarms()
        runCatching {
            if (exact) am.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, at, intent(a)) else am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, at, intent(a))
        }
        if (fresh) askNotifications(a)
        // Android 14+ precīzu laiku atļauj tikai lietotājs; paprasa vienreiz
        if (!exact && !a.prefs.timerAsked && Build.VERSION.SDK_INT >= 31) {
            a.prefs.timerAsked = true
            android.app.AlertDialog.Builder(a, a.dialogTheme()).setTitle(tr("Taimeris"))
                .setMessage(tr("Lai taimeris atskanētu laikā arī ar izslēgtu ekrānu, atļauj Brauzer iestatīt modinātājus."))
                .setNegativeButton(tr("Vēlāk"), null)
                .setPositiveButton(tr("Atļaut")) { _, _ -> runCatching { a.startActivity(Intent(android.provider.Settings.ACTION_REQUEST_SCHEDULE_EXACT_ALARM, Uri.parse("package:" + a.packageName))) } }
                .show()
        }
    }

    fun askNotifications(a: Activity) {
        if (Build.VERSION.SDK_INT >= 33 && a.checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED)
            a.requestPermissions(arrayOf(android.Manifest.permission.POST_NOTIFICATIONS), 79)
    }

    fun ring(c: Context) {
        end = 0
        val nm = c.getSystemService(NotificationManager::class.java)
        if (nm.getNotificationChannel(CH) == null) nm.createNotificationChannel(NotificationChannel(CH, tr("Taimeris"), NotificationManager.IMPORTANCE_HIGH).apply {
            enableVibration(true)
            setSound(android.media.RingtoneManager.getDefaultUri(android.media.RingtoneManager.TYPE_ALARM), android.media.AudioAttributes.Builder().setUsage(android.media.AudioAttributes.USAGE_ALARM).build())
        })
        val open = PendingIntent.getActivity(c, 4312, Intent(c, BrowserActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE)
        nm.notify(ID, Notification.Builder(c, CH).setSmallIcon(R.drawable.ic_history).setContentTitle(tr("Taimeris: laiks ir beidzies"))
            .setCategory(Notification.CATEGORY_ALARM).setAutoCancel(true).setContentIntent(open).setTimeoutAfter(600_000).build())
    }
}

class StartTimerReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) = StartTimer.ring(c)
}
