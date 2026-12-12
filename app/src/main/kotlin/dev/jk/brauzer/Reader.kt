package dev.jk.brauzer

import android.annotation.SuppressLint
import android.content.res.ColorStateList
import android.view.Gravity
import android.view.ViewGroup
import android.webkit.WebResourceRequest
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.webkit.WebViewCompat
import org.json.JSONObject
import org.json.JSONTokener

/**
 * Lasīšanas režīms: raksts bez reklāmām un izvēlnēm, "Lasi man priekšā" un "Lasīt vēlāk" (bezsaistē).
 */
object ReaderJs {
    /** Atrod rakstu lapā un atgriež tīru HTML (tikai droši tagi, bez skriptiem/atribūtiem) + rindkopu tekstus runai. */
    const val EXTRACT = """(function(){
var D=document;
function txt(e){return (e.innerText||e.textContent||'').replace(/\s+/g,' ').trim()}
var map=new Map();
D.querySelectorAll('p, pre, blockquote').forEach(function(p){var t=txt(p);if(t.length<40)return;var s=1+Math.min(t.length/100,3)+(t.split(',').length-1)*0.3;
 var par=p.parentElement;if(!par)return;map.set(par,(map.get(par)||0)+s);var gp=par.parentElement;if(gp)map.set(gp,(map.get(gp)||0)+s/2)});
var best=null,bs=0;
map.forEach(function(v,k){var c=(String(k.className)+' '+k.id).toLowerCase();
 if(/comment|footer|sidebar|related|promo|share|widget|teaser/.test(c))v*=0.3;
 if(/article|content|story|post|entry|text|body|main/.test(c))v*=1.25;
 if(k.tagName==='ARTICLE'||k.getAttribute('itemprop')==='articleBody')v*=1.4;
 if(v>bs){bs=v;best=k}});
if(!best)return JSON.stringify({ok:false});
function esc(s){return s.replace(/[&<>"]/g,function(c){return{'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c]})}
var KEEP=/^(P|H1|H2|H3|H4|H5|H6|UL|OL|LI|BLOCKQUOTE|PRE|FIGURE|FIGCAPTION|B|STRONG|EM|I|TABLE|THEAD|TBODY|TR|TD|TH|CODE|SUP|SUB)$/;
var SKIP=/^(SCRIPT|STYLE|NOSCRIPT|IFRAME|FORM|BUTTON|NAV|ASIDE|FOOTER|SVG|INPUT|SELECT|TEXTAREA|VIDEO|AUDIO|CANVAS|OBJECT|EMBED|HEADER)$/;
var JUNK=/share|social|related|comment|advert|promo|newsletter|banner|subscribe|cookie|paywall|teaser|recommend/;
function walk(n){
 if(n.nodeType===3)return esc(n.nodeValue);
 if(n.nodeType!==1)return '';
 var tg=n.tagName;if(SKIP.test(tg))return '';
 var cs=getComputedStyle(n);if(cs.display==='none'||cs.visibility==='hidden')return '';
 var c=(String(n.className)+' '+n.id).toLowerCase();if(tg!=='P'&&JUNK.test(c))return '';
 if(tg==='IMG'){var src=n.currentSrc||n.src||n.getAttribute('data-src')||'';if(!/^https?:/.test(src)||(n.naturalWidth||n.width)<140)return '';return '<img src="'+esc(src)+'">'}
 if(tg==='BR')return '<br>';
 var inner='';for(var k=n.firstChild;k;k=k.nextSibling)inner+=walk(k);
 if(tg==='A'){var h=n.href;return /^https?:/.test(h||'')&&inner.trim()?'<a href="'+esc(h)+'">'+inner+'</a>':inner}
 if(KEEP.test(tg)){var tl=tg.toLowerCase();if(!inner.replace(/<[^>]+>/g,'').trim()&&inner.indexOf('<img')<0)return '';return '<'+tl+'>'+inner+'</'+tl+'>'}
 if(/block|flex|grid|table|list-item/.test(cs.display))return inner.trim()?'<div>'+inner+'</div>':'';
 return inner}
var html=walk(best);
// Ievads (lead) bieži ir ārpus raksta teksta bloka – pievieno, ja tas ir pirms tā
var lead=null;D.querySelectorAll('[class*="lead" i],[class*="intro" i],[class*="summary" i],[class*="perex" i],[class*="excerpt" i],[class*="standfirst" i]').forEach(function(e){
 if(lead||best.contains(e)||e.contains(best))return;var t=txt(e);if(t.length<60||t.length>1500)return;
 if(!(e.compareDocumentPosition(best)&Node.DOCUMENT_POSITION_FOLLOWING))return;if(e.closest('nav,header,footer,aside,a'))return;lead=e});
if(lead)html='<p><b>'+esc(txt(lead))+'</b></p>'+html;
var meta=function(s){var m=D.querySelector(s);return m?(m.content||'').trim():''};
var title=meta('meta[property="og:title"]')||(D.querySelector('h1')?txt(D.querySelector('h1')):'')||D.title;
var site=meta('meta[property="og:site_name"]')||location.hostname.replace(/^www\./,'');
var by=meta('meta[name="author"]');
var hero=meta('meta[property="og:image"]');
var tmp=D.createElement('div');tmp.innerHTML=html;
var h1=tmp.querySelector('h1');if(h1&&txt(h1)===title)h1.remove();
var paras=[],i=0;
tmp.querySelectorAll('h1,h2,h3,h4,h5,h6,p,li,blockquote,pre,figcaption,td,div').forEach(function(e){
 if(e.querySelector('h1,h2,h3,h4,h5,h6,p,li,blockquote,pre,figcaption,td,div'))return;
 var t=(e.textContent||'').replace(/\s+/g,' ').trim();if(t.length<2)return;e.setAttribute('id','r'+i);paras.push(t);i++});
var words=paras.join(' ').split(' ').length;
if(words<120)return JSON.stringify({ok:false});
if(hero&&!tmp.querySelector('img'))tmp.insertAdjacentHTML('afterbegin','<img src="'+esc(hero)+'">');
return JSON.stringify({ok:true,title:title,site:site,by:by,lang:(D.documentElement.lang||'').slice(0,5),html:tmp.innerHTML,paras:[title].concat(paras),words:words});
})()"""
}

