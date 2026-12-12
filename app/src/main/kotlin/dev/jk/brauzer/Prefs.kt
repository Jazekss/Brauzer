package dev.jk.brauzer

import android.content.Context
import android.content.SharedPreferences

/** Kopīgi iestatījumi (abiem režīmiem vienādi). */
class Prefs(ctx: Context) {
    private val sp: SharedPreferences = ctx.getSharedPreferences("prefs", Context.MODE_PRIVATE)

    private fun b(k: String, d: Boolean) = sp.getBoolean(k, d)
    private fun setB(k: String, v: Boolean) = sp.edit().putBoolean(k, v).apply()

    /** 0 = pēc sistēmas, 1 = gaišā, 2 = tumšā */
    var theme: Int
        get() = sp.getInt("theme", 0)
        set(v) = sp.edit().putInt("theme", v).apply()

    /** 0 = Google, 1 = DuckDuckGo, 2 = Bing */
    var engine: Int
        get() = sp.getInt("engine", 0)
        set(v) = sp.edit().putInt("engine", v).apply()

    var adBlock: Boolean get() = b("adblock", true); set(v) = setB("adblock", v)
    var lite: Boolean get() = b("lite", false); set(v) = setB("lite", v)
    var liteAuto: Boolean get() = b("lite_auto", true); set(v) = setB("lite_auto", v)
    var liteNoImages: Boolean get() = b("lite_noimg", false); set(v) = setB("lite_noimg", v)
    var javascript: Boolean get() = b("js", true); set(v) = setB("js", v)
    var desktopDefault: Boolean get() = b("desktop", false); set(v) = setB("desktop", v)
    var savePasswords: Boolean get() = b("savepw", true); set(v) = setB("savepw", v)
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
