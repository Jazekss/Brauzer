package dev.jk.brauzer

import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.provider.MediaStore
import android.webkit.WebView
import androidx.webkit.JavaScriptReplyProxy
import androidx.webkit.WebViewCompat
import org.json.JSONArray
import org.json.JSONObject
import java.security.SecureRandom
import java.util.WeakHashMap
import java.util.concurrent.Executors

/**
 * Paplašinājumi ar manifesta lauku "brauzer_vault": kods un dati glabājas šifrēti datubāzē (Store.vault*), nevis failos.
 * Android WebView nav izolētas pasaules, tāpēc tilts (BzV) dokumenta sākumā – pirms lapas skriptiem – tiek paņemts un no lapas izdzēsts,
 * un katrai ziņai vajag atslēgu, ko zina tikai paplašinājuma kods. Ja tiltu izdzēst neizdodas, paplašinājums nedarbojas.
 * Datus sinhronizē kolekcija s.ext – tikai pievienojot un mainot (tas pats, kas Windows VaultExt.cs).
 */
object VaultExt {
    class Script(val hosts: List<String>, val js: String, val css: String, val main: Boolean)
    class Ext(val id: String, val name: String, val version: String, val description: String, val action: String, val home: String,
              val scripts: List<Script>, val files: Map<String, String>, var on: Boolean)

    private const val MAX_VALUE = 200_000
    private val pool = Executors.newSingleThreadExecutor()
    private val ui = Handler(Looper.getMainLooper())
    @Volatile private var all: List<Ext>? = null
    /** Mainās līdz ar datiem – sinhronizācija tos pārlasa tikai tad */
    @Volatile var rev = 1L; private set
    private val live = WeakHashMap<WebView, Pair<String, JavaScriptReplyProxy>>()
    /** Cilne, kurā pēc ielādes jāpalaiž paplašinājuma darbība */
    private var pending = -1L

    private fun st(a: BrowserActivity) = a.store(Mode.SECRET)

    fun isVault(files: Map<String, ByteArray>) =
        runCatching { JSONObject(String(files["manifest.json"]!!, Charsets.UTF_8)).optBoolean("brauzer_vault") }.getOrDefault(false)

    fun list(a: BrowserActivity): List<Ext> {
        all?.let { return it }
        val out = ArrayList<Ext>()
        val rows = runCatching { st(a).vaultAll() }.getOrNull() ?: return out // glabātava īslaicīgi nav pieejama – nākamreiz mēģina vēlreiz
        for ((k, v) in rows) if (k.first.isEmpty()) runCatching {
            val o = JSONObject(v); val f = o.getJSONObject("files")
            out += parse(f.keys().asSequence().associateWith { f.getString(it) }, o.optBoolean("on", true))
        }
        all = out
        return out
    }

    private fun parse(files: Map<String, String>, on: Boolean): Ext {
        val m = JSONObject(files["manifest.json"] ?: error("manifest.json"))
        fun strs(a: JSONArray?) = if (a == null) emptyList() else (0 until a.length()).map { a.getString(it) }
        fun src(a: JSONArray?) = strs(a).joinToString("\n;\n") { files[it] ?: error(it) }
        val cs = m.optJSONArray("content_scripts") ?: JSONArray()
        val scripts = (0 until cs.length()).map { cs.getJSONObject(it) }.map { s ->
            // tikai vietnes ("*://*.piemers.lv/*"); ceļš vienmēr ir /*
            val hosts = strs(s.optJSONArray("matches")).map { it.substringAfter("://").substringBefore('/').lowercase() }.filter { it.isNotEmpty() && it != "*" }
            Script(hosts, src(s.optJSONArray("js")), strs(s.optJSONArray("css")).joinToString("\n") { files[it] ?: error(it) }, s.optString("world") == "MAIN")
        }
        return Ext(m.getString("id"), m.optString("name"), m.optString("version"), m.optString("description"), m.optString("brauzer_action"), m.optString("brauzer_home"), scripts, files, on)
    }

    private fun write(a: BrowserActivity, e: Ext) =
        st(a).vaultPut("", mapOf(e.id to JSONObject().put("on", e.on).put("files", JSONObject(e.files)).toString()))

    /** Uzstāda vai atjaunina; iepriekšējie dati paliek. Fona pavedienā. */
    fun install(a: BrowserActivity, files: Map<String, ByteArray>) {
        val e = parse(files.filterKeys { it.substringAfterLast('.') in setOf("js", "css", "json") }.mapValues { String(it.value, Charsets.UTF_8) }, true)
        write(a, e)
        all = list(a).filter { it.id != e.id } + e
    }
    fun set(a: BrowserActivity, e: Ext, on: Boolean) { e.on = on; write(a, e) }
    /** Noņem kodu; saglabātie dati paliek (uzstādot vēlreiz, tie ir atpakaļ) */
    fun remove(a: BrowserActivity, e: Ext) { st(a).vaultDelete("", e.id); all = list(a).filter { it.id != e.id } }

