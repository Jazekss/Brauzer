package dev.jk.brauzer

import android.webkit.CookieManager
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import java.io.ByteArrayInputStream
import java.net.HttpURLConnection
import java.net.URL
import java.nio.charset.Charset
import java.util.Locale

/**
 * Minimālais režīms ("WAP stils"): pārlūks pats lejupielādē tikai lapas HTML,
 * izmet skriptus, stilus, attēlus, video, iframe un ieliek savu vieglu, lasāmu noformējumu.
 * Visi pārējie pieprasījumi tiek bloķēti (Blocker, level 2), tāpēc datu apjoms krīt par ~90 %.
 */
object Minimal {
    class Result(val response: WebResourceResponse, val originalBytes: Int, val outBytes: Int)

    private const val MAX = 6 * 1024 * 1024

    fun fetch(req: WebResourceRequest, cookies: CookieManager, ua: String): Result? {
        if (req.method != "GET") return null
        var url = req.url.toString()
        if (!url.startsWith("http://") && !url.startsWith("https://")) return null
        var conn: HttpURLConnection? = null
        try {
            var hops = 0
            while (true) {
                val c = URL(url).openConnection() as HttpURLConnection
                c.instanceFollowRedirects = false
                c.connectTimeout = 25_000; c.readTimeout = 40_000
                c.setRequestProperty("User-Agent", ua)
                c.setRequestProperty("Accept", "text/html,application/xhtml+xml;q=0.9,*/*;q=0.5")
                c.setRequestProperty("Accept-Language", req.requestHeaders["Accept-Language"] ?: "lv,en;q=0.8")
                cookies.getCookie(url)?.let { c.setRequestProperty("Cookie", it) }
                val code = c.responseCode
                c.headerFields["Set-Cookie"]?.forEach { cookies.setCookie(url, it) }
                if (code in 300..399 && hops < 8) {
                    val loc = c.getHeaderField("Location")
                    c.disconnect()
                    if (loc == null) return null
                    url = URL(URL(url), loc).toString(); hops++
                    continue
                }
                conn = c
                break
            }
            val c = conn!!
            val code = c.responseCode
            val ct = c.contentType ?: "text/html"
            val stream = (if (code >= 400) c.errorStream else c.inputStream) ?: return null
            val mime = ct.substringBefore(';').trim().lowercase(Locale.ROOT)
            if (!mime.contains("html")) {
                // ne-HTML (piem. attēls, kuru lietotājs atvēra) – nododam kā ir
                val bytes = stream.use { it.readBytes() }
                val cs = Regex("charset=([\\w-]+)", RegexOption.IGNORE_CASE).find(ct)?.groupValues?.get(1)
                return Result(WebResourceResponse(mime, cs, code.coerceIn(200, 599).let { if (it in 300..399) 200 else it },
                    c.responseMessage?.ifBlank { "OK" } ?: "OK", emptyMap(), ByteArrayInputStream(bytes)), bytes.size, bytes.size)
            }
            val bytes = stream.use { s ->
                val out = java.io.ByteArrayOutputStream()
                val buf = ByteArray(16 * 1024)
                while (true) { val n = s.read(buf); if (n < 0 || out.size() > MAX) break; out.write(buf, 0, n) }
                out.toByteArray()
            }
            val charset = detectCharset(ct, bytes)
            val html = String(bytes, charset)
            val out = simplify(html, url).toByteArray(Charsets.UTF_8)
            val status = if (code in 300..399) 200 else code
            return Result(
                WebResourceResponse("text/html", "utf-8", status, c.responseMessage?.ifBlank { "OK" } ?: "OK",
                    mapOf("Cache-Control" to "no-store"), ByteArrayInputStream(out)),
                bytes.size, out.size)
        } catch (e: Exception) {
            return null
        } finally {
            conn?.disconnect()
        }
    }

    private fun detectCharset(ct: String, bytes: ByteArray): Charset {
        val name = Regex("charset=[\"']?([\\w-]+)", RegexOption.IGNORE_CASE).find(ct)?.groupValues?.get(1)
            ?: Regex("<meta[^>]+charset=[\"']?([\\w-]+)", RegexOption.IGNORE_CASE)
                .find(String(bytes, 0, minOf(bytes.size, 4096), Charsets.ISO_8859_1))?.groupValues?.get(1)
        return runCatching { Charset.forName(name ?: "UTF-8") }.getOrDefault(Charsets.UTF_8)
    }

