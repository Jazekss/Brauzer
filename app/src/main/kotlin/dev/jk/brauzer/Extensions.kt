package dev.jk.brauzer

import android.content.Context
import android.net.Uri
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.zip.ZipInputStream

/**
 * Brauzer paplašinājumi – vienkāršots Chrome paplašinājumu formāts (.zip ar manifest.json).
 * Formāta apraksts: extensions/README.md projekta saknē.
 *
 * Paplašinājuma skripti ievadās lapās dokumenta sākumā (document_start) vai pēc DOM ielādes (document_end).
 * Skriptam ir pieejams objekts `brauzer` ar:
 *   brauzer.id                – paplašinājuma id
 *   brauzer.send(tips, dati)  – ziņa pārlūkam (piem. 'media' – atrasts lejupielādējams fails)
 */
object Extensions {
    data class Script(val matches: List<String>, val js: String, val css: String, val runAt: String, val allFrames: Boolean)

    data class Ext(
        val id: String,
        val name: String,
        val version: String,
        val description: String,
        val author: String,
        val permissions: List<String>,
        val scripts: List<Script>,
        val builtin: Boolean,
        /** Veikala rīka darbība: palaiž no paplašinājumu saraksta ({bzExtAction} lapai); "" – darbojas pats */
        val action: String = "",
    ) {
        /** Viss paplašinājuma kods, iesaiņots tā, lai darbotos tikai atbilstošās lapās. */
        val wrapped: String by lazy { wrap(this) }
    }

    val PERMISSION_NAMES = mapOf(
        "media" to tr("Atrast lapās audio/video failus lejupielādei"),
    )

    /** Rīki, kam vajag datora iespējas (krāsu paņemšana no ekrāna, savs kods lapām) */
    private val PC_ONLY = setOf("color-picker", "page-designer", "converter")
    private fun text(name: String) = name.substringAfterLast('.') in setOf("js", "css", "json")

    // Rīka iestatījumi (chrome.storage.local aizstājējs): mazi, jo ziņas var sūtīt arī pati lapa
    fun state(ctx: Context, id: String): String = prefs(ctx).getString("st_$id", null) ?: "{}"
    fun saveState(ctx: Context, id: String, add: JSONObject): Boolean {
        if (all.none { it.id == id && it.action.isNotEmpty() } || !isEnabled(ctx, id)) return false
        val o = JSONObject(state(ctx, id)); add.keys().forEach { o.put(it, add.get(it)) }
        val s = o.toString()
        if (s.length > 4000 || s == state(ctx, id)) return false
        prefs(ctx).edit().putString("st_$id", s).apply()
        return true
    }
    fun code(ctx: Context, e: Ext) = if (e.action.isEmpty()) e.wrapped else e.wrapped.replace("/*ST*/{}", state(ctx, e.id).replace("\u2028", "").replace("\u2029", ""))

    private const val MAX_ZIP = 5 * 1024 * 1024
    private val idRe = Regex("^[a-z0-9][a-z0-9._-]{2,63}$")

    @Volatile var all: List<Ext> = emptyList(); private set

    private fun dir(ctx: Context) = File(ctx.filesDir, "extensions").apply { mkdirs() }
    private fun prefs(ctx: Context) = ctx.getSharedPreferences("extensions", Context.MODE_PRIVATE)

    fun isEnabled(ctx: Context, id: String) = prefs(ctx).getBoolean("on_$id", true)
    fun setEnabled(ctx: Context, id: String, on: Boolean) = prefs(ctx).edit().putBoolean("on_$id", on).apply()
    fun enabled(ctx: Context) = all.filter { isEnabled(ctx, it.id) }
    fun hasPermission(ctx: Context, perm: String) = enabled(ctx).any { perm in it.permissions }
    fun canUse(ctx: Context, extId: String, perm: String) =
        all.firstOrNull { it.id == extId }?.let { perm in it.permissions && isEnabled(ctx, it.id) } == true

