package dev.jk.brauzer

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.text.Html
import android.util.Xml
import org.json.JSONArray
import org.json.JSONObject
import org.xmlpull.v1.XmlPullParser
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.URL
import java.text.SimpleDateFormat
import java.util.Locale
import java.util.concurrent.Callable
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.ThreadPoolExecutor
import java.util.concurrent.TimeUnit

/** Jaunumi (vietņu RSS, bez sīkdatnēm) un laikapstākļi (Open-Meteo) jaunajai cilnei. Neko neielādē, kamēr lapa to neprasa. */
object StartFeeds {
    class Lang(val name: String, val topics: LinkedHashMap<String, List<Pair<String, String>>>)
    private data class Item(val title: String, val url: String, val source: String, val image: String, val date: Long)

    /** Pavedieni pazūd pēc 5 s dīkstāves */
    val net = ThreadPoolExecutor(6, 6, 5, TimeUnit.SECONDS, LinkedBlockingQueue()).apply { allowCoreThreadTimeOut(true) }
    private val main = ThreadPoolExecutor(2, 2, 5, TimeUnit.SECONDS, LinkedBlockingQueue()).apply { allowCoreThreadTimeOut(true) }

    private var feeds: Map<String, Lang>? = null
    @Synchronized fun feeds(c: Context): Map<String, Lang> = feeds ?: run {
        val o = JSONObject(c.assets.open("start/feeds.json").bufferedReader().readText())
        o.keys().asSequence().associateWith { k ->
            val l = o.getJSONObject(k); val t = l.getJSONObject("topics"); val m = LinkedHashMap<String, List<Pair<String, String>>>()
            t.keys().forEach { id -> val a = t.getJSONArray(id); m[id] = (0 until a.length()).map { a.getJSONArray(it).let { f -> f.getString(0) to f.getString(1) } } }
            Lang(l.getString("name"), m)
        }.also { feeds = it }
    }

    /** Līdz max baitiem; cut – vairāk nevajag (lapas sākums), citādi pārāk liels fails ir kļūda. Bez sīkdatnēm. */
    fun get(url: String, max: Int, cut: Boolean = false): ByteArray {
        var u = url
        repeat(6) {
            val c = URL(u).openConnection() as HttpURLConnection
            try {
                c.instanceFollowRedirects = false; c.connectTimeout = 8000; c.readTimeout = 12000
                // telefona identitātei Bing RSS vietā atdod HTML lapu
                c.setRequestProperty("User-Agent", if (u.startsWith("https://www.bing.com/news/search?")) "Brauzer" else "Mozilla/5.0 (Linux; Android 10; K) Brauzer")
                val code = c.responseCode
                if (code in 300..399) { u = URL(URL(u), c.getHeaderField("Location") ?: error("bez adreses")).toString(); return@repeat }
                if (code != 200) error("HTTP $code")
                return c.inputStream.use { read(it, max, cut) }
            } finally { c.disconnect() }
        }
        error("par daudz pāradresāciju")
    }

    private fun read(s: InputStream, max: Int, cut: Boolean): ByteArray {
        val out = ByteArrayOutputStream(); val buf = ByteArray(16384); val till = System.currentTimeMillis() + 20_000
        while (true) {
            val n = s.read(buf); if (n < 0) break
            out.write(buf, 0, n)
            if (out.size() > max) { if (cut) break; error("pārāk liels") }
            if (System.currentTimeMillis() > till) error("pārāk lēns")
        }
        return out.toByteArray()
    }

    // ---------- Jaunumi ----------
    private var news: JSONObject? = null; private var newsRead = false; @Volatile private var busy = ""
    private fun cache(c: Context) = File(c.cacheDir, "newtab-news.json")
    @Synchronized fun lastNews(c: Context): JSONObject? {
        if (!newsRead) { newsRead = true; news = runCatching { JSONObject(cache(c).readText()) }.getOrNull() }
        return news
    }

