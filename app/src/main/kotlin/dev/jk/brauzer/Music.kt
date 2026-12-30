package dev.jk.brauzer

import android.annotation.SuppressLint
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.media.MediaMetadata
import android.media.session.MediaSession
import android.media.session.PlaybackState
import android.net.Uri
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.webkit.PermissionRequest
import android.webkit.WebChromeClient
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout
import android.widget.LinearLayout
import androidx.webkit.WebViewCompat
import androidx.webkit.WebViewFeature
import org.json.JSONObject

/**
 * Mūzikas atskaņotājs jaunajai cilnei: Spotify / SoundCloud iegultā lapa savā WebView. To var paslēpt – skan tālāk citā cilnē,
 * citā lietotnē un ar izslēgtu ekrānu (priekšplāna serviss ar pogām paziņojumā). WebView izveido tikai atskaņojot, «Beigt» to atbrīvo.
 */
object Music {
    private val ui = Handler(Looper.getMainLooper())
    @SuppressLint("StaticFieldLeak") private var web: WebView? = null // ar lietotnes kontekstu
    private var sheet: View? = null
    private var app: Context? = null
    private var id = ""
    var name = ""; private set
    var on = false; private set
    val active get() = web != null
    val shown get() = sheet != null

    /** Lapas adrese pakalpojumā; null – nederīgs ieraksts */
    fun page(service: String, id: String): String? = when {
        service == "spotify" && Regex("^(playlist|album|track|artist|show|episode)/\\w{10,40}$").matches(id) -> "https://open.spotify.com/$id"
        service == "soundcloud" && Regex("^https://((www|m|on)\\.)?soundcloud\\.com/[\\w./%~-]+$").matches(id) -> id
        else -> null
    }

    fun state(): JSONObject? = if (web == null) null else JSONObject().put("id", id).put("on", on)

    private fun changed() {
        StartPage.push(JSONObject().put("mu", state() ?: JSONObject.NULL))
        app?.let { MusicService.update(it) }
        ui.removeCallbacks(idle)
        if (web != null && !on) ui.postDelayed(idle, 600_000)
    }

    /** Pauzē ilgāk par 10 minūtēm un paslēpts – atbrīvo atmiņu */
    private val idle = Runnable { if (!on && sheet == null) stop() }

    fun play(a: BrowserActivity, service: String, item: String, title: String) {
        val p = page(service, item) ?: return
        app = a.applicationContext
        id = item; name = title; on = false
        val w = web ?: create(a.applicationContext).also { web = it }
        StartTimer.askNotifications(a)
        MusicService.start(a.applicationContext)
        dark = a.isDark()
        w.setBackgroundColor(if (dark) 0xFF18181C.toInt() else -1)
        w.loadUrl(if (service == "spotify") p.replace("spotify.com/", "spotify.com/embed/") + (if (dark) "?theme=0" else "")
            else "https://w.soundcloud.com/player/?url=" + Uri.encode(p) + "&auto_play=true&visual=false&show_teaser=false")
        show(a)
        changed()
    }

    /** Vai kaut kas skan: atskaņotāju <audio> elementi nav lapas kokā, tāpēc seko pašai play() izsaukšanai */
    private const val WATCH = "(function(){var P=HTMLMediaElement.prototype,p=P.play,s=new Set(),l=null;window.__bzOn=function(){return [...s].some(function(e){return !e.paused&&!e.ended})};function r(){var o=__bzOn();if(o!==l){l=o;BzMusic.postMessage(o?'1':'0')}}" +
        "P.play=function(){if(!s.has(this)){s.add(this);var e=this;['playing','pause','ended','emptied'].forEach(function(n){e.addEventListener(n,function(){setTimeout(r,250)})})}return p.apply(this,arguments)}})()"
    private var dark = false
    /** SoundCloud atskaņotājam sava tumšā izskata nav: apgriež krāsas, vāku attēlus atstājot īstus */
    private const val DARK = "(function(){if(location.hostname!=='w.soundcloud.com'||document.getElementById('bzd'))return;var s=document.createElement('style');s.id='bzd';s.textContent=\"html{filter:invert(.9) hue-rotate(180deg)!important;background:#fff!important}img,video,[style*='background-image']{filter:invert(1) hue-rotate(180deg)!important}\";(document.head||document.documentElement).appendChild(s)})()"
    private const val BTN = "document.querySelector('[data-testid=play-pause-button],.playButton')"

