package dev.jk.brauzer

import android.content.Context
import android.util.Log
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.util.Locale

/**
 * Reklāmu bloķēšanas dzinējs uz Adblock Plus / uBlock filtru sarakstu bāzes
 * (EasyList, EasyPrivacy, Latvian List, Fanboy Annoyances).
 *
 * Atbalstītā sintakse (aptver lielāko daļu sarakstu):
 *  - tīkls:  ||host^   ||host^$third-party   ||host^$domain=a.lv|b.lv   ||host/ceļš
 *  - izņēmumi: @@||host^
 *  - kosmētika: ##.klase  ###id  ##sarežģīts[selektors]  domēns##selektors   domēns#@#selektors
 * Neatbalstīts (izlaists): regex, * ceļos, $popup, $csp, $redirect, #?#, ##+js, :has-text u.c.
 */
object Filters {
    data class ListDef(val id: String, val name: String, val url: String)

    val LISTS = listOf(
        ListDef("easylist", tr("EasyList (reklāmas)"), "https://easylist.to/easylist/easylist.txt"),
        ListDef("easyprivacy", tr("EasyPrivacy (izsekotāji)"), "https://easylist.to/easylist/easyprivacy.txt"),
        ListDef("latvian", tr("Latvian List (Latvijas vietnes)"), "https://raw.githubusercontent.com/Latvian-List/adblock-latvian/master/lists/latvian-list.txt"),
        ListDef("annoyances", tr("Fanboy Annoyances (uznirstošie logi, sīkdatņu paziņojumi)"), "https://secure.fanboy.co.nz/fanboy-annoyance.txt"),
    )

    private class Engine {
        /** host -> 0 = vienmēr, 1 = tikai trešās puses pieprasījumi */
        val hosts = HashMap<String, Int>(120_000)
        /** host -> lapu domēni, kuros noteikums darbojas ($domain=) */
        val hostDomains = HashMap<String, MutableList<String>>()
        /** host -> ceļu prefiksi (||host/ceļš) */
        val paths = HashMap<String, MutableList<String>>()
        val allow = HashSet<String>()
        /** vienkāršie vispārīgie selektori: ".klase" / "#id" */
        val simple = HashSet<String>(50_000)
        /** sarežģītie vispārīgie selektori – iepriekš salikts CSS */
        var complexCss = ""
        val complexList = ArrayList<String>()
        val specific = HashMap<String, MutableList<String>>()
        val except = HashMap<String, HashSet<String>>()
        var ruleCount = 0
    }

    @Volatile private var engine = Engine()
    @Volatile var ready = false; private set
    @Volatile var updating = false; private set

    private const val TAG = "Filters"
    private val simpleRe = Regex("^[.#][A-Za-z_][A-Za-z0-9_-]*$")
    private val hostRe = Regex("^[a-z0-9][a-z0-9.-]*[a-z0-9]$")
    private val okTypes = setOf("third-party", "3p", "script", "image", "stylesheet", "xmlhttprequest", "subdocument",
        "media", "font", "object", "ping", "other", "websocket", "all", "important", "match-case")

    private fun dir(ctx: Context) = File(ctx.filesDir, "filters").apply { mkdirs() }

    fun ruleCount() = engine.ruleCount

    fun lastUpdate(ctx: Context): Long =
        LISTS.mapNotNull { File(dir(ctx), "${it.id}.txt").takeIf { f -> f.exists() }?.lastModified() }.maxOrNull() ?: 0L

    /** Ielādē sarakstus no diska (fona pavedienā). Ja to vēl nav – izmanto iebūvēto mazo sarakstu. */
    fun load(ctx: Context, enabled: Set<String>) {
        val e = Engine()
        val t0 = System.currentTimeMillis()
        var any = false
        LISTS.filter { it.id in enabled }.forEach { l ->
            val f = File(dir(ctx), "${l.id}.txt")
            if (f.exists()) { any = true; f.bufferedReader().useLines { lines -> lines.forEach { parse(e, it) } } }
        }
        if (!any) runCatching {
            ctx.assets.open("blocklist.txt").bufferedReader().useLines { lines ->
                lines.forEach { l -> val h = l.trim(); if (h.isNotEmpty() && !h.startsWith("#")) { e.hosts[h] = 0; e.ruleCount++ } }
            }
        }
        finishComplex(e)
        engine = e
        ready = true
        Log.i(TAG, "Ielādēti ${e.ruleCount} noteikumi (${e.hosts.size} hosti, ${e.simple.size} vienkāršie, ${e.specific.size} vietnes) ${System.currentTimeMillis() - t0} ms")
    }