    // ---------- Darbība lapā ----------

    private fun match(host: String, p: String) = if (p.startsWith("*.")) host == p.substring(2) || host.endsWith(p.substring(1)) else host == p
    private fun matches(e: Ext, url: String): Boolean {
        val u = Uri.parse(url); val h = u.host?.lowercase() ?: return false
        return (u.scheme == "https" || u.scheme == "http") && e.scripts.any { s -> s.hosts.any { match(h, it) } }
    }

    /** Pieslēdz cilnes WebView (izsauc installExtScripts – arī pēc uzstādīšanas un ieslēgšanas) */
    fun attach(a: BrowserActivity, w: WebView, t: Tab) {
        runCatching { WebViewCompat.removeWebMessageListener(w, "BzV") }
        live.remove(w)
        if (t.base != Mode.SECRET || t.incognito) return
        val e = list(a).firstOrNull { it.on } ?: return // pagaidām viens vienlaikus: tilts ir viens
        val rules = e.scripts.flatMap { it.hosts }.flatMap { listOf("https://$it", "http://$it") }.toSet() // dažas vietnes joprojām strādā tikai ar http
        if (rules.isEmpty()) return
        val key = ByteArray(16).also { SecureRandom().nextBytes(it) }.joinToString("") { "%02x".format(it) }
        runCatching {
            WebViewCompat.addWebMessageListener(w, "BzV", rules) { view, msg, _, isMain, reply -> if (isMain) onMessage(a, t, view, e, key, msg.data ?: "", reply) }
            t.extScripts += WebViewCompat.addDocumentStartJavaScript(w, code(e, key), rules)
        }
    }

    private fun onMessage(a: BrowserActivity, t: Tab, w: WebView, e: Ext, key: String, data: String, reply: JavaScriptReplyProxy) {
        val o = runCatching { JSONObject(data) }.getOrNull() ?: return
        if (o.optString("key") != key || !e.on) return
        live[w] = e.id to reply
        if (pending == t.id) { pending = -1; post(w, e) }
        val i = o.optInt("i")
        fun send(s: String) = ui.post { runCatching { reply.postMessage(s) } }
        pool.execute {
            runCatching {
                when (o.optString("op")) {
                    "get" -> send("{\"i\":$i,\"ok\":1,\"v\":${get(a, e.id, o.opt("k"))}}")
                    "set" -> {
                        put(a, e.id, o.getJSONObject("o"))
                        send("{\"i\":$i,\"ok\":1}") // tikai pēc ieraksta diskā
                        ui.post { notifyAll(e.id); Sync.touchSoon(a) }
                    }
                    "save" -> { save(a, o.getString("name"), o.getString("text")); send("{\"i\":$i,\"ok\":1}"); ui.post { a.toast(tr("Lejupielādes") + ": " + o.getString("name")) } }
                    else -> error("op")
                }
            }.onFailure { send("{\"i\":$i,\"ok\":0,\"e\":\"store\"}") }
        }
    }

    private fun get(a: BrowserActivity, ext: String, k: Any?): String {
        val d = st(a).vaultAll()
        val keys: Collection<String> = when (k) {
            is String -> listOf(k)
            is JSONArray -> (0 until k.length()).map { k.getString(it) }.distinct()
            else -> d.keys.filter { it.first == ext }.map { it.second }
        }
        return keys.mapNotNull { n -> d[ext to n]?.let { JSONObject.quote(n) + ":" + it } }.joinToString(",", "{", "}")
    }

    /** Vērtības pienāk jau kā JSON teksts – glabā un sinhronizē bez izmaiņām */
    private fun put(a: BrowserActivity, ext: String, o: JSONObject) {
        val m = o.keys().asSequence().associateWith { o.getString(it) }
        require(m.all { (k, v) -> k.length in 1..500 && '\n' !in k && v.length <= MAX_VALUE })
        st(a).vaultPut(ext, m)
        rev++
    }