    @SuppressLint("SetJavaScriptEnabled")
    private fun create(c: Context): WebView {
        val w = WebView(android.view.ContextThemeWrapper(c, R.style.Web_Dark))
        if (WebViewFeature.isFeatureSupported(WebViewFeature.MULTI_PROFILE)) WebViewCompat.setProfile(w, Mode.NORMAL.profile) // tā pati pieteikšanās Spotify, kas parastajās cilnēs
        w.settings.apply {
            javaScriptEnabled = true; domStorageEnabled = true; mediaPlaybackRequiresUserGesture = false
            allowFileAccess = false; allowContentAccess = false; setSupportMultipleWindows(true)
            userAgentString = userAgentString.replace("; wv", "").replace(Regex("Version/\\d+\\.\\d+ "), "")
        }
        w.setRendererPriorityPolicy(WebView.RENDERER_PRIORITY_IMPORTANT, false)
        val hosts = setOf("https://open.spotify.com", "https://w.soundcloud.com")
        if (WebViewFeature.isFeatureSupported(WebViewFeature.WEB_MESSAGE_LISTENER) && WebViewFeature.isFeatureSupported(WebViewFeature.DOCUMENT_START_SCRIPT)) {
            WebViewCompat.addWebMessageListener(w, "BzMusic", hosts) { v, m, _, _, _ -> if (v === web) { on = m.data == "1"; changed() } }
            WebViewCompat.addDocumentStartJavaScript(w, WATCH, hosts)
        }
        w.webViewClient = object : WebViewClient() {
            // saites no atskaņotāja atver parastā cilnē
            override fun shouldOverrideUrlLoading(view: WebView, r: WebResourceRequest): Boolean {
                if (r.url.host in setOf("open.spotify.com", "w.soundcloud.com") && ("/embed/" in (r.url.path ?: "") || r.url.path?.startsWith("/player") == true)) return false
                if (r.url.scheme == "https" && r.hasGesture()) StartPage.activity?.get()?.let { hide(); it.newTab(r.url.toString(), false, focus = false) }
                return true
            }
            override fun onPageCommitVisible(view: WebView, url: String) { if (dark) view.evaluateJavascript(DARK, null) }
            override fun onPageFinished(view: WebView, url: String) { if (dark) view.evaluateJavascript(DARK, null); autoStart(view, id, 0) }
            override fun onRenderProcessGone(view: WebView, d: android.webkit.RenderProcessGoneDetail): Boolean { stop(); return true }
        }
        w.webChromeClient = object : WebChromeClient() {
            // Spotify dziesmas ir šifrētas; citas atļaujas atskaņotājam nedod
            override fun onPermissionRequest(r: PermissionRequest) {
                if (r.origin.host == "open.spotify.com" && PermissionRequest.RESOURCE_PROTECTED_MEDIA_ID in r.resources) r.grant(arrayOf(PermissionRequest.RESOURCE_PROTECTED_MEDIA_ID)) else r.deny()
            }
            override fun onCreateWindow(v: WebView, dialog: Boolean, gesture: Boolean, msg: android.os.Message): Boolean {
                if (!gesture) return false
                val tmp = WebView(v.context)
                tmp.webViewClient = object : WebViewClient() {
                    override fun shouldOverrideUrlLoading(t: WebView, r: WebResourceRequest): Boolean {
                        if (r.url.scheme == "https") StartPage.activity?.get()?.let { hide(); it.newTab(r.url.toString(), false, focus = false) }
                        t.post { t.destroy() }
                        return true
                    }
                }
                (msg.obj as WebView.WebViewTransport).webView = tmp; msg.sendToTarget()
                return true
            }
        }
        return w
    }