    fun news(c: Context, key: String, lang: String, topics: List<String>, images: Boolean) {
        val id = "$key$images"; val now = System.currentTimeMillis()
        if (busy == id) return
        lastNews(c)?.let { if (it.optString("key") == key && now - it.optLong("at") < 600_000) { StartPage.push(JSONObject().put("news", it)); return } }
        busy = id
        main.execute {
            try {
                val l = feeds(c)[lang]?.let { collect(it, lang, topics, images) } ?: emptyList()
                if (busy != id) return@execute // tikmēr izvēlētas citas tēmas
                val old = lastNews(c); val at = System.currentTimeMillis() - if (l.isEmpty()) 1_500_000 else 0
                // nav interneta – paliek iepriekšējie raksti
                val n = if (l.isEmpty() && old?.optString("key") == key) JSONObject(old.toString()).put("at", at)
                    else JSONObject().put("key", key).put("at", at).put("l", JSONArray(l.map { JSONObject().put("n", it.title).put("u", it.url).put("s", it.source).put("i", it.image).put("d", it.date) }))
                synchronized(this) { news = n }
                StartPage.push(JSONObject().put("news", n))
                if (l.isNotEmpty()) runCatching { cache(c).writeText(n.toString()) }
            } catch (_: Exception) {
            } finally { if (busy == id) busy = "" }
        }
    }

    private val markets = mapOf("lv" to "lv-LV", "en" to "en-US", "ru" to "ru-RU", "uk" to "uk-UA", "de" to "de-DE", "et" to "et-EE", "lt" to "lt-LT", "nb" to "nb-NO", "pl" to "pl-PL", "sv" to "sv-SE")
    /** Papildu tēmas un lietotāja vārdi (q:vārds) – Bing ziņu RSS */
    private fun search(word: String, lang: String): String {
        val m = markets[lang] ?: "en-US"
        return "https://www.bing.com/news/search?format=rss&q=${Uri.encode(word.take(40))}&setlang=${m.take(2)}&cc=${m.takeLast(2)}&mkt=$m"
    }

    private fun collect(f: Lang, lang: String, topics: List<String>, images: Boolean): List<Item> {
        val max = topics.size.coerceIn(8, 16)
        // viena plūsma var būt vairākās tēmās – ielādē vienreiz
        val urls = topics.take(40).flatMap { t -> if (t.startsWith("q:")) listOf(Triple(t, "", search(t.drop(2), lang))) else f.topics[t].orEmpty().map { Triple(t, it.first, it.second) } }.distinctBy { it.third }
        val got = net.invokeAll(urls.map { (t, src, u) -> Callable { t to runCatching { parse(get(u, 4_000_000), src, u) }.getOrDefault(emptyList()) } }).map { it.get() }
        // no katras tēmas pēc kārtas svaigākais raksts, bez atkārtojumiem; avoti tēmā mijas
        val queues = got.groupBy({ it.first }, { it.second }).values.map { ls -> ArrayDeque((0 until 8).flatMap { i -> ls.mapNotNull { it.getOrNull(i) } }) }
        val res = ArrayList<Item>(); val seen = HashSet<String>()
        while (res.size < max && queues.any { it.isNotEmpty() }) for (q in queues) while (true) {
            val it = q.removeFirstOrNull() ?: break
            if (seen.add(it.url.substringBefore('?')) and seen.add(it.title.lowercase())) { if (res.size < max) res += it; break }
        }
        val full = if (!images) res else net.invokeAll(res.map { x -> Callable {
            if (x.image.isNotEmpty()) x else runCatching { x.copy(image = ogImage(String(get(x.url, 120_000, cut = true)), x.url)) }.getOrDefault(x)
        } }).map { it.get() }
        return full.sortedByDescending { it.date }
    }

    fun clean(s: String?): String = Html.fromHtml(Html.fromHtml(s ?: "", Html.FROM_HTML_MODE_LEGACY).toString().replace(Regex("<[^>]+>"), ""), Html.FROM_HTML_MODE_LEGACY)
        .toString().replace("\uFFFC", "").replace(Regex("\\s+"), " ").trim()