    /** Ielādē iebūvētos (assets/extensions) un instalētos (files/extensions) paplašinājumus. */
    fun load(ctx: Context) {
        // Vienreiz: sīkdatņu logu noraidītājs daudzās vietnēs (piem., Google) traucē – pēc noklusējuma izslēgts
        prefs(ctx).let { p -> if (!p.getBoolean("mig2", false)) p.edit().putBoolean("on_lv.brauzer.cookies", true).putBoolean("mig1", true).putBoolean("mig2", true).apply() }
        val out = ArrayList<Ext>()
        ctx.assets.list("extensions")?.forEach { name ->
            runCatching {
                val files = HashMap<String, String>()
                ctx.assets.list("extensions/$name")?.forEach { f ->
                    files[f] = ctx.assets.open("extensions/$name/$f").bufferedReader().readText()
                }
                out += parse(files, builtin = true)
            }
        }
        dir(ctx).listFiles()?.filter { it.isDirectory }?.forEach { d ->
            runCatching {
                val files = HashMap<String, String>()
                d.walkTopDown().filter { it.isFile && text(it.name) }.forEach { f -> files[f.relativeTo(d).path.replace('\\', '/')] = f.readText() }
                val e = parse(files, builtin = false)
                if (out.none { it.id == e.id }) out += e
            }
        }
        all = out
    }

    private fun parse(files: Map<String, String>, builtin: Boolean): Ext {
        val m = JSONObject(files["manifest.json"] ?: error("Nav manifest.json"))
        // Brauzer veikala rīki – Chrome formātā: id ir «brauzer_action», nosaukums _locales mapē
        val action = m.optString("brauzer_action")
        val id = m.optString("id").ifEmpty { if (action.isEmpty()) error("Nav id") else "store.$action" }.lowercase()
        require(action !in PC_ONLY) { tr("Šis paplašinājums darbojas tikai datorā") }
        val msgs = if (action.isEmpty()) null else listOf(L.code, "en").firstNotNullOfOrNull { l -> files["_locales/$l/messages.json"]?.let { runCatching { JSONObject(it) }.getOrNull() } }
        fun msg(s: String) = Regex("^__MSG_(\\w+)__$").find(s)?.let { msgs?.optJSONObject(it.groupValues[1])?.optString("message") } ?: s
        require(idRe.matches(id)) { tr("Nederīgs id: {0}", id) }
        val scripts = ArrayList<Script>()
        val cs = m.optJSONArray("content_scripts") ?: JSONArray()
        for (i in 0 until cs.length()) {
            val s = cs.getJSONObject(i)
            val matches = s.optJSONArray("matches")?.let { a -> (0 until a.length()).map { a.getString(it) } } ?: listOf("<all_urls>")
            val js = s.optJSONArray("js")?.let { a -> (0 until a.length()).joinToString("\n;\n") { files[a.getString(it)] ?: error("Nav faila ${a.getString(it)}") } } ?: ""
            val css = s.optJSONArray("css")?.let { a -> (0 until a.length()).joinToString("\n") { files[a.getString(it)] ?: error("Nav faila ${a.getString(it)}") } } ?: ""
            scripts += Script(matches, js, css, s.optString("run_at", "document_end"), s.optBoolean("all_frames", false))
        }
        val perms = m.optJSONArray("permissions")?.let { a -> (0 until a.length()).map { a.getString(it) } } ?: emptyList()
        // Iebūvēto paplašinājumu nosaukumi/apraksti ir latviski – tulko tos
        fun loc(s: String) = if (builtin) tr(s) else msg(s)
        return Ext(id, loc(m.optString("name", id)), m.optString("version", "1.0"), loc(m.optString("description")),
            m.optString("author"), if (action.isEmpty()) perms else emptyList(), scripts, builtin, action)
    }

    // ---------- Instalēšana no .zip ----------

    class Pending(val ext: Ext, val files: Map<String, ByteArray>)

    /** Nolasa un pārbauda .zip (bez instalēšanas) – lietotājs vispirms redz, ko paplašinājums dara. */
    fun read(ctx: Context, uri: Uri): Pending = read(ctx.contentResolver.openInputStream(uri) ?: error(tr("Nevar atvērt failu")))

