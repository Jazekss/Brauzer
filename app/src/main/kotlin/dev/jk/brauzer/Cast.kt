package dev.jk.brauzer

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.drawable.Icon
import android.media.MediaMetadata
import android.media.VolumeProvider
import android.media.session.MediaSession
import android.media.session.PlaybackState
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.net.wifi.WifiManager
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.SystemClock
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.File
import java.io.InputStream
import java.io.OutputStream
import java.net.DatagramSocket
import java.net.HttpURLConnection
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.URL
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509TrustManager
import kotlin.concurrent.thread

/** Chromecast / Google TV ierīce tīklā */
data class CastDevice(val id: String, val name: String, val host: InetAddress, val port: Int)

/** TV meklēšana (_googlecast._tcp) – tikai, kad lietotājs grib straumēt */
object CastDiscovery {
    fun find(ctx: Context, ms: Long = 3500, done: (List<CastDevice>) -> Unit) {
        val nsd = ctx.getSystemService(NsdManager::class.java)
        val wifi = ctx.applicationContext.getSystemService(WifiManager::class.java)
        val lock = wifi.createMulticastLock("brauzer-cast").apply { setReferenceCounted(false); runCatching { acquire() } }
        val found = ConcurrentHashMap<String, CastDevice>()
        val main = Handler(Looper.getMainLooper())
        val pending = java.util.concurrent.LinkedBlockingQueue<NsdServiceInfo>()
        val resolving = java.util.concurrent.atomic.AtomicBoolean(false)
        fun next() {
            if (!resolving.compareAndSet(false, true)) return
            val s = pending.poll() ?: run { resolving.set(false); return }
            @Suppress("DEPRECATION")
            nsd.resolveService(s, object : NsdManager.ResolveListener {
                override fun onResolveFailed(si: NsdServiceInfo, code: Int) { resolving.set(false); next() }
                override fun onServiceResolved(si: NsdServiceInfo) {
                    val a = si.attributes
                    fun attr(k: String) = a[k]?.let { String(it) } ?: ""
                    @Suppress("DEPRECATION") val host = si.host
                    if (host != null) {
                        val id = attr("id").ifBlank { host.hostAddress ?: "" }
                        found[id] = CastDevice(id, attr("fn").ifBlank { attr("md").ifBlank { si.serviceName } }, host, si.port)
                    }
                    resolving.set(false); next()
                }
            })
        }
        val listener = object : NsdManager.DiscoveryListener {
            override fun onStartDiscoveryFailed(t: String, c: Int) {}
            override fun onStopDiscoveryFailed(t: String, c: Int) {}
            override fun onDiscoveryStarted(t: String) {}
            override fun onDiscoveryStopped(t: String) {}
            override fun onServiceLost(si: NsdServiceInfo) {}
            override fun onServiceFound(si: NsdServiceInfo) { pending.add(si); main.post { next() } }
        }
        runCatching { nsd.discoverServices("_googlecast._tcp", NsdManager.PROTOCOL_DNS_SD, listener) }
        main.postDelayed({
            runCatching { nsd.stopServiceDiscovery(listener) }
            runCatching { lock.release() }
            done(found.values.distinctBy { it.host.hostAddress }.sortedBy { it.name })
        }, ms)
    }
}

/** Cast v2 savienojums ar Default Media Receiver */
class CastSession(val dev: CastDevice, private val ctx: Context) {
    companion object {
        const val NS_CONN = "urn:x-cast:com.google.cast.tp.connection"; const val NS_BEAT = "urn:x-cast:com.google.cast.tp.heartbeat"
        const val NS_RECV = "urn:x-cast:com.google.cast.receiver"; const val NS_MEDIA = "urn:x-cast:com.google.cast.media"; const val APP = "CC1AD845"
    }
    @Volatile var state = "IDLE"; @Volatile var time = 0.0; @Volatile var duration = 0.0
    @Volatile var volume = 1.0; @Volatile var muted = false; var title = ""; var error: String? = null
    private var timeAt = SystemClock.elapsedRealtime()
    var onChange: (() -> Unit)? = null
    var onEnd: (() -> Unit)? = null
    private var sock: SSLSocket? = null
    private var out: OutputStream? = null
    private var req = 0
    private var transport: String? = null; private var sessionId: String? = null; private var mediaSession = 0
    @Volatile private var closed = false
    private val launched = CountDownLatch(1); private val loaded = CountDownLatch(1); @Volatile private var loadOk = false