    private class Media(val url: String, val type: String, val medium: String, val w: Int)

    private fun parse(data: ByteArray, source: String, feed: String): List<Item> {
        val x = Xml.newPullParser().apply { setFeature(XmlPullParser.FEATURE_PROCESS_NAMESPACES, true); setInput(ByteArrayInputStream(data), null) }
        val now = System.currentTimeMillis(); val out = ArrayList<Item>(); val days = if (source.isEmpty()) 400L else 45L // meklētajiem vārdiem der arī vecāki raksti
        while (out.size < 60) {
            val e = runCatching { x.next() }.getOrDefault(XmlPullParser.END_DOCUMENT) // bojāts gals – paliek jau nolasītie
            if (e == XmlPullParser.END_DOCUMENT) break
            if (e != XmlPullParser.START_TAG || (x.name != "item" && x.name != "entry")) continue
            val depth = x.depth; var title = ""; var link = ""; var src = source; val dates = HashMap<String, String>(); var htmlImg = ""; val media = ArrayList<Media>()
            val ok = runCatching {
                while (true) {
                    val ev = x.next()
                    if (ev == XmlPullParser.END_DOCUMENT || ev == XmlPullParser.END_TAG && x.depth == depth) break
                    if (ev != XmlPullParser.START_TAG) continue
                    val n = x.name; val direct = x.depth == depth + 1; val mediaNs = x.namespace?.contains("media") == true
                    fun at(k: String) = x.getAttributeValue(null, k) ?: ""
                    if (n == "enclosure" || mediaNs && (n == "content" || n == "thumbnail")) media += Media(at("url"), at("type"), at("medium"), at("width").toIntOrNull() ?: 0)
                    else if (direct && n == "link" && !mediaNs) { val rel = at("rel"); val href = at("href"); if ((rel.isEmpty() || rel == "alternate") && link.isEmpty()) link = href.ifEmpty { text(x) } }
                    else if (direct && n == "title" && !mediaNs) title = clean(text(x))
                    else if (direct && n == "Source") { if (src.isEmpty()) src = clean(text(x)) }
                    else if (direct && n == "Image") htmlImg = text(x).trim().let { if ("bing.com/th?" in it) it.replace("http://", "https://") + "&w=480&h=270&c=14" else it }
                    else if (direct && n in setOf("pubDate", "published", "updated", "date")) dates[n] = text(x)
                    else if (direct && htmlImg.isEmpty() && n in setOf("description", "encoded", "content", "summary", "image")) {
                        val v = text(x)
                        if (n == "image" && v.trim().startsWith("http")) htmlImg = v.trim()
                        else Regex("<img\\b[^>]*?\\bsrc\\s*=\\s*[\"']([^\"']+)", RegexOption.IGNORE_CASE).find(v.replace("&lt;", "<").replace("&gt;", ">").replace("&quot;", "\""))
                            ?.takeIf { !Regex("width\\s*=\\s*[\"']?1\\b").containsMatchIn(it.value) }?.let { htmlImg = it.groupValues[1] }
                    }
                }
            }.isSuccess
            if (!ok) break
            val u = direct(abs(link, feed)); if (title.isEmpty() || u.isEmpty()) continue
            val d = date(dates["pubDate"] ?: dates["published"] ?: dates["updated"] ?: dates["date"] ?: "").coerceAtMost(now)
            if (d in 1 until now - days * 86_400_000L) continue
            // mazākais attēls, kas kartītei vēl ir ass; ja tādu nav – lielākais
            val m = media.filter { it.url.isNotEmpty() && !it.type.startsWith("video") && !it.type.startsWith("audio") && it.medium in setOf("", "image") }
            val img = m.filter { it.w == 0 || it.w >= 400 }.minByOrNull { it.w }?.url ?: m.maxByOrNull { it.w }?.url ?: htmlImg
            out += Item(if (title.length > 220) title.take(217) + "…" else title, u, src, image(img.replace("/ace/standard/240/", "/ace/standard/480/"), u), d)
        }
        return out.sortedByDescending { it.date }
    }

