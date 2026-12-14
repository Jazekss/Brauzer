package dev.jk.brauzer

import android.animation.ObjectAnimator
import android.animation.ValueAnimator
import android.view.Gravity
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

    /** Pašreizējā aktivitāte – pēc valodas/tēmas maiņas tā tiek izveidota no jauna, bet taimeris ir viens. */
    private var activity: java.lang.ref.WeakReference<BrowserActivity>? = null
    private val handler = android.os.Handler(android.os.Looper.getMainLooper())

    fun schedule(a: BrowserActivity) {
        activity = java.lang.ref.WeakReference(a)
        a.root.post { showDot(a) }
        if (scheduled) return
        scheduled = true
        val r = object : Runnable {
            override fun run() {
                val x = activity?.get()
                if (x != null && !x.isDestroyed && x.prefs.updateCheck) check(x, manual = false)
                handler.postDelayed(this, INTERVAL)
            }
        }
        handler.postDelayed(r, FIRST_DELAY)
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
                            // jau bija paziņots par citu jaunu versiju, kas netika uzstādīta → "vēl viena versija"
                            val seen = a.prefs.updateSeen
                            val skipped = !manual && seen.isNotBlank() && seen != rel.version && newer(seen, current)
                            a.prefs.updateSeen = rel.version
                            offer(a, rel.version, skipped)
                        }
                    }
                }
            }
        }.start()
    }

    fun available(a: BrowserActivity): String? =
        a.prefs.updateAvail.takeIf { it.isNotBlank() && newer(it, a.appVersion()) }

    private var bubble: android.widget.PopupWindow? = null

    private fun install(a: BrowserActivity) {
        val link = a.prefs.updatePage
        val t = a.cur
        if (link.endsWith(".apk") && t != null) a.startDownload(t, link, null, null, "application/vnd.android.package-archive")
        else a.newTab(PAGE, false, focus = false)
    }

    /**
     * Neuzbāzīgs burbulis virs izvēlnes pogas (nevis logs): lapu var lietot tālāk, pazūd pats pēc 15 s.
     * skipped – iepriekšējā paziņotā versija arī netika uzstādīta.
     */
    fun offer(a: BrowserActivity, ver: String, skipped: Boolean = false) {
        runCatching { bubble?.dismiss() }
        val p = a.pal
        val box = a.column().apply {
            background = rounded(p.bar, a.dp(14).toFloat(), 1, p.divider)
            setPadding(a.dp(14), a.dp(12), a.dp(10), a.dp(8))
        }
        box.addView(a.label(tr("Pieejama jauna versija {0}", ver), p.text, 15f, bold = true))
        box.addView(a.label(
            if (skipped) tr("Iznākusi vēl viena versija – iepriekšējais atjauninājums netika uzstādīts. Tev ir {0}.", a.appVersion())
            else tr("Tev ir Brauzer {0}. Lejupielādē jauno versiju un atver failu, lai instalētu.", a.appVersion()),
            p.dim, 13f, lines = 0).apply { setPadding(0, a.dp(4), 0, a.dp(4)) })
        val row = a.row().apply { gravity = Gravity.END }
        fun btn(text: String, color: Int, bold: Boolean, onClick: () -> Unit) = a.label(text, color, 14f, bold = bold).apply {
            gravity = Gravity.CENTER
            setPadding(a.dp(10), a.dp(8), a.dp(10), a.dp(8))
            background = ripple(0, withAlpha(color, 0x2A), a.dp(8).toFloat())
            setOnClickListener { bubble?.dismiss(); onClick() }
        }
        row.addView(btn(tr("Vēlāk"), p.dim, false) {})
        row.addView(btn(tr("Atvērt lapu"), p.text, false) { a.newTab(PAGE, false, focus = false) })
        row.addView(btn(tr("Lejupielādēt"), p.accent, true) { install(a) })
        box.addView(row)
        val w = (a.resources.displayMetrics.widthPixels - a.dp(16)).coerceAtMost(a.dp(380))
        val pw = android.widget.PopupWindow(box, w, android.view.ViewGroup.LayoutParams.WRAP_CONTENT, false).apply {
            elevation = a.dp(10).toFloat()
            setBackgroundDrawable(transparent())
            isOutsideTouchable = false
            animationStyle = android.R.style.Animation_Toast
        }
        bubble = pw
        runCatching { pw.showAtLocation(a.root, Gravity.BOTTOM or Gravity.END, a.dp(8), a.root.paddingBottom + a.bar.height + a.dp(4)) }
        a.root.postDelayed({ if (bubble === pw) { pw.dismiss(); bubble = null } }, 15_000)
    }

    /** Mierīgi pulsējošs punkts uz izvēlnes pogas, kamēr ir neinstalēts atjauninājums. */
    fun showDot(a: BrowserActivity) {
        val dot = a.updateDot
        if (available(a) != null) {
            dot.background = rounded(a.pal.accent, a.dp(5).toFloat())
            dot.visibility = View.VISIBLE
            // pēc valodas/tēmas maiņas aktivitāte tiek izveidota no jauna – animācijai jābūt uz jaunā punkta
            if (pulse?.target !== dot) { pulse?.cancel(); pulse = null }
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
