package dev.jk.brauzer

import android.app.AlertDialog
import android.content.Intent
import android.content.res.ColorStateList
import android.net.Uri
import android.view.Gravity
import android.view.View
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.PopupWindow
import android.widget.ScrollView
import androidx.webkit.WebViewCompat
import org.json.JSONObject
import java.util.concurrent.Executors

/** Lapā atrasts lejupielādējams fails vai straume. */
class MediaItem(val url: String, val kind: String, var label: String, val pageUrl: String) {
    var info: String? = null
    var variants: List<Hls.Variant>? = null
    val hls get() = kind == "hls"
}

private val mediaPool = Executors.newFixedThreadPool(2)
private val SEG_NAME = Regex("^(seg|segment|chunk|frag|fragment|init|part|range)[\\W_\\d]|^\\d+\\.(mp4|m4a|m4v|webm|aac)$")
private val MEDIA_EXT = Regex("\\.(m3u8|mp4|m4a|m4v|mp3|webm|ogg|oga|opus|flac|wav|aac|mov)$")

/** Paplašinājums ar "media" atļauju ir ieslēgts (atjauno, mainot paplašinājumus). */
@Volatile var mediaSniff = false
private val cookieToasted = HashSet<String>()

/** Tīkla pieprasījumu pārbaude (fona pavediens): audio/video faili un HLS saraksti. */
fun BrowserActivity.sniffMedia(t: Tab, req: WebResourceRequest) {
    if (!mediaSniff || req.isForMainFrame) return
    val u = req.url
    val path = u.path?.lowercase() ?: return
    val m = MEDIA_EXT.find(path) ?: return
    // straumju gabali (DASH/HLS segmenti), nevis veseli faili
    if (SEG_NAME.containsMatchIn(path.substringAfterLast('/')) || Regex("(^|&)(range|bytestart|byterange)=").containsMatchIn(u.query ?: "")) return
    val ext = m.groupValues[1]
    val kind = if (ext == "m3u8") "hls" else if (ext in setOf("mp3", "m4a", "oga", "opus", "flac", "wav", "aac")) "audio" else "video"
    val url = u.toString()
    runOnUiThread { addMedia(t, url, kind, "", fromNet = true) }
}

/** Ziņa no paplašinājuma skripta (BzExt). */
fun BrowserActivity.onExtMessage(t: Tab, data: String) {
    val o = runCatching { JSONObject(data) }.getOrNull() ?: return
    val ext = o.optString("ext")
    when (o.optString("t")) {
        "cookie" -> {
            val h = t.pageHost ?: return
            t.consent = if (o.optJSONObject("d")?.optBoolean("accepted") == true) "accepted" else "rejected"
            if (t === cur) updateSiteBadge(t)
            if (t.consent == "rejected" && cookieToasted.add(h)) toast(tr("Sīkdatnes noraidītas")) // apstiprināšanu rāda tikai ikona adreses joslā
        }
        "store" -> o.optJSONObject("d")?.let { d ->
            if (d.toString().length < 4000 && Extensions.saveState(this, ext, d)) tabs.values.flatten().forEach { x -> x.web?.let { installExtScripts(it, x) } }
        }
        "adtap" -> adTap(t, o)
        "media" -> {
            if (!Extensions.canUse(this, ext, "media")) return
            val d = o.optJSONObject("d") ?: return
            val url = d.optString("url")
            if (!url.startsWith("http")) return
            val kind = when {
                url.substringBefore('?').lowercase().endsWith(".m3u8") -> "hls"
                d.optString("kind") == "audio" -> "audio"
                d.optString("kind") == "link" -> if (Regex("\\.(mp3|m4a|oga|opus|flac|wav|aac)").containsMatchIn(url.lowercase())) "audio" else "video"
                else -> "video"
            }
            addMedia(t, url, kind, d.optString("label"), fromNet = false)
        }
    }
}

private var lastAdTap = 0L

