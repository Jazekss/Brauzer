package dev.jk.brauzer

import android.app.AlertDialog
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Typeface
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.view.View
import android.webkit.WebView
import android.widget.CheckBox
import android.widget.EditText
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.webkit.JavaScriptReplyProxy
import org.json.JSONObject
import org.json.JSONTokener

/** Īpašs "noteikums": atbloķēt lapas ritināšanu (pēc lielas uznirstošās loga paslēpšanas). */
const val UNLOCK_SCROLL = "::unlock-scroll"

/** ScrollView ar maksimālo augstumu (ieteikumu sarakstam: redzami ~5, pārējie ritināmi). */
class MaxHeightScrollView(ctx: Context, private val maxH: Int) : ScrollView(ctx) {
    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        super.onMeasure(widthMeasureSpec, MeasureSpec.makeMeasureSpec(maxH, MeasureSpec.AT_MOST))
    }
}

// ======================================================================
//  Saziņa ar lapas skriptu (kosmētiskā bloķēšana, uznirstošie logi, iezīmētājs)
// ======================================================================

fun BrowserActivity.onCoreMessage(t: Tab, d: String, origin: Uri, isMain: Boolean, reply: JavaScriptReplyProxy) {
    if (d.isEmpty()) return
    val host = origin.host ?: return
    val blocking = prefs.adBlock && !t.siteOff
    when (d[0]) {
        'i' -> {
            val user = if (isMain) hostChain(host).let { if (it.isEmpty()) emptyList() else store(t.base).rulesFor(host) } else emptyList()
            val sels = user.filter { it != UNLOCK_SCROLL }
            val sb = StringBuilder()
            if (blocking) sb.append(Filters.initialCss(host, sels))
            else if (sels.isNotEmpty()) sb.append(":is(").append(sels.joinToString(",")).append("){display:none!important}")
            if (UNLOCK_SCROLL in user) sb.append("html,body{overflow:auto!important}")
            if (sb.isNotEmpty()) reply.postMessage("c$sb")
            if (blocking) reply.postMessage("s")
            if (isMain && blocking && prefs.killOverlays && !store(t.base).consentOff(host)) reply.postMessage("o")
        }
        't' -> if (blocking) {
            val css = Filters.genericCss(host, d.substring(1).split(' '))
            if (css.isNotEmpty()) reply.postMessage("c$css")
        }
        'k' -> if (isMain) {
            t.overlays++
            if (t === cur) updateSiteBadge(t)
            if (t === cur && t.overlays == 1) toast(tr("Paslēpts uznirstošais logs"))
        }
        'p' -> if (isMain && pickerTab === t) onPickerUpdate(d.substring(1))
        // attēla lapas (lightbox) poga «Lejupielādēt»
        'g' -> if (isMain) d.substring(1).takeIf { it.startsWith("http") }?.let { u -> runOnUiThread { startDownload(t, u, t.web?.settings?.userAgentString, null, null, t.web?.url) } }
    }
}

// ======================================================================
//  Turēšanas izvēlne
// ======================================================================

fun BrowserActivity.onWebLongPress(t: Tab, w: WebView): Boolean {
    val r = w.hitTestResult
    // jaunajā cilnē saitēm ir sava izvēlne (pārsaukt, piespraust…)
    if (t.startKey.isNotEmpty() && isInternal(w.url ?: "")) return r.type != WebView.HitTestResult.EDIT_TEXT_TYPE
    val fx = touchX / w.width.coerceAtLeast(1)
    val fy = touchY / w.height.coerceAtLeast(1)
    when (r.type) {
        WebView.HitTestResult.SRC_ANCHOR_TYPE -> linkMenu(t, r.extra, null, fx, fy)
        WebView.HitTestResult.SRC_IMAGE_ANCHOR_TYPE -> {
            val img = r.extra
            val h = Handler(Looper.getMainLooper()) { m -> linkMenu(t, m.data.getString("url"), img, fx, fy); true }
            w.requestFocusNodeHref(h.obtainMessage())
        }
        WebView.HitTestResult.IMAGE_TYPE -> linkMenu(t, null, r.extra, fx, fy)
        else -> return false // teksta atlasīšana u.c. – pēc noklusējuma
    }
    return true
}