    fun read(input: java.io.InputStream): Pending {
        val files = HashMap<String, ByteArray>()
        var total = 0
        input.use { inp ->
            ZipInputStream(inp).use { z ->
                while (true) {
                    val e = z.nextEntry ?: break
                    if (e.isDirectory) continue
                    var name = e.name.replace('\\', '/')
                    // zip-slip aizsardzība
                    require(!name.startsWith("/") && !name.split('/').contains("..")) { tr("Nederīgs faila ceļš: {0}", name) }
                    val bytes = z.readBytes()
                    total += bytes.size
                    require(total <= MAX_ZIP) { tr("Paplašinājums ir pārāk liels (maks. 5 MB)") }
                    files[name] = bytes
                }
            }
        }
        // ja viss ir vienā mapē (zip ar virsmapi) – noņemam to
        if ("manifest.json" !in files) {
            val root = files.keys.firstOrNull { it.endsWith("/manifest.json") }?.removeSuffix("manifest.json")
                ?: error(tr("Zip failā nav manifest.json"))
            val strip = files.filterKeys { it.startsWith(root) }.mapKeys { it.key.removePrefix(root) }
            files.clear(); files.putAll(strip)
        }
        val ext = parse(files.filterKeys { text(it) }.mapValues { String(it.value, Charsets.UTF_8) }, builtin = false)
        require(all.none { it.id == ext.id && it.builtin }) { tr("Šāds iebūvēts paplašinājums jau ir") }
        return Pending(ext, files)
    }

    fun install(ctx: Context, p: Pending) {
        val d = File(dir(ctx), p.ext.id)
        d.deleteRecursively()
        p.files.forEach { (name, bytes) -> File(d, name).apply { parentFile?.mkdirs(); writeBytes(bytes) } }
        setEnabled(ctx, p.ext.id, true)
        load(ctx)
    }

    fun remove(ctx: Context, id: String) {
        File(dir(ctx), id).deleteRecursively()
        prefs(ctx).edit().remove("on_$id").remove("st_$id").apply()
        load(ctx)
    }

    // ---------- Skripta iesaiņošana ----------

    // "<all_urls>" vai "*://*.delfi.lv/*" -> JS regex virkne
    private fun matchToRegex(m: String): String {
        if (m == "<all_urls>" || m == "*://*/*") return "^https?://"
        val sch = m.substringBefore("://", "*")
        val rest = m.substringAfter("://")
        val host = rest.substringBefore('/')
        val path = "/" + rest.substringAfter('/', "*")
        fun esc(s: String) = s.replace(Regex("[.+?^\${}()|\\[\\]\\\\]")) { "\\" + it.value }
        val schRe = if (sch == "*") "https?" else esc(sch)
        val hostRe = when {
            host == "*" -> "[^/]+"
            host.startsWith("*.") -> "(?:[^/]*\\.)?" + esc(host.substring(2))
            else -> esc(host)
        }
        val pathRe = esc(path).replace("*", ".*")
        return "^$schRe://$hostRe(?::\\d+)?$pathRe$"
    }

    private fun wrap(e: Ext): String {
        val sb = StringBuilder()
        e.scripts.forEach { s ->
            val res = JSONArray(s.matches.map { matchToRegex(it) }).toString()
            val body = StringBuilder()
            if (s.css.isNotBlank()) body.append("(function(){var st=document.createElement('style');st.textContent=")
                .append(JSONObject.quote(s.css))
                .append(";(document.head||document.documentElement).appendChild(st)})();\n")
            body.append(s.js)
            val run = if (s.runAt == "document_start") body.toString()
            else "if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',function(){$body});else{$body}"
            sb.append("(function(){")
                .append(if (!s.allFrames) "if(window.top!==window)return;" else "")
                .append("var __re=").append(res).append(";var __u=location.href;")
                .append("if(!__re.some(function(r){return new RegExp(r).test(__u)}))return;")
                .append("var brauzer={id:").append(JSONObject.quote(e.id))
                .append(",send:function(t,d){if(typeof BzExt!=='undefined')BzExt.postMessage(JSON.stringify({ext:this.id,t:t,d:d}))}};")
                .append(if (e.action.isEmpty()) "" else "(window.__bzx=window.__bzx||{})[" + JSONObject.quote(e.action) + "]=1;var __st=/*ST*/{};var chrome={storage:{local:{get:function(k,cb){var r={};(typeof k==='string'?[k]:k||Object.keys(__st)).forEach(function(x){if(x in __st)r[x]=__st[x]});cb(r)},set:function(o){Object.assign(__st,o);brauzer.send('store',o)}}}};")
                .append("try{").append(run).append("\n}catch(err){console.error('[").append(e.id).append("]',err)}")
                .append("})();\n")
        }
        return sb.toString()
    }
}
