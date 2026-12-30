package dev.jk.brauzer

import android.content.Context
import android.content.SharedPreferences

/** Kopīgi iestatījumi (abiem režīmiem vienādi). */
class Prefs(ctx: Context) {
    private val sp: SharedPreferences = ctx.getSharedPreferences("prefs", Context.MODE_PRIVATE)

    private fun b(k: String, d: Boolean) = sp.getBoolean(k, d)
    /** Pēdējā no citas lietotnes atvērtā saite – lai, atjaunojot lietotni, to neatvērtu vēlreiz */
    var lastIntentUrl: String?
        get() = sp.getString("last_intent_url", null)
        set(v) = sp.edit().putString("last_intent_url", v).commit().let { }
    private fun setB(k: String, v: Boolean) = sp.edit().putBoolean(k, v).apply()

    /** 0 = pēc sistēmas, 1 = gaišā, 2 = tumšā */
    var theme: Int
        get() = sp.getInt("theme", 0)
        set(v) = sp.edit().putInt("theme", v).apply()

    /** 0 = Google, 1 = DuckDuckGo, 2 = Bing */
    var engine: Int
        get() = sp.getInt("engine", 0)
        set(v) = sp.edit().putInt("engine", v).apply()

    /** "" = pēc sistēmas valodas */
    var lang: String get() = sp.getString("lang", "") ?: ""; set(v) = sp.edit().putString("lang", v).commit().let { }

    // ---- Jaunā cilne ----
    var startOn: Boolean get() = b("start_on", true); set(v) = setB("start_on", v)
    var startLinksOn: Boolean get() = b("start_links_on", true); set(v) = setB("start_links_on", v)
    /** Piespraustās saites: JSON [{u,n}] */
    var startLinks: String get() = sp.getString("start_links", "[]") ?: "[]"; set(v) = sp.edit().putString("start_links", v).apply()
    /** Vietnes, ko lietotājs noņēmis no biežāk lietotajām */
    var startHidden: Set<String> get() = sp.getStringSet("start_hidden", null)?.toSet() ?: emptySet(); set(v) = sp.edit().putStringSet("start_hidden", v).apply()
    var timerAsked: Boolean get() = b("timer_asked", false); set(v) = setB("timer_asked", v)

    /** Grāmatzīmju josla lietotnes augšā (kā datorā) */
    var bookmarkBar: Boolean get() = b("bm_bar", false); set(v) = setB("bm_bar", v)

    // ---- Lasīšana ----
    var readerZoom: Int get() = sp.getInt("reader_zoom", 100); set(v) = sp.edit().putInt("reader_zoom", v).apply()
    var ttsRate: Float get() = sp.getFloat("tts_rate", 1f); set(v) = sp.edit().putFloat("tts_rate", v).apply()

    // ---- Datu patēriņš ----
    /** Mobilo datu limits mēnesī MB (0 = nav) */
    var dataLimitMb: Int get() = sp.getInt("data_limit", 0); set(v) = sp.edit().putInt("data_limit", v).apply()
    /** Kurš brīdinājums šomēnes jau parādīts ("yyyyMM:80" / "yyyyMM:100") */
    var dataWarned: String get() = sp.getString("data_warned", "") ?: ""; set(v) = sp.edit().putString("data_warned", v).apply()

    // ---- Ātri paslēpt ----
    var panicFlip: Boolean get() = b("panic_flip", true); set(v) = setB("panic_flip", v)
    var panicShake: Boolean get() = b("panic_shake", false); set(v) = setB("panic_shake", v)

