package dev.jk.brauzer

import android.app.AlertDialog
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Color
import android.net.Uri
import android.view.Gravity
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import com.google.zxing.BarcodeFormat
import com.google.zxing.EncodeHintType
import com.google.zxing.qrcode.QRCodeWriter
import org.json.JSONObject

// ======================================================================
//  QR kodi: saites kopīgošana starp ierīcēm (arī ar datora Brauzer).
//  Saitei var būt vieta lapā – teksta fragments (#:~:text=…, tīmekļa standarts).
// ======================================================================

/** Iezīmētais teksts vai teksts, kas redzams ekrāna augšā (tas pats, kas datora versijā). */
private const val SNIPPET_JS = """(function(){
function enc(s){return encodeURIComponent(s).replace(/-/g,'%2D').replace(/,/g,'%2C').replace(/&/g,'%26');}
function words(s){return s.replace(/\s+/g,' ').trim().split(' ').filter(Boolean);}
var sel=(getSelection()+'').trim();
if(sel){var w=words(sel);if(w.length<=8)return {f:'text='+enc(w.join(' ')),sel:1};return {f:'text='+enc(w.slice(0,4).join(' '))+','+enc(w.slice(-4).join(' ')),sel:1};}
if(scrollY<150||!document.body)return {f:''};
var xs=[.5,.4,.6,.3,.7];
for(var y=.1;y<.7;y+=.04)for(var k=0;k<xs.length;k++){
 var el=document.elementFromPoint(innerWidth*xs[k],innerHeight*y);
 while(el&&el!==document.body&&!/^(P|LI|H[1-6]|TD|TH|BLOCKQUOTE|DD|DT|FIGCAPTION|PRE)$/.test(el.tagName))el=el.parentElement;
 if(!el||el===document.body)continue;
 var cs=getComputedStyle(el);if(cs.position=='fixed'||cs.position=='sticky')continue;
 var w=words((el.innerText||'').split('\n')[0]);if(w.length>=4)return {f:'text='+enc(w.slice(0,6).join(' '))};}
return {f:''};
})()"""

fun qrBitmap(text: String, size: Int): Bitmap {
    val m = QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, size, size, mapOf(EncodeHintType.MARGIN to 1))
    val px = IntArray(m.width * m.height) { i -> if (m.get(i % m.width, i / m.width)) Color.BLACK else Color.WHITE }
    return Bitmap.createBitmap(px, m.width, m.height, Bitmap.Config.ARGB_8888)
}

/** Parāda lapas saiti kā QR kodu (otrs telefons vai dators to noskenē). */
fun BrowserActivity.shareQr(t: Tab) {
    if (isInternal(t.url)) return
    val web = t.web
    if (web == null) { showQr(t, t.url.substringBefore(":~:").trimEnd('#'), "", false); return }
    web.evaluateJavascript(SNIPPET_JS) { res ->
        val o = runCatching { JSONObject(res) }.getOrNull()
        showQr(t, t.url.substringBefore(":~:").trimEnd('#'), o?.optString("f") ?: "", o?.has("sel") == true)
    }
}

private fun BrowserActivity.showQr(t: Tab, base: String, frag: String, fromSel: Boolean) {
    val p = pal
    var place = frag.isNotEmpty()
    fun url() = if (place && frag.isNotEmpty()) base + (if ('#' in base) ":~:" else "#:~:") + frag else base
    val box = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(dp(20), dp(12), dp(20), 0); gravity = Gravity.CENTER_HORIZONTAL }
    val img = ImageView(this).apply { setBackgroundColor(Color.WHITE); setPadding(dp(8), dp(8), dp(8), dp(8)) }
    val side = (resources.displayMetrics.widthPixels * 0.62).toInt()
    box.addView(img, LinearLayout.LayoutParams(side, side))
    val txt = TextView(this).apply { textSize = 12f; setTextColor(p.dim); maxLines = 3; setPadding(0, dp(10), 0, 0) }
    fun render() { val u = url(); img.setImageBitmap(qrBitmap(u, 600)); txt.text = u }
    if (frag.isNotEmpty()) {
        @Suppress("DEPRECATION")
        val sw = android.widget.Switch(this).apply {
            text = if (fromSel) tr("Ar iezīmēto tekstu") else tr("Ar vietu lapā")
            setTextColor(p.text); isChecked = true; setPadding(0, dp(12), 0, 0)
            setOnCheckedChangeListener { _, v -> place = v; render() }
        }
        box.addView(sw, LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT))
    }
    box.addView(txt, LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT))
    render()
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Kopīgot ar QR kodu"))
        .setView(box)
        .setPositiveButton(tr("Kopīgot…")) { _, _ ->
            startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).apply { type = "text/plain"; putExtra(Intent.EXTRA_TEXT, url()); putExtra(Intent.EXTRA_SUBJECT, t.title) }, null))
        }
        .setNeutralButton(tr("Kopēt saiti")) { _, _ ->
            getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("url", url())); toast(tr("Saite nokopēta"))
        }
        .setNegativeButton(tr("Aizvērt"), null)
        .show()
}

/** Skenē QR ar Google Play pakalpojumu skeneri (nevajag kameras atļauju – attēls Brauzer nesasniedz). */
fun BrowserActivity.scanQr() {
    val opts = GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).enableAutoZoom().build()
    GmsBarcodeScanning.getClient(this, opts).startScan()
        .addOnSuccessListener { openScanned(it.rawValue ?: "") }
        .addOnFailureListener { toast(tr("Skeneris nav pieejams: {0}", it.message ?: "")) }
}

private fun BrowserActivity.openScanned(text: String) {
    val s = text.trim()
    if (s.startsWith("http://", true) || s.startsWith("https://", true)) {
        newTab(s, cur?.incognito == true)
        return
    }
    if (s.isEmpty()) return
    if (Sync.isPairCode(s)) { joinSync(s); return }
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("QR kodā ir teksts"))
        .setMessage(s)
        .setPositiveButton(tr("Kopēt")) { _, _ -> getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("qr", s)); toast(tr("Nokopēts")) }
        .setNegativeButton(tr("Aizvērt"), null)
        .show()
}

/** Teksta fragmenta sākums no saites (#:~:text=[prefix-,]sākums[,beigas][,-sufikss]) */
fun textFragment(url: String): String? {
    val d = url.substringAfter(":~:", "").takeIf { it.isNotEmpty() } ?: return null
    val v = d.split('&').firstOrNull { it.startsWith("text=") }?.removePrefix("text=") ?: return null
    val parts = v.split(',').filter { !it.endsWith("-") && !it.startsWith("-") }
    return parts.firstOrNull()?.let { Uri.decode(it) }?.takeIf { it.isNotBlank() }
}

/** Ja WebView pats neaizritināja līdz teksta fragmentam – atrod un iezīmē to. */
fun findTextJs(s: String) = "(function(s){setTimeout(function(){if(scrollY>40||!window.find)return;" +
    "if(window.find(s,false,false,true)){var g=getSelection();if(g.rangeCount){var r=g.getRangeAt(0).getBoundingClientRect();scrollBy(0,r.top-innerHeight/3);}}},700)})(" +
    JSONObject.quote(s) + ")"