/** Īsts pieskāriens YouTube reklāmas pogai "Izlaist" (skripta click() YouTube neņem vērā). */
fun BrowserActivity.adTap(t: Tab, o: JSONObject) {
    val w = t.web ?: return
    val host = Uri.parse(w.url ?: return).host ?: return
    if (!prefs.adBlock || !Regex("(^|\\.)youtube\\.com$").containsMatchIn(host)) return
    val now = android.os.SystemClock.uptimeMillis()
    if (now - lastAdTap < 1000) return
    lastAdTap = now
    @Suppress("DEPRECATION") val sc = w.scale
    val x = o.optDouble("x", -1.0).toFloat() * sc
    val y = o.optDouble("y", -1.0).toFloat() * sc
    if (x < 0 || y < 0 || x > w.width || y > w.height) return
    val down = android.view.MotionEvent.obtain(now, now, android.view.MotionEvent.ACTION_DOWN, x, y, 0)
    val up = android.view.MotionEvent.obtain(now, now + 60, android.view.MotionEvent.ACTION_UP, x, y, 0)
    w.dispatchTouchEvent(down); w.dispatchTouchEvent(up)
    down.recycle(); up.recycle()
}

fun BrowserActivity.addMedia(t: Tab, url: String, kind: String, label: String, fromNet: Boolean) {
    if (url in t.media || url in t.mediaChildren) {
        if (label.isNotBlank()) t.media[url]?.let { if (it.label.isBlank()) it.label = label }
        return
    }
    // Daudz failu no vienas mapes = straumes segmenti, nevis atsevišķi faili
    if (fromNet && kind != "hls") {
        val dir = url.substringBefore('?').substringBeforeLast('/')
        val n = (t.mediaDirs[dir] ?: 0) + 1
        t.mediaDirs[dir] = n
        if (n > 2) { t.media.keys.removeAll { it.substringBefore('?').substringBeforeLast('/') == dir }; updateMediaButton(); return }
    }
    val item = MediaItem(url, kind, label, t.url)
    t.media[url] = item
    updateMediaButton()
    if (kind == "hls") {
        val headers = mediaHeaders(t, url)
        mediaPool.execute {
            runCatching {
                val text = String(Hls.fetch(url, headers))
                if (Hls.isMaster(text)) {
                    val v = Hls.variants(url, text)
                    runOnUiThread {
                        item.variants = v
                        item.info = tr("{0} kvalitātes", v.size) + (v.firstOrNull()?.height?.takeIf { it > 0 }?.let { tr(", līdz {0}p", it) } ?: "")
                        v.forEach { x -> t.mediaChildren += x.url; x.audioUrl?.let { t.mediaChildren += it }; t.media.remove(x.url); x.audioUrl?.let { t.media.remove(it) } }
                        updateMediaButton()
                    }
                } else {
                    val m = Hls.media(url, text, headers)
                    runOnUiThread {
                        item.info = when { m.sampleAes -> tr("aizsargāts (DRM)"); m.live -> tr("tiešraide"); else -> Hls.formatDuration(m.duration) }
                        updateMediaButton()
                    }
                }
            }
        }
    }
}

fun BrowserActivity.mediaHeaders(t: Tab, url: String): Map<String, String> {
    val h = HashMap<String, String>()
    h["User-Agent"] = t.web?.settings?.userAgentString ?: uaMobile
    if (!isInternal(t.url)) h["Referer"] = t.url
    runCatching { t.cookies?.getCookie(url) }.getOrNull()?.let { h["Cookie"] = it }
    return h
}

fun BrowserActivity.visibleMedia(t: Tab?) = t?.media?.values?.filter { it.url !in t.mediaChildren && it.info != tr("aizsargāts (DRM)") } ?: emptyList()

/** Ārējs serviss video lejupielādei no vietnēm, kur tieša lejupielāde nav iespējama (YouTube u.c.). Tas pats, kas Windows VideoGrab.cs. */
object VideoGrab {
    class Svc(val id: String, val name: String, val template: String)
    /** {url} – lapas adrese (kodēta), {id} – YouTube video ID */
    val SERVICES = listOf(
        Svc("cobalt", "cobalt.tools", "https://cobalt.tools/#{url}"),
        Svc("ssyoutube", "ssyoutube.com", "https://ssyoutube.com/watch?v={id}"),
        Svc("y2mate", "y2mate", "https://www.y2mate.com/youtube/{id}"),
    )
    private val YT_ID = Regex("(?:youtube(?:-nocookie)?\\.com/(?:watch\\?(?:.*&)?v=|shorts/|embed/|live/)|youtu\\.be/)([\\w-]{11})", RegexOption.IGNORE_CASE)
    private val HOSTS = Regex("^https?://([\\w-]+\\.)*(youtube\\.com|youtu\\.be|tiktok\\.com|instagram\\.com|x\\.com|twitter\\.com|vimeo\\.com|reddit\\.com|soundcloud\\.com|twitch\\.tv|facebook\\.com|bilibili\\.com|pinterest\\.\\w+|dailymotion\\.com|tumblr\\.com|vk\\.com|ok\\.ru|rutube\\.ru|streamable\\.com|bsky\\.app|loom\\.com)/.+", RegexOption.IGNORE_CASE)
    fun youTubeId(url: String) = YT_ID.find(url)?.groupValues?.get(1)
    fun supported(url: String?): Boolean {
        if (url == null || !HOSTS.matches(url)) return false
        if (Regex("youtube\\.com|youtu\\.be", RegexOption.IGNORE_CASE).containsMatchIn(url)) return youTubeId(url) != null
        return true
    }
    fun current(p: Prefs) = SERVICES.firstOrNull { it.id == p.videoService }
        ?: if ('{' in p.videoService) Svc("custom", Uri.parse(p.videoService.replace("{url}", "x").replace("{id}", "x")).host?.removePrefix("www.") ?: "?", p.videoService) else SERVICES[0]
    fun serviceUrl(p: Prefs, page0: String): String {
        var t = current(p).template
        val id = youTubeId(page0)
        if ("{id}" in t && id == null) t = SERVICES[0].template
        val page = if (id != null) "https://www.youtube.com/watch?v=$id" else page0
        return t.replace("{url}", Uri.encode(page)).replace("{id}", id ?: "")
    }
}