    /** Elementa teksts kopā ar iekšējo elementu tekstu */
    private fun text(x: XmlPullParser): String {
        val sb = StringBuilder(); val d = x.depth
        while (true) { val e = x.next(); if (e == XmlPullParser.END_DOCUMENT || e == XmlPullParser.END_TAG && x.depth == d) break; if (e == XmlPullParser.TEXT) sb.append(x.text) }
        return sb.toString()
    }

    private fun abs(s: String, base: String): String = if (s.isBlank()) "" else runCatching { URL(URL(base), s.trim().replace("&amp;", "&")).toString() }.getOrDefault("").takeIf { it.startsWith("http") } ?: ""
    /** Bing saite ved caur skaitītāju – ņem īsto raksta adresi */
    private fun direct(u: String) = if ("bing.com/news/apiclick" in u) runCatching { Uri.parse(u).getQueryParameter("url") }.getOrNull()?.takeIf { it.startsWith("http") } ?: u else u
    private fun image(s: String, page: String) = abs(s, page).takeIf { !it.substringBefore('?').endsWith(".svg") } ?: ""

    private val zones = mapOf("EST" to "-0500", "EDT" to "-0400", "PST" to "-0800", "PDT" to "-0700", "CET" to "+0100", "CEST" to "+0200", "EET" to "+0200", "EEST" to "+0300", "MSK" to "+0300", "GMT" to "+0000", "UTC" to "+0000", "UT" to "+0000", "Z" to "+0000")
    private fun date(s0: String): Long {
        val s = s0.trim(); if (s.isEmpty()) return 0
        if (s[0].isDigit() && s.length > 10 && s[4] == '-') {
            runCatching { return java.time.OffsetDateTime.parse(s.replace(' ', 'T').replace(Regex("([+-]\\d\\d)(\\d\\d)$"), "$1:$2")).toInstant().toEpochMilli() }
            return runCatching { java.time.LocalDateTime.parse(s.replace(' ', 'T')).toInstant(java.time.ZoneOffset.UTC).toEpochMilli() }.getOrDefault(0)
        }
        val z = s.substringAfter(',').trim().replace(Regex("\\s([A-Z]{1,4})$")) { " " + (zones[it.groupValues[1]] ?: "+0000") }.replace(Regex("([+-]\\d\\d):(\\d\\d)$"), "$1$2")
        for (f in listOf("d MMM yyyy HH:mm:ss Z", "d MMM yyyy HH:mm Z", "d MMM yyyy HH:mm:ss")) runCatching { return SimpleDateFormat(f, Locale.US).apply { timeZone = java.util.TimeZone.getTimeZone("UTC") }.parse(z)!!.time }
        return 0
    }

    private fun ogImage(html: String, page: String): String {
        for (m in Regex("<meta\\b[^>]*>", RegexOption.IGNORE_CASE).findAll(html)) {
            if (!Regex("(property|name)\\s*=\\s*[\"']?(og:image|twitter:image)[\"'\\s]", RegexOption.IGNORE_CASE).containsMatchIn(m.value)) continue
            val c = Regex("content\\s*=\\s*(\"([^\"]+)\"|'([^']+)')", RegexOption.IGNORE_CASE).find(m.value) ?: continue
            return image(c.groupValues[2] + c.groupValues[3], page)
        }
        return ""
    }

    // ---------- Laikapstākļi ----------
    @Volatile var lastWeather: JSONObject? = null; private set
    private var wxPlace = ""; @Volatile private var wxBusy = false
    private fun r2(v: Double) = String.format(Locale.ROOT, "%.2f", v)