/** Pašlaik atvērtais raksts lasīšanas režīmā */
private var readerArticle: Article? = null
private var readerWeb: WebView? = null
private var readerPlay: ImageView? = null
private var readerStatus: TextView? = null

fun BrowserActivity.openReaderFromPage(t: Tab, then: ((Article) -> Unit)? = null) {
    val w = t.web ?: return
    if (!prefs.javascript) { toast(tr("Lasīšanas režīmam vajag ieslēgtu JavaScript")); return }
    w.evaluateJavascript(ReaderJs.EXTRACT) { res ->
        val str = runCatching { JSONTokener(res).nextValue() as? String }.getOrNull()
        val o = str?.let { runCatching { JSONObject(it) }.getOrNull() }
        if (o == null || !o.optBoolean("ok")) { toast(tr("Šajā lapā neatradu rakstu")); return@evaluateJavascript }
        val arr = o.getJSONArray("paras")
        val a = Article(t.url, o.optString("title"), o.optString("site"), o.optString("lang"),
            o.optString("html"), List(arr.length()) { arr.getString(it) }, o.optInt("words"),
            saved = if (t.incognito) null else store(t.base).savedByUrl(t.url))
        if (then != null) then(a) else openReader(a, t)
    }
}

/** Saglabā lapu "Lasīt vēlāk" (bez lasīšanas režīma atvēršanas). */
fun BrowserActivity.saveForLater(t: Tab) {
    if (t.incognito) { toast(tr("Inkognito cilnēs rakstus nesaglabā")); return }
    openReaderFromPage(t) { a ->
        store(t.base).saveArticle(a)
        toast(tr("Saglabāts lasīšanai vēlāk"))
    }
}

