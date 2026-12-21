package dev.jk.brauzer

import android.text.Editable
import android.text.TextWatcher
import android.view.Gravity
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import org.json.JSONArray
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

/**
 * Tulkotājs (tāpat kā Windows): visa lapa caur Google tulkotāja starpnieku (*.translate.goog)
 * un panelis – augšā teksts (iezīmētais ielīmējas pats), valoda, zemāk tulkojums. Teksts tiek sūtīts Google.
 */
object Translate {
    val LANGS = listOf(
        "lv" to "Latviešu", "en" to "English", "ru" to "Русский", "uk" to "Українська", "lt" to "Lietuvių", "et" to "Eesti",
        "de" to "Deutsch", "pl" to "Polski", "sv" to "Svenska", "no" to "Norsk", "fi" to "Suomi", "fr" to "Français",
        "es" to "Español", "it" to "Italiano", "pt" to "Português", "nl" to "Nederlands", "cs" to "Čeština", "tr" to "Türkçe",
        "zh-CN" to "中文", "ja" to "日本語", "ko" to "한국어", "ar" to "العربية",
    )

    fun enc(s: String): String = URLEncoder.encode(s, "UTF-8")

    /** null – neizdevās */
    fun text(src: String, to: String): Pair<String, String>? = runCatching {
        val sb = StringBuilder(); var from = ""
        var rest = src
        while (rest.isNotEmpty()) {
            var cut = rest.length
            if (cut > 1800) {
                cut = rest.lastIndexOfAny(charArrayOf('\n', '.', '!', '?'), 1799) + 1
                if (cut < 600) cut = rest.lastIndexOf(' ', 1799) + 1
                if (cut < 1) cut = 1800
            }
            val part = rest.substring(0, cut); rest = rest.substring(cut)
            val c = URL("https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=${enc(to)}&dt=t&q=${enc(part)}")
                .openConnection() as HttpURLConnection
            c.connectTimeout = 10000; c.readTimeout = 15000
            c.setRequestProperty("User-Agent", "Mozilla/5.0")
            try {
                if (c.responseCode != 200) return null
                val body = c.inputStream.bufferedReader().readText()
                if (!body.startsWith("[")) return null
                val r = JSONArray(body)
                val segs = r.optJSONArray(0)
                if (segs != null) for (i in 0 until segs.length()) segs.optJSONArray(i)?.optString(0)?.let { sb.append(it) }
                if (from.isEmpty()) from = r.optString(2, "")
            } finally { c.disconnect() }
        }
        sb.toString() to from
    }.getOrNull()
}

private fun BrowserActivity.trTarget(): String =
    prefs.translateTo.ifBlank { if (L.code == "nb") "no" else L.code }

fun BrowserActivity.translatePage(t: Tab) {
    val url = t.url
    if (!url.startsWith("http")) return
    if (url.contains(".translate.goog")) { toast(tr("Lapa jau ir tulkota")); return }
    t.web?.loadUrl("https://translate.google.com/translate?sl=auto&tl=${Translate.enc(trTarget())}&u=${Translate.enc(url)}")
}

fun BrowserActivity.openTranslator(text: String = "") {
    val p = pal
    val body = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(dp(16), dp(12), dp(16), dp(12)) }
    fun box(ro: Boolean) = EditText(this).apply {
        setTextColor(p.text); setHintTextColor(p.dim); textSize = 16f
        gravity = Gravity.TOP or Gravity.START
        minLines = 4
        background = rounded(p.bar, dp(10).toFloat(), 1, p.divider)
        setPadding(dp(12), dp(10), dp(12), dp(10))
        if (ro) { isFocusable = false; isFocusableInTouchMode = false; setTextIsSelectable(true); isLongClickable = true }
    }
    val input = box(false).apply { setText(text); hint = tr("Ieraksti vai ielīmē tekstu") }
    body.addView(input, lp(-1, -2))
    val mid = row().apply { gravity = Gravity.CENTER_VERTICAL; setPadding(0, dp(10), 0, dp(10)) }
    val from = label("", p.dim, 13f)
    mid.addView(from, lp(0, -2, 1f))
    fun langName() = Translate.LANGS.firstOrNull { it.first == trTarget() }?.second ?: trTarget()
    val to = label(tr("Uz:") + " " + langName() + " ▾", p.accent, 15f, bold = true).apply {
        setPadding(dp(12), dp(8), dp(12), dp(8))
        background = ripple(0, withAlpha(p.accent, 0x22), dp(8).toFloat())
    }
    mid.addView(to)
    body.addView(mid)
    val output = box(true)
    body.addView(output, lp(-1, -2))
    val foot = row().apply { gravity = Gravity.CENTER_VERTICAL; setPadding(0, dp(10), 0, 0) }
    foot.addView(label(tr("Teksts tiek sūtīts Google tulkotājam."), p.dim, 12f, lines = 2), lp(0, -2, 1f))
    fun btn(s: String, on: () -> Unit) = label(s, p.accent, 14f, bold = true).apply {
        setPadding(dp(12), dp(10), dp(12), dp(10))
        background = ripple(0, withAlpha(p.accent, 0x22), dp(8).toFloat())
        setOnClickListener { on() }
    }
    foot.addView(btn(tr("Kopēt")) {
        val s = output.text.toString()
        if (s.isNotEmpty()) {
            (getSystemService(android.content.ClipboardManager::class.java)).setPrimaryClip(android.content.ClipData.newPlainText("", s))
            toast(tr("Nokopēts"))
        }
    })
    foot.addView(btn(tr("Google tulkotājā")) {
        closePanel()
        newTab("https://translate.google.com/?sl=auto&tl=${Translate.enc(trTarget())}&op=translate&text=${Translate.enc(input.text.toString())}", cur?.incognito == true)
    })
    body.addView(foot)

    var gen = 0
    fun run() {
        val my = ++gen
        val src = input.text.toString().trim()
        if (src.isEmpty()) { output.setText(""); from.text = ""; return }
        output.setText("…")
        val target = trTarget()
        Thread {
            val r = Translate.text(src, target)
            runOnUiThread {
                if (my != gen || isDestroyed) return@runOnUiThread
                if (r == null) { output.setText(tr("Neizdevās iztulkot. Mēģini «Google tulkotājā».")); from.text = ""; return@runOnUiThread }
                output.setText(r.first)
                val fn = Translate.LANGS.firstOrNull { it.first.equals(r.second, true) }?.second ?: r.second
                from.text = if (r.second.isNotEmpty()) tr("No: {0}", fn) else ""
            }
        }.start()
    }
    to.setOnClickListener {
        val names = Translate.LANGS.map { it.second }.toTypedArray()
        android.app.AlertDialog.Builder(this, dialogTheme())
            .setTitle(tr("Uz:"))
            .setItems(names) { _, i ->
                prefs.translateTo = Translate.LANGS[i].first
                to.text = tr("Uz:") + " " + langName() + " ▾"
                run()
            }.show()
    }
    val debounce = Runnable { run() }
    input.addTextChangedListener(object : TextWatcher {
        override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun afterTextChanged(s: Editable?) { input.removeCallbacks(debounce); input.postDelayed(debounce, 700) }
    })
    val scroll = ScrollView(this).apply { addView(body) }
    openPanel("translator", tr("Tulkotājs"), null, scroll)
    if (text.isNotBlank()) run() else input.post {
        input.requestFocus()
        getSystemService(android.view.inputmethod.InputMethodManager::class.java)?.showSoftInput(input, android.view.inputmethod.InputMethodManager.SHOW_IMPLICIT)
    }
}
