package dev.jk.brauzer

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.media.MediaCodec
import android.media.MediaExtractor
import android.media.MediaFormat
import android.media.MediaMuxer
import android.net.Uri
import android.os.IBinder
import android.provider.MediaStore
import java.io.File
import java.io.FileOutputStream
import java.net.HttpURLConnection
import java.net.URL
import java.nio.ByteBuffer
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.LinkedBlockingQueue
import javax.crypto.Cipher
import javax.crypto.spec.IvParameterSpec
import javax.crypto.spec.SecretKeySpec

/** HLS (.m3u8) atskaņošanas sarakstu lasīšana. */
object Hls {
    data class Variant(val url: String, val bandwidth: Long, val height: Int, val audioUrl: String?) {
        val label: String get() = buildString {
            append(if (height > 0) "${height}p" else tr("Kvalitāte"))
            if (bandwidth > 0) append(" · ").append(String.format("%.1f Mbit/s", bandwidth / 1_000_000.0))
        }
    }
    class Segment(val url: String, val range: LongArray?, val key: ByteArray?, val iv: ByteArray?)
    class Media(val segments: List<Segment>, val init: Segment?, val duration: Double, val live: Boolean, val sampleAes: Boolean)

    private val attrRe = Regex("([A-Z0-9-]+)=(\"[^\"]*\"|[^,]*)")
    private fun attrs(s: String) = attrRe.findAll(s.substringAfter(':')).associate { it.groupValues[1] to it.groupValues[2].trim('"') }
    private fun abs(base: String, u: String) = URL(URL(base), u).toString()

    fun fetch(url: String, headers: Map<String, String>, range: LongArray? = null): ByteArray {
        var u = url
        repeat(5) {
            val c = URL(u).openConnection() as HttpURLConnection
            c.connectTimeout = 15000; c.readTimeout = 30000; c.instanceFollowRedirects = false
            headers.forEach { (k, v) -> c.setRequestProperty(k, v) }
            if (range != null) c.setRequestProperty("Range", "bytes=${range[1]}-${range[1] + range[0] - 1}")
            try {
                when (val code = c.responseCode) {
                    in 300..399 -> { u = abs(u, c.getHeaderField("Location") ?: error(tr("Pāradresācija bez adreses"))); return@repeat }
                    in 200..299 -> return c.inputStream.use { it.readBytes() }
                    else -> error("HTTP $code")
                }
            } finally { c.disconnect() }
        }
        error(tr("Pārāk daudz pāradresāciju"))
    }

    fun isMaster(text: String) = text.contains("#EXT-X-STREAM-INF")

    /** Galvenā saraksta varianti, sakārtoti no labākās kvalitātes. */
    fun variants(base: String, text: String): List<Variant> {
        val audio = HashMap<String, String>()
        val lines = text.lines().map { it.trim() }
        lines.filter { it.startsWith("#EXT-X-MEDIA:") }.forEach { l ->
            val a = attrs(l)
            if (a["TYPE"] == "AUDIO" && a["URI"] != null) {
                val g = a["GROUP-ID"] ?: return@forEach
                if (g !in audio || a["DEFAULT"] == "YES") audio[g] = abs(base, a["URI"]!!)
            }
        }
        val out = ArrayList<Variant>()
        lines.forEachIndexed { i, l ->
            if (!l.startsWith("#EXT-X-STREAM-INF")) return@forEachIndexed
            val a = attrs(l)
            val uri = lines.drop(i + 1).firstOrNull { it.isNotEmpty() && !it.startsWith("#") } ?: return@forEachIndexed
            val h = a["RESOLUTION"]?.substringAfter('x')?.toIntOrNull() ?: 0
            out += Variant(abs(base, uri), a["BANDWIDTH"]?.toLongOrNull() ?: 0, h, a["AUDIO"]?.let { audio[it] })
        }
        return out.distinctBy { it.url }.sortedWith(compareByDescending<Variant> { it.height }.thenByDescending { it.bandwidth })
    }