@SuppressLint("SetJavaScriptEnabled")
fun BrowserActivity.openReader(a: Article, from: Tab?) {
    popup?.dismiss()
    val p = pal
    val incog = from?.incognito == true
    var art = a
    readerArticle = a
    val body = FrameLayout(this)
    val w = WebView(this)
    if (multiProfile && from != null) runCatching { WebViewCompat.setProfile(w, profileName(from)) }
    w.settings.apply {
        javaScriptEnabled = true          // tikai mūsu izcelšanai; raksta HTML ir attīrīts no skriptiem
        textZoom = prefs.readerZoom
        cacheMode = WebSettings.LOAD_CACHE_ELSE_NETWORK   // bezsaistē attēli no kešatmiņas, ja ir
        allowFileAccess = false
        blockNetworkImage = Usage.quotaLevel(this@openReader) > 0 || liteLevel >= 1 && prefs.liteNoImages
    }
    w.setBackgroundColor(p.bg)
    w.webViewClient = object : WebViewClient() {
        override fun shouldOverrideUrlLoading(view: WebView, req: WebResourceRequest): Boolean {
            val u = req.url.toString()
            if (u.startsWith("http")) { closeReader(); newTab(u, incog, focus = false) }
            return true
        }
    }
    readerWeb = w
    w.loadDataWithBaseURL(a.url, readerHtml(a), "text/html", "utf-8", null)
    body.addView(w, FrameLayout.LayoutParams(-1, -1))

    // Apakšējā josla: A− A+  ·  ātrums  ·  ▶ Klausīties
    val bar = row().apply {
        setPadding(dp(8), dp(6), dp(8), dp(6))
        setBackgroundColor(p.bar)
        gravity = Gravity.CENTER_VERTICAL
        elevation = dp(4).toFloat()
    }
    fun txtBtn(s: String, onClick: () -> Unit) = label(s, p.text, 15f, bold = true).apply {
        gravity = Gravity.CENTER
        setPadding(dp(14), dp(10), dp(14), dp(10))
        background = ripple(0, withAlpha(p.text, 0x22), dp(8).toFloat())
        setOnClickListener { onClick() }
    }
    bar.addView(txtBtn("A−") { prefs.readerZoom = (prefs.readerZoom - 10).coerceAtLeast(70); w.settings.textZoom = prefs.readerZoom })
    bar.addView(txtBtn("A+") { prefs.readerZoom = (prefs.readerZoom + 10).coerceAtMost(220); w.settings.textZoom = prefs.readerZoom })
    lateinit var rate: TextView
    rate = txtBtn(rateLabel()) {
        val steps = floatArrayOf(0.8f, 1f, 1.2f, 1.4f, 1.7f)
        val i = steps.indexOfFirst { it >= prefs.ttsRate - 0.01f }.let { if (it < 0) 0 else it }
        prefs.ttsRate = steps[(i + 1) % steps.size]
        rate.text = rateLabel()
        Speech.setRate(prefs.ttsRate)
    }
    bar.addView(rate)
    val status = label("", p.dim, 12.5f).apply { gravity = Gravity.CENTER }
    readerStatus = status
    bar.addView(status, lp(0, -2, 1f))
    val play = ImageView(this).apply {
        setPadding(dp(12), dp(12), dp(12), dp(12))
        imageTintList = ColorStateList.valueOf(0xFFFFFFFF.toInt())
        background = rounded(p.accent, dp(24).toFloat())
        setOnClickListener { togglePlay(art, incog || from?.base == Mode.SECRET) }
    }
    readerPlay = play
    bar.addView(play, LinearLayout.LayoutParams(dp(48), dp(48)))
    val holder = column()
    holder.addView(body, lp(h = 0, weight = 1f))
    holder.addView(bar)

    val canSave = !incog
    val v = openPanel("reader", a.site.ifBlank { tr("Lasīšana") },
        if (!canSave) null else (if (a.saved != null) tr("Saglabāts ✓") else tr("Lasīt vēlāk")) to {
            val st = store(from?.base ?: mode)
            if (art.saved == null) {
                art = art.copy(saved = st.saveArticle(art)); readerArticle = art
                toast(tr("Saglabāts – atrodams izvēlnē \"Lasīt vēlāk\""))
            } else {
                st.deleteArticle(art.saved!!); art = art.copy(saved = null); readerArticle = art
                toast(tr("Noņemts no \"Lasīt vēlāk\""))
            }
            updateReaderAction(art)
        }, holder)
    v.tag = "reader"
    if (a.saved != null && a.done.not()) store(from?.base ?: mode).setArticleDone(a.saved, true)
    Speech.listener = { idx, playing -> runOnUiThread { onSpeech(idx, playing) } }
    onSpeech(if (Speech.isFor(a.url)) Speech.index else -1, Speech.isFor(a.url) && Speech.playing)
}