    private fun finishComplex(e: Engine) {
        // :is() ir "piedodošs" – nederīgs selektors neizjauc visu grupu
        e.complexCss = e.complexList.chunked(300).joinToString("") { ":is(${it.joinToString(",")}){display:none!important}" }
        e.complexList.clear()
    }

    private fun parse(e: Engine, raw: String) {
        val line = raw.trim()
        if (line.isEmpty() || line[0] == '!' || line[0] == '[') return
        // --- kosmētika ---
        val ci = line.indexOf("##")
        val ei = line.indexOf("#@#")
        if (ei >= 0) {
            val sel = line.substring(ei + 3)
            if (sel.isEmpty() || sel.startsWith("+js")) return
            val doms = line.substring(0, ei)
            if (doms.isEmpty()) return
            doms.split(',').filter { !it.startsWith("~") && it.isNotEmpty() }.forEach { d ->
                e.except.getOrPut(d.lowercase(Locale.ROOT)) { HashSet() }.add(sel)
            }
            return
        }
        if (ci >= 0) {
            val sel = line.substring(ci + 2)
            if (sel.isEmpty() || sel.startsWith("+js") || sel.contains(":-abp") || sel.contains(":has-text") ||
                sel.contains(":upward") || sel.contains(":remove") || sel.contains(":matches-") || sel.contains(":xpath") ||
                sel.contains(":style(") || sel.contains(":min-text-length") || sel.contains(":watch-attr")) return
            if (line.contains("#?#") || line.contains("#$#")) return
            val doms = line.substring(0, ci)
            if (doms.isEmpty()) {
                if (simpleRe.matches(sel)) e.simple += sel else e.complexList += sel
            } else {
                val ds = doms.split(',').filter { it.isNotEmpty() && !it.startsWith("~") }
                if (ds.isEmpty()) return
                ds.forEach { d -> e.specific.getOrPut(d.lowercase(Locale.ROOT)) { ArrayList(2) }.add(sel) }
            }
            e.ruleCount++
            return
        }
        // --- tīkls ---
        val exception = line.startsWith("@@")
        val body = if (exception) line.substring(2) else line
        if (!body.startsWith("||")) return
        val dollar = body.indexOf('$')
        val pattern = if (dollar >= 0) body.substring(2, dollar) else body.substring(2)
        val opts = if (dollar >= 0) body.substring(dollar + 1).split(',') else emptyList()
        var thirdParty = false
        var domains: List<String>? = null
        for (o in opts) {
            when {
                o == "third-party" || o == "3p" -> thirdParty = true
                o.startsWith("domain=") -> domains = o.substring(7).split('|').filter { it.isNotEmpty() && !it.startsWith("~") }
                o.startsWith("~") -> {}
                o in okTypes -> {}
                else -> return // popup, csp, redirect, document, ... – neatbalstām
            }
        }
        if (pattern.contains('*')) return
        val hostEnd = pattern.indexOfFirst { it == '^' || it == '/' || it == '|' }
        val host = (if (hostEnd < 0) pattern else pattern.substring(0, hostEnd)).lowercase(Locale.ROOT)
        if (!hostRe.matches(host) || !host.contains('.')) return
        val rest = if (hostEnd < 0) "" else pattern.substring(hostEnd)
        if (exception) {
            if (rest.isEmpty() || rest == "^" || rest == "^|") e.allow += host
            return
        }
        when {
            rest.isEmpty() || rest == "^" || rest == "^|" -> {
                if (domains != null) {
                    if (domains.isEmpty()) return
                    e.hostDomains.getOrPut(host) { ArrayList(2) }.addAll(domains)
                } else {
                    val prev = e.hosts[host]
                    e.hosts[host] = if (prev == 0) 0 else if (thirdParty) 1 else 0
                }
            }
            rest.startsWith("/") && domains == null && !rest.contains('^') -> {
                e.paths.getOrPut(host) { ArrayList(2) }.add(rest.trimEnd('|'))
            }
            else -> return
        }
        e.ruleCount++
    }

    private fun matchesDomain(pageHost: String?, list: List<String>): Boolean {
        if (pageHost == null) return false
        return list.any { pageHost == it || pageHost.endsWith(".$it") }
    }

    private fun sameSite(a: String, b: String?): Boolean {
        if (b == null) return false
        fun base(h: String): String { val p = h.split('.'); return if (p.size >= 2) p.takeLast(2).joinToString(".") else h }
        return base(a) == base(b)
    }