private fun BrowserActivity.linkMenu(t: Tab, link: String?, img: String?, fx: Float, fy: Float) {
    popup?.dismiss()
    val p = pal
    val box = column().apply {
        background = rounded(p.bar, dp(16).toFloat(), 1, p.divider)
        setPadding(dp(6), dp(10), dp(6), dp(6))
    }
    box.addView(label(link ?: img ?: "", p.dim, 12.5f, lines = 2).apply { setPadding(dp(14), 0, dp(14), dp(6)) })
    box.addView(hline(this, p.divider))
    fun item(icon: Int, text: String, action: () -> Unit) {
        val r = row().apply {
            setPadding(dp(14), 0, dp(14), 0); minimumHeight = dp(46)
            background = ripple(0, withAlpha(p.text, 0x22), dp(10).toFloat())
            setOnClickListener { popup?.dismiss(); action() }
        }
        r.addView(ImageView(this).apply { setImageResource(icon); imageTintList = ColorStateList.valueOf(p.text) },
            LinearLayout.LayoutParams(dp(20), dp(20)).apply { rightMargin = dp(14) })
        r.addView(label(text, p.text, 15f), lp(0, -2, 1f))
        box.addView(r)
    }
    if (link != null && !link.startsWith("javascript:")) {
        item(R.drawable.ic_add, tr("Atvērt jaunā cilnē")) { openInBackground(t, link) }
        item(R.drawable.ic_incognito, tr("Atvērt inkognito cilnē")) { newTab(link, true, focus = false) }
        item(R.drawable.ic_star_border, tr("Pievienot grāmatzīmēm")) {
            store(t.base).addBookmark(link, Uri.parse(link).host ?: link); toast(tr("Pievienots grāmatzīmēm"))
        }
        item(R.drawable.ic_share, tr("Kopēt saiti")) { copy(link); toast(tr("Saite nokopēta")) }
    }
    if (img != null && !img.startsWith("data:")) {
        item(R.drawable.ic_globe, tr("Atvērt attēlu")) { load(t, img) }
        item(R.drawable.ic_download, tr("Lejupielādēt attēlu")) { startDownload(t, img, null, null, null) }
    }
    if (Sync.on(this) && !t.incognito && mode != Mode.SECRET) {
        if (link != null && link.startsWith("http")) item(R.drawable.ic_desktop, tr("Atvērt datorā")) {
            Sync.send(this, "tab", Uri.parse(link).host ?: link, "", link) { ok -> toast(if (ok) tr("Nosūtīts uz datoru") else tr("Neizdevās nosūtīt")) }
        }
        if (img != null && img.startsWith("http")) item(R.drawable.ic_article, tr("Note+ datorā")) {
            Sync.send(this, "Note+", t.title, "", t.url, t.url, imgUrl = img) { ok -> toast(if (ok) tr("Nosūtīts uz datoru – Note+") else tr("Neizdevās nosūtīt")) }
        }
        if (img != null && img.startsWith("http")) item(R.drawable.ic_download, tr("AniSprite datorā")) {
            Sync.send(this, "AniSprite", t.title, "", img, t.url) { ok -> toast(if (ok) tr("Nosūtīts uz datoru – AniSprite") else tr("Neizdevās nosūtīt")) }
        }
    }
    item(R.drawable.ic_shield, tr("Bloķēt elementu")) { startPicker(t, fx, fy) }
    val here = t.pageHost?.let { h -> hostChain(h).toSet() }.orEmpty()
    val hidden = if (here.isEmpty()) emptyList() else store(t.base).allRules().filter { it.host in here && it.selector != UNLOCK_SCROLL }
    if (hidden.isNotEmpty()) item(R.drawable.ic_select, tr("Paslēptie elementi šeit ({0})", hidden.size)) { showHiddenHere(t, hidden) }
    showUpPopup(box, dp(300).coerceAtMost(resources.displayMetrics.widthPixels - dp(16)))
}

/** Šīs lapas paslēptie elementi: pieskaries, lai atkal rādītu (noteikums tiek dzēsts, lapa pārlādējas). */
fun BrowserActivity.showHiddenHere(t: Tab, rules: List<UserRule>) {
    val st = store(t.base)
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Paslēptie elementi šeit ({0})", rules.size))
        .setItems(rules.map { it.selector }.toTypedArray()) { _, i ->
            val r = rules[i]
            st.deleteRule(r.uuid)
            if (st.allRules().none { it.host == r.host && it.selector != UNLOCK_SCROLL })
                st.allRules().filter { it.host == r.host }.forEach { st.deleteRule(it.uuid) }
            t.web?.reload()
            toast(tr("Elements atkal redzams"))
        }
        .setPositiveButton(tr("Rādīt visus")) { _, _ ->
            rules.forEach { st.deleteRule(it.uuid) }
            rules.map { it.host }.distinct().forEach { h -> st.allRules().filter { it.host == h }.forEach { st.deleteRule(it.uuid) } }
            t.web?.reload()
            toast(tr("Elements atkal redzams"))
        }
        .setNegativeButton(tr("Aizvērt"), null)
        .show()
}

