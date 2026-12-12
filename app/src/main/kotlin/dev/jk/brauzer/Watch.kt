package dev.jk.brauzer

import android.annotation.SuppressLint
import android.app.AlertDialog
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.job.JobInfo
import android.app.job.JobParameters
import android.app.job.JobScheduler
import android.app.job.JobService
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.res.ColorStateList
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import androidx.webkit.WebViewCompat
import androidx.webkit.WebViewFeature
import org.json.JSONObject
import org.json.JSONTokener

/**
 * Lapu sargi: lietotājs iezīmē vietu lapā (cenu, sludinājumu sarakstu, tabulas rindu),
 * pārlūks fonā to periodiski pārbauda un paziņo, kad saturs mainās.
 * Lapa tiek ielādēta ar tā paša režīma profilu (sīkdatnes/pieteikšanās), inkognito – nekad.
 */
val WATCH_INTERVALS = intArrayOf(15, 60, 360, 1440)
fun intervalName(min: Int) = when (min) { 15 -> tr("ik {0} min", 15); 60 -> tr("ik stundu"); 360 -> tr("ik {0} h", 6); 1440 -> tr("reizi dienā"); else -> tr("ik {0} min", min) }

fun agoLv(ts: Long): String {
    val m = (System.currentTimeMillis() - ts) / 60_000
    return when {
        m < 1 -> tr("tikko")
        m < 60 -> tr("pirms {0} min", m)
        m < 48 * 60 -> tr("pirms {0} h", m / 60)
        else -> tr("pirms {0} d.", m / 1440)
    }
}

fun BrowserActivity.startWatchPicker(t: Tab) {
    if (t.incognito) { toast(tr("Inkognito cilnēs lapām sekot nevar")); return }
    pickerForWatch = true
    startPicker(t)
    if (pickerTab == null) pickerForWatch = false
}

fun BrowserActivity.confirmWatchPicker(t: Tab, w: WebView) {
    w.evaluateJavascript("window.__bzPick?window.__bzPick.peek():''") { res ->
        pickerTab = null
        pickerForWatch = false
        pickerBox.visibility = android.view.View.GONE
        val str = runCatching { JSONTokener(res).nextValue() as? String }.getOrNull()
        val o = str?.takeIf { it.isNotEmpty() }?.let { runCatching { JSONObject(it) }.getOrNull() } ?: return@evaluateJavascript
        val sel = o.optString("sel").takeIf { it.isNotBlank() } ?: return@evaluateJavascript
        val text = o.optString("text")
        var every = 60
        val names = WATCH_INTERVALS.map { intervalName(it) }.toTypedArray()
        AlertDialog.Builder(this, dialogTheme())
            .setTitle(tr("Sekot izmaiņām"))
            .setSingleChoiceItems(names, 1) { _, i -> every = WATCH_INTERVALS[i] }
            .setMessage(null)
            .setPositiveButton(tr("Sekot")) { _, _ ->
                store(t.base).addWatch(t.url, t.title.ifBlank { t.pageHost ?: t.url }, sel, text, every)
                WatchJob.schedule(this)
                if (android.os.Build.VERSION.SDK_INT >= 33 &&
                    checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED)
                    requestPermissions(arrayOf(android.Manifest.permission.POST_NOTIFICATIONS), 78)
                toast(tr("Sekoju. Paziņošu, kad tas mainīsies."))
            }
            .setNegativeButton(tr("Atcelt"), null)
            .show()
        if (text.isNotBlank()) toast(text.take(120))
    }
}