    fun media(base: String, text: String, headers: Map<String, String>): Media {
        val segs = ArrayList<Segment>()
        var key: ByteArray? = null; var iv: ByteArray? = null
        var seq = 0L; var dur = 0.0; var init: Segment? = null; var sampleAes = false
        var range: LongArray? = null; var nextOff = 0L
        val keys = HashMap<String, ByteArray>()
        for (raw in text.lines()) {
            val l = raw.trim()
            when {
                l.isEmpty() -> {}
                l.startsWith("#EXT-X-MEDIA-SEQUENCE:") -> seq = l.substringAfter(':').toLongOrNull() ?: 0
                l.startsWith("#EXT-X-KEY:") -> {
                    val a = attrs(l)
                    when (a["METHOD"]) {
                        "NONE" -> { key = null; iv = null }
                        "AES-128" -> {
                            val ku = abs(base, a["URI"] ?: error(tr("Atslēgai nav adreses")))
                            key = keys.getOrPut(ku) { fetch(ku, headers) }
                            iv = a["IV"]?.removePrefix("0x")?.removePrefix("0X")?.padStart(32, '0')?.chunked(2)?.map { it.toInt(16).toByte() }?.toByteArray()
                        }
                        else -> sampleAes = true
                    }
                }
                l.startsWith("#EXT-X-MAP:") -> {
                    val a = attrs(l)
                    val r = a["BYTERANGE"]?.let { br -> br.split('@').let { longArrayOf(it[0].toLong(), it.getOrNull(1)?.toLong() ?: 0) } }
                    init = Segment(abs(base, a["URI"] ?: continue), r, null, null)
                }
                l.startsWith("#EXTINF:") -> dur += l.substringAfter(':').substringBefore(',').toDoubleOrNull() ?: 0.0
                l.startsWith("#EXT-X-BYTERANGE:") -> {
                    val p = l.substringAfter(':').split('@')
                    val len = p[0].toLong(); val off = p.getOrNull(1)?.toLong() ?: nextOff
                    range = longArrayOf(len, off); nextOff = off + len
                }
                l.startsWith("#") -> {}
                else -> {
                    val segIv = iv ?: key?.let { ByteArray(16).also { b -> var s = seq; for (i in 15 downTo 8) { b[i] = (s and 0xff).toByte(); s = s shr 8 } } }
                    segs += Segment(abs(base, l), range, key, segIv)
                    range = null; seq++
                }
            }
        }
        return Media(segs, init, dur, !text.contains("#EXT-X-ENDLIST"), sampleAes)
    }

    fun decrypt(data: ByteArray, s: Segment): ByteArray {
        val k = s.key ?: return data
        val c = Cipher.getInstance("AES/CBC/PKCS5Padding")
        c.init(Cipher.DECRYPT_MODE, SecretKeySpec(k, "AES"), IvParameterSpec(s.iv))
        return c.doFinal(data)
    }

    fun formatDuration(sec: Double): String {
        val s = sec.toLong(); return if (s >= 3600) "%d:%02d:%02d".format(s / 3600, s / 60 % 60, s % 60) else "%d:%02d".format(s / 60, s % 60)
    }
}

/**
 * Lejupielādē HLS straumi fonā (priekšplāna serviss ar paziņojumu):
 * segmenti -> pagaidu fails -> pārpakošana MP4 (MediaExtractor + MediaMuxer) -> Downloads.
 * Ja pārpakot neizdodas, saglabā oriģinālo .ts.
 */
class HlsService : Service() {
    class Job(val id: Long, val name: String, val video: String, val audio: String?, val headers: Map<String, String>, val modeKey: String?)

    companion object {
        private const val CH = "downloads"
        private val queue = LinkedBlockingQueue<Job>()
        /** Darba statuss lejupielāžu sarakstam (id -> teksts) */
        val status = ConcurrentHashMap<Long, String>()
        @Volatile private var cancelId = 0L
        /** Pašreizējās straumes progress svītriņai zem izvēlnes pogas: -1 – nekas nenotiek, 0 – sākas */
        @Volatile var liveDone = 0
        @Volatile var liveTotal = -1

        fun start(ctx: Context, job: Job) {
            status[job.id] = "Gaida…"
            if (liveTotal < 0) { liveDone = 0; liveTotal = 0 }
            queue += job
            ctx.startForegroundService(Intent(ctx, HlsService::class.java))
        }
        fun cancel(id: Long) { cancelId = id; queue.removeIf { it.id == id }; status[id] = tr("Atcelts") }
    }

