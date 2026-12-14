package dev.jk.brauzer

import android.annotation.SuppressLint
import android.graphics.Outline
import android.view.Gravity
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration
import android.view.ViewOutlineProvider
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.roundToInt

// ======================================================================
//  Ātrā ciļņu pāršķiršana: velkot pa adreses joslu (vai ciļņu pogu) uz sāniem
//  parādās ciļņu kartiņas; izvēlētā ir palielināta, atlaižot – tā atveras.
//  Īss vilciens bez apstāšanās – vienkārši nākamā/iepriekšējā cilne.
// ======================================================================

@SuppressLint("ClickableViewAccessibility")
fun BrowserActivity.attachTabSwipe(vararg views: View) {
    val slop = ViewConfiguration.get(this).scaledTouchSlop * 2
    var x0 = 0f; var y0 = 0f; var dragging = false
    var sw: TabSwiper? = null
    val listener = View.OnTouchListener { v, ev ->
        if (v === address && address.hasFocus()) return@OnTouchListener false
        when (ev.actionMasked) {
            MotionEvent.ACTION_DOWN -> { x0 = ev.rawX; y0 = ev.rawY; dragging = false; false }
            MotionEvent.ACTION_MOVE -> {
                val dx = ev.rawX - x0; val dy = ev.rawY - y0
                if (!dragging && abs(dx) > slop && abs(dx) > abs(dy) * 1.5f) {
                    val list = tabs[mode]!!.filter { it.incognito == (cur?.incognito == true) }
                    if (list.size < 2) return@OnTouchListener false
                    dragging = true
                    // pārējie (EditText fokuss, ilgais spiediens) šo pieskārienu vairs nesaņem
                    val c = MotionEvent.obtain(ev).apply { action = MotionEvent.ACTION_CANCEL }
                    v.onTouchEvent(c); c.recycle()
                    v.parent?.requestDisallowInterceptTouchEvent(true)
                    sw = TabSwiper(this, list).also { it.show() }
                }
                if (dragging) { sw?.move(ev.rawX - x0); true } else false
            }
            MotionEvent.ACTION_UP -> { if (dragging) { sw?.release(ev.rawX - x0); sw = null; dragging = false; true } else false }
            MotionEvent.ACTION_CANCEL -> { if (dragging) { sw?.cancel(); sw = null; dragging = false; true } else false }
            else -> dragging
        }
    }
    views.forEach { it.setOnTouchListener(listener) }
}

private class TabSwiper(val a: BrowserActivity, val list: List<Tab>) {
    val start = max(0, list.indexOf(a.cur))
    val step = a.dp(118).toFloat()
    val cw = a.dp(104); val ch = a.dp(176)
    val overlay = FrameLayout(a)
    val cards = ArrayList<View>()
    var pos = start.toFloat()
    var sel = start

    fun show() {
        val p = a.pal
        overlay.setBackgroundColor(withAlpha(0xFF000000.toInt(), 0xD8))
        overlay.isClickable = true
        list.forEachIndexed { i, t ->
            val card = LinearLayout(a).apply {
                orientation = LinearLayout.VERTICAL
                gravity = Gravity.CENTER_HORIZONTAL
            }
            val shot = FrameLayout(a).apply {
                background = rounded(p.bg, a.dp(14).toFloat(), 1, p.divider)
                clipToOutline = true
                outlineProvider = object : ViewOutlineProvider() {
                    override fun getOutline(view: View, o: Outline) { o.setRoundRect(0, 0, view.width, view.height, a.dp(14).toFloat()) }
                }
            }
            val bmp = a.thumbOf(t)
            if (bmp != null) shot.addView(ImageView(a).apply { setImageBitmap(bmp); scaleType = ImageView.ScaleType.CENTER_CROP }, FrameLayout.LayoutParams(-1, -1))
            else shot.addView(TextView(a).apply {
                text = (if (a.isInternal(t.url)) "B" else (t.title.ifBlank { hostOf(t.url) }.firstOrNull()?.uppercase() ?: "•"))
                textSize = 40f; setTextColor(p.dim); gravity = Gravity.CENTER
            }, FrameLayout.LayoutParams(-1, -1))
            card.addView(shot, LinearLayout.LayoutParams(cw, ch))
            card.addView(TextView(a).apply {
                text = if (a.isInternal(t.url)) tr("Jauna cilne") else t.title.ifBlank { hostOf(t.url) }
                setTextColor(0xFFFFFFFF.toInt()); textSize = 12f; maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.END; gravity = Gravity.CENTER
                setPadding(0, a.dp(8), 0, 0)
            }, LinearLayout.LayoutParams(cw + a.dp(10), -2))
            overlay.addView(card, FrameLayout.LayoutParams(-2, -2))
            cards += card
        }
        overlay.addView(TextView(a).apply {
            setTextColor(0xCCFFFFFF.toInt()); textSize = 12f; gravity = Gravity.CENTER; tag = "count"
        }, FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM).apply { bottomMargin = a.bar.height + a.dp(20) })
        a.root.addView(overlay, FrameLayout.LayoutParams(-1, -1))
        overlay.alpha = 0f
        overlay.animate().alpha(1f).setDuration(120).start()
        overlay.post { layout() }
    }

    private fun hostOf(u: String) = runCatching { android.net.Uri.parse(u).host?.removePrefix("www.") }.getOrNull() ?: u

    fun layout() {
        val w = overlay.width.toFloat(); val h = overlay.height.toFloat()
        if (w == 0f) return
        val cy = h * 0.5f - ch / 2f
        cards.forEachIndexed { i, c ->
            val d = i - pos
            val near = max(0f, 1f - abs(d))
            val s = 0.82f + 0.38f * near
            c.pivotX = c.width / 2f; c.pivotY = c.height.toFloat()
            c.scaleX = s; c.scaleY = s
            c.translationX = w / 2f + d * step - c.width / 2f
            c.translationY = cy - (c.height - ch) + 0f
            c.alpha = if (abs(d) > 3.2f) 0f else 0.55f + 0.45f * near
            c.translationZ = near * 10f
        }
        (overlay.findViewWithTag<TextView>("count"))?.text = "${sel + 1} / ${list.size}"
    }

    fun move(dx: Float) {
        // pirksts pa kreisi → nākamās cilnes (pa labi sarakstā)
        pos = (start - dx / step).coerceIn(-0.4f, list.size - 0.6f)
        val s = pos.roundToInt().coerceIn(0, list.size - 1)
        if (s != sel) { sel = s; overlay.performHapticFeedback(HapticFeedbackConstants.CLOCK_TICK) }
        layout()
    }

    fun release(dx: Float) {
        var target = pos.roundToInt().coerceIn(0, list.size - 1)
        if (target == start && abs(dx) > a.dp(40)) target = (start + if (dx < 0) 1 else -1).coerceIn(0, list.size - 1)
        close()
        if (target != start) a.showTab(list[target])
    }

    fun cancel() = close()

    private fun close() {
        overlay.animate().alpha(0f).setDuration(110).withEndAction { a.root.removeView(overlay) }.start()
    }
}
