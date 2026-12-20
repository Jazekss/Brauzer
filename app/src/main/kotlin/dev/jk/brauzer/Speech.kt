package dev.jk.brauzer

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Bundle
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.speech.tts.TextToSpeech
import android.speech.tts.UtteranceProgressListener
import java.util.Locale

/**
 * "Lasi man priekšā": runas sintēze, kas turpinās arī ar izslēgtu ekrānu (priekšplāna serviss).
 * Ja noklusētajai runas sintēzei nav vajadzīgās valodas, mēģina Google runas sintēzi.
 */
object Speech {
    private const val GOOGLE = "com.google.android.tts"
    private var tts: TextToSpeech? = null
    private var engine: String? = null
    private var article: Article? = null
    @Volatile var index = -1; private set
    @Volatile var playing = false; private set
    var private = false; private set
    var listener: ((Int, Boolean) -> Unit)? = null
    private val main = Handler(Looper.getMainLooper())
    private var rate = 1f
    private var app: Context? = null
    /** Rindkopas sadalītas gabalos (TTS ierobežojums ~4000 zīmes); pāris (rindkopa, teksts) */
    private var chunks: List<Pair<Int, String>> = emptyList()

    fun isFor(url: String?) = url != null && article?.url == url

    fun title() = article?.title ?: ""

    fun setRate(r: Float) { rate = r; tts?.setSpeechRate(r) ; if (playing) { tts?.stop(); speakFrom(index) } }

    fun start(ctx: Context, a: Article, private: Boolean, onError: (String) -> Unit) {
        stop(ctx)
        article = a; index = 0; this.private = private
        rate = Prefs(ctx).ttsRate
        val locale = localeOf(a)
        val app = ctx.applicationContext
        this.app = app
        init(app, null, locale, onError, triedGoogle = false)
    }

    private fun init(app: Context, eng: String?, locale: Locale, onError: (String) -> Unit, triedGoogle: Boolean) {
        var t: TextToSpeech? = null
        t = TextToSpeech(app, { status ->
            val ok = status == TextToSpeech.SUCCESS && (t!!.isLanguageAvailable(locale) >= TextToSpeech.LANG_AVAILABLE)
            if (!ok) {
                t!!.shutdown()
                val googleInstalled = runCatching { app.packageManager.getPackageInfo(GOOGLE, 0) }.isSuccess
                if (!triedGoogle && googleInstalled && eng != GOOGLE) init(app, GOOGLE, locale, onError, true)
                else { article = null; index = -1; onError(tr("Runas sintēze neatbalsta valodu: {0}.", locale.getDisplayLanguage(Locale("lv")))) }
                return@TextToSpeech
            }
            val tt = t!!
            tts = tt; engine = eng
            tt.language = locale
            tt.setSpeechRate(rate)
            tt.setOnUtteranceProgressListener(object : UtteranceProgressListener() {
                override fun onStart(id: String) {
                    val p = id.substringBefore(':').toIntOrNull() ?: return
                    if (p != index) { index = p; notifyUi(); SpeechService.update(app) }
                }
                override fun onDone(id: String) {
                    if (id.substringAfter(':') == "end") main.post { playing = false; index = -1; notifyUi(); SpeechService.stop(app) }
                }
                @Deprecated("Deprecated in Java") override fun onError(id: String) {}
            })
            buildChunks()
            main.post { resume(app) }
        }, eng)
    }

    private fun buildChunks() {
        val max = (TextToSpeech.getMaxSpeechInputLength() - 100).coerceAtLeast(500)
        val out = ArrayList<Pair<Int, String>>()
        article?.paras?.forEachIndexed { i, p ->
            if (p.length <= max) out.add(i to p)
            else {
                var rest = p
                while (rest.length > max) {
                    val cut = rest.lastIndexOfAny(charArrayOf('.', '!', '?', ';'), max).takeIf { it > max / 3 } ?: max
                    out.add(i to rest.substring(0, cut + 1)); rest = rest.substring(cut + 1)
                }
                if (rest.isNotBlank()) out.add(i to rest)
            }
        }
        chunks = out
    }

    private fun speakFrom(p: Int) {
        val t = tts ?: return
        val start = chunks.indexOfFirst { it.first >= p }.coerceAtLeast(0)
        chunks.drop(start).forEachIndexed { k, (pi, text) ->
            val last = start + k == chunks.lastIndex
            t.speak(text, TextToSpeech.QUEUE_ADD, Bundle(), if (last) "$pi:end" else "$pi:$k")
        }
    }