    private var worker: Thread? = null
    private lateinit var nm: NotificationManager

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        nm = getSystemService(NotificationManager::class.java)
        nm.createNotificationChannel(NotificationChannel(CH, tr("Lejupielādes"), NotificationManager.IMPORTANCE_LOW))
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        startForeground(1, notif("Gatavojas…", 0, 0), ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC)
        if (worker?.isAlive != true) worker = Thread { loop() }.apply { start() }
        return START_NOT_STICKY
    }

    private fun notif(text: String, done: Int, total: Int, finished: Boolean = false): Notification {
        val open = PendingIntent.getActivity(this, 0, Intent(this, BrowserActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        return Notification.Builder(this, CH)
            .setSmallIcon(R.drawable.ic_download)
            .setContentTitle(if (finished) tr("Lejupielāde pabeigta") else tr("Lejupielādē straumi"))
            .setContentText(text)
            .setContentIntent(open)
            .setOngoing(!finished)
            .setOnlyAlertOnce(true)
            .apply { if (!finished) setProgress(total, done, total == 0) }
            .build()
    }

    private fun loop() {
        while (true) {
            val job = queue.poll() ?: break
            runCatching { run(job) }.onFailure { e ->
                if (status[job.id] != tr("Atcelts")) status[job.id] = tr("Neizdevās: {0}", e.message ?: e.javaClass.simpleName).take(80)
            }
        }
        liveTotal = -1
        stopForeground(STOP_FOREGROUND_DETACH)
        stopSelf()
    }

    private fun run(job: Job) {
        val tmp = File(cacheDir, "hls").apply { mkdirs() }
        val vFile = File(tmp, "${job.id}_v"); val aFile = File(tmp, "${job.id}_a")
        try {
            val vMedia = load(job.video, job.headers)
            val aMedia = job.audio?.let { load(it, job.headers) }
            val total = vMedia.segments.size + (aMedia?.segments?.size ?: 0)
            var done = 0
            liveDone = 0; liveTotal = total
            fun progress() {
                liveDone = done
                val pct = if (total > 0) done * 100 / total else 0
                status[job.id] = tr("Lejupielādē {0}%", pct)
                nm.notify(1, notif("${job.name} · $pct%", done, total))
            }
            for ((m, f) in listOfNotNull(vMedia to vFile, aMedia?.let { it to aFile })) {
                FileOutputStream(f).use { out ->
                    m.init?.let { out.write(Hls.fetch(it.url, job.headers, it.range)) }
                    for (s in m.segments) {
                        if (cancelId == job.id) error(tr("Atcelts"))
                        var data: ByteArray? = null
                        for (attempt in 0..2) {
                            data = runCatching { Hls.fetch(s.url, job.headers, s.range) }.getOrNull()
                            if (data != null) break
                            Thread.sleep(1000L * (attempt + 1))
                        }
                        out.write(Hls.decrypt(data ?: error(tr("Segments nav pieejams")), s))
                        done++; if (done % 3 == 0 || done == total) progress()
                    }
                }
            }
            status[job.id] = tr("Saglabā…")
            nm.notify(1, notif(tr("{0} · pārveido uz MP4", job.name), 0, 0))
            val inputs = listOfNotNull(vFile, aFile.takeIf { aMedia != null })
            val uri = remuxToDownloads(job.name, inputs) ?: copyRaw(job.name, vFile, vMedia.init != null)
            job.modeKey?.let { key -> Mode.entries.firstOrNull { it.key == key } }?.let { m ->
                val st = Store(applicationContext, m); try { st.addDownload(job.id, displayName ?: job.name, uri.toString()) } finally { st.close() }
            }
            status[job.id] = tr("Pabeigts")
            nm.notify(job.id.toInt(), notif(displayName ?: job.name, 0, 0, finished = true))
        } finally {
            vFile.delete(); aFile.delete()
        }
    }

    private var displayName: String? = null

    private fun load(url: String, headers: Map<String, String>): Hls.Media {
        val text = String(Hls.fetch(url, headers))
        val m = Hls.media(url, text, headers)
        if (m.sampleAes) error(tr("Straume aizsargāta (DRM)"))
        if (m.live) error(tr("Tiešraidi nevar lejupielādēt"))
        if (m.segments.isEmpty()) error(tr("Tukšs saraksts"))
        return m
    }

    private fun newDownload(name: String, mime: String): Uri {
        displayName = name
        val cv = ContentValues().apply {
            put(MediaStore.Downloads.DISPLAY_NAME, name)
            put(MediaStore.Downloads.MIME_TYPE, mime)
            put(MediaStore.Downloads.IS_PENDING, 1)
        }
        return contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, cv) ?: error(tr("Nevar izveidot failu"))
    }

    private fun publish(uri: Uri) = contentResolver.update(uri, ContentValues().apply { put(MediaStore.Downloads.IS_PENDING, 0) }, null, null)

    /** Pārpako (bez pārkodēšanas) visus video/audio celiņus vienā MP4 (vai M4A, ja video nav). */
    private fun remuxToDownloads(base: String, inputs: List<File>): Uri? {
        class Src(val ex: MediaExtractor, val track: Int, var last: Long = -1, var off: Long = 0)
        val srcs = ArrayList<Src>()
        var hasVideo = false; var hasAudio = false
        val formats = ArrayList<MediaFormat>()
        try {
            for (f in inputs) {
                val probe = MediaExtractor().apply { setDataSource(f.path) }
                for (i in 0 until probe.trackCount) {
                    val fmt = probe.getTrackFormat(i)
                    val mime = fmt.getString(MediaFormat.KEY_MIME) ?: continue
                    val video = mime.startsWith("video/"); val audio = mime.startsWith("audio/")
                    if ((video && hasVideo) || (audio && hasAudio) || (!video && !audio)) continue
                    if (video) hasVideo = true else hasAudio = true
                    srcs += Src(MediaExtractor().apply { setDataSource(f.path); selectTrack(i) }, -1)
                    formats += fmt
                }
                probe.release()
            }
            if (srcs.isEmpty()) return null
        } catch (e: Exception) { srcs.forEach { it.ex.release() }; return null }

        val name = base + if (hasVideo) ".mp4" else ".m4a"
        val uri = newDownload(name, if (hasVideo) "video/mp4" else "audio/mp4")
        var ok = false
        try {
            contentResolver.openFileDescriptor(uri, "rw")!!.use { pfd ->
                val mux = MediaMuxer(pfd.fileDescriptor, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4)
                val tracks = formats.map { mux.addTrack(it) }
                val ready = srcs.mapIndexed { i, s -> Src(s.ex, tracks[i]) }
                mux.start()
                val buf = ByteBuffer.allocate(8 * 1024 * 1024)
                val info = MediaCodec.BufferInfo()
                val start = ready.minOf { it.ex.sampleTime.let { t -> if (t < 0) Long.MAX_VALUE else t } }.let { if (it == Long.MAX_VALUE) 0 else it }
                while (true) {
                    val s = ready.filter { it.ex.sampleTime >= 0 }.minByOrNull { it.ex.sampleTime } ?: break
                    val size = s.ex.readSampleData(buf, 0)
                    if (size < 0) { s.ex.advance(); continue }
                    var pts = s.ex.sampleTime - start + s.off
                    // pārrāvumi (piem. reklāmu ielaidumi) – laika zīmogi nedrīkst iet atpakaļ
                    if (pts <= s.last) { s.off += s.last + 1000 - pts; pts = s.last + 1000 }
                    s.last = pts
                    val flags = if (s.ex.sampleFlags and MediaExtractor.SAMPLE_FLAG_SYNC != 0) MediaCodec.BUFFER_FLAG_KEY_FRAME else 0
                    info.set(0, size, pts.coerceAtLeast(0), flags)
                    mux.writeSampleData(s.track, buf, info)
                    s.ex.advance()
                }
                mux.stop(); mux.release()
            }
            publish(uri); ok = true
            return uri
        } catch (e: Exception) {
            return null
        } finally {
            srcs.forEach { it.ex.release() }
            if (!ok) runCatching { contentResolver.delete(uri, null, null) }
        }
    }

    private fun copyRaw(base: String, f: File, fmp4: Boolean): Uri {
        val uri = newDownload(base + if (fmp4) ".mp4" else ".ts", if (fmp4) "video/mp4" else "video/mp2t")
        contentResolver.openOutputStream(uri)!!.use { out -> f.inputStream().use { it.copyTo(out) } }
        publish(uri)
        return uri
    }
}