fun BrowserActivity.videoSvcHere(t: Tab?) = t != null && !isInternal(t.url) && Extensions.hasPermission(this, "media") && VideoGrab.supported(t.url)

private fun BrowserActivity.openVideoService(t: Tab) {
    newTab(VideoGrab.serviceUrl(prefs, t.url), t.incognito, parent = t, sameGroup = true)
}

private fun BrowserActivity.pickVideoService(t: Tab) {
    val names = VideoGrab.SERVICES.map { it.name } + tr("Cits (adrese ar {url})")
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Video lejupielādes serviss"))
        .setItems(names.toTypedArray()) { _, i ->
            if (i < VideoGrab.SERVICES.size) { prefs.videoService = VideoGrab.SERVICES[i].id; openVideoService(t); return@setItems }
            val input = dialogInput(if ('{' in prefs.videoService) prefs.videoService else "https://")
            AlertDialog.Builder(this, dialogTheme())
                .setTitle(tr("Video lejupielādes serviss"))
                .setMessage(tr("Adrese, kur {url} – video lapas adrese, {id} – YouTube video ID"))
                .setView(input)
                .setPositiveButton("OK") { _, _ ->
                    val v = input.text.toString().trim()
                    if (v.startsWith("http") && ("{url}" in v || "{id}" in v)) { prefs.videoService = v; openVideoService(t) }
                }
                .setNegativeButton(tr("Atcelt"), null).show()
        }
        .setNegativeButton(tr("Atcelt"), null)
        .show()
}

fun BrowserActivity.updateMediaButton() {
    val n = visibleMedia(cur).size
    mediaBtn.visibility = if ((n > 0 || videoSvcHere(cur)) && panel == null && pickerTab == null) View.VISIBLE else View.GONE
    mediaCount.text = n.toString()
    mediaCount.visibility = if (n > 1) View.VISIBLE else View.GONE
}

/** Lejupielādes poga virs adreses joslas (labajā apakšējā stūrī). */
fun BrowserActivity.buildMediaButton(area: FrameLayout) {
    val btn = FrameLayout(this).apply { visibility = View.GONE }
    val icon = ImageView(this).apply {
        setImageResource(R.drawable.ic_download)
        setPadding(dp(13), dp(13), dp(13), dp(13))
        elevation = dp(6).toFloat()
        setOnClickListener { openMediaSheet() }
        contentDescription = tr("Lejupielādēt saturu")
    }
    btn.addView(icon, FrameLayout.LayoutParams(dp(50), dp(50)))
    val count = label("1", 0xFFFFFFFF.toInt(), 11f, bold = true).apply {
        gravity = Gravity.CENTER; elevation = dp(7).toFloat(); minWidth = dp(18)
        setPadding(dp(4), 0, dp(4), 0)
    }
    btn.addView(count, FrameLayout.LayoutParams(-2, dp(18), Gravity.TOP or Gravity.END))
    area.addView(btn, FrameLayout.LayoutParams(dp(54), dp(54), Gravity.BOTTOM or Gravity.END).apply { setMargins(0, 0, dp(14), dp(14)) })
    mediaBtn = btn; mediaIcon = icon; mediaCount = count
}