fun BrowserActivity.copy(text: String) {
    getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("saite", text))
}

/** Atver saiti jaunā cilnē fonā (paliek pašreizējā lapā). */
fun BrowserActivity.openInBackground(parent: Tab, url: String) {
    val nt = Tab(mode, parent.incognito, url, Uri.parse(url).host ?: url, prefs.desktopDefault)
    nt.lastUsed = System.currentTimeMillis()
    insertTab(nt, parent, sameGroup = true)
    saveTabs(mode)
    updateBar()
    toast(tr("Atvērts jaunā cilnē"))
}

// ======================================================================
//  Elementu bloķētājs (iezīmētājs)
// ======================================================================

fun BrowserActivity.startPicker(t: Tab, fx: Float = -1f, fy: Float = -1f) {
    val w = t.web ?: return
    if (!msgListener || !prefs.javascript || liteLevel >= 2) {
        toast(tr("Elementu bloķēšanai vajag ieslēgtu JavaScript (un ne minimālo režīmu)")); return
    }
    popup?.dismiss(); closePanel(); address.clearFocus()
    pickerTab = t
    w.evaluateJavascript(Scripts.PICKER + ";window.__bzPick&&window.__bzPick.start($fx,$fy)", null)
    showPickerBox(null, 0)
}

fun BrowserActivity.stopPicker() {
    pickerForWatch = false
    pickerTab?.web?.evaluateJavascript("window.__bzPick&&window.__bzPick.stop()", null)
    pickerTab = null
    pickerBox.visibility = View.GONE
}

private fun BrowserActivity.onPickerUpdate(json: String) {
    val o = runCatching { JSONObject(json) }.getOrNull() ?: return
    showPickerBox(o.optString("sel"), o.optInt("n"))
}

private fun BrowserActivity.showPickerBox(sel: String?, n: Int) {
    val p = pal
    pickerBox.removeAllViews()
    pickerBox.setPadding(dp(14), dp(10), dp(10), dp(8))
    pickerBox.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).setMargins(-dp(14), -dp(10), -dp(10), dp(8)) })
    if (sel == null) {
        pickerBox.addView(label(if (pickerForWatch) tr("Pieskaries vietai, kurai sekot (cena, saraksts, teksts…).") else tr("Pieskaries elementam, ko paslēpt. Vari vilkt ar pirkstu."), p.text, 14f, lines = 2))
    } else {
        pickerBox.addView(label(sel, p.text, 13f, lines = 3).apply { typeface = Typeface.MONOSPACE })
        pickerBox.addView(label(if (n == 1) tr("Atbilst 1 elements") else tr("Atbilst {0} elementi", n), p.dim, 12f).apply { setPadding(0, dp(2), 0, 0) })
    }
    val r = row().apply { setPadding(0, dp(6), 0, 0) }
    fun btn(text: String, color: Int, bold: Boolean = false, onClick: () -> Unit) = label(text, color, 14f, bold = bold).apply {
        gravity = Gravity.CENTER
        setPadding(dp(12), dp(9), dp(12), dp(9))
        background = ripple(0, withAlpha(color, 0x2A), dp(8).toFloat())
        setOnClickListener { onClick() }
    }
    val w = pickerTab?.web
    r.addView(btn(tr("▲ Lielāks"), p.text) { w?.evaluateJavascript("window.__bzPick&&window.__bzPick.up()", null) })
    r.addView(btn(tr("▼ Mazāks"), p.text) { w?.evaluateJavascript("window.__bzPick&&window.__bzPick.down()", null) })
    r.addView(View(this), lp(0, 1, 1f))
    r.addView(btn(tr("Atcelt"), p.dim) { stopPicker() })
    r.addView(btn("OK", p.accent, bold = true) { confirmPicker() }.apply { isEnabled = sel != null; alpha = if (sel != null) 1f else 0.4f })
    pickerBox.addView(r)
    pickerBox.visibility = View.VISIBLE
}

