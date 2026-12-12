package dev.jk.brauzer

import android.annotation.SuppressLint
import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Typeface
import android.graphics.drawable.ColorDrawable
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.RippleDrawable
import android.text.TextUtils
import android.view.Gravity
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View
import android.view.ViewGroup
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView

fun Context.dp(v: Int): Int = (v * resources.displayMetrics.density + 0.5f).toInt()

fun rounded(color: Int, radius: Float, stroke: Int = 0, strokeColor: Int = 0) = GradientDrawable().apply {
    setColor(color); cornerRadius = radius
    if (stroke > 0) setStroke(stroke, strokeColor)
}

fun withAlpha(c: Int, a: Int) = (c and 0x00FFFFFF) or (a shl 24)

fun ripple(base: Int, pressed: Int, radius: Float = 0f): RippleDrawable {
    val content = if (base == 0) null else rounded(base, radius)
    val mask = rounded(0xFFFFFFFF.toInt(), radius)
    return RippleDrawable(ColorStateList.valueOf(pressed), content, mask)
}

fun Context.iconView(res: Int, tint: Int, sizeDp: Int = 44, padDp: Int = 10): ImageView = ImageView(this).apply {
    setImageResource(res)
    imageTintList = ColorStateList.valueOf(tint)
    val p = dp(padDp)
    setPadding(p, p, p, p)
    layoutParams = LinearLayout.LayoutParams(dp(sizeDp), dp(sizeDp))
    background = ripple(0, withAlpha(tint, 0x30), dp(sizeDp).toFloat())
    isClickable = true
    isFocusable = true
}

fun Context.label(text: String, color: Int, sizeSp: Float = 15f, bold: Boolean = false, lines: Int = 1): TextView =
    TextView(this).apply {
        this.text = text
        setTextColor(color)
        textSize = sizeSp
        if (bold) typeface = Typeface.DEFAULT_BOLD
        if (lines > 0) { maxLines = lines; ellipsize = TextUtils.TruncateAt.END }
    }

fun hline(ctx: Context, color: Int) = View(ctx).apply {
    setBackgroundColor(color)
    layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 1)
}

fun lp(w: Int = ViewGroup.LayoutParams.MATCH_PARENT, h: Int = ViewGroup.LayoutParams.WRAP_CONTENT, weight: Float = 0f) =
    LinearLayout.LayoutParams(w, h, weight)

fun Context.row(): LinearLayout = LinearLayout(this).apply {
    orientation = LinearLayout.HORIZONTAL
    gravity = Gravity.CENTER_VERTICAL
}

fun Context.column(): LinearLayout = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }

fun transparent() = ColorDrawable(0)

/**
 * Īss klikšķis -> onClick; turēt [holdMs] ms -> onHold (ar haptisku atbildi).
 * Izmanto slepenā režīma pārslēgšanai uz "Jauna cilne" ikonas – ārēji nekas neliecina, ka tāda funkcija ir.
 */
@SuppressLint("ClickableViewAccessibility")
fun View.holdOrClick(holdMs: Long, onClick: () -> Unit, onHold: () -> Unit) {
    var fired = false
    var cancelled = false
    val r = Runnable {
        fired = true
        isPressed = false
        performHapticFeedback(HapticFeedbackConstants.LONG_PRESS)
        onHold()
    }
    setOnTouchListener { v, e ->
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                fired = false; cancelled = false
                v.isPressed = true
                v.drawableHotspotChanged(e.x, e.y)
                v.postDelayed(r, holdMs)
            }
            MotionEvent.ACTION_MOVE -> {
                val slop = v.width * 0.25f
                if (!cancelled && (e.x < -slop || e.y < -slop || e.x > v.width + slop || e.y > v.height + slop)) {
                    cancelled = true; v.isPressed = false; v.removeCallbacks(r)
                }
            }
            MotionEvent.ACTION_UP -> {
                v.removeCallbacks(r)
                v.isPressed = false
                if (!fired && !cancelled) { v.playSoundEffect(android.view.SoundEffectConstants.CLICK); onClick() }
            }
            MotionEvent.ACTION_CANCEL -> { v.removeCallbacks(r); v.isPressed = false; cancelled = true }
        }
        true
    }
}
