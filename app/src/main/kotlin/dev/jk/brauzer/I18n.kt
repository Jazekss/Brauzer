package dev.jk.brauzer

import android.app.Application
import android.content.Context
import org.json.JSONObject
import java.util.Locale

/**
 * Tulkojumi. Avota valoda ir latviešu: kodā rakstām tr("Latviešu teksts {0}", x),
 * citām valodām tulkojums tiek meklēts assets/i18n/<kods>.json ({"latviešu teksts": "tulkojums"}).
 * Ja tulkojuma nav – rāda latviski (nevis tukšumu).
 */
object L {
    /** Valodas: kods → nosaukums tās pašas valodā */
    val LANGS = linkedMapOf(
        "lv" to "Latviešu", "en" to "English", "lt" to "Lietuvių", "et" to "Eesti", "ru" to "Русский",
        "uk" to "Українська", "pl" to "Polski", "de" to "Deutsch", "sv" to "Svenska", "nb" to "Norsk",
    )
    @Volatile var code = "lv"; private set
    private var map: Map<String, String> = emptyMap()

    /** "" = pēc sistēmas valodas */
    fun init(ctx: Context) {
        val chosen = ctx.getSharedPreferences("prefs", Context.MODE_PRIVATE).getString("lang", "") ?: ""
        var c = chosen.ifBlank { Locale.getDefault().language }
        if (c == "no" || c == "nn") c = "nb"
        if (c !in LANGS) c = "en"
        code = c
        map = if (c == "lv") emptyMap() else runCatching {
            val o = JSONObject(ctx.assets.open("i18n/$c.json").bufferedReader().readText())
            o.keys().asSequence().associateWith { o.getString(it) }
        }.getOrDefault(emptyMap())
    }

    fun t(lv: String, vararg args: Any?): String {
        var s = map[lv] ?: lv
        args.forEachIndexed { i, a -> s = s.replace("{$i}", a.toString()) }
        return s
    }
}

fun tr(lv: String, vararg args: Any?) = L.t(lv, *args)

class App : Application() {
    override fun onCreate() {
        super.onCreate()
        L.init(this)
        Scripts.PASSWORDS = assets.open("scripts/passwords.js").bufferedReader().readText()
        Scripts.PWEYE = assets.open("scripts/pweye.js").bufferedReader().readText()
        Scripts.CASTBTN = "window.__bzCastLabel=" + org.json.JSONObject.quote(tr("Straumēt uz TV")) + ";" + assets.open("scripts/castbtn.js").bufferedReader().readText()
        Scripts.SITEFIX = assets.open("scripts/sitefix.js").bufferedReader().readText().replace("__BZLANG__", L.code)
        Scripts.ADSKIP = assets.open("scripts/adskip.js").bufferedReader().readText()
        Scripts.SURROGATES = listOf("ima3.js", "gpt.js", "adsbygoogle.js").associateWith { assets.open("scripts/surrogates/$it").readBytes() }
    }
}