    val now: Double get() = if (state == "PLAYING") minOf(if (duration > 0) duration else Double.MAX_VALUE, time + (SystemClock.elapsedRealtime() - timeAt) / 1000.0) else time

    /** TV sertifikāts ir paštaisīts: pirmajā reizē to atceras (pēc ierīces id), vēlāk pieņem tikai to pašu */
    private fun trust() = object : X509TrustManager {
        override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = throw CertificateException()
        override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
            val c = chain?.firstOrNull() ?: throw CertificateException("no cert")
            c.checkValidity()
            val fp = MessageDigest.getInstance("SHA-256").digest(c.encoded).joinToString("") { "%02x".format(it) }
            val sp = ctx.getSharedPreferences("cast_certs", Context.MODE_PRIVATE)
            val known = sp.getString(dev.id, null)
            if (known == null) sp.edit().putString(dev.id, fp).apply()
            else if (known != fp) throw CertificateException("TV sertifikāts mainījies")
        }
        override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
    }

    /** Bloķējošs – izsauc fona pavedienā */
    fun start(url: String, type: String, title: String, live: Boolean) {
        this.title = title
        val sc = SSLContext.getInstance("TLS").apply { init(null, arrayOf(trust()), SecureRandom()) }
        val raw = Socket().apply { connect(InetSocketAddress(dev.host, dev.port), 6000) }
        val s = sc.socketFactory.createSocket(raw, dev.host.hostAddress, dev.port, true) as SSLSocket
        s.startHandshake()
        sock = s; out = s.outputStream
        thread(name = "cast-read") { readLoop(s.inputStream) }
        send(NS_CONN, "receiver-0", JSONObject().put("type", "CONNECT"))
        thread(name = "cast-beat") { while (!closed) { Thread.sleep(5000); if (closed) break; runCatching { send(NS_BEAT, "receiver-0", JSONObject().put("type", "PING")); if (state == "PLAYING" || state == "BUFFERING") media("GET_STATUS") } } }
        send(NS_RECV, "receiver-0", JSONObject().put("type", "LAUNCH").put("appId", APP).put("requestId", ++req))
        if (!launched.await(15, TimeUnit.SECONDS)) throw java.io.IOException(tr("TV neatbild"))
        send(NS_CONN, transport!!, JSONObject().put("type", "CONNECT"))
        send(NS_MEDIA, transport!!, JSONObject().put("type", "LOAD").put("requestId", ++req).put("sessionId", sessionId).put("autoplay", true).put("currentTime", 0)
            .put("media", JSONObject().put("contentId", url).put("contentType", type).put("streamType", if (live) "LIVE" else "BUFFERED")
                .put("metadata", JSONObject().put("metadataType", 0).put("title", title))))
        if (!loaded.await(30, TimeUnit.SECONDS)) throw java.io.IOException(tr("TV neielādēja video"))
        if (!loadOk) throw java.io.IOException(error ?: "LOAD_FAILED")
    }

    private fun media(type: String, extra: JSONObject? = null) {
        val tr = transport ?: return
        if (mediaSession == 0) return
        val o = JSONObject().put("type", type).put("requestId", ++req).put("mediaSessionId", mediaSession)
        extra?.keys()?.forEach { o.put(it, extra.get(it)) }
        send(NS_MEDIA, tr, o)
    }
    private fun async(f: () -> Unit) = thread { runCatching(f) }
    fun play() = async { media("PLAY") }
    fun pause() = async { media("PAUSE") }
    fun seek(s: Double) { time = s.coerceAtLeast(0.0); timeAt = SystemClock.elapsedRealtime(); async { media("SEEK", JSONObject().put("currentTime", time)) } }
    fun changeVolume(v: Double) { volume = v.coerceIn(0.0, 1.0); async { send(NS_RECV, "receiver-0", JSONObject().put("type", "SET_VOLUME").put("requestId", ++req).put("volume", JSONObject().put("level", volume))) } }
    fun stop() {
        val sid = sessionId
        thread { runCatching { if (sid != null) send(NS_RECV, "receiver-0", JSONObject().put("type", "STOP").put("requestId", ++req).put("sessionId", sid)) }; close() }
    }
    fun close() { if (closed) return; closed = true; runCatching { sock?.close() } }

    @Synchronized private fun send(ns: String, dest: String, payload: JSONObject) {
        val o = out ?: return
        val msg = proto(ns, dest, payload.toString())
        val f = ByteArray(4 + msg.size)
        f[0] = (msg.size ushr 24).toByte(); f[1] = (msg.size ushr 16).toByte(); f[2] = (msg.size ushr 8).toByte(); f[3] = msg.size.toByte()
        System.arraycopy(msg, 0, f, 4, msg.size)
        o.write(f); o.flush()
    }

    // CastMessage protobuf: 1 version, 2 source, 3 destination, 4 namespace, 5 payload_type, 6 payload_utf8
    private fun proto(ns: String, dest: String, json: String): ByteArray {
        val o = ByteArrayOutputStream()
        fun v(x: Int) { var n = x; while (n > 0x7F) { o.write(n and 0x7F or 0x80); n = n ushr 7 }; o.write(n) }
        fun str(f: Int, s: String) { val b = s.toByteArray(); o.write(f shl 3 or 2); v(b.size); o.write(b) }
        o.write(0x08); o.write(0); str(2, "sender-0"); str(3, dest); str(4, ns); o.write(0x28); o.write(0); str(6, json)
        return o.toByteArray()
    }

    private fun readLoop(ins: InputStream) {
        val d = DataInputStream(ins)
        try {
            while (!closed) {
                val len = d.readInt()
                if (len <= 0 || len > 1 shl 20) break
                val b = ByteArray(len); d.readFully(b)
                var p = 0; var ns = ""; var js = ""
                fun v(): Long { var r = 0L; var sh = 0; while (true) { val x = b[p++].toInt() and 0xFF; r = r or ((x and 0x7F).toLong() shl sh); if (x < 0x80) break; sh += 7 }; return r }
                while (p < b.size) {
                    val tag = v().toInt(); val f = tag shr 3; val w = tag and 7
                    if (w == 0) { v(); continue }
                    if (w != 2) break
                    val l = v().toInt(); val s = String(b, p, l); p += l
                    if (f == 4) ns = s else if (f == 6) js = s
                }
                if (js.isNotEmpty()) handle(ns, js)
            }
        } catch (_: Exception) { }
        if (!closed) { state = "IDLE"; onEnd?.invoke() }
    }

    private fun handle(ns: String, js: String) {
        val o = runCatching { JSONObject(js) }.getOrNull() ?: return
        val type = o.optString("type")
        if (ns == NS_BEAT && type == "PING") { runCatching { send(NS_BEAT, "receiver-0", JSONObject().put("type", "PONG")) }; return }
        if (ns == NS_CONN && type == "CLOSE") { state = "IDLE"; onEnd?.invoke(); close(); return }
        if (ns == NS_RECV && type == "RECEIVER_STATUS") {
            val st = o.optJSONObject("status")
            st?.optJSONObject("volume")?.let { volume = it.optDouble("level", volume); muted = it.optBoolean("muted", muted) }
            val apps = st?.optJSONArray("applications") ?: JSONArray()
            var app: JSONObject? = null
            for (i in 0 until apps.length()) if (apps.getJSONObject(i).optString("appId") == APP) app = apps.getJSONObject(i)
            if (app != null && transport == null) { transport = app.optString("transportId"); sessionId = app.optString("sessionId"); launched.countDown() }
            else if (app == null && transport != null) { state = "IDLE"; onEnd?.invoke() }
            onChange?.invoke(); return
        }
        if (ns != NS_MEDIA) return
        if (type == "LOAD_FAILED" || type == "LOAD_CANCELLED" || type == "INVALID_REQUEST") { error = type; loaded.countDown(); return }
        if (type != "MEDIA_STATUS") return
        val s = o.optJSONArray("status")?.optJSONObject(0) ?: return
        mediaSession = s.optInt("mediaSessionId", mediaSession)
        state = s.optString("playerState", state)
        if (s.has("currentTime")) { time = s.optDouble("currentTime"); timeAt = SystemClock.elapsedRealtime() }
        s.optJSONObject("media")?.optDouble("duration")?.takeIf { !it.isNaN() && it > 0 }?.let { duration = it }
        if (state == "PLAYING" || state == "PAUSED" || state == "BUFFERING") { loadOk = true; loaded.countDown() }
        if (state == "IDLE") when (s.optString("idleReason")) {
            "ERROR" -> { error = "ERROR"; loaded.countDown(); onEnd?.invoke() }
            "FINISHED", "CANCELLED", "INTERRUPTED" -> onEnd?.invoke()
        }
        onChange?.invoke()
    }
}

