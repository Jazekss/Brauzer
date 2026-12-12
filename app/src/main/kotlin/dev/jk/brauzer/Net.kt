package dev.jk.brauzer

import android.content.Context
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.os.Handler
import android.os.Looper
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import java.io.ByteArrayInputStream
import java.util.Locale

/**
 * Reklāmu/izsekotāju bloķētājs un lēnā interneta filtrs.
 * Darbojas WebViewClient.shouldInterceptRequest līmenī – bloķētais pieprasījums
 * vispār neaiziet tīklā, tāpēc ietaupa gan datus, gan laiku.
 */
object Blocker {
    @Volatile private var hosts: HashSet<String> = HashSet()

    fun load(ctx: Context) {
        Thread {
            val set = HashSet<String>(4096)
            runCatching {
                ctx.assets.open("blocklist.txt").bufferedReader().useLines { lines ->
                    lines.forEach { l ->
                        val h = l.trim().lowercase(Locale.ROOT)
                        if (h.isNotEmpty() && !h.startsWith("#")) set += h
                    }
                }
            }
            hosts = set
        }.start()
    }

    fun isAd(host: String): Boolean {
        var h = host.lowercase(Locale.ROOT)
        val set = hosts
        while (true) {
            if (h in set) return true
            val i = h.indexOf('.')
            if (i < 0 || i == h.lastIndexOf('.')) return false
            h = h.substring(i + 1)
        }
    }

    private val fontExt = arrayOf(".woff2", ".woff", ".ttf", ".otf", ".eot")
    private val mediaExt = arrayOf(".mp4", ".webm", ".m3u8", ".mpd", ".ts", ".m4s", ".mp3", ".ogg")
    private val imgExt = arrayOf(".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif", ".bmp", ".svg", ".ico")
    private val fontHosts = arrayOf("fonts.googleapis.com", "fonts.gstatic.com", "use.typekit.net", "use.fontawesome.com")

    /** Atgriež tukšu atbildi, ja pieprasījums jābloķē, citādi null. */
    fun filter(req: WebResourceRequest, adBlock: Boolean, lite: Boolean, liteNoImages: Boolean): WebResourceResponse? {
        if (req.isForMainFrame) return null
        val url = req.url
        val scheme = url.scheme ?: return null
        if (scheme != "http" && scheme != "https") return null
        val host = url.host ?: return null
        if (adBlock && isAd(host)) return empty()
        if (lite) {
            val path = (url.path ?: "").lowercase(Locale.ROOT)
            if (fontHosts.any { host.endsWith(it) } || fontExt.any { path.endsWith(it) }) return empty()
            // automātiski atskaņojamie video un fona audio lēnā režīmā netiek ielādēti
            if (!req.hasGesture() && mediaExt.any { path.endsWith(it) }) return empty()
            if (liteNoImages) {
                val accept = req.requestHeaders["Accept"] ?: ""
                if (accept.startsWith("image/") || imgExt.any { path.endsWith(it) }) return empty()
            }
        }
        return null
    }

    private fun empty() = WebResourceResponse("text/plain", "utf-8", ByteArrayInputStream(ByteArray(0)))
}

/** Seko tīkla stāvoklim: lēns / bez interneta. */
class NetMonitor(ctx: Context, private val onChange: () -> Unit) {
    private val cm = ctx.getSystemService(ConnectivityManager::class.java)
    private val main = Handler(Looper.getMainLooper())

    @Volatile var slow = false; private set
    @Volatile var offline = false; private set
    @Volatile var kbps = 0; private set

    private val cb = object : ConnectivityManager.NetworkCallback() {
        override fun onCapabilitiesChanged(network: Network, caps: NetworkCapabilities) = update()
        override fun onLost(network: Network) = update()
        override fun onAvailable(network: Network) = update()
    }

    fun start() {
        runCatching { cm.registerDefaultNetworkCallback(cb) }
        update()
    }

    fun stop() { runCatching { cm.unregisterNetworkCallback(cb) } }

    private fun update() {
        val caps = cm.activeNetwork?.let { cm.getNetworkCapabilities(it) }
        val off = caps == null || !caps.hasCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET)
        val down = caps?.linkDownstreamBandwidthKbps ?: 0
        // < ~1.5 Mbit/s uzskatām par lēnu (2G/3G/vājš signāls)
        val s = !off && down in 1 until 1500
        val changed = s != slow || off != offline
        slow = s; offline = off; kbps = down
        if (changed) main.post(onChange)
    }
}
