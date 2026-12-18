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
 * Tīkla filtrs: reklāmas/izsekotāji (Filters) + lēnā interneta līmeņi.
 * Darbojas shouldInterceptRequest līmenī – bloķētais pieprasījums vispār neaiziet tīklā.
 */
object Blocker {
    private val fontExt = arrayOf(".woff2", ".woff", ".ttf", ".otf", ".eot")
    private val mediaExt = arrayOf(".mp4", ".webm", ".m3u8", ".mpd", ".ts", ".m4s", ".mp3", ".ogg")
    private val imgExt = arrayOf(".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif", ".bmp", ".svg", ".ico")
    private val fontHosts = arrayOf("fonts.googleapis.com", "fonts.gstatic.com", "use.typekit.net", "use.fontawesome.com")

    /**
     * @param level 0 = parasts, 1 = taupīgais, 2 = minimālais (tikai HTML)
     * @return tukša atbilde, ja jābloķē, citādi null
     */
    fun filter(req: WebResourceRequest, adBlock: Boolean, pageHost: String?, level: Int, noImages: Boolean): WebResourceResponse? {
        if (req.isForMainFrame) return null
        val url = req.url
        val scheme = url.scheme ?: return null
        if (scheme != "http" && scheme != "https") return null
        val host = url.host ?: return null
        if (level >= 2) return empty()
        val path = url.encodedPath ?: ""
        if (adBlock && Filters.shouldBlock(host, path, pageHost)) return surrogate(host, path, req) ?: empty()
        if (level == 1) {
            val p = path.lowercase(Locale.ROOT)
            if (fontHosts.any { host.endsWith(it) } || fontExt.any { p.endsWith(it) }) return empty()
            // automātiski atskaņojamie video un fona audio netiek ielādēti
            if (!req.hasGesture() && mediaExt.any { p.endsWith(it) }) return empty()
            if (noImages) {
                val accept = req.requestHeaders["Accept"] ?: ""
                if (accept.startsWith("image/") || imgExt.any { p.endsWith(it) }) return empty()
            }
        }
        return null
    }

    fun empty() = WebResourceResponse("text/plain", "utf-8", ByteArrayInputStream(ByteArray(0)))

    /**
     * Bloķēta reklāmu SDK vietā – aizstājējs, kas saka "reklāmu nav" (citādi video atskaņotāji gaida bezgalīgi),
     * VAST pieprasījumam – tukšs VAST. Kopīgs ar Windows (AdSurrogates.cs).
     */
    private fun surrogate(host: String, path: String, req: WebResourceRequest): WebResourceResponse? {
        val p = path.lowercase(Locale.ROOT)
        val name = when {
            p.endsWith("/ima3.js") || p.endsWith("/ima3_debug.js") || p.endsWith("/ima3_dai.js") -> "ima3.js"
            p.endsWith("/gpt.js") || p.contains("/pubads_impl") -> "gpt.js"
            p.endsWith("/adsbygoogle.js") || p.endsWith("/show_ads.js") -> "adsbygoogle.js"
            else -> null
        }
        if (name != null) {
            val b = Scripts.SURROGATES[name] ?: return null
            return WebResourceResponse("application/javascript", "utf-8", ByteArrayInputStream(b))
        }
        val accept = req.requestHeaders["Accept"] ?: ""
        if (!accept.startsWith("text/html") && VAST_URL.containsMatchIn(p + "?" + (req.url.query ?: "")))
            return WebResourceResponse("application/xml", "utf-8", ByteArrayInputStream(EMPTY_VAST)).apply {
                responseHeaders = mapOf("Access-Control-Allow-Origin" to (req.requestHeaders["Origin"] ?: "*"), "Access-Control-Allow-Credentials" to "true")
            }
        return null
    }

    private val VAST_URL = Regex("vast|vmap|adtag|preroll|/ads\\?|vpaid|splash\\.php|idzone=|zoneid=", RegexOption.IGNORE_CASE)
    private val EMPTY_VAST = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><VAST version=\"3.0\"></VAST>".toByteArray()
}

/** Seko tīkla stāvoklim: lēns / bez interneta. */
class NetMonitor(ctx: Context, private val onChange: () -> Unit) {
    private val cm = ctx.getSystemService(ConnectivityManager::class.java)
    private val main = Handler(Looper.getMainLooper())

    @Volatile var slow = false; private set
    @Volatile var offline = false; private set
    @Volatile var kbps = 0; private set
    /** Mobilie dati (nevis Wi-Fi) */
    @Volatile var mobile = false; private set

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
        val mob = caps?.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) == true
        val changedMob = mob != mobile
        slow = s; offline = off; kbps = down; mobile = mob
        if (changedMob && !changed) main.post(onChange)
        if (changed) main.post(onChange)
    }
}