    fun resume(ctx: Context) {
        if (tts == null || article == null) return
        playing = true
        speakFrom(index.coerceAtLeast(0))
        SpeechService.start(ctx.applicationContext)
        SpeechService.update(ctx.applicationContext)
        notifyUi()
    }

    fun pause() {
        playing = false
        tts?.stop()
        notifyUi()
        app?.let { SpeechService.update(it) }
    }

    fun stop(ctx: Context) {
        playing = false
        tts?.stop(); tts?.shutdown(); tts = null
        article = null; index = -1
        SpeechService.stop(ctx.applicationContext)
        notifyUi()
    }

    fun skip(d: Int) {
        if (tts == null) return
        index = (index + d).coerceIn(0, (article?.paras?.size ?: 1) - 1)
        if (playing) { tts?.stop(); speakFrom(index) }
        notifyUi()
    }

    private fun notifyUi() { val l = listener ?: return; val i = index; val p = playing; main.post { l(i, p) } }

    private fun localeOf(a: Article): Locale {
        val l = a.lang.substringBefore('-').lowercase()
        // lapas norādītā valoda var būt nepareiza (piem. tvnet saka "en") – latviešu burti tekstā ir drošāka zīme
        val text = a.paras.take(12).joinToString(" ")
        if (text.isNotEmpty() && Regex("[āēīūķļņģ]", RegexOption.IGNORE_CASE).findAll(text).count() > text.length / 100) return Locale("lv", "LV")
        if (l.length == 2) return if (l == "lv") Locale("lv", "LV") else Locale(l)
        val sample = a.paras.take(6).joinToString(" ")
        return when {
            Regex("[āēīūčšžģķļņ]", RegexOption.IGNORE_CASE).containsMatchIn(sample) -> Locale("lv", "LV")
            Regex("[а-яё]", RegexOption.IGNORE_CASE).containsMatchIn(sample) -> Locale("ru")
            else -> Locale.ENGLISH
        }
    }
}

/** Priekšplāna serviss, lai runa neapstātos, izslēdzot ekrānu. Paziņojumā: pauze / nākamā / beigt. */
class SpeechService : Service() {
    companion object {
        private const val CH = "speech"
        private const val ID = 4207
        fun start(ctx: Context) {
            runCatching { ctx.startForegroundService(Intent(ctx, SpeechService::class.java)) }
        }
        fun update(ctx: Context) {
            if (Speech.playing || Speech.index >= 0) runCatching {
                ctx.getSystemService(NotificationManager::class.java).notify(ID, build(ctx))
            }
        }
        fun stop(ctx: Context) { ctx.stopService(Intent(ctx, SpeechService::class.java)) }

        private fun build(ctx: Context): Notification {
            val nm = ctx.getSystemService(NotificationManager::class.java)
            if (nm.getNotificationChannel(CH) == null)
                nm.createNotificationChannel(NotificationChannel(CH, tr("Lasīšana priekšā"), NotificationManager.IMPORTANCE_LOW))
            fun act(a: String, rc: Int) = PendingIntent.getService(ctx, rc, Intent(ctx, SpeechService::class.java).setAction(a),
                PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
            val open = PendingIntent.getActivity(ctx, 0, Intent(ctx, BrowserActivity::class.java)
                .addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE)
            // Slepenajā režīmā / inkognito – bez raksta nosaukuma un neredzams bloķētā ekrānā
            val title = if (Speech.private) tr("Lasīšana priekšā") else Speech.title()
            return Notification.Builder(ctx, CH)
                .setSmallIcon(R.drawable.ic_headphones)
                .setContentTitle(title)
                .setContentText(if (Speech.playing) tr("Lasu priekšā") else tr("Pauze"))
                .setContentIntent(open)
                .setOngoing(Speech.playing)
                .setVisibility(if (Speech.private) Notification.VISIBILITY_SECRET else Notification.VISIBILITY_PUBLIC)
                .addAction(Notification.Action.Builder(null, if (Speech.playing) tr("Pauze") else tr("Turpināt"), act(if (Speech.playing) "pause" else "play", 1)).build())
                .addAction(Notification.Action.Builder(null, tr("Nākamā"), act("next", 2)).build())
                .addAction(Notification.Action.Builder(null, tr("Beigt"), act("stop", 3)).build())
                .build()
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            "pause" -> Speech.pause()
            "play" -> Speech.resume(this)
            "next" -> Speech.skip(1)
            "stop" -> { Speech.stop(this); return START_NOT_STICKY }
        }
        val n = build(this)
        if (android.os.Build.VERSION.SDK_INT >= 29) startForeground(ID, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK)
        else startForeground(ID, n)
        return START_NOT_STICKY
    }
}
