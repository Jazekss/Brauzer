package dev.jk.brauzer

import android.app.AlertDialog
import android.content.Context
import android.net.TrafficStats
import android.os.Process
import android.text.InputType
import android.text.format.Formatter
import android.view.View
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.ScrollView
import org.json.JSONObject
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/**
 * Datu patēriņš pa vietnēm (šomēnes), atsevišķi mobilajiem datiem un Wi-Fi.
 * Lietotnes baiti (TrafficStats) tiek pieskaitīti vietnei, kas tobrīd atvērta.
 * Katram režīmam savs fails – otra režīma vietnes šeit neparādās.
 */
object Usage {
    class Month(val key: String) {
        val mobile = HashMap<String, Long>()
        val wifi = HashMap<String, Long>()
        val mobileTotal get() = mobile.values.sum()
        val wifiTotal get() = wifi.values.sum()
    }

    private val uid = Process.myUid()
    private var last = -1L
    private val months = HashMap<Mode, Month>()
    private var dirty = false
    const val PRIVATE = "(inkognito)"
    const val SYSTEM = "(cits)"

    private fun monthKey() = SimpleDateFormat("yyyyMM", Locale.ROOT).format(Date())
    private fun file(ctx: Context, m: Mode) = File(ctx.filesDir, "usage_${m.key}.json")

    fun month(ctx: Context, m: Mode): Month {
        val key = monthKey()
        months[m]?.takeIf { it.key == key }?.let { return it }
        val mo = Month(key)
        runCatching {
            val o = JSONObject(file(ctx, m).readText())
            if (o.optString("month") == key) {
                o.optJSONObject("mobile")?.let { j -> j.keys().forEach { mo.mobile[it] = j.getLong(it) } }
                o.optJSONObject("wifi")?.let { j -> j.keys().forEach { mo.wifi[it] = j.getLong(it) } }
            }
        }
        months[m] = mo
        return mo
    }

    /** Mobilie dati šomēnes abos režīmos kopā (limitam). */
    fun mobileAll(ctx: Context) = Mode.entries.sumOf { month(ctx, it).mobileTotal }

    /** Pieskaita kopš pēdējās reizes patērētos baitus pašreizējai vietnei. */
    fun tick(a: BrowserActivity) {
        val rx = TrafficStats.getUidRxBytes(uid); val tx = TrafficStats.getUidTxBytes(uid)
        if (rx < 0 || tx < 0) return
        val total = rx + tx
        if (last < 0) { last = total; return }
        val d = total - last
        last = total
        if (d <= 0) return
        val t = a.cur
        val host = when {
            t == null || a.isInternal(t.url) -> SYSTEM
            t.incognito -> PRIVATE
            else -> t.pageHost?.removePrefix("www.") ?: SYSTEM
        }
        val mo = month(a, a.mode)
        val map = if (a.net.mobile) mo.mobile else mo.wifi
        map[host] = (map[host] ?: 0) + d
        dirty = true
        if (a.net.mobile) a.checkDataLimit()
    }

    /** Fona darbības (lapu sargi) neskaitās kādai vietnei */
    fun resetBaseline() { last = -1 }

    fun flush(ctx: Context) {
        if (!dirty) return
        dirty = false
        months.forEach { (m, mo) ->
            runCatching {
                file(ctx, m).writeText(JSONObject().put("month", mo.key)
                    .put("mobile", JSONObject(mo.mobile as Map<*, *>)).put("wifi", JSONObject(mo.wifi as Map<*, *>)).toString())
            }
        }
    }

    fun clear(ctx: Context, m: Mode) { months.remove(m); file(ctx, m).delete() }

    /** 0 = nav ierobežojuma, 1 = taupīgais (≥80 %), 2 = minimālais (limits sasniegts) – tikai mobilajos datos */
    fun quotaLevel(a: BrowserActivity): Int {
        val lim = a.prefs.dataLimitMb
        if (lim <= 0 || !a.net.mobile) return 0
        val used = mobileAll(a)
        val limBytes = lim * 1024L * 1024L
        return when { used >= limBytes -> 2; used >= limBytes * 8 / 10 -> 1; else -> 0 }
    }
}

/** Brīdinājums par limitu (vienreiz par katru slieksni mēnesī) un automātiska lapu samazināšana. */
fun BrowserActivity.checkDataLimit() {
    val q = Usage.quotaLevel(this)
    if (q == 0) return
    val key = SimpleDateFormat("yyyyMM", Locale.ROOT).format(Date()) + ":" + (if (q == 2) "100" else "80")
    if (prefs.dataWarned == key || prefs.dataWarned.endsWith(":100") && prefs.dataWarned.startsWith(key.substringBefore(':'))) return
    prefs.dataWarned = key
    runOnUiThread {
        updateLite()
        val used = Formatter.formatShortFileSize(this, Usage.mobileAll(this))
        AlertDialog.Builder(this, dialogTheme())
            .setTitle(if (q == 2) tr("Mobilo datu limits sasniegts") else tr("Izlietoti 80 % mobilo datu"))
            .setMessage(tr("Šomēnes izmantoti {0} no {1} MB.\n\n", used, prefs.dataLimitMb) +
                if (q == 2) tr("Mobilajos datos ieslēgts minimālais režīms (tikai teksts).") else tr("Mobilajos datos ieslēgts taupīgais režīms (bez fontiem, video automātiskas ielādes)."))
            .setPositiveButton(tr("Labi"), null)
            .setNeutralButton(tr("Patēriņš")) { _, _ -> openDataUsage() }
            .show()
    }
}