    /** Nospiež «Play» (lietotājs to jau izdarīja jaunajā cilnē). Atkārto tikai tad, ja poga pēc tam nav mainījusies – citādi pati nopauzētu */
    private fun autoStart(w: WebView, item: String, n: Int) {
        if (n > 4) return
        val look = "(function(b){return b&&!b.disabled?(b.getAttribute('aria-label')||'')+'|'+b.title+'|'+b.className:''})($BTN)"
        fun ok() = w === web && item == id && !on
        ui.postDelayed({
            if (ok()) w.evaluateJavascript(look) { before ->
                if (before.length <= 2) { autoStart(w, item, n + 1); return@evaluateJavascript }
                if (!ok()) return@evaluateJavascript
                w.evaluateJavascript("$BTN.click()", null)
                ui.postDelayed({ if (ok()) w.evaluateJavascript(look) { if (it == before) autoStart(w, item, n + 1) } }, 1500)
            }
        }, 900)
    }

    fun toggle() { web?.evaluateJavascript("$BTN&&$BTN.click()", null) }
    /** No paziņojuma, austiņām, bloķētā ekrāna: skatās īsto stāvokli lapā, nevis pēdējo zināmo */
    fun set(play: Boolean) { web?.evaluateJavascript("(window.__bzOn?__bzOn():$on)!==$play&&$BTN&&$BTN.click()", null) }

    // ---------- Lapiņa ekrāna apakšā ----------
    fun show(a: BrowserActivity) {
        val w = web ?: return
        if (a.mode == Mode.SECRET) return
        hide()
        val p = a.pal
        val box = a.column().apply { isClickable = true; background = rounded(p.bar, a.dp(18).toFloat(), 1, p.divider); clipToOutline = true }
        box.addView(a.row().apply {
            setPadding(a.dp(16), a.dp(4), a.dp(4), a.dp(4))
            addView(a.label(tr("Mūzika"), p.text, 15f, bold = true), lp(0, -2, 1f))
            addView(a.label(tr("Beigt"), p.dim, 14f).apply { setPadding(a.dp(12), a.dp(10), a.dp(12), a.dp(10)); background = ripple(0, withAlpha(p.text, 0x22), a.dp(8).toFloat()); setOnClickListener { stop() } })
            addView(a.label(tr("Paslēpt"), p.accent, 14f, bold = true).apply { setPadding(a.dp(12), a.dp(10), a.dp(12), a.dp(10)); background = ripple(0, withAlpha(p.accent, 0x22), a.dp(8).toFloat()); setOnClickListener { hide() } })
        }, lp())
        (w.parent as? ViewGroup)?.removeView(w)
        box.addView(w, LinearLayout.LayoutParams(-1, a.dp(352)))
        val back = FrameLayout(a).apply { setBackgroundColor(0x66000000); setOnClickListener { hide() } }
        back.addView(box, FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM).apply { setMargins(a.dp(8), a.dp(8), a.dp(8), a.dp(8)) })
        a.root.addView(back, FrameLayout.LayoutParams(-1, -1))
        sheet = back
        w.onResume()
    }

    /** Paslēpj; mūzika skan tālāk (WebView paliek dzīvs, tikai nav ekrānā) */
    fun hide() {
        val s = sheet ?: return
        sheet = null
        web?.let { (it.parent as? ViewGroup)?.removeView(it) }
        (s.parent as? ViewGroup)?.removeView(s)
        changed()
    }

    fun stop() {
        val w = web ?: return
        hide()
        web = null; on = false; id = ""
        w.stopLoading(); w.loadUrl("about:blank"); w.destroy()
        changed()
        app?.let { MusicService.stop(it) }
    }
}