/** Starpserveris telefonā: TV ielādē video caur Brauzer ar lapas sīkdatnēm un adresi, HLS saraksti pārrakstīti; darbojas tikai straumēšanas laikā */
object CastRelay {
    private data class Item(val url: String, val file: String?, val referer: String, val cookie: String, val ua: String)
    private val items = ConcurrentHashMap<String, Item>()
    private val tokens = ConcurrentHashMap<Item, String>()
    private var server: ServerSocket? = null
    val port get() = server?.localPort ?: 0

    @Synchronized private fun ensure() {
        if (server != null) return
        val s = ServerSocket(0)
        server = s
        thread(name = "cast-relay") {
            while (!s.isClosed) { val c = runCatching { s.accept() }.getOrNull() ?: break; thread { serve(c) } }
        }
    }

    @Synchronized fun stop() { runCatching { server?.close() }; server = null; items.clear(); tokens.clear() }

    private fun add(it: Item): String = tokens.getOrPut(it) {
        val b = ByteArray(12).also { r -> SecureRandom().nextBytes(r) }
        b.joinToString("") { x -> "%02x".format(x) }.also { t -> items[t] = it }
    }

    private fun hostFor(tv: InetAddress): String = DatagramSocket().use { it.connect(tv, 9); it.localAddress.hostAddress ?: "" }