fun BrowserActivity.styleMediaButton() {
    mediaIcon.background = rounded(pal.accent, dp(25).toFloat())
    mediaIcon.imageTintList = ColorStateList.valueOf(0xFFFFFFFF.toInt())
    mediaCount.background = rounded(0xFFE53935.toInt(), dp(9).toFloat())
}

/** Apakšējā loga failu izvēle. */
fun BrowserActivity.openMediaSheet() {
    val t = cur ?: return
    val items = visibleMedia(t)
    val svc = videoSvcHere(t)
    if (items.isEmpty() && !svc) return
    popup?.dismiss()
    val p = pal
    val box = column().apply {
        background = rounded(p.bar, dp(18).toFloat(), 1, p.divider)
        setPadding(dp(8), dp(12), dp(8), dp(12))
    }
    box.addView(label(tr("Atrasts saturs"), p.text, 16f, bold = true).apply { setPadding(dp(12), 0, 0, dp(2)) })
    box.addView(label(Uri.parse(t.url).host?.removePrefix("www.") ?: "", p.dim, 12.5f).apply { setPadding(dp(12), 0, 0, dp(8)) })
    if (svc) {
        fun svcRow(title: String, sub: String, icon: Int, onClick: () -> Unit) = row().apply {
            setPadding(dp(12), dp(10), dp(12), dp(10))
            background = ripple(0, withAlpha(p.text, 0x22), dp(10).toFloat())
            isClickable = true
            setOnClickListener { popup?.dismiss(); onClick() }
            addView(ImageView(this@openMediaSheet).apply { setImageResource(icon); imageTintList = ColorStateList.valueOf(p.accent) },
                LinearLayout.LayoutParams(dp(22), dp(22)).apply { rightMargin = dp(14) })
            val col = column()
            col.addView(label(title, p.text, 14f, lines = 2))
            if (sub.isNotEmpty()) col.addView(label(sub, p.dim, 12f, lines = 2))
            addView(col, lp(0, -2, 1f))
        }
        val s = VideoGrab.current(prefs)
        box.addView(svcRow(tr("Lejupielādēt video ar {0}", s.name), tr("Atver video adresi lejupielādes servisā"), R.drawable.ic_download) { openVideoService(t) })
        box.addView(svcRow(tr("Cits serviss"), "", R.drawable.ic_settings) { pickVideoService(t) })
    }
    // straumēšana uz TV: labākā atrastā straume (HLS, tad video, tad audio)
    val castable = items.firstOrNull { it.kind == "hls" } ?: items.firstOrNull { it.kind == "video" } ?: items.firstOrNull { it.kind == "audio" }
    fun castRow(title: String, sub: String, onClick: () -> Unit) = row().apply {
        setPadding(dp(12), dp(10), dp(12), dp(10))
        background = ripple(0, withAlpha(p.text, 0x22), dp(10).toFloat())
        isClickable = true
        setOnClickListener { popup?.dismiss(); onClick() }
        addView(ImageView(this@openMediaSheet).apply { setImageResource(R.drawable.ic_cast); imageTintList = ColorStateList.valueOf(p.accent) },
            LinearLayout.LayoutParams(dp(22), dp(22)).apply { rightMargin = dp(14) })
        val col = column()
        col.addView(label(title, p.text, 14f, lines = 2))
        if (sub.isNotEmpty()) col.addView(label(sub, p.dim, 12f, lines = 2))
        addView(col, lp(0, -2, 1f))
    }
    CastService.session?.let { s -> box.addView(castRow(tr("Apturēt straumēšanu"), tr("Straumē uz {0}", s.dev.name)) { CastService.stopAll(this) }) }
    if (castable != null) box.addView(castRow(tr("Straumēt uz TV"), tr("Google TV / Chromecast tajā pašā tīklā")) {
        castMedia(t, castable.url, castable.kind, castable.label.ifBlank { t.title })
    })
    items.forEach { m ->
        val r = row().apply {
            setPadding(dp(12), dp(10), dp(12), dp(10))
            background = ripple(0, withAlpha(p.text, 0x22), dp(10).toFloat())
            isClickable = true
            setOnClickListener { popup?.dismiss(); downloadMedia(t, m) }
        }
        val badge = label(when (m.kind) { "hls" -> "HLS"; "audio" -> "AUDIO"; else -> "VIDEO" }, p.accent, 10.5f, bold = true).apply {
            background = rounded(withAlpha(p.accent, 0x26), dp(6).toFloat())
            setPadding(dp(6), dp(3), dp(6), dp(3))
        }
        r.addView(badge, LinearLayout.LayoutParams(-2, -2).apply { rightMargin = dp(12) })
        val col = column()
        val file = Uri.parse(m.url).lastPathSegment ?: m.url
        col.addView(label(m.label.ifBlank { t.title.ifBlank { file } }, p.text, 14f, lines = 2))
        col.addView(label(listOfNotNull(m.info, if (m.hls) tr("straume → MP4") else file).joinToString(" · "), p.dim, 12f))
        r.addView(col, lp(0, -2, 1f))
        r.addView(ImageView(this).apply { setImageResource(R.drawable.ic_download); imageTintList = ColorStateList.valueOf(p.dim) },
            LinearLayout.LayoutParams(dp(22), dp(22)).apply { leftMargin = dp(10) })
        box.addView(r)
    }
    if (!svc) box.addView(label(tr("Aizsargāts (DRM) saturs netiek atbalstīts."), p.dim, 11.5f, lines = 2).apply { setPadding(dp(12), dp(8), dp(12), 0) })

    val scroll = ScrollView(this).apply { isVerticalScrollBarEnabled = false; addView(box) }
    val w = resources.displayMetrics.widthPixels - dp(16)
    box.measure(View.MeasureSpec.makeMeasureSpec(w, View.MeasureSpec.EXACTLY), View.MeasureSpec.UNSPECIFIED)
    val maxH = (root.height * 0.6f).toInt()
    val pw = PopupWindow(scroll, w, box.measuredHeight.coerceAtMost(maxH), true).apply {
        elevation = dp(12).toFloat()
        setBackgroundDrawable(transparent())
        animationStyle = android.R.style.Animation_InputMethod
    }
    popup = pw
    val loc = IntArray(2); bar.getLocationInWindow(loc)
    pw.showAtLocation(root, Gravity.TOP or Gravity.START, dp(8), loc[1] - pw.height - dp(6))
}