/** Priekšplāna serviss: mūzika neapstājas ar izslēgtu ekrānu; pogas paziņojumā un bloķētajā ekrānā. */
class MusicService : Service() {
    companion object {
        private const val CH = "music"
        private const val ID = 4310
        private var session: MediaSession? = null
        fun start(c: Context) { runCatching { c.startForegroundService(Intent(c, MusicService::class.java)) } }
        fun stop(c: Context) { c.stopService(Intent(c, MusicService::class.java)) }
        fun update(c: Context) { if (Music.active && session != null) runCatching { c.getSystemService(NotificationManager::class.java).notify(ID, build(c)) } }

        private fun build(c: Context): Notification {
            val nm = c.getSystemService(NotificationManager::class.java)
            if (nm.getNotificationChannel(CH) == null) nm.createNotificationChannel(NotificationChannel(CH, tr("Mūzika"), NotificationManager.IMPORTANCE_LOW))
            fun act(a: String, rc: Int) = PendingIntent.getService(c, rc, Intent(c, MusicService::class.java).setAction(a), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
            val open = PendingIntent.getActivity(c, 4310, Intent(c, BrowserActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP).putExtra("bz_player", true), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
            val s = session ?: MediaSession(c, "Brauzer").also { m ->
                m.setCallback(object : MediaSession.Callback() {
                    override fun onPlay() = Music.set(true)
                    override fun onPause() = Music.set(false)
                    override fun onStop() = Music.stop()
                    override fun onCustomAction(action: String, extras: android.os.Bundle?) { if (action == "stop") Music.stop() }
                })
                m.isActive = true; session = m
            }
            s.setMetadata(MediaMetadata.Builder().putString(MediaMetadata.METADATA_KEY_TITLE, Music.name).putString(MediaMetadata.METADATA_KEY_ARTIST, "Brauzer").build())
            s.setPlaybackState(PlaybackState.Builder().setActions(PlaybackState.ACTION_PLAY or PlaybackState.ACTION_PAUSE or PlaybackState.ACTION_PLAY_PAUSE or PlaybackState.ACTION_STOP)
                .setState(if (Music.on) PlaybackState.STATE_PLAYING else PlaybackState.STATE_PAUSED, PlaybackState.PLAYBACK_POSITION_UNKNOWN, 1f)
                .addCustomAction(PlaybackState.CustomAction.Builder("stop", tr("Beigt"), R.drawable.ic_close).build()).build())
            return Notification.Builder(c, CH).setSmallIcon(R.drawable.ic_headphones).setContentTitle(Music.name).setContentText(if (Music.on) tr("skan") else tr("Pauze"))
                .setContentIntent(open).setOngoing(true).setShowWhen(false).setVisibility(Notification.VISIBILITY_PUBLIC)
                .addAction(Notification.Action.Builder(android.graphics.drawable.Icon.createWithResource(c, if (Music.on) R.drawable.ic_pause else R.drawable.ic_play), if (Music.on) tr("Pauze") else tr("Turpināt"), act("toggle", 1)).build())
                .addAction(Notification.Action.Builder(android.graphics.drawable.Icon.createWithResource(c, R.drawable.ic_close), tr("Beigt"), act("stop", 2)).build())
                .setStyle(Notification.MediaStyle().setMediaSession(s.sessionToken).setShowActionsInCompactView(0, 1)).build()
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(i: Intent?, flags: Int, startId: Int): Int {
        val n = build(this)
        if (android.os.Build.VERSION.SDK_INT >= 29) startForeground(ID, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK) else startForeground(ID, n)
        when (i?.action) { "toggle" -> Music.toggle(); "stop" -> Music.stop() }
        if (!Music.active) stopSelf()
        return START_NOT_STICKY
    }

    /** Lietotne izmesta no nesenajām – mūzika beidzas */
    override fun onTaskRemoved(rootIntent: Intent?) = Music.stop()

    override fun onDestroy() { session?.release(); session = null; super.onDestroy() }
}