    fun forUrl(tv: InetAddress, url: String, referer: String, cookie: String, ua: String): String {
        ensure()
        val ext = Regex("\\.[a-z0-9]{2,5}$").find(URL(url).path.lowercase())?.value ?: ""
        return "http://${hostFor(tv)}:$port/m/${add(Item(url, null, referer, cookie, ua))}/v$ext"
    }

    fun forFile(tv: InetAddress, path: String): String {
        ensure()
        return "http://${hostFor(tv)}:$port/f/${add(Item("", path, "", "", ""))}/" + java.net.URLEncoder.encode(File(path).name, "UTF-8")
    }

    /** Atbildes Content-Type pirmajiem baitiem (lai neraidītu HTML lapu) */
    fun probe(url: String, referer: String, cookie: String, ua: String): String = runCatching {
        val c = URL(url).openConnection() as HttpURLConnection
        c.connectTimeout = 8000; c.readTimeout = 8000
        if (ua.isNotEmpty()) c.setRequestProperty("User-Agent", ua)
        if (referer.isNotEmpty()) c.setRequestProperty("Referer", referer)
        if (cookie.isNotEmpty()) c.setRequestProperty("Cookie", cookie)
        c.setRequestProperty("Range", "bytes=0-1023")
        val t = c.contentType ?: ""
        c.disconnect(); t
    }.getOrDefault("")

    fun contentType(url: String, kind: String): String {
        val p = url.substringBefore('?').lowercase()
        if (kind == "hls" || p.endsWith(".m3u8")) return "application/x-mpegURL"
        return when (p.substringAfterLast('.', "")) {
            "webm" -> "video/webm"; "mp3" -> "audio/mpeg"; "m4a", "aac" -> "audio/mp4"; "ogg", "opus" -> "audio/ogg"; "wav" -> "audio/wav"; "flac" -> "audio/flac"
            else -> if (kind == "audio") "audio/mpeg" else "video/mp4"
        }
    }