    private fun save(ctx: Context, name: String, text: String) {
        val r = ctx.contentResolver
        val u = r.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, ContentValues().apply {
            put(MediaStore.Downloads.DISPLAY_NAME, name.replace(Regex("[^\\w.-]"), "_")); put(MediaStore.Downloads.MIME_TYPE, "application/json"); put(MediaStore.Downloads.IS_PENDING, 1)
        }) ?: error("insert")
        r.openOutputStream(u)!!.use { it.write(text.toByteArray(Charsets.UTF_8)) }
        r.update(u, ContentValues().apply { put(MediaStore.Downloads.IS_PENDING, 0) }, null, null)
    }

    private fun notifyAll(ext: String? = null) =
        live.values.toList().forEach { (id, r) -> if (ext == null || id == ext) runCatching { r.postMessage("{\"ev\":\"changed\"}") } }

    private fun post(w: WebView, e: Ext) = w.evaluateJavascript("window.postMessage({bzExtAction:${JSONObject.quote(e.action)}},'*')", null)

    /** Paplašinājuma poga: darbojas atvērtajā lapā; ja tā nav paplašinājuma vietne – atver to jaunā cilnē */
    fun run(a: BrowserActivity, e: Ext) {
        a.closePanel()
        val t = a.cur
        if (t != null && t.base == Mode.SECRET && t.web != null && matches(e, t.url)) { post(t.web!!, e); return }
        if (a.mode == Mode.SECRET && matches(e, e.home)) pending = a.newTab(e.home, false, focus = false).id
    }

    // ---------- Sinhronizācija (atslēga: paplašinājums + "\n" + atslēga) ----------

    fun snap(a: BrowserActivity): Map<String, JSONObject> =
        st(a).vaultAll().filterKeys { it.first.isNotEmpty() }.entries.associate { (k, v) -> (k.first + "\n" + k.second) to JSONObject().put("x", v) }

    fun apply(a: BrowserActivity, items: List<Pair<String, JSONObject>>) {
        items.filter { (k, v) -> k.indexOf('\n') > 0 && runCatching { org.json.JSONTokener(v.getString("x")).nextValue() }.isSuccess }
            .groupBy { it.first.substringBefore('\n') }
            .forEach { (ext, l) -> st(a).vaultPut(ext, l.associate { (k, v) -> k.substringAfter('\n') to v.getString("x") }) }
        rev++
        ui.post { notifyAll() }
    }

    private fun code(e: Ext, key: String): String {
        fun hosts(s: Script) = JSONArray(s.hosts).toString()
        val main = e.scripts.filter { it.main }.joinToString("\n") { "if(on(${hosts(it)}))(function(){\n${it.js}\n})();" }
        val iso = e.scripts.filter { !it.main }.joinToString("\n") { "if(on(${hosts(it)}))(function(){\ncss(${JSONObject.quote(it.css)});\n${it.js}\n})();" }
        return SHIM.replace("/*KEY*/", key).replace("/*CODE*/", main + "\n" + iso)
    }

    /** chrome.storage.local un onChanged tāpat kā datorā; brauzer.save – faila saglabāšana (blob: lejupielāde WebView nestrādā) */
    private const val SHIM = """
(function(){
var P=window.BzV;
if(!P||window.top!==window)return;
if(!delete window.BzV||window.BzV)return;
var parse=JSON.parse,str=JSON.stringify,own=Object.getOwnPropertyDescriptor;
var pend={},n=0,subs=[],rt={};
// WebView te padod nevis MessageEvent, bet vienkāršu objektu {data}
P.onmessage=function(ev){var m=parse(own(ev,'data').value);if(m.ev==='changed'){subs.forEach(function(f){f()});return}var f=pend[m.i];if(f){delete pend[m.i];f(m)}};
function ask(o){return new Promise(function(r){o.i=++n;o.key='/*KEY*/';pend[o.i]=r;P.postMessage(str(o))})}
function back(m,cb,a){if(!m.ok)rt.lastError={message:m.e||'store'};try{cb.apply(null,a)}finally{delete rt.lastError}}
var chrome={runtime:rt,storage:{local:{
 get:function(k,cb){ask({op:'get',k:k===undefined?null:k}).then(function(m){back(m,cb,[m.v||{}])})},
 set:function(o,cb){var t={};for(var k in o)t[k]=str(o[k]);ask({op:'set',o:t}).then(function(m){back(m,cb||function(){},[])})}
},onChanged:{addListener:function(f){subs.push(f)}}}};
var brauzer={save:function(name,text){return ask({op:'save',name:name,text:text})}};
function on(l){var h=location.hostname;return l.some(function(p){return p.indexOf('*.')===0?h===p.slice(2)||h.endsWith(p.slice(1)):h===p})}
function css(t){if(t)try{var s=new CSSStyleSheet();s.replaceSync(t);document.adoptedStyleSheets=[...document.adoptedStyleSheets,s]}catch(e){}}
function run(){try{
/*CODE*/
}catch(e){console.error(e)}}
if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',run);else run();
})();
"""
}