fun BrowserActivity.readerPlayNow(a: Article, from: Tab) = togglePlay(a, from.incognito || from.base == Mode.SECRET)

private fun BrowserActivity.rateLabel() = "${"%.1f".format(prefs.ttsRate).replace('.', ',')}×"

private fun BrowserActivity.updateReaderAction(a: Article) {
    val head = (panel as? ViewGroup)?.getChildAt(0) as? ViewGroup ?: return
    (head.getChildAt(head.childCount - 1) as? TextView)?.text = if (a.saved != null) tr("Saglabāts ✓") else tr("Lasīt vēlāk")
}

private fun BrowserActivity.togglePlay(a: Article, private: Boolean) {
    if (Speech.isFor(a.url) && Speech.playing) { Speech.pause(); return }
    if (Speech.isFor(a.url) && Speech.index >= 0) { Speech.resume(this); return }
    if (android.os.Build.VERSION.SDK_INT >= 33 &&
        checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED) {
        requestPermissions(arrayOf(android.Manifest.permission.POST_NOTIFICATIONS), 77)
    }
    readerStatus?.text = "Gatavojos…"
    Speech.start(this, a, private) { err ->
        runOnUiThread {
            readerStatus?.text = ""
            android.app.AlertDialog.Builder(this, dialogTheme())
                .setTitle(tr("Nav balss šai valodai"))
                .setMessage(err + tr("\n\nIestatījumos var izvēlēties citu runas sintēzi (piem. Google) un lejupielādēt balsi."))
                .setPositiveButton(tr("Atvērt iestatījumus")) { _, _ ->
                    runCatching { startActivity(android.content.Intent("com.android.settings.TTS_SETTINGS")) }
                        .onFailure { runCatching { startActivity(android.content.Intent(android.speech.tts.TextToSpeech.Engine.ACTION_INSTALL_TTS_DATA)) } }
                }
                .setNegativeButton(tr("Aizvērt"), null)
                .show()
        }
    }
}

private fun BrowserActivity.onSpeech(idx: Int, playing: Boolean) {
    readerPlay?.setImageResource(if (playing) R.drawable.ic_pause else R.drawable.ic_headphones)
    val a = readerArticle
    val total = a?.paras?.size ?: 0
    readerStatus?.text = when {
        idx >= 0 && total > 0 && Speech.isFor(a?.url) -> "${idx + 1} / $total"
        a != null -> tr("~{0} min", (a.words / 200).coerceAtLeast(1))
        else -> ""
    }
    if (idx >= 1 && Speech.isFor(a?.url)) readerWeb?.evaluateJavascript(
        "(function(){var o=document.querySelector('.bzhl');if(o)o.classList.remove('bzhl');var e=document.getElementById('r${idx - 1}');" +
            "if(e){e.classList.add('bzhl');" + (if (playing) "e.scrollIntoView({block:'center',behavior:'smooth'});" else "") + "}})()", null)
}

fun BrowserActivity.closeReader() {
    if (panel?.tag == "reader") closePanel()
}

/** Atstājot lasīšanas paneli, runa turpinās (fonā); notīra tikai UI saites. */
fun readerDetached() {
    readerWeb?.destroy(); readerWeb = null; readerPlay = null; readerStatus = null; readerArticle = null
    Speech.listener = null
}

