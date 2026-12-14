package dev.jk.brauzer

import android.animation.ObjectAnimator
import android.animation.ValueAnimator
import android.app.AlertDialog
import android.view.View
import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL

/**
 * Atjauninājumu pārbaude: GitHub `releases/latest` (Jazekss/Brauzer) 15 s pēc starta, tad ik 12 h.
 * Par jaunu versiju paziņo VIENREIZ (logs), pēc tam tikai pulsējošs punkts uz izvēlnes pogas.
 */
object Updates {
    const val REPO = "Jazekss/Brauzer"
    const val PAGE = "https://github.com/$REPO/releases/latest"
    const val COFFEE_URL = "https://buymeacoffee.com/jazeknom"
    const val SITE_URL = "https://jkdizains.lv/apps/"
    const val GITHUB_URL = "https://github.com/Jazekss"
    const val AUTHOR = "Jazekss"
    private const val FIRST_DELAY = 15_000L
    private const val INTERVAL = 12 * 3600_000L

    class Release(val version: String, val page: String, val apk: String?)

    /** "0.10.1" > "0.9.3" */
    fun newer(a: String, b: String): Boolean {
        val x = a.trim().removePrefix("v").split('.', '-').map { it.toIntOrNull() ?: 0 }
        val y = b.trim().removePrefix("v").split('.', '-').map { it.toIntOrNull() ?: 0 }
        for (i in 0 until maxOf(x.size, y.size)) {
            val d = (x.getOrElse(i) { 0 }) - (y.getOrElse(i) { 0 })
            if (d != 0) return d > 0
        }
        return false
    }

    /** null = nav izdevies pārbaudīt (nav tīkla, repozitorijs privāts u.c.) */
    fun fetch(): Release? = runCatching {
        val c = URL("https://api.github.com/repos/$REPO/releases/latest").openConnection() as HttpURLConnection
        c.connectTimeout = 10000; c.readTimeout = 10000
        c.setRequestProperty("Accept", "application/vnd.github+json")
        c.setRequestProperty("User-Agent", "Brauzer")
        try {
            if (c.responseCode != 200) return null
            val o = JSONObject(c.inputStream.bufferedReader().readText())
            val assets = o.optJSONArray("assets")
            var apk: String? = null
            var ver: String? = null
            if (assets != null) for (i in 0 until assets.length()) {
                val a = assets.getJSONObject(i)
                val n = a.optString("name")
                if (n.endsWith(".apk")) {
                    apk = a.optString("browser_download_url")
                    // vienā laidienā ir arī Windows versija ar citu numuru – Android versija ir APK nosaukumā
                    ver = Regex("^Brauzer_(\\d+(?:\\.\\d+)+)_android", RegexOption.IGNORE_CASE).find(n)?.groupValues?.get(1)
                    break
                }
            }
            if (apk == null) return null // šajā laidienā nav Android versijas
            Release(ver ?: o.getString("tag_name").removePrefix("v"), o.optString("html_url", PAGE), apk)
        } finally { c.disconnect() }
    }.getOrNull()

    private var scheduled = false
    private var pulse: ObjectAnimator? = null

    fun schedule(a: BrowserActivity) {
        if (scheduled) return
        scheduled = true
        val r = object : Runnable {
            override fun run() {
                if (a.isDestroyed) return
                if (a.prefs.updateCheck) check(a, manual = false)
                a.root.postDelayed(this, INTERVAL)
            }
        }
        a.root.postDelayed(r, FIRST_DELAY)
        showDot(a)
    }

    fun check(a: BrowserActivity, manual: Boolean) {
        Thread {
            val rel = fetch()
            a.runOnUiThread {
                val current = a.appVersion()
                when {
                    rel == null -> if (manual) a.toast(tr("Neizdevās pārbaudīt atjauninājumus"))
                    !newer(rel.version, current) -> {
                        a.prefs.updateAvail = ""
                        showDot(a)
                        if (manual) a.toast(tr("Tev ir jaunākā versija ({0})", current))
                    }
                    else -> {
                        a.prefs.updateAvail = rel.version
                        a.prefs.updatePage = rel.apk ?: rel.page
                        showDot(a)
                        if (manual || a.prefs.updateSeen != rel.version) {
                            a.prefs.updateSeen = rel.version
                            offer(a, rel.version)
                        }
                    }
                }
            }
        }.start()
    }

    fun available(a: BrowserActivity): String? =
        a.prefs.updateAvail.takeIf { it.isNotBlank() && newer(it, a.appVersion()) }

    fun offer(a: BrowserActivity, ver: String) {
        val link = a.prefs.updatePage
        AlertDialog.Builder(a, a.dialogTheme())
            .setTitle(tr("Pieejama jauna versija {0}", ver))
            .setMessage(tr("Tev ir Brauzer {0}. Lejupielādē jauno versiju un atver failu, lai instalētu.", a.appVersion()))
            .setPositiveButton(tr("Lejupielādēt")) { _, _ ->
                val t = a.cur
                if (link.endsWith(".apk") && t != null) a.startDownload(t, link, null, null, "application/vnd.android.package-archive")
                else a.newTab(PAGE, false, focus = false)
            }
            .setNeutralButton(tr("Atvērt lapu")) { _, _ -> a.newTab(PAGE, false, focus = false) }
            .setNegativeButton(tr("Vēlāk"), null)
            .show()
    }

    /** Mierīgi pulsējošs punkts uz izvēlnes pogas, kamēr ir neinstalēts atjauninājums. */
    fun showDot(a: BrowserActivity) {
        val dot = a.updateDot
        if (available(a) != null) {
            dot.background = rounded(a.pal.accent, a.dp(5).toFloat())
            dot.visibility = View.VISIBLE
            if (pulse == null) pulse = ObjectAnimator.ofFloat(dot, View.ALPHA, 1f, 0.25f).apply {
                duration = 1400; repeatMode = ValueAnimator.REVERSE; repeatCount = ValueAnimator.INFINITE; start()
            }
        } else {
            pulse?.cancel(); pulse = null
            dot.visibility = View.GONE
            a.refreshSyncDot()
        }
    }
}

fun BrowserActivity.appVersion(): String =
    runCatching { packageManager.getPackageInfo(packageName, 0).versionName }.getOrNull() ?: "0"