    private const val CORS = "Access-Control-Allow-Origin: *\r\nAccess-Control-Allow-Headers: *\r\nAccess-Control-Allow-Methods: GET, HEAD, OPTIONS\r\nAccess-Control-Expose-Headers: Content-Length, Content-Range, Accept-Ranges\r\n"

    private fun serve(c: Socket) = c.use {
        runCatching {
            val ins = c.getInputStream(); val out = c.getOutputStream()
            val head = readHead(ins) ?: return@use
            val lines = head.split("\r\n")
            val rl = lines[0].split(' ')
            if (rl.size < 2) return@use
            val method = rl[0]
            val hdrs = lines.drop(1).filter { ':' in it }.associate { it.substringBefore(':').trim().lowercase() to it.substringAfter(':').trim() }
            if (method == "OPTIONS") { out.write("HTTP/1.1 204 No Content\r\n${CORS}Content-Length: 0\r\nConnection: close\r\n\r\n".toByteArray()); return@use }
            val parts = rl[1].split('/').filter { it.isNotEmpty() }
            val item = if (parts.size >= 2) items[parts[1]] else null
            if (item == null) { out.write("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".toByteArray()); return@use }
            val range = hdrs["range"]
            if (item.file != null) { serveFile(out, item.file, range, method == "HEAD"); return@use }
            val u = URL(item.url).openConnection() as HttpURLConnection
            u.connectTimeout = 15000; u.readTimeout = 30000; u.instanceFollowRedirects = true
            if (method == "HEAD") u.requestMethod = "HEAD"
            if (item.ua.isNotEmpty()) u.setRequestProperty("User-Agent", item.ua)
            if (item.referer.isNotEmpty()) { u.setRequestProperty("Referer", item.referer); runCatching { val r = URL(item.referer); u.setRequestProperty("Origin", "${r.protocol}://${r.authority}") } }
            if (item.cookie.isNotEmpty()) u.setRequestProperty("Cookie", item.cookie)
            if (range != null) u.setRequestProperty("Range", range)
            val code = u.responseCode
            val ct = u.contentType ?: ""
            val final = u.url.toString()
            val isList = ct.contains("mpegurl", true) || final.substringBefore('?').endsWith(".m3u8", true)
            if (isList && code in 200..299) {
                val text = (u.inputStream).bufferedReader().readText()
                val body = rewrite(text, final, item, hdrs["host"] ?: "").toByteArray()
                out.write("HTTP/1.1 200 OK\r\nContent-Type: application/vnd.apple.mpegurl\r\nContent-Length: ${body.size}\r\nCache-Control: no-cache\r\n${CORS}Connection: close\r\n\r\n".toByteArray())
                if (method != "HEAD") out.write(body)
                return@use
            }
            val sb = StringBuilder("HTTP/1.1 $code ${u.responseMessage ?: ""}\r\n")
            if (ct.isNotEmpty()) sb.append("Content-Type: ").append(ct).append("\r\n")
            u.getHeaderField("Content-Length")?.let { sb.append("Content-Length: ").append(it).append("\r\n") }
            u.getHeaderField("Content-Range")?.let { sb.append("Content-Range: ").append(it).append("\r\n") }
            sb.append("Accept-Ranges: bytes\r\n").append(CORS).append("Connection: close\r\n\r\n")
            out.write(sb.toString().toByteArray())
            if (method != "HEAD") (if (code >= 400) u.errorStream else u.inputStream)?.use { it.copyTo(out, 1 shl 16) }
            out.flush()
        }
    }

    private fun rewrite(text: String, base: String, it: Item, host: String): String {
        val b = URL(base)
        fun prox(s: String): String {
            val abs = URL(b, s).toString()
            val ext = Regex("\\.[a-z0-9]{2,5}$").find(URL(abs).path.lowercase())?.value ?: ""
            return "http://$host/m/${add(it.copy(url = abs))}/s$ext"
        }
        return text.split('\n').joinToString("\n") { raw ->
            val l = raw.trimEnd('\r')
            when {
                l.isEmpty() -> l
                l.startsWith("#") -> Regex("URI=\"([^\"]+)\"").replace(l) { m -> "URI=\"" + prox(m.groupValues[1]) + "\"" }
                else -> prox(l)
            }
        }
    }

