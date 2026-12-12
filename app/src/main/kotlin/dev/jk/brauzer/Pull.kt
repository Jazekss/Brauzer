package dev.jk.brauzer

import android.content.Context
import android.content.res.ColorStateList
import android.view.Gravity
import android.view.MotionEvent
import android.webkit.WebView
import android.widget.FrameLayout
import android.widget.ImageView
import kotlin.math.abs

/** WebView, kas pasaka, kad lapa "pārvilkta" pāri augšējai malai (pull-to-refresh). */
class BzWebView(ctx: Context) : WebView(ctx) {
    @Volatile var overTop = false
    /** Lapa horizontāli jau pie malas un tiek "pārvilkta" (atpakaļ/uz priekšu žests) */
    @Volatile var overX = false
    override fun onOverScrolled(scrollX: Int, scrollY: Int, clampedX: Boolean, clampedY: Boolean) {
        if (clampedY && scrollY <= 0) overTop = true
        if (clampedX) overX = true
        super.onOverScrolled(scrollX, scrollY, clampedX, clampedY)
    }
}

private var pullStartY = 0f
private var pulling = false
private var pullArmed = false
private var pullStartX = 0f
private var swiping = 0   // -1 = atpakaļ (velk pa labi), 1 = uz priekšu (velk pa kreisi)

fun BrowserActivity.buildPullIndicator(area: FrameLayout) {
    pullIcon = ImageView(this).apply {
        setImageResource(R.drawable.ic_refresh)
        setPadding(dp(9), dp(9), dp(9), dp(9))
        elevation = dp(6).toFloat()
        alpha = 0f
        translationY = -dp(48).toFloat()
    }
    area.addView(pullIcon, FrameLayout.LayoutParams(dp(40), dp(40), Gravity.TOP or Gravity.CENTER_HORIZONTAL))
    navIcon = ImageView(this).apply {
        setPadding(dp(10), dp(10), dp(10), dp(10))
        elevation = dp(6).toFloat()
        alpha = 0f
    }
    area.addView(navIcon, FrameLayout.LayoutParams(dp(44), dp(44), Gravity.CENTER_VERTICAL or Gravity.START))
}

/**
 * Pavelkot lapu uz leju, kad tā jau ir pašā augšā, – pārlāde.
 * Strādā tikai, ja pati lapa ziņo par pārvilkšanu (nevis, ja ritina iekšējs bloks).
 */
fun BrowserActivity.handlePull(t: Tab, w: BzWebView, e: MotionEvent) {
    val threshold = dp(96).toFloat()
    when (e.actionMasked) {
        MotionEvent.ACTION_DOWN -> {
            pullStartY = e.rawY; pulling = false; pullArmed = w.scrollY == 0; w.overTop = false
            pullStartX = e.rawX; swiping = 0; w.overX = false
        }
        MotionEvent.ACTION_MOVE -> {
            val dy = e.rawY - pullStartY
            val dx = e.rawX - pullStartX
            // Horizontāli: ja lapa vairs neritinās uz sāniem – atpakaļ / uz priekšu
            if (swiping == 0 && !pulling && w.overX && abs(dx) > dp(28) && abs(dx) > 2 * abs(dy) && e.pointerCount == 1) {
                val dir = if (dx > 0) -1 else 1
                if ((dir == -1 && w.canGoBack()) || (dir == 1 && w.canGoForward())) swiping = dir
            }
            if (swiping != 0) {
                val f = (abs(dx) / (resources.displayMetrics.widthPixels * 0.33f)).coerceAtMost(1.2f)
                val lp = navIcon.layoutParams as FrameLayout.LayoutParams
                val g = Gravity.CENTER_VERTICAL or (if (swiping == -1) Gravity.START else Gravity.END)
                if (lp.gravity != g) { lp.gravity = g; navIcon.layoutParams = lp }
                navIcon.setImageResource(if (swiping == -1) R.drawable.ic_back else R.drawable.ic_forward)
                navIcon.background = rounded(if (f >= 1f) pal.accent else pal.bar, dp(22).toFloat(), 1, pal.divider)
                navIcon.imageTintList = ColorStateList.valueOf(if (f >= 1f) 0xFFFFFFFF.toInt() else pal.text)
                navIcon.alpha = f.coerceAtMost(1f)
                navIcon.translationX = (if (swiping == -1) 1 else -1) * (-dp(44) + f * dp(60))
                return
            }
            if (!pulling && pullArmed && w.overTop && dy > dp(8) && w.scrollY == 0 && e.pointerCount == 1) {
                pulling = true; pullStartY = e.rawY - dp(8)
            }
            if (pulling) {
                if (w.scrollY > 0) { resetPull(); return }
                val d = (e.rawY - pullStartY).coerceAtLeast(0f)
                val f = (d / threshold).coerceAtMost(1.4f)
                pullIcon.background = rounded(pal.bar, dp(20).toFloat(), 1, pal.divider)
                pullIcon.imageTintList = ColorStateList.valueOf(if (f >= 1f) pal.accent else pal.dim)
                pullIcon.alpha = f.coerceAtMost(1f)
                pullIcon.translationY = -dp(48) + f * dp(90)
                pullIcon.rotation = f * 270f
            }
        }
        MotionEvent.ACTION_UP -> {
            if (swiping != 0) {
                val dx = abs(e.rawX - pullStartX)
                if (dx >= resources.displayMetrics.widthPixels * 0.33f) { if (swiping == -1) w.goBack() else w.goForward() }
                swiping = 0
                navIcon.animate().alpha(0f).setDuration(180).start()
                return
            }
            if (pulling && e.rawY - pullStartY >= threshold && w.scrollY == 0) {
                pullIcon.animate().rotationBy(360f).setDuration(500).withEndAction { resetPull() }.start()
                t.web?.reload()
                pulling = false
            } else resetPull()
        }
        MotionEvent.ACTION_CANCEL, MotionEvent.ACTION_POINTER_DOWN -> { resetPull(); swiping = 0; navIcon.animate().alpha(0f).setDuration(150).start() }
    }
}

private fun BrowserActivity.resetPull() {
    pulling = false
    pullIcon.animate().alpha(0f).translationY(-dp(48).toFloat()).setDuration(180).start()
}