fun BrowserActivity.openWatches() {
    popup?.dismiss()
    val p = pal
    val st = store(mode)
    val box = column().apply { setPadding(0, dp(4), 0, dp(24)) }
    val list = st.watches()
    if (list.isEmpty()) box.addView(label(tr("Atver lapu → izvēlne → \"Sekot izmaiņām lapā\" un pieskaries vietai (cenai, sludinājumu sarakstam, tabulas rindai). ") +
        tr("Pārlūks to pārbaudīs fonā un paziņos, kad tas mainīsies."), p.dim, 14f, lines = 0).apply {
        setPadding(dp(24), dp(32), dp(24), dp(24)); gravity = Gravity.CENTER
    })
    list.forEach { wt ->
        val r = row().apply {
            setPadding(dp(16), dp(10), dp(6), dp(10))
            background = ripple(0, withAlpha(p.text, 0x22))
            setOnClickListener { st.seenWatch(wt.uuid); closePanel(); newTab(wt.url, false) }
        }
        r.addView(ImageView(this).apply { setImageResource(R.drawable.ic_eye); imageTintList = ColorStateList.valueOf(if (wt.unseen) p.accent else p.dim) },
            LinearLayout.LayoutParams(dp(20), dp(20)).apply { rightMargin = dp(14) })
        val col = column()
        col.addView(label((if (wt.unseen) "● " else "") + wt.title, if (wt.unseen) p.accent else p.text, 14.5f, bold = wt.unseen, lines = 2))
        col.addView(label((wt.last ?: "").ifBlank { tr("(tukšs)") }, p.text, 12.5f, lines = 3).apply { alpha = 0.85f })
        col.addView(label(tr("mainījās {0} · {1}", agoLv(wt.changed), intervalName(wt.every)), p.dim, 11.5f).apply {
            setOnClickListener {
                val i = WATCH_INTERVALS.indexOf(wt.every)
                st.setWatchEvery(wt.uuid, WATCH_INTERVALS[(i + 1) % WATCH_INTERVALS.size]); openWatches()
            }
        })
        r.addView(col, lp(0, -2, 1f))
        r.addView(iconView(R.drawable.ic_close, p.dim, 40, 11).apply {
            setOnClickListener { confirm(tr("Pārtraukt sekot \"{0}\"?", wt.title)) { st.deleteWatch(wt.uuid); WatchJob.schedule(this@openWatches); openWatches() } }
        })
        box.addView(r)
    }
    openPanel("watches", tr("Lapu sargi"), if (list.isEmpty()) null else tr("Pārbaudīt") to {
        toast(tr("Pārbaudu…"))
        WatchChecker(applicationContext, force = true) { n ->
            runOnUiThread { toast(if (n > 0) tr("Izmaiņas: {0}", n) else tr("Izmaiņu nav")); if (panel?.tag == "watches") openWatches() }
        }.run()
    }, ScrollView(this).apply { addView(box) })
}

/** Ielādē sargu lapas neredzamā WebView pa vienai un salīdzina iezīmēto tekstu. */
class WatchChecker(private val ctx: Context, private val force: Boolean = false, private val done: (Int) -> Unit) {
    private val main = Handler(Looper.getMainLooper())
    private val queue = ArrayList<Pair<Mode, Watch>>()
    private var web: WebView? = null
    private var changes = 0
    private var finished = false

    fun run() {
        val now = System.currentTimeMillis()
        Mode.entries.forEach { m ->
            val st = Store(ctx, m)
            try {
                st.watches().filter { force || now - it.checked >= it.every * 60_000L - 60_000L }.forEach { queue.add(m to it) }
            } finally { st.close() }
        }
        main.post { next() }
    }