private fun BrowserActivity.confirmPicker() {
    val t = pickerTab ?: return
    val w = t.web ?: return
    if (pickerForWatch) { confirmWatchPicker(t, w); return }
    w.evaluateJavascript("window.__bzPick?window.__bzPick.done():''") { res ->
        pickerTab = null
        pickerBox.visibility = View.GONE
        val str = runCatching { JSONTokener(res).nextValue() as? String }.getOrNull()
        val o = str?.takeIf { it.isNotEmpty() }?.let { runCatching { JSONObject(it) }.getOrNull() } ?: return@evaluateJavascript
        val sel = o.optString("sel").takeIf { it.isNotBlank() } ?: return@evaluateJavascript
        val host = t.pageHost?.let { hostChain(it).firstOrNull() } ?: return@evaluateJavascript
        val st = store(t.base)
        st.addRule(host, sel)
        if (o.optBoolean("big")) st.addRule(host, UNLOCK_SCROLL)
        toast(tr("Paslēpts vietnē {0}. Noteikumus var dzēst Paplašinājumos.", host))
    }
}

// ======================================================================
//  Adreses joslas ieteikumi + grāmatzīmju josla
// ======================================================================

fun BrowserActivity.showSuggestions(q: String) {
    suggestBox.removeAllViews()
    val text = q.trim()
    val t = cur
    val bms = if (t?.incognito == true || text.isEmpty() || text == t?.url) emptyList() else store(mode).suggestBookmarks(text)
    val items = if (t?.incognito == true) emptyList() else store(mode).suggest(text, 20).filter { h -> bms.none { it.url == h.url } }
    if (text.isNotEmpty()) {
        val target = resolve(text)
        val isSearch = target == prefs.searchUrl(text)
        suggestBox.addView(suggestRow(if (isSearch) R.drawable.ic_search else R.drawable.ic_globe,
            if (isSearch) tr("Meklēt: {0}", text) else text, if (isSearch) null else tr("Atvērt")) { go(text) })
    }
    // nekas vēl nav rakstīts: atsūtītās saites un citu ierīču pēdējās atvērtās lapas
    if (mode == Mode.NORMAL && t?.incognito != true && Sync.on(this) && (text.isEmpty() || text == t?.url)) {
        Sync.received(this).take(6).forEach { r ->
            suggestBox.addView(suggestRow(R.drawable.ic_download, r.title.ifBlank { r.url }, tr("Atsūtīts no {0}", r.from) + " · " + r.url) {
                Sync.removeReceived(this, r.key); refreshSyncDot(); go(r.url)
            })
        }
        Sync.markSeen(this); refreshSyncDot()
        synchronized(Sync.otherTabs) { Sync.otherTabs.sortedByDescending { it.time }.toList() }.forEach { d ->
            val c = d.cur ?: d.tabs.firstOrNull() ?: return@forEach
            suggestBox.addView(suggestRow(R.drawable.ic_desktop, c.second.ifBlank { c.first }, tr("Atvērts ierīcē {0}", d.name) + " · " + c.first) { go(c.first) })
        }
    }
    bms.forEach { b -> suggestBox.addView(suggestRow(R.drawable.ic_star, b.title.ifBlank { b.url }, b.url) { go(b.url) }) }
    items.forEach { h -> suggestBox.addView(suggestRow(R.drawable.ic_history, h.title.ifBlank { h.url }, h.url) { go(h.url) }) }
    suggestScroll.visibility = if (suggestBox.childCount > 0) View.VISIBLE else View.GONE
    suggestScroll.scrollTo(0, 0)
    suggestWrap.visibility = View.VISIBLE
}

private fun BrowserActivity.suggestRow(icon: Int, title: String, sub: String?, onClick: () -> Unit): View {
    val r = row().apply {
        setPadding(dp(14), dp(8), dp(14), dp(8))
        minimumHeight = dp(52)
        background = ripple(0, withAlpha(pal.text, 0x22))
        setOnClickListener { onClick() }
    }
    r.addView(ImageView(this).apply { setImageResource(icon); imageTintList = ColorStateList.valueOf(pal.dim) },
        LinearLayout.LayoutParams(dp(18), dp(18)).apply { rightMargin = dp(14) })
    val col = column()
    col.addView(label(title, pal.text, 14f))
    if (sub != null) col.addView(label(sub, pal.dim, 12f))
    r.addView(col, lp(0, -2, 1f))
    return r
}