private fun BrowserActivity.readerHtml(a: Article): String {
    val p = pal
    fun hex(c: Int) = String.format("#%06X", c and 0xFFFFFF)
    fun rgba(c: Int, a: Double) = "rgba(${(c shr 16) and 255},${(c shr 8) and 255},${c and 255},$a)"
    val ttl = a.title.replace("<", "&lt;")
    val words = (a.words / 200).coerceAtLeast(1)
    return """<!DOCTYPE html><html lang="${a.lang.replace("\"", "")}"><head><meta name="viewport" content="width=device-width,initial-scale=1">
<style>
body{margin:0;padding:18px 20px 60px;background:${hex(p.bg)};color:${hex(p.text)};font:18px/1.65 Georgia,'Noto Serif',serif;word-wrap:break-word}
h1.t{font:700 1.45em/1.25 system-ui,sans-serif;margin:6px 0 6px}
.m{color:${hex(p.dim)};font:13px system-ui,sans-serif;margin-bottom:22px}
h1,h2,h3,h4{font-family:system-ui,sans-serif;line-height:1.3}
img{max-width:100%;height:auto;border-radius:8px;display:block;margin:14px auto}
a{color:${hex(p.accent)}}
blockquote{margin:12px 0;padding:2px 14px;border-left:3px solid ${hex(p.accent)};color:${hex(p.dim)}}
pre{white-space:pre-wrap;font-size:.85em}
figcaption{font-size:.8em;color:${hex(p.dim)}}
table{border-collapse:collapse;font-size:.85em}td,th{border:1px solid ${hex(p.divider)};padding:4px}
.bzhl{background:${rgba(p.accent, 0.16)};border-radius:4px;box-shadow:0 0 0 5px ${rgba(p.accent, 0.16)}}
</style></head><body><h1 class="t" id="r-1">$ttl</h1><div class="m">${a.site.replace("<", "&lt;")} · ${tr("~{0} min lasīšana", words)}</div>${a.html}</body></html>"""
}

// ======================================================================
//  "Lasīt vēlāk" saraksts
// ======================================================================

fun BrowserActivity.openSaved() {
    popup?.dismiss()
    val p = pal
    val st = store(mode)
    val box = column().apply { setPadding(0, dp(4), 0, dp(24)) }
    val list = st.savedList()
    if (list.isEmpty()) box.addView(label(tr("Šeit būs raksti, ko saglabāsi lasīšanai vēlāk.\n\nAtver rakstu → izvēlne → \"Lasīt vēlāk\". Teksts ir pieejams arī bez interneta."), p.dim, 14f, lines = 0).apply {
        setPadding(dp(24), dp(32), dp(24), dp(24)); gravity = Gravity.CENTER
    })
    var doneHeader = false
    list.forEach { a ->
        if (a.done && !doneHeader) {
            doneHeader = true
            box.addView(label(tr("IZLASĪTS"), p.accent, 11f, bold = true).apply { setPadding(dp(16), dp(16), dp(16), dp(4)) })
        }
        val r = row().apply {
            setPadding(dp(16), dp(10), dp(6), dp(10))
            background = ripple(0, withAlpha(p.text, 0x22))
            setOnClickListener { st.loadArticle(a.saved!!)?.let { openReader(it, Tab(mode, false, it.url, it.title, false)) } }
        }
        r.addView(ImageView(this).apply { setImageResource(R.drawable.ic_article); imageTintList = ColorStateList.valueOf(if (a.done) p.dim else p.accent) },
            LinearLayout.LayoutParams(dp(20), dp(20)).apply { rightMargin = dp(14) })
        val col = column()
        col.addView(label(a.title.ifBlank { a.url }, if (a.done) p.dim else p.text, 14.5f, lines = 2))
        col.addView(label("${a.site} · " + tr("~{0} min", (a.words / 200).coerceAtLeast(1)), p.dim, 12f))
        r.addView(col, lp(0, -2, 1f))
        r.addView(iconView(R.drawable.ic_close, p.dim, 40, 11).apply {
            setOnClickListener { st.deleteArticle(a.saved!!); openSaved() }
        })
        box.addView(r)
    }
    openPanel("saved", tr("Lasīt vēlāk"), null, ScrollView(this).apply { addView(box) })
}