    @SuppressLint("SetJavaScriptEnabled")
    private fun next() {
        web?.destroy(); web = null
        val (m, wt) = queue.removeFirstOrNull() ?: run { finish(); return }
        val w = runCatching { WebView(ctx) }.getOrNull() ?: run { finish(); return }
        if (WebViewFeature.isFeatureSupported(WebViewFeature.MULTI_PROFILE)) runCatching { WebViewCompat.setProfile(w, m.profile) }
        w.settings.javaScriptEnabled = true
        w.settings.domStorageEnabled = true
        w.settings.blockNetworkImage = true
        w.settings.mediaPlaybackRequiresUserGesture = true
        web = w
        var handled = false
        val timeout = Runnable { if (!handled) { handled = true; next() } }
        w.webViewClient = object : WebViewClient() {
            override fun onPageFinished(view: WebView, url: String) {
                if (handled) return
                main.postDelayed({
                    if (handled) return@postDelayed
                    val js = "(function(){var t=[];document.querySelectorAll(${JSONObject.quote(wt.selector)}).forEach(function(e){t.push((e.innerText||'').replace(/\\s+/g,' ').trim())});return t.length?t.join(' | ').slice(0,3000):null})()"
                    view.evaluateJavascript(js) { res ->
                        if (handled) return@evaluateJavascript
                        handled = true
                        main.removeCallbacks(timeout)
                        val text = runCatching { JSONTokener(res).nextValue() as? String }.getOrNull()
                        val st = Store(ctx, m)
                        try {
                            // Ja elements vairs neatrodas (lapa nav ielādējusies, pieprasa pieteikšanos) – neuzskata par izmaiņu
                            val changed = text != null && text != wt.last
                            st.updateWatch(wt.uuid, text, changed)
                            if (changed) { changes++; notifyChange(m, wt, text!!) }
                        } finally { st.close() }
                        next()
                    }
                }, 2500)
            }
        }
        main.postDelayed(timeout, 30_000)
        w.loadUrl(wt.url)
    }

    private fun finish() {
        if (finished) return
        finished = true
        web?.destroy(); web = null
        done(changes)
    }

    private fun notifyChange(m: Mode, wt: Watch, text: String) {
        val nm = ctx.getSystemService(NotificationManager::class.java)
        if (nm.getNotificationChannel("watch") == null)
            nm.createNotificationChannel(NotificationChannel("watch", tr("Lapu izmaiņas"), NotificationManager.IMPORTANCE_DEFAULT))
        val secret = m == Mode.SECRET
        val open = PendingIntent.getActivity(ctx, wt.uuid.hashCode(), Intent(ctx, BrowserActivity::class.java)
            .addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP).putExtra("bz_watch", wt.uuid).putExtra("bz_mode", m.key),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        // Slepenā režīma sargi: bez nosaukuma un teksta, neredzams bloķētā ekrānā
        val n = Notification.Builder(ctx, "watch")
            .setSmallIcon(R.drawable.ic_eye)
            .setContentTitle(if (secret) "Brauzer" else tr("Izmaiņas: {0}", wt.title))
            .setContentText(if (secret) tr("Ir jaunumi") else text.take(200))
            .setStyle(if (secret) null else Notification.BigTextStyle().bigText(text.take(600)))
            .setVisibility(if (secret) Notification.VISIBILITY_SECRET else Notification.VISIBILITY_PRIVATE)
            .setContentIntent(open)
            .setAutoCancel(true)
            .build()
        runCatching { nm.notify(wt.uuid.hashCode(), n) }
    }
}

/** Periodisks fona darbs (Android ļauj ne biežāk kā ik 15 min). */
class WatchJob : JobService() {
    companion object {
        private const val ID = 5101
        fun schedule(ctx: Context) {
            val js = ctx.getSystemService(JobScheduler::class.java)
            val any = Mode.entries.any { m -> val st = Store(ctx, m); try { st.watches().isNotEmpty() } finally { st.close() } }
            if (!any) { js.cancel(ID); return }
            if (js.getPendingJob(ID) != null) return
            js.schedule(JobInfo.Builder(ID, ComponentName(ctx, WatchJob::class.java))
                .setRequiredNetworkType(JobInfo.NETWORK_TYPE_ANY)
                .setPeriodic(15 * 60_000L)
                .setPersisted(true)
                .build())
        }
    }

    override fun onStartJob(params: JobParameters): Boolean {
        WatchChecker(applicationContext) { jobFinished(params, false) }.run()
        return true
    }

    override fun onStopJob(params: JobParameters) = true
}