fun BrowserActivity.downloadMedia(t: Tab, m: MediaItem) {
    val base = safeName(m.label.ifBlank { t.title }.ifBlank { Uri.parse(m.url).host ?: "video" })
    if (!m.hls) {
        startDownload(t, m.url, t.web?.settings?.userAgentString, null, null, referer = t.url)
        return
    }
    val v = m.variants
    when {
        v == null -> startHls(t, base, m.url, null)
        v.size == 1 -> startHls(t, base, v[0].url, v[0].audioUrl)
        else -> AlertDialog.Builder(this, dialogTheme())
            .setTitle(tr("Izvēlies kvalitāti"))
            .setItems(v.map { it.label }.toTypedArray()) { _, i -> startHls(t, base, v[i].url, v[i].audioUrl) }
            .setNegativeButton(tr("Atcelt"), null)
            .show()
    }
}

private fun safeName(s: String) = s.replace(Regex("[\\\\/:*?\"<>|\\n\\r\\t]+"), " ").trim().take(80).ifBlank { "video" }

private fun BrowserActivity.startHls(t: Tab, name: String, video: String, audio: String?) {
    if (android.os.Build.VERSION.SDK_INT >= 33 &&
        checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED)
        requestPermissions(arrayOf(android.Manifest.permission.POST_NOTIFICATIONS), 43)
    val id = -System.currentTimeMillis()
    val modeKey = if (t.incognito) null else t.base.key
    if (modeKey != null) store(t.base).addDownload(id, "$name.mp4", "")
    HlsService.start(applicationContext, HlsService.Job(id, name, video, audio, mediaHeaders(t, video), modeKey))
    watchDownloads()
    toast(tr("Lejupielādē straumi: {0}", name))
}

// ======================================================================
//  Paplašinājumu skriptu ievadīšana WebView
// ======================================================================

fun BrowserActivity.installExtScripts(w: WebView, t: Tab) {
    t.extScripts.forEach { runCatching { it.remove() } }
    t.extScripts.clear()
    if (!docStartSupported) return
    // «Neaizvērt logus» vietnes – sīkdatņu paplašinājums tajās nedarbojas
    val off = store(t.base).consentOffHosts()
    val guard = "if(" + org.json.JSONArray(off).toString() + ".some(function(h){return location.hostname===h||location.hostname.endsWith('.'+h)}))return;"
    Extensions.enabled(this).forEach { e ->
        val js = if (e.id == "lv.brauzer.cookies") e.wrapped.replace("(function(){", "(function(){$guard") else Extensions.code(this, e)
        if (e.scripts.isNotEmpty()) runCatching { t.extScripts += WebViewCompat.addDocumentStartJavaScript(w, js, setOf("*")) }
    }
    VaultExt.attach(this, w, t)
}