    private val O = setOf(RegexOption.IGNORE_CASE, RegexOption.DOT_MATCHES_ALL)
    private val removeBlocks = listOf("script", "style", "iframe", "svg", "video", "audio", "object", "canvas", "template", "noembed", "math")
        .map { Regex("<$it\\b.*?</$it\\s*>", O) }
    private val removeTags = listOf(
        Regex("<link\\b[^>]*>", O), Regex("<meta\\b[^>]*(charset|viewport)[^>]*>", O),
        Regex("<(embed|source|track|base)\\b[^>]*>", O), Regex("</?(noscript|picture)\\b[^>]*>", O),
        Regex("<!--.*?-->", O),
    )
    private val attrs = Regex("\\s(style|on[a-z]+|srcset|sizes|loading|decoding)\\s*=\\s*(\"[^\"]*\"|'[^']*'|[^\\s>]+)", O)
    private val img = Regex("<img\\b([^>]*)>", O)
    private val srcAttr = Regex("\\s(?:data-src|data-lazy-src|src)\\s*=\\s*(\"[^\"]*\"|'[^']*'|[^\\s>]+)", O)
    private val altAttr = Regex("\\salt\\s*=\\s*(\"[^\"]*\"|'[^']*')", O)
    private val headOpen = Regex("<head\\b[^>]*>", O)
    private val navOpen = Regex("<nav\\b[^>]*>", O)
    private val navClose = Regex("</nav\\s*>", O)

    private fun unq(v: String) = v.trim().removeSurrounding("\"").removeSurrounding("'")

    fun simplify(src: String, baseUrl: String): String {
        var s = src
        removeBlocks.forEach { s = it.replace(s, "") }
        removeTags.forEach { s = it.replace(s, "") }
        s = img.replace(s) { m ->
            val a = m.groupValues[1]
            val url = srcAttr.find(a)?.groupValues?.get(1)?.let(::unq)?.takeIf { it.isNotBlank() && !it.startsWith("data:") }
            val alt = altAttr.find(a)?.groupValues?.get(1)?.let(::unq)?.take(60)?.replace(Regex("&[a-zA-Z#0-9]*$"), "")?.ifBlank { null }
            if (url == null) "" else "<a class=\"bzimg\" href=\"$url\">[" + tr("attēls") + "${alt?.let { ": " + it.replace("<", "") } ?: ""}]</a>"
        }
        s = attrs.replace(s, "")
        // navigācija – saliekamā blokā "☰ Izvēlne", lai raksts sākas uzreiz
        s = navOpen.replace(s) { "<details class=\"bznav\"><summary>☰ " + tr("Izvēlne") + "</summary>" + it.value }
        s = navClose.replace(s) { it.value + "</details>" }
        val head = """<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><base href="${baseUrl.replace("\"", "%22")}"><style>$CSS</style>"""
        val m = headOpen.find(s)
        return if (m != null) s.substring(0, m.range.last + 1) + head + s.substring(m.range.last + 1)
        else "<!doctype html><html><head>$head</head><body>$s</body></html>"
    }

    private const val CSS = "html{-webkit-text-size-adjust:100%}" +
        "body{font:16px/1.55 system-ui,sans-serif;max-width:760px;margin:0 auto;padding:10px 14px;background:#fff;color:#1b1b1f;word-wrap:break-word}" +
        "*{max-width:100%!important;position:static!important;float:none!important;box-sizing:border-box;min-height:0!important}" +
        "a{color:#1a56c4}h1{font-size:1.45em}h2{font-size:1.25em}h3{font-size:1.1em}" +
        "ul,ol{padding-left:1.2em}table{display:block;overflow:auto;border-collapse:collapse}td,th{padding:2px 6px}" +
        "input,select,textarea,button{font:inherit;padding:4px;background:transparent;color:inherit;border:1px solid #8886;border-radius:4px}" +
        "input[type=checkbox],input[type=radio],input[type=hidden],button:empty,a:empty{display:none}" +
        ".bznav{margin:4px 0}.bznav>summary{cursor:pointer;font-size:14px;opacity:.75;padding:4px 0}" +
        ".bzimg{font-size:13px;color:#888;text-decoration:none;margin:0 3px}" +
        "[hidden],[aria-hidden=true]{display:none!important}" +
        // izvēlnes (nav/header/footer) – kompaktās rindās, nevis garos sarakstos
        "nav ul,header ul,footer ul,nav ol,header ol{list-style:none;padding:0;margin:4px 0;display:flex;flex-wrap:wrap;gap:2px 14px;font-size:14px}" +
        "nav li,header li,footer li{margin:0}nav,header,footer{font-size:14px;border-bottom:1px solid #8884;padding-bottom:4px;margin-bottom:6px}" +
        "@media(prefers-color-scheme:dark){body{background:#121316;color:#ddd}a{color:#8ab4f8}.bzimg{color:#888}}"
}