    fun weather(lat: Double, lon: Double) {
        if (wxBusy || lat.isNaN() || lon.isNaN()) return
        val place = r2(lat) + "," + r2(lon)
        lastWeather?.let { if (place == wxPlace && System.currentTimeMillis() - it.optLong("at") < 1_500_000) { StartPage.push(JSONObject().put("wx", it)); return } }
        wxBusy = true
        main.execute {
            runCatching {
                val d = JSONObject(String(get("https://api.open-meteo.com/v1/forecast?latitude=${r2(lat)}&longitude=${r2(lon)}&current=temperature_2m,weather_code,wind_speed_10m&wind_speed_unit=ms&daily=sunrise,sunset&forecast_days=1&timezone=auto", 200_000)))
                val cur = d.getJSONObject("current"); val day = d.getJSONObject("daily")
                fun h(k: String): Double? = runCatching { java.time.LocalDateTime.parse(day.getJSONArray(k).getString(0)) }.getOrNull()?.takeIf { it.year > 2000 }?.let { it.hour + it.minute / 60.0 }
                var rise = h("sunrise"); var set = h("sunset")
                // aiz polārā loka saule var nelēkt vai nerietēt – tad debesis seko pulkstenim
                if (rise == null || set == null || rise >= set) { rise = null; set = null }
                val w = JSONObject().put("t", cur.getDouble("temperature_2m")).put("c", cur.getInt("weather_code")).put("w", cur.optDouble("wind_speed_10m", 0.0)).put("rise", rise ?: JSONObject.NULL).put("set", set ?: JSONObject.NULL).put("at", System.currentTimeMillis())
                wxPlace = place; lastWeather = w
                StartPage.push(JSONObject().put("wx", w))
            }
            wxBusy = false
        }
    }

    fun findCity(q: String, done: (JSONArray) -> Unit) {
        if (q.length !in 2..60) return
        main.execute {
            val a = JSONArray()
            runCatching {
                val r = JSONObject(String(get("https://geocoding-api.open-meteo.com/v1/search?name=${Uri.encode(q)}&count=4&language=${L.code}&format=json", 200_000))).optJSONArray("results") ?: JSONArray()
                for (i in 0 until r.length()) r.getJSONObject(i).let { x ->
                    a.put(JSONObject().put("n", x.optString("name")).put("r", listOf(x.optString("admin1"), x.optString("country")).filter { it.isNotEmpty() }.distinct().joinToString(", "))
                        .put("lat", x.getDouble("latitude")).put("lon", x.getDouble("longitude")))
                }
            }
            done(a)
        }
    }

    /** Saraksta nosaukums (pakalpojuma oEmbed) – tikai pievienojot sarakstu */
    fun playlistName(service: String, id: String) {
        val page = Music.page(service, id) ?: return
        val api = if (service == "spotify") "https://open.spotify.com/oembed?url=" else "https://soundcloud.com/oembed?format=json&url="
        main.execute {
            runCatching {
                val t = clean(JSONObject(String(get(api + Uri.encode(page), 200_000))).getString("title"))
                StartPage.push(JSONObject().put("mname", JSONObject().put("id", id).put("n", t)))
            }
        }
    }
}

/** Saišu ikonas – no pašām vietnēm, bez sīkdatnēm. Glabā tikai pašlaik redzamajām saitēm. */
object StartIcons {
    private fun dir(c: Context, st: Store) = File(c.filesDir, if (st.mode == Mode.SECRET) "starticons2" else "starticons").apply { mkdirs() }
    private fun file(c: Context, st: Store, url: String) = File(dir(c, st), java.security.MessageDigest.getInstance("SHA-256").digest(StartPage.site(url).toByteArray()).take(12).joinToString("") { "%02x".format(it) })

    /** null – nav (vai vietnei ikonas nav: tukšs fails, mēģina vēlreiz pēc nedēļas) */
    fun cached(c: Context, st: Store, url: String): ByteArray? = file(c, st, url).takeIf { it.length() > 0 }?.readBytes()

