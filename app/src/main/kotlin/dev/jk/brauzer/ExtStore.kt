package dev.jk.brauzer

import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

/**
 * Paplašinājumu veikals telefonā (jkdizains.lv/apps/brauzer/extensions). Ziņas pieņem tikai no šīs vietnes (BzStore).
 * Lapa var tikai palūgt uzstādīt: Brauzer pats lejupielādē no jkdizains.lv, pārbauda SHA-256 un jautā lietotājam.
 */
object ExtStore {
    const val URL = "https://jkdizains.lv/apps/brauzer/extensions/"
    private const val MAX = 5 * 1024 * 1024
    private val hosts = setOf("jkdizains.lv", "www.jkdizains.lv")
    private fun trusted(u: URL) = u.protocol == "https" && u.host in hosts

    fun installed(): JSONObject = JSONObject().apply { Extensions.all.filter { it.action.isNotEmpty() }.forEach { put(it.action, it.version) } }

    fun download(url: String, sha: String): ByteArray {
        var u = URL(url)
        for (hop in 0 until 4) {
            require(trusted(u)) { tr("Nederīgs paplašinājums") }
            val c = (u.openConnection() as HttpURLConnection).apply { connectTimeout = 15_000; readTimeout = 30_000; instanceFollowRedirects = false }
            try {
                val code = c.responseCode
                if (code in 300..399) { u = URL(u, c.getHeaderField("Location") ?: error("HTTP $code")); continue }
                require(code == 200) { "HTTP $code" }
                val out = ByteArrayOutputStream(); val buf = ByteArray(16_384)
                c.inputStream.use { i -> while (true) { val n = i.read(buf); if (n < 0) break; out.write(buf, 0, n); require(out.size() <= MAX) { tr("Paplašinājums ir pārāk liels (maks. 5 MB)") } } }
                val data = out.toByteArray()
                val got = MessageDigest.getInstance("SHA-256").digest(data).joinToString("") { "%02x".format(it) }
                require(got == sha) { tr("Faila kontrolsumma nesakrīt – paplašinājums netika uzstādīts") }
                return data
            } finally { c.disconnect() }
        }
        error("HTTP 3xx")
    }
}

fun BrowserActivity.onStoreMessage(t: Tab, data: String) {
    val o = runCatching { JSONObject(data) }.getOrNull() ?: return
    val cb = o.optInt("cb")
    fun reply(r: JSONObject) = runOnUiThread { t.web?.evaluateJavascript("window.brauzer&&brauzer._done&&brauzer._done($cb,$r)", null) }
    fun fail(e: String?) = reply(JSONObject().put("ok", false).put("error", e ?: ""))
    fun done() = reply(JSONObject().put("ok", true).put("installed", ExtStore.installed()))
    when (o.optString("t")) {
        "extlist" -> done()
        "extinstall" -> {
            val id = o.optString("id"); val sha = o.optString("sha256").lowercase()
            if (!Regex("^[a-z0-9][a-z0-9-]{1,40}$").matches(id) || !Regex("^[0-9a-f]{64}$").matches(sha)) return fail(tr("Nederīgs paplašinājums"))
            Thread {
                runCatching { Extensions.read(ExtStore.download(o.optString("url"), sha).inputStream()).also { require(it.ext.action == id) { tr("Nederīgs paplašinājums") } } }
                    .onFailure { fail(it.message) }
                    .onSuccess { p -> runOnUiThread { confirmInstall(p) { ok, err -> if (ok) done() else if (err != null) fail(err) else reply(JSONObject().put("ok", false).put("cancelled", true)) } } }
            }.start()
        }
    }
}

/** Palaiž veikala rīku pašreizējā lapā (tāpat kā poga Windows versijā) */
fun BrowserActivity.runExtAction(e: Extensions.Ext) {
    val t = cur ?: return
    if (isInternal(t.url)) { toast(tr("Vispirms atver lapu, kurā rīku lietot")); return }
    closePanel()
    // lapa atvērta pirms uzstādīšanas: rīka kods tajā vēl nav – ieliek tagad
    t.web?.evaluateJavascript("if(!(window.__bzx||{})[${JSONObject.quote(e.action)}]){${Extensions.code(this, e)}}", null)
    t.web?.evaluateJavascript("window.postMessage({bzExtAction:${JSONObject.quote(e.action)}},'*')", null)
}