fun BrowserActivity.openDataUsage() {
    popup?.dismiss()
    Usage.tick(this)
    val p = pal
    val mo = Usage.month(this, mode)
    val box = column().apply { setPadding(dp(16), dp(12), dp(16), dp(24)) }
    fun size(b: Long) = Formatter.formatShortFileSize(this, b)

    // Limits
    val lim = prefs.dataLimitMb
    val usedAll = Usage.mobileAll(this)
    box.addView(label(tr("Mobilie dati šomēnes"), p.text, 15.5f, bold = true))
    box.addView(label(if (lim > 0) tr("{0} no {1} MB", size(usedAll), lim) else tr("{0} · limits nav iestatīts", size(usedAll)), p.dim, 13f))
    if (lim > 0) box.addView(ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal).apply {
        max = 1000; progress = (usedAll * 1000 / (lim * 1024L * 1024L)).toInt().coerceIn(0, 1000)
        progressTintList = android.content.res.ColorStateList.valueOf(if (progress >= 800) 0xFFE53935.toInt() else p.accent)
    }, lp(-1, dp(10)).apply { topMargin = dp(6) })
    box.addView(label(if (lim > 0) tr("Mainīt limitu") else tr("Iestatīt mēneša limitu"), p.accent, 14f).apply {
        setPadding(0, dp(10), 0, dp(4))
        setOnClickListener { askDataLimit { openDataUsage() } }
    })
    box.addView(label(tr("Pie 80 % ieslēdzas taupīgais režīms, pie 100 % – minimālais (tikai mobilajos datos)."), p.dim, 12f, lines = 2))
    box.addView(label(tr("Wi-Fi šomēnes: {0}", size(mo.wifiTotal)), p.dim, 13f).apply { setPadding(0, dp(10), 0, 0) })
    box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).setMargins(0, dp(14), 0, dp(8)) })

    // Pa vietnēm
    val hosts = (mo.mobile.keys + mo.wifi.keys).toSet()
        .map { h -> Triple(h, mo.mobile[h] ?: 0L, mo.wifi[h] ?: 0L) }
        .sortedByDescending { it.second + it.third }
    val max = hosts.maxOfOrNull { it.second + it.third }?.coerceAtLeast(1) ?: 1
    box.addView(label(tr("Pa vietnēm"), p.text, 15.5f, bold = true).apply { setPadding(0, 0, 0, dp(6)) })
    if (hosts.isEmpty()) box.addView(label(tr("Šomēnes vēl nav datu."), p.dim, 13f))
    hosts.take(60).forEach { (h, m, w) ->
        val r = column().apply { setPadding(0, dp(6), 0, dp(6)) }
        val top = row()
        top.addView(label(if (h.startsWith("(")) tr(h) else h, p.text, 14f), lp(0, -2, 1f))
        top.addView(label(size(m + w), p.text, 13.5f, bold = true))
        r.addView(top)
        val bar = row()
        val wM = (m * 1000 / max).toInt(); val wW = (w * 1000 / max).toInt()
        bar.addView(View(this).apply { background = rounded(p.accent, dp(3).toFloat()) }, LinearLayout.LayoutParams(0, dp(6), wM.toFloat().coerceAtLeast(0.001f)))
        bar.addView(View(this).apply { background = rounded(withAlpha(p.accent, 0x55), dp(3).toFloat()) }, LinearLayout.LayoutParams(0, dp(6), wW.toFloat().coerceAtLeast(0.001f)))
        bar.addView(View(this), LinearLayout.LayoutParams(0, dp(6), (1000 - wM - wW).toFloat().coerceAtLeast(0.001f)))
        r.addView(bar, lp().apply { topMargin = dp(4) })
        r.addView(label(tr("mobilie {0} · Wi-Fi {1}", size(m), size(w)), p.dim, 11.5f))
        box.addView(r)
    }
    openPanel("usage", tr("Datu patēriņš"), tr("Notīrīt") to {
        confirm(tr("Notīrīt šī mēneša statistiku?")) { Usage.clear(this, mode); openDataUsage() }
    }, ScrollView(this).apply { addView(box) })
}

fun BrowserActivity.askDataLimit(then: () -> Unit) {
    val input = EditText(this).apply {
        inputType = InputType.TYPE_CLASS_NUMBER
        hint = tr("piem. 5000")
        if (prefs.dataLimitMb > 0) setText(prefs.dataLimitMb.toString())
        setSelectAllOnFocus(true)
    }
    val wrap = FrameLayout(this).apply { setPadding(dp(20), dp(8), dp(20), 0); addView(input) }
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Mobilo datu limits mēnesī (MB)"))
        .setMessage(tr("1 GB = 1024 MB. 0 – bez limita."))
        .setView(wrap)
        .setPositiveButton(tr("Saglabāt")) { _, _ ->
            prefs.dataLimitMb = input.text.toString().toIntOrNull()?.coerceIn(0, 10_000_000) ?: 0
            prefs.dataWarned = ""
            updateLite(); then()
        }
        .setNegativeButton(tr("Atcelt"), null)
        .show()
}