    /** Piekrišanas (sīkdatņu, privātuma) platformas: ja tās bloķē, logu nevar apstiprināt un lapa iestrēgst */
    private val consent = hashSetOf("cookiebot.com", "consensu.org", "quantcast.com", "onetrust.com", "cookielaw.org", "didomi.io", "privacy-center.org", "usercentrics.eu", "cookiefirst.com", "cookieyes.com", "iubenda.com", "consentmanager.net", "trustarc.com", "privacy-mgmt.com", "fundingchoicesmessages.google.com", "osano.com")

    /** Vai bloķēt pieprasījumu uz [host]/[path], ja lapa ir [pageHost]. */
    fun shouldBlock(host: String, path: String, pageHost: String?): Boolean {
        val e = engine
        var h = host.lowercase(Locale.ROOT)
        while (true) {
            if (h in e.allow || h in consent) return false
            e.hosts[h]?.let { flag -> if (flag == 0 || !sameSite(host, pageHost)) return true }
            e.hostDomains[h]?.let { if (matchesDomain(pageHost, it)) return true }
            e.paths[h]?.let { ps -> if (ps.any { path.startsWith(it) }) return true }
            val i = h.indexOf('.')
            if (i < 0 || i == h.lastIndexOf('.')) return false
            h = h.substring(i + 1)
        }
    }

    /** CSS lapas sākumā: sarežģītie vispārīgie + šai vietnei specifiskie selektori. */
    fun initialCss(host: String, extra: List<String>): String {
        val e = engine
        val sb = StringBuilder(e.complexCss.length + 1024)
        val ex = exceptionsFor(e, host)
        if (ex.isEmpty()) sb.append(e.complexCss)
        val spec = ArrayList<String>()
        hostSuffixes(host).forEach { d -> e.specific[d]?.let { spec.addAll(it) } }
        spec.addAll(extra)
        val list = spec.filter { it !in ex }
        if (list.isNotEmpty()) list.chunked(300).forEach { sb.append(":is(").append(it.joinToString(",")).append("){display:none!important}") }
        return sb.toString()
    }

    /** No lapā atrastajām klasēm/ID atlasa tās, kurām ir vispārīgs slēpšanas noteikums. */
    fun genericCss(host: String, tokens: List<String>): String {
        val e = engine
        val ex = exceptionsFor(e, host)
        val hit = tokens.filter { it in e.simple && it !in ex }
        if (hit.isEmpty()) return ""
        return hit.joinToString(",") + "{display:none!important}"
    }

    private fun exceptionsFor(e: Engine, host: String): Set<String> {
        if (e.except.isEmpty()) return emptySet()
        val out = HashSet<String>()
        hostSuffixes(host).forEach { d -> e.except[d]?.let { out.addAll(it) } }
        return out
    }

    private fun hostSuffixes(host: String): List<String> {
        var h = host.lowercase(Locale.ROOT)
        val out = ArrayList<String>()
        while (true) {
            out += h
            val i = h.indexOf('.')
            if (i < 0 || i == h.lastIndexOf('.')) break
            h = h.substring(i + 1)
        }
        return out
    }

    /** Lejupielādē sarakstus (ja vecāki par [maxAgeMs] vai force). Atgriež true, ja kaut kas mainījās. */
    fun update(ctx: Context, enabled: Set<String>, force: Boolean, maxAgeMs: Long = 7 * 24 * 3600_000L): Boolean {
        if (updating) return false
        updating = true
        var changed = false
        try {
            LISTS.filter { it.id in enabled }.forEach { l ->
                val f = File(dir(ctx), "${l.id}.txt")
                if (!force && f.exists() && System.currentTimeMillis() - f.lastModified() < maxAgeMs) return@forEach
                runCatching {
                    val c = URL(l.url).openConnection() as HttpURLConnection
                    c.connectTimeout = 20_000; c.readTimeout = 60_000
                    c.setRequestProperty("User-Agent", "Brauzer")
                    if (c.responseCode == 200) {
                        val tmp = File(f.path + ".tmp")
                        c.inputStream.use { inp -> tmp.outputStream().use { inp.copyTo(it) } }
                        if (tmp.length() > 1000) { tmp.renameTo(f.also { it.delete() }); changed = true }
                        else tmp.delete()
                    }
                    c.disconnect()
                }.onFailure { Log.w(TAG, "Neizdevās lejupielādēt ${l.id}: ${it.message}") }
            }
        } finally { updating = false }
        if (changed) load(ctx, enabled)
        return changed
    }
}