    // ---- Atjauninājumi ----
    var updateCheck: Boolean get() = b("upd_check", true); set(v) = setB("upd_check", v)
    /** Video lejupielādes serviss: VideoGrab.SERVICES id vai paša adrese ar {url}/{id} */
    var videoService: String get() = sp.getString("video_svc", "cobalt") ?: "cobalt"; set(v) = sp.edit().putString("video_svc", v).apply()
    /** Tulkotāja mērķa valoda ("" – lietotnes valoda) */
    var translateTo: String get() = sp.getString("tr_to", "") ?: ""; set(v) = sp.edit().putString("tr_to", v).apply()
    var updateAvail: String get() = sp.getString("upd_avail", "") ?: ""; set(v) = sp.edit().putString("upd_avail", v).apply()
    var updatePage: String get() = sp.getString("upd_page", "") ?: ""; set(v) = sp.edit().putString("upd_page", v).apply()
    /** Versija, par kuru lietotājam jau vienreiz paziņots */
    var updateSeen: String get() = sp.getString("upd_seen", "") ?: ""; set(v) = sp.edit().putString("upd_seen", v).apply()

    var adBlock: Boolean get() = b("adblock", true); set(v) = setB("adblock", v)
    /** Aizvērt lielus uznirstošos logus, kas parādās bez lietotāja darbības */
    var killOverlays: Boolean get() = b("kill_overlays", true); set(v) = setB("kill_overlays", v)

    /** Ieslēgtie filtru saraksti (Filters.LISTS id) */
    var lists: Set<String>
        get() = sp.getStringSet("lists", null) ?: setOf("easylist", "easyprivacy", "latvian", "annoyances")
        set(v) = sp.edit().putStringSet("lists", v).apply()

    /** Lēnā interneta režīms, ieslēgts ar roku: 0 = izslēgts, 1 = taupīgais, 2 = minimālais */
    var liteLevel: Int
        get() = sp.getInt("lite_level", if (b("lite", false)) 1 else 0)
        set(v) = sp.edit().putInt("lite_level", v).apply()

    /** Ko darīt, ja tīkls lēns: 0 = pajautāt (reizi startā), 1 = ieslēgt automātiski, 2 = neko */
    var liteAuto: Int
        get() = sp.getInt("lite_auto_mode", 0)
        set(v) = sp.edit().putInt("lite_auto_mode", v).apply()

    /** Kuru līmeni ieslēgt automātiski (1/2) */
    var liteAutoLevel: Int
        get() = sp.getInt("lite_auto_level", 1)
        set(v) = sp.edit().putInt("lite_auto_level", v).apply()

    var liteNoImages: Boolean get() = b("lite_noimg", false); set(v) = setB("lite_noimg", v)

    // ---- Statistika (šim mēnesim) ----
    private fun monthKey() = java.text.SimpleDateFormat("yyyyMM", java.util.Locale.ROOT).format(java.util.Date())

    private fun rollMonth() {
        val m = monthKey()
        if (sp.getString("stat_month", null) != m) sp.edit().putString("stat_month", m).putLong("stat_blocked", 0).putLong("stat_saved", 0).apply()
    }

    @Synchronized fun addStats(blocked: Long, savedBytes: Long) {
        rollMonth()
        sp.edit().putLong("stat_blocked", sp.getLong("stat_blocked", 0) + blocked)
            .putLong("stat_saved", sp.getLong("stat_saved", 0) + savedBytes).apply()
    }

    val statBlocked: Long get() { rollMonth(); return sp.getLong("stat_blocked", 0) }
    val statSaved: Long get() { rollMonth(); return sp.getLong("stat_saved", 0) }
    var javascript: Boolean get() = b("js", true); set(v) = setB("js", v)
    var desktopDefault: Boolean get() = b("desktop", false); set(v) = setB("desktop", v)
    var savePasswords: Boolean get() = b("savepw", true); set(v) = setB("savepw", v)
    /** Sinhronizēt vēsturi (pēdējās 30 dienas) ar citām ierīcēm */
    var syncHistory: Boolean get() = b("synchist", true); set(v) = setB("synchist", v)
    var darkPages: Boolean get() = b("darkpages", false); set(v) = setB("darkpages", v)

    fun searchUrl(q: String): String {
        val e = java.net.URLEncoder.encode(q, "UTF-8")
        return when (engine) {
            1 -> "https://duckduckgo.com/?q=$e"
            2 -> "https://www.bing.com/search?q=$e"
            else -> "https://www.google.com/search?q=$e"
        }
    }
}