    private fun serveFile(out: OutputStream, path: String, range: String?, head: Boolean) {
        val f = File(path); val len = f.length(); var from = 0L; var to = len - 1
        val m = range?.let { Regex("bytes=(\\d*)-(\\d*)").find(it) }
        if (m != null) {
            val a = m.groupValues[1]; val z = m.groupValues[2]
            if (a.isNotEmpty()) from = a.toLong()
            if (z.isNotEmpty()) to = minOf(len - 1, z.toLong())
            if (a.isEmpty() && z.isNotEmpty()) { from = len - z.toLong(); to = len - 1 }
        }
        val type = when (f.extension.lowercase()) {
            "mp4", "m4v" -> "video/mp4"; "webm" -> "video/webm"; "mkv" -> "video/x-matroska"; "mp3" -> "audio/mpeg"; "m4a", "aac" -> "audio/mp4"
            "jpg", "jpeg" -> "image/jpeg"; "png" -> "image/png"; else -> "application/octet-stream"
        }
        val st = if (m != null) "206 Partial Content" else "200 OK"
        val cr = if (m != null) "Content-Range: bytes $from-$to/$len\r\n" else ""
        out.write("HTTP/1.1 $st\r\nContent-Type: $type\r\nContent-Length: ${to - from + 1}\r\n${cr}Accept-Ranges: bytes\r\n${CORS}Connection: close\r\n\r\n".toByteArray())
        if (head) return
        java.io.RandomAccessFile(f, "r").use { r ->
            r.seek(from); val buf = ByteArray(1 shl 16); var left = to - from + 1
            while (left > 0) { val n = r.read(buf, 0, minOf(buf.size.toLong(), left).toInt()); if (n <= 0) break; out.write(buf, 0, n); left -= n }
        }
    }

    private fun readHead(ins: InputStream): String? {
        val b = ByteArrayOutputStream()
        while (b.size() < 16384) {
            val x = ins.read(); if (x < 0) return null
            b.write(x)
            val a = b.toByteArray(); val n = a.size
            if (n >= 4 && a[n - 4] == '\r'.code.toByte() && a[n - 3] == '\n'.code.toByte() && a[n - 2] == '\r'.code.toByte() && a[n - 1] == '\n'.code.toByte()) return String(a)
        }
        return null
    }
}

/** Straumēšanas pults paziņojumā un bloķētā ekrānā; telefona skaļuma pogas maina TV skaļumu */
class CastService : Service() {
    companion object {
        private const val CH = "cast"; private const val ID = 4311
        @Volatile var session: CastSession? = null
        private var ms: MediaSession? = null

        fun start(ctx: Context, s: CastSession) {
            session = s
            runCatching { ctx.startForegroundService(Intent(ctx, CastService::class.java)) }
        }
        fun stopAll(ctx: Context) {
            session?.stop(); session = null
            CastRelay.stop()
            ctx.stopService(Intent(ctx, CastService::class.java))
        }
    }

