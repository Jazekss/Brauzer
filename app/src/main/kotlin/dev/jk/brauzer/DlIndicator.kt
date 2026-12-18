package dev.jk.brauzer

import android.animation.ValueAnimator
import android.app.DownloadManager
import android.graphics.drawable.GradientDrawable
import android.view.View
import android.view.animation.LinearInterpolator

/** Lejupielāžu kopējais stāvoklis: sistēmas DownloadManager (tikai Brauzer lejupielādes) + paša Brauzer straumes (HLS).
 *  frac == null – izmērs nav zināms. */
class DlLive(val count: Int, val frac: Double?)

fun BrowserActivity.dlLive(): DlLive {
    var n = 0
    val known = ArrayList<Double>()
    runCatching {
        val q = DownloadManager.Query().setFilterByStatus(DownloadManager.STATUS_RUNNING or DownloadManager.STATUS_PENDING or DownloadManager.STATUS_PAUSED)
        getSystemService(DownloadManager::class.java).query(q).use { c ->
            val iD = c.getColumnIndex(DownloadManager.COLUMN_BYTES_DOWNLOADED_SO_FAR)
            val iT = c.getColumnIndex(DownloadManager.COLUMN_TOTAL_SIZE_BYTES)
            while (c.moveToNext()) {
                n++
                val t = c.getLong(iT)
                if (t > 0) known += (c.getLong(iD).toDouble() / t).coerceIn(0.0, 1.0)
            }
        }
    }
    val ht = HlsService.liveTotal
    if (ht >= 0) { n++; if (ht > 0) known += (HlsService.liveDone.toDouble() / ht).coerceIn(0.0, 1.0) }
    return DlLive(n, if (known.isEmpty()) null else known.average())
}

/** Sāk sekot lejupielādēm (ik 0,5 s), kamēr kāda notiek – svītriņa zem izvēlnes pogas */
fun BrowserActivity.watchDownloads() {
    if (dlWatching) return
    dlWatching = true
    root.post(object : Runnable {
        override fun run() {
            if (isFinishing || isDestroyed) { dlWatching = false; return }
            val l = dlLive()
            showDl(l)
            if (l.count > 0) root.postDelayed(this, 500) else dlWatching = false
        }
    })
}

private fun BrowserActivity.stopDlAnim() { dlAnim?.cancel(); dlAnim = null; dlBar.translationX = 0f }

private fun BrowserActivity.setBar(widthPx: Int, color: Int) {
    dlBar.background = GradientDrawable().apply { cornerRadius = dp(2).toFloat(); setColor(color) }
    val lp = dlBar.layoutParams; if (lp.width != widthPx) { lp.width = widthPx; dlBar.layoutParams = lp }
}

fun BrowserActivity.showDl(l: DlLive) {
    val w = dp(22)
    dlTrack.background = GradientDrawable().apply { cornerRadius = dp(2).toFloat(); setColor(withAlpha(pal.text, 0x30)) }
    dlTrack.removeCallbacks(hideDl)
    if (l.count > 0) {
        dlWasActive = true
        dlTrack.visibility = View.VISIBLE
        val f = l.frac
        if (f == null) {
            // izmērs nav zināms – īss gabaliņš lēni skrien
            setBar(dp(8), pal.accent)
            if (dlAnim == null) dlAnim = ValueAnimator.ofFloat(-dp(8).toFloat(), w.toFloat()).apply {
                duration = 1100; repeatCount = ValueAnimator.INFINITE; interpolator = LinearInterpolator()
                addUpdateListener { dlBar.translationX = it.animatedValue as Float }
                start()
            }
        } else {
            stopDlAnim()
            setBar(maxOf(dp(2), (w * f).toInt()), pal.accent)
        }
    } else {
        stopDlAnim()
        if (dlWasActive) {
            // pabeigts – uz brīdi pilna zaļa svītra
            dlWasActive = false
            dlTrack.visibility = View.VISIBLE
            setBar(w, 0xFF22C55E.toInt())
            dlTrack.postDelayed(hideDl, 1400)
        } else dlTrack.visibility = View.GONE
    }
}

/** Izvēlnes rindai «Lejupielādes»: «45 %» vai «…», ja kaut kas notiek */
fun BrowserActivity.dlBadge(): String? {
    val l = dlLive()
    if (l.count == 0) return null
    return l.frac?.let { "${(it * 100).toInt()} %" } ?: "…"
}