fun BrowserActivity.buildBookmarkStrip() {
    bookmarkStrip.removeAllViews()
    val t = cur ?: return
    val st = store(t.base)
    val p = pal
    fun chip(text: String, letter: String?, onClick: () -> Unit, onLong: (() -> Unit)?): View {
        val c = row().apply {
            setPadding(dp(6), dp(4), dp(12), dp(4))
            background = ripple(p.field, withAlpha(p.text, 0x22), dp(16).toFloat())
            setOnClickListener { onClick() }
            if (onLong != null) setOnLongClickListener { onLong(); true }
        }
        if (letter != null) c.addView(label(letter, p.bar, 12f, bold = true).apply {
            gravity = Gravity.CENTER; background = rounded(p.accent, dp(11).toFloat())
        }, LinearLayout.LayoutParams(dp(22), dp(22)).apply { rightMargin = dp(6) })
        c.addView(label(text, p.text, 13.5f))
        return c
    }
    val bms = st.bookmarks()
    bms.forEach { b ->
        val name = b.title.ifBlank { Uri.parse(b.url).host ?: b.url }.take(22)
        val letter = (Uri.parse(b.url).host?.removePrefix("www.")?.firstOrNull() ?: '•').uppercaseChar().toString()
        bookmarkStrip.addView(chip(name, letter, { go(b.url) }, { bookmarkOptions(st, b) }),
            LinearLayout.LayoutParams(-2, dp(32)).apply { rightMargin = dp(6) })
    }
    if (!isInternal(t.url) && !st.isBookmarked(t.url)) {
        bookmarkStrip.addView(chip(tr("★ Pievienot šo lapu"), null, {
            st.addBookmark(t.url, t.title.ifBlank { Uri.parse(t.url).host ?: t.url }); buildBookmarkStrip()
        }, null), LinearLayout.LayoutParams(-2, dp(32)))
    }
    (bookmarkStrip.parent as View).visibility = if (bookmarkStrip.childCount > 0) View.VISIBLE else View.GONE
}

private fun BrowserActivity.bookmarkOptions(st: Store, b: Bookmark) {
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(b.title.ifBlank { b.url })
        .setItems(arrayOf(tr("Pārdēvēt"), tr("Dzēst"))) { _, i ->
            if (i == 0) {
                val et = dialogInput(b.title).apply { setSelectAllOnFocus(true) }
                AlertDialog.Builder(this, dialogTheme()).setTitle(tr("Nosaukums")).setView(et)
                    .setPositiveButton(tr("Saglabāt")) { _, _ -> st.renameBookmark(b.uuid, et.text.toString().trim()); buildBookmarkStrip() }
                    .setNegativeButton(tr("Atcelt"), null).show()
            } else { st.removeBookmark(b.url); buildBookmarkStrip() }
        }.show()
}

// ======================================================================
//  Lēnais internets – jautājums vienreiz sesijā
// ======================================================================

fun BrowserActivity.askLite() {
    if (liteAsked) return
    liteAsked = true
    root.post {
        if (isFinishing) return@post
        val remember = CheckBox(this).apply {
            text = tr("Atcerēties izvēli")
            setTextColor(pal.text)
            buttonTintList = ColorStateList.valueOf(pal.accent)
        }
        val box = column().apply {
            setPadding(dp(22), dp(8), dp(22), 0)
            addView(label(tr("Taupīgais: bloķē reklāmas, fontus un automātiskos video, lapas izskatās kā parasti.\n\n") +
                tr("Minimālais: tikai lapas teksts un saites (bez skriptiem un attēliem), līdzīgi kā senās WAP lapas – ") +
                tr("līdz pat 90 % mazāk datu."), pal.text, 14f, lines = 0))
            addView(remember)
        }
        fun pick(level: Int) {
            sessionLite = level
            if (remember.isChecked) {
                prefs.liteAuto = if (level > 0) 1 else 2
                if (level > 0) prefs.liteAutoLevel = level
            }
            updateLite(reloadCurrent = level > 0)
        }
        AlertDialog.Builder(this, dialogTheme())
            .setTitle(tr("Lēns internets"))
            .setView(box)
            .setPositiveButton(tr("Taupīgais")) { _, _ -> pick(1) }
            .setNeutralButton(tr("Minimālais")) { _, _ -> pick(2) }
            .setNegativeButton(tr("Nē")) { _, _ -> pick(0) }
            .setCancelable(false)
            .show()
    }
}