    private val main = Handler(Looper.getMainLooper())
    private var vol: VolumeProvider? = null

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val s = session ?: run { stopSelf(); return START_NOT_STICKY }
        when (intent?.action) {
            "play" -> s.play(); "pause" -> s.pause()
            "back" -> s.seek(s.now - 10); "fwd" -> s.seek(s.now + 10)
            "stop" -> { stopAll(this); return START_NOT_STICKY }
        }
        if (ms == null) setup(s)
        val n = build(s)
        if (android.os.Build.VERSION.SDK_INT >= 29) startForeground(ID, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK) else startForeground(ID, n)
        return START_NOT_STICKY
    }

    private fun setup(s: CastSession) {
        val m = MediaSession(this, "BrauzerCast")
        m.setCallback(object : MediaSession.Callback() {
            override fun onPlay() { s.play() }
            override fun onPause() { s.pause() }
            override fun onSeekTo(pos: Long) { s.seek(pos / 1000.0) }
            override fun onRewind() { s.seek(s.now - 10) }
            override fun onFastForward() { s.seek(s.now + 10) }
            override fun onStop() { stopAll(this@CastService) }
        })
        // skaļuma pogas (arī bloķētā ekrānā) regulē TV skaļumu
        vol = object : VolumeProvider(VOLUME_CONTROL_ABSOLUTE, 20, (s.volume * 20).toInt()) {
            override fun onSetVolumeTo(v: Int) { s.changeVolume(v / 20.0); currentVolume = v }
            override fun onAdjustVolume(d: Int) { val v = (currentVolume + d).coerceIn(0, 20); s.changeVolume(v / 20.0); currentVolume = v }
        }
        m.setPlaybackToRemote(vol!!)
        m.isActive = true
        ms = m
        s.onChange = { main.post { refresh() } }
        s.onEnd = { main.post { stopAll(this) } }
        refresh()
    }

    private fun refresh() {
        val s = session ?: return
        val m = ms ?: return
        m.setMetadata(MediaMetadata.Builder().putString(MediaMetadata.METADATA_KEY_TITLE, s.title)
            .putString(MediaMetadata.METADATA_KEY_ARTIST, s.dev.name)
            .putLong(MediaMetadata.METADATA_KEY_DURATION, (s.duration * 1000).toLong()).build())
        val playing = s.state == "PLAYING"
        m.setPlaybackState(PlaybackState.Builder()
            .setActions(PlaybackState.ACTION_PLAY or PlaybackState.ACTION_PAUSE or PlaybackState.ACTION_PLAY_PAUSE or PlaybackState.ACTION_SEEK_TO
                or PlaybackState.ACTION_REWIND or PlaybackState.ACTION_FAST_FORWARD or PlaybackState.ACTION_STOP)
            .setState(when (s.state) { "PLAYING" -> PlaybackState.STATE_PLAYING; "BUFFERING" -> PlaybackState.STATE_BUFFERING; "PAUSED" -> PlaybackState.STATE_PAUSED; else -> PlaybackState.STATE_STOPPED },
                (s.now * 1000).toLong(), if (playing) 1f else 0f).build())
        vol?.currentVolume = (s.volume * 20).toInt()
        runCatching { getSystemService(NotificationManager::class.java).notify(ID, build(s)) }
    }

    private fun build(s: CastSession): Notification {
        val nm = getSystemService(NotificationManager::class.java)
        if (nm.getNotificationChannel(CH) == null) nm.createNotificationChannel(NotificationChannel(CH, tr("Straumēt uz TV"), NotificationManager.IMPORTANCE_LOW))
        fun act(a: String, rc: Int) = PendingIntent.getService(this, rc, Intent(this, CastService::class.java).setAction(a), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        fun a(icon: Int, title: String, action: String, rc: Int) = Notification.Action.Builder(Icon.createWithResource(this, icon), title, act(action, rc)).build()
        val open = PendingIntent.getActivity(this, 0, Intent(this, BrowserActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP), PendingIntent.FLAG_IMMUTABLE)
        val playing = s.state == "PLAYING"
        return Notification.Builder(this, CH)
            .setSmallIcon(R.drawable.ic_cast)
            .setContentTitle(s.title)
            .setContentText(tr("Straumē uz {0}", s.dev.name))
            .setContentIntent(open)
            .setOngoing(true)
            .setVisibility(Notification.VISIBILITY_PUBLIC)
            .addAction(a(R.drawable.ic_replay10, tr("10 s atpakaļ"), "back", 1))
            .addAction(if (playing) a(R.drawable.ic_pause, tr("Pauze"), "pause", 2) else a(R.drawable.ic_play, tr("Turpināt"), "play", 2))
            .addAction(a(R.drawable.ic_forward10, tr("10 s uz priekšu"), "fwd", 3))
            .addAction(a(R.drawable.ic_close, tr("Apturēt"), "stop", 4))
            .setStyle(Notification.MediaStyle().setMediaSession(ms?.sessionToken).setShowActionsInCompactView(0, 1, 2))
            .build()
    }

    override fun onDestroy() {
        ms?.isActive = false; ms?.release(); ms = null
        super.onDestroy()
    }
}