/** Pēc paplašinājumu ieslēgšanas/izslēgšanas: pārreģistrē skriptus visās dzīvajās cilnēs. */
fun BrowserActivity.refreshExtensions(reload: Boolean = true) {
    mediaSniff = Extensions.hasPermission(this, "media")
    tabs.values.flatten().forEach { t -> t.web?.let { installExtScripts(it, t) } }
    if (!mediaSniff) tabs.values.flatten().forEach { it.media.clear() }
    updateMediaButton()
    if (reload) cur?.web?.takeIf { !isInternal(cur!!.url) }?.reload()
}

// ======================================================================
//  Instalēšana no ierīces
// ======================================================================

const val REQ_EXT = 42
/** Failu izvēle atvērta otrajā režīmā: kods pārdzīvo arī to, ka Android pa to laiku lietotni izmet no atmiņas */
const val REQ_EXT_VAULT = 44

fun BrowserActivity.pickExtensionFile() {
    val i = Intent(Intent.ACTION_OPEN_DOCUMENT).apply {
        addCategory(Intent.CATEGORY_OPENABLE)
        type = "*/*"
        putExtra(Intent.EXTRA_MIME_TYPES, arrayOf("application/zip", "application/x-zip-compressed", "application/octet-stream"))
    }
    runCatching { startActivityForResult(i, if (mode == Mode.SECRET) REQ_EXT_VAULT else REQ_EXT) }.onFailure { toast(tr("Nav failu pārvaldnieka")) }
}

fun BrowserActivity.onExtensionFile(uri: Uri, vaultOk: Boolean) {
    Thread {
        val res = runCatching { Extensions.read(applicationContext, uri) }
        runOnUiThread {
            res.onFailure { toast(tr("Nevar instalēt: {0}", it.message)) }
            res.onSuccess { p -> confirmInstall(p, vaultOk) }
        }
    }.start()
}

/** done: (uzstādīts, kļūda) – (false, null), ja lietotājs atcēla */
fun BrowserActivity.confirmInstall(p: Extensions.Pending, vaultOk: Boolean = false, done: (Boolean, String?) -> Unit = { _, _ -> }) {
    val e = p.ext
    val vault = VaultExt.isVault(p.files)
    if (vault && !vaultOk) { toast(tr("Nevar instalēt: {0}", e.name)); done(false, null); return }
    val sites = e.scripts.flatMap { it.matches }.distinct()
        .joinToString(", ") { if (it == "<all_urls>" || it == "*://*/*") tr("visās vietnēs") else it }
    val perms = e.permissions.map { Extensions.PERMISSION_NAMES[it] ?: it }
    val replace = if (vault) VaultExt.list(this).any { it.id == e.id } else Extensions.all.any { it.id == e.id }
    val msg = buildString {
        append(e.description.ifBlank { tr("(bez apraksta)") }).append("\n\n")
        if (e.author.isNotBlank()) append("Autors: ").append(e.author).append("\n")
        append("Versija: ").append(e.version).append("\n\n")
        if (sites.isNotEmpty()) append(tr("⚠ Varēs lasīt un mainīt lapas: ")).append(sites).append("\n")
        perms.forEach { append("• ").append(it).append("\n") }
        append(tr("\nInstalē tikai paplašinājumus no avotiem, kam uzticies."))
    }
    AlertDialog.Builder(this, dialogTheme())
        .setTitle((if (replace) tr("Atjaunināt ") else tr("Instalēt ")) + "\"${e.name}\"?")
        .setMessage(msg)
        .setPositiveButton(if (replace) tr("Atjaunināt") else tr("Instalēt")) { _, _ ->
            Thread {
                val r = runCatching { if (vault) VaultExt.install(this, p.files) else Extensions.install(applicationContext, p) }
                runOnUiThread {
                    r.onFailure { toast(tr("Neizdevās: {0}", it.message)); done(false, it.message ?: "") }
                    r.onSuccess { done(true, null); toast(tr("Instalēts: {0}", e.name)); refreshExtensions(reload = vault || e.action.isEmpty()); if (panel?.tag == "ext") openExtensions() }
                }
            }.start()
        }
        .setNegativeButton(tr("Atcelt")) { _, _ -> done(false, null) }
        .setOnCancelListener { done(false, null) }
        .show()
}
