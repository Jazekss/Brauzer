package dev.jk.brauzer

import android.content.Context
import android.content.res.ColorStateList
import android.view.Gravity
import android.view.MotionEvent
import android.webkit.WebView
import android.widget.FrameLayout
import android.widget.ImageView

/** WebView, kas pasaka, kad lapa "pārvilkta" pāri augšējai malai (pull-to-refresh). */
class BzWebView(ctx: Context) : WebView(ctx) {
    @Volatile var overTop = false
    override fun onOverScrolled(scrollX: Int, scrollY: Int, clampedX: Boolean, clampedY: Boolean) {
        if (clampedY && scrollY <= 0) overTop = true
        super.onOverScrolled(scrollX, scrollY, clampedX, clampedY)
    }
}

private var pullStartY = 0f
private var pulling = false
private var pullArmed = false

fun BrowserActivity.buildPullIndicator(area: FrameLayout) {
    pullIcon = ImageView(this).apply {
        setImageResource(R.drawable.ic_refresh)
        setPadding(dp(9), dp(9), dp(9), dp(9))
        elevation = dp(6).toFloat()
        alpha = 0f
        translationY = -dp(48).toFloat()
    }
    area.addView(pullIcon, FrameLayout.LayoutParams(dp(40), dp(40), Gravity.TOP or Gravity.CENTER_HORIZONTAL))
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
        }
        MotionEvent.ACTION_MOVE -> {
            val dy = e.rawY - pullStartY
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
            if (pulling && e.rawY - pullStartY >= threshold && w.scrollY == 0) {
                pullIcon.animate().rotationBy(360f).setDuration(500).withEndAction { resetPull() }.start()
                t.web?.reload()
                pulling = false
            } else resetPull()
        }
        MotionEvent.ACTION_CANCEL, MotionEvent.ACTION_POINTER_DOWN -> resetPull()
    }
}

private fun BrowserActivity.resetPull() {
    pulling = false
    pullIcon.animate().alpha(0f).translationY(-dp(48).toFloat()).setDuration(180).start()
}
