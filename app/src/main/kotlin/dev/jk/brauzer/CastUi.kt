package dev.jk.brauzer

import android.app.AlertDialog
import android.net.Uri
import android.webkit.CookieManager
import org.json.JSONObject
import kotlin.concurrent.thread

/** Straumēšana uz TV (Android): ierīces izvēle, video no lapas, pults paziņojumā */

fun BrowserActivity.pickCastDevice(done: (CastDevice) -> Unit) {
    toast(tr("Meklē TV tīklā…"))
    CastDiscovery.find(this) { list ->
        if (list.isEmpty()) { toast(tr("TV netika atrasts. Pārbaudi, vai TV ir ieslēgts un vienā tīklā ar datoru.")); return@find }
        val last = getSharedPreferences("cast", android.content.Context.MODE_PRIVATE).getString("device", "")
        val sorted = list.sortedBy { it.id != last }
        AlertDialog.Builder(this).setTitle(tr("Straumēt uz TV"))
            .setItems(sorted.map { it.name }.toTypedArray()) { _, i -> done(sorted[i]) }
            .setNegativeButton(tr("Atcelt"), null).show()
    }
}

/** Ziņa no pogas video stūrī: tieša video adrese vai lapā atrastā straume */
fun BrowserActivity.onCastMessage(t: Tab, data: String) {
    val o = runCatching { JSONObject(data) }.getOrNull() ?: return
    val src = o.optString("src"); val title = o.optString("title")
    if (o.optString("t") == "m3u8") {
        // atskaņotāja HLS saraksts bez .m3u8 adresē
        if (!mediaSniff || !src.startsWith("http")) return
        runOnUiThread { if (visibleMedia(t).none { it.kind == "hls" }) addMedia(t, src, "hls", "", fromNet = true) }
        return
    }
    runOnUiThread {
        if (t !== cur) return@runOnUiThread
        var url = src
        var kind = if (src.substringBefore('?').endsWith(".m3u8", true)) "hls" else "video"
        if (!src.startsWith("http")) {
            val items = visibleMedia(t)
            val best = items.firstOrNull { it.kind == "hls" } ?: items.firstOrNull { it.kind == "video" }
            if (best == null) { toast(tr("Šim video neatradu adresi straumēšanai. Palaid video un mēģini vēlreiz.")); return@runOnUiThread }
            url = best.url; kind = best.kind
        }
        castMedia(t, url, kind, title.ifBlank { t.title })
    }
}

fun BrowserActivity.castMedia(t: Tab, url: String, kind: String, title: String) {
    pickCastDevice { dev ->
        val cookie = CookieManager.getInstance().getCookie(url) ?: ""
        val ua = t.web?.settings?.userAgentString ?: ""
        val page = t.url
        toast(tr("Savienojas ar {0}…", dev.name))
        thread {
            val ct = CastRelay.probe(url, page, cookie, ua)
            if (ct.startsWith("text/html", true)) {
                runOnUiThread { t.media.remove(url); updateMediaButton(); toast(tr("Šī adrese nav video – vietne atdod HTML lapu. Palaid video lapā un mēģini vēlreiz.")) }
                return@thread
            }
            val k = if (ct.contains("mpegurl", true)) "hls" else kind
            CastService.session?.stop()
            val s = CastSession(dev, applicationContext)
            try {
                s.start(CastRelay.forUrl(dev.host, url, page, cookie, ua), CastRelay.contentType(url, k), title, false)
            } catch (e: Exception) {
                s.close(); CastRelay.stop()
                runOnUiThread { toast(tr("Neizdevās straumēt uz {0}: {1}", dev.name, e.message ?: "")) }
                return@thread
            }
            runOnUiThread {
                getSharedPreferences("cast", android.content.Context.MODE_PRIVATE).edit().putString("device", dev.id).apply()
                CastService.start(this, s)
                // video telefonā apstājas – citādi skan abās vietās
                t.web?.evaluateJavascript("window.__bzCastPause?window.__bzCastPause():document.querySelectorAll('video,audio').forEach(function(v){v.pause()})", null)
                toast(tr("Straumē uz {0}", dev.name) + " · " + tr("pults paziņojumos"))
            }
        }
    }
}