    /** Apmeklētas lapas ikona: ja vietne pati to pārlūka vietā neiedeva (piem., tikai SVG vai aizsardzība pret robotiem) */
    fun visited(c: Context, st: Store, url: String, icon: Bitmap) = StartPage.io.execute {
        runCatching {
            if (icon.width < 16) return@execute
            val f = file(c, st, url)
            if (f.length() > 0 || StartPage.linkUrls(c, st).none { StartPage.site(it) == StartPage.site(url) }) return@execute
            f.outputStream().use { icon.compress(Bitmap.CompressFormat.PNG, 100, it) }
            StartPage.refreshLinks(c, st)
        }
    }

    fun keep(c: Context, st: Store, urls: List<String>) {
        val ok = urls.map { file(c, st, it).name }.toSet()
        dir(c, st).listFiles()?.forEach { if (it.name !in ok) it.delete() }
    }

    @Volatile private var busy = false
    fun fetch(c: Context, st: Store) {
        if (busy) return
        busy = true
        StartPage.io.execute {
            val miss = runCatching { StartPage.linkUrls(c, st) }.getOrDefault(emptyList())
                .filter { u -> file(c, st, u).let { f -> !f.exists() || f.length() == 0L && System.currentTimeMillis() - f.lastModified() > 7 * 86_400_000L } }
            if (miss.isEmpty()) { busy = false; return@execute }
            // tīkls ārpus io rindas, lai lapa neatpaliktu
            Thread {
                val got = runCatching { StartFeeds.net.invokeAll(miss.map { u -> Callable { val b = runCatching { load(u) }.getOrNull(); file(c, st, u).writeBytes(b ?: ByteArray(0)); b != null } }).any { it.get() } }.getOrDefault(false)
                busy = false
                if (got) StartPage.refreshLinks(c, st)
            }.start()
        }
    }

    internal fun load(url: String): ByteArray? {
        val u = Uri.parse(url); val home = "${u.scheme}://${u.encodedAuthority}/"
        val html = runCatching { String(StartFeeds.get(home, 150_000, cut = true)) }.getOrDefault("")
        fun attr(tag: String, k: String) = Regex("\\b$k\\s*=\\s*(\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOption.IGNORE_CASE).find(tag)?.groupValues?.drop(2)?.firstOrNull { it.isNotEmpty() } ?: ""
        val tags = Regex("<link\\b[^>]*>", RegexOption.IGNORE_CASE).findAll(html).map { it.value }.filter { "icon" in attr(it, "rel").lowercase() && "mask" !in attr(it, "rel").lowercase() }.toList()
        val c = tags.sortedByDescending { t -> if ("apple" in attr(t, "rel").lowercase()) 180 else attr(t, "sizes").substringBefore('x').toIntOrNull()?.coerceAtMost(192) ?: 16 }
            .mapNotNull { t -> runCatching { URL(URL(home), attr(t, "href").replace("&amp;", "&")).toString() }.getOrNull() }.filter { it.startsWith("http") && !it.substringBefore('?').endsWith(".svg") }
        for (i in c.take(3) + (home + "favicon.ico")) {
            val b = runCatching { StartFeeds.get(i, 400_000) }.getOrNull() ?: continue
            val o = BitmapFactory.Options().apply { inJustDecodeBounds = true }; BitmapFactory.decodeByteArray(b, 0, b.size, o)
            if (o.outWidth !in 8..2048 || o.outHeight !in 8..2048) continue
            val bmp = BitmapFactory.decodeByteArray(b, 0, b.size) ?: continue
            val s = if (bmp.width > 96) Bitmap.createScaledBitmap(bmp, 96, (96f * bmp.height / bmp.width).toInt().coerceAtLeast(1), true) else bmp
            return ByteArrayOutputStream().also { s.compress(Bitmap.CompressFormat.PNG, 100, it) }.toByteArray()
        }
        return null
    }
}
