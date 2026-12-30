package dev.jk.brauzer

import android.app.AlertDialog
import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.text.Editable
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.HorizontalScrollView
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ListView
import android.widget.PopupWindow
import android.widget.ScrollView
import android.widget.TextView
import java.io.File
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors

// ======================================================================
//  Grāmatzīmes: rinda virs adreses joslas, saraksts ar mapēm, josla augšā (izslēdzama)
//  Mape ir ceļš "A/B" (kā sinhronizācijā ar datoru); tukša mapju nav – tās rodas no grāmatzīmēm.
// ======================================================================

private const val STRIP_MAX = 12

private fun Bookmark.name() = title.ifBlank { Uri.parse(url).host?.removePrefix("www.") ?: url }
private val Bookmark.dir get() = folder ?: ""

/** Apakšmapes tieši zem [path] */
private fun subFolders(all: List<Bookmark>, path: String): List<String> {
    val pre = if (path.isEmpty()) "" else "$path/"
    return all.asSequence().map { it.dir }.filter { it.isNotEmpty() && it != path && it.startsWith(pre) }
        .map { it.substring(pre.length).substringBefore('/') }.distinct().sortedBy { it.lowercase() }.map { pre + it }.toList()
}
private fun inTree(b: Bookmark, path: String) = b.dir == path || b.dir.startsWith("$path/")

/** Pēc lietotāja izmaiņas: pārzīmē rindas un sinhronizē */
fun BrowserActivity.bookmarksChanged() {
    if (address.hasFocus()) buildBookmarkStrip()
    buildBookmarkBar()
    if (mode == Mode.NORMAL) Sync.touchSoon(this)
}

fun BrowserActivity.bookmarkPage(t: Tab) {
    store(t.base).addBookmark(t.url, t.title.ifBlank { Uri.parse(t.url).host ?: t.url })
    BmIcons.fromTab(this, t)
    toast(tr("Pievienots grāmatzīmēm"))
    bookmarksChanged()
}

/** Vietnes ikona vai, kamēr tās nav, burts */
private fun BrowserActivity.bmIcon(st: Store, b: Bookmark, sizeDp: Int): View {
    val host = Uri.parse(b.url).host?.removePrefix("www.") ?: ""
    val f = FrameLayout(this)
    val letter = label((host.firstOrNull() ?: '•').uppercaseChar().toString(), pal.bar, sizeDp * 0.55f, bold = true).apply {
        gravity = Gravity.CENTER; background = rounded(pal.accent, dp(sizeDp).toFloat())
    }
    f.addView(letter, FrameLayout.LayoutParams(-1, -1))
    val iv = ImageView(this).apply { scaleType = ImageView.ScaleType.FIT_CENTER; visibility = View.GONE }
    f.addView(iv, FrameLayout.LayoutParams(-1, -1))
    BmIcons.load(this, st, b.url, net = cur?.incognito != true) { bmp -> iv.setImageBitmap(bmp); iv.visibility = View.VISIBLE; letter.visibility = View.GONE }
    return f
}

private fun BrowserActivity.chip(text: String, icon: View?, accent: Boolean = false, onLong: (() -> Unit)? = null, onClick: (View) -> Unit): View {
    val c = row().apply {
        setPadding(dp(if (icon != null) 7 else 12), dp(4), dp(12), dp(4))
        background = ripple(if (accent) pal.accent else pal.field, withAlpha(if (accent) pal.bar else pal.text, 0x33), dp(16).toFloat())
        setOnClickListener { onClick(it) }
        if (onLong != null) setOnLongClickListener { onLong(); true }
    }
    if (icon != null) c.addView(icon, LinearLayout.LayoutParams(dp(20), dp(20)).apply { rightMargin = dp(6) })
    c.addView(label(text, if (accent) pal.bar else pal.text, 13.5f, bold = accent).apply { maxWidth = dp(150) })
    return c
}

private fun BrowserActivity.tinted(res: Int, color: Int) = ImageView(this).apply { setImageResource(res); imageTintList = ColorStateList.valueOf(color) }

// ---------------- Rinda virs adreses joslas ----------------

/** «Pievienot ★» vienmēr pirmā; tad tikai paša pievienotās (ne importētās, ne mapēs); beigās – viss saraksts */
fun BrowserActivity.buildBookmarkStrip() {
    bookmarkStrip.removeAllViews()
    val t = cur ?: return
    val st = store(t.base)
    fun add(v: View) = bookmarkStrip.addView(v, LinearLayout.LayoutParams(-2, dp(34)).apply { rightMargin = dp(6) })
    if (!isInternal(t.url)) {
        val b = st.bookmark(t.url)
        if (b == null) add(chip(tr("Pievienot") + " ★", null, accent = true) { bookmarkPage(t) })
        else add(chip(tr("Grāmatzīmēs") + " ★", null) { bookmarkOptions(st, b) })
    }
    val all = st.bookmarks()
    all.filter { !it.imported && it.dir.isEmpty() && it.url != t.url }.take(STRIP_MAX).forEach { b ->
        add(chip(b.name(), bmIcon(st, b, 20), onLong = { bookmarkOptions(st, b) }) { go(b.url) })
    }
    if (all.isNotEmpty()) add(chip(tr("Visas grāmatzīmes"), tinted(R.drawable.ic_bookmark, pal.dim)) { address.clearFocus(); openBookmarks() })
    val sc = bookmarkStrip.parent as HorizontalScrollView
    sc.scrollTo(0, 0)
    sc.visibility = if (bookmarkStrip.childCount > 0) View.VISIBLE else View.GONE
}

// ---------------- Darbības ----------------

private fun BrowserActivity.bookmarkOptions(st: Store, b: Bookmark, then: () -> Unit = {}) {
    fun done() { bookmarksChanged(); then() }
    val items = listOf<Pair<String, () -> Unit>>(
        tr("Atvērt jaunā cilnē") to { closePanel(); address.clearFocus(); newTab(b.url, cur?.incognito == true); Unit },
        tr("Pārdēvēt") to {
            val et = dialogInput(b.title).apply { setSelectAllOnFocus(true) }
            AlertDialog.Builder(this, dialogTheme()).setTitle(tr("Nosaukums")).setView(et)
                .setPositiveButton(tr("Saglabāt")) { _, _ -> st.renameBookmark(b.uuid, et.text.toString().trim()); done() }
                .setNegativeButton(tr("Atcelt"), null).show()
            Unit
        },
        tr("Pārvietot uz mapi") to { pickFolder(st, b) { done() } },
        tr("Dzēst") to { st.removeBookmark(b.url); done() },
    )
    AlertDialog.Builder(this, dialogTheme()).setTitle(b.name())
        .setItems(items.map { it.first }.toTypedArray()) { _, i -> items[i].second() }.show()
}

private fun BrowserActivity.pickFolder(st: Store, b: Bookmark, then: () -> Unit) {
    // visas mapes, arī tās, kurās ir tikai apakšmapes
    val dirs = st.bookmarks().flatMap { x -> val p = x.dir.split('/'); p.indices.map { p.take(it + 1).joinToString("/") } }
        .filter { it.isNotEmpty() }.distinct().sortedBy { it.lowercase() }
    val names = listOf(tr("Bez mapes")) + dirs.map { it.replace("/", " › ") } + ("+ " + tr("Jauna mape"))
    AlertDialog.Builder(this, dialogTheme()).setTitle(tr("Pārvietot uz mapi"))
        .setItems(names.toTypedArray()) { _, i ->
            when (i) {
                0 -> { st.moveBookmark(b.url, ""); then() }
                names.lastIndex -> {
                    val et = dialogInput()
                    AlertDialog.Builder(this, dialogTheme()).setTitle(tr("Jauna mape")).setView(et)
                        .setPositiveButton(tr("Saglabāt")) { _, _ ->
                            val n = et.text.toString().trim().replace("/", "∕")
                            if (n.isNotEmpty()) { st.moveBookmark(b.url, n); then() }
                        }.setNegativeButton(tr("Atcelt"), null).show()
                }
                else -> { st.moveBookmark(b.url, dirs[i - 1]); then() }
            }
        }.show()
}

// ---------------- Saraksts (izvēlne, cilņu skats) ----------------

private sealed class BmRow { class Dir(val path: String, val count: Int) : BmRow(); class Item(val b: Bookmark) : BmRow() }

/** [inNew] – atvērt jaunā cilnē (no ciļņu skata), citādi pašreizējā */
fun BrowserActivity.openBookmarks(path: String = "", inNew: Boolean = false, incognito: Boolean = cur?.incognito == true) {
    popup?.dismiss()
    val st = store(mode)
    val p = pal
    val body = column()
    val search = EditText(this).apply {
        hint = tr("Meklēt grāmatzīmēs")
        setSingleLine(); textSize = 14.5f
        setTextColor(p.text); setHintTextColor(p.dim)
        background = rounded(p.field, dp(20).toFloat(), 1, p.divider)
        setPadding(dp(16), dp(10), dp(16), dp(10))
        importantForAutofill = View.IMPORTANT_FOR_AUTOFILL_NO
    }
    body.addView(search, lp().apply { setMargins(dp(12), dp(10), dp(12), dp(6)) })
    val lv = ListView(this).apply { divider = null; selector = transparent(); clipToPadding = false; setPadding(0, 0, 0, dp(16)) }
    val empty = label("", p.dim, 14f, lines = 0).apply { gravity = Gravity.CENTER; setPadding(dp(24), dp(48), dp(24), dp(48)) }
    lateinit var adapter: LambdaAdapter<BmRow>
    fun refresh() {
        val all = st.bookmarks()
        val q = search.text.toString().trim()
        adapter.items = if (q.isNotEmpty()) all.filter { it.title.contains(q, true) || it.url.contains(q, true) }.map { BmRow.Item(it) }
        else all.filter { it.dir == path }.map { BmRow.Item(it) } + subFolders(all, path).map { d -> BmRow.Dir(d, all.count { inTree(it, d) }) }
        adapter.notifyDataSetChanged()
        empty.text = if (q.isNotEmpty()) tr("Nekas nav atrasts") else tr("Pievieno lapas grāmatzīmēm ar ★ – tās parādīsies šeit")
        empty.visibility = if (adapter.items.isEmpty()) View.VISIBLE else View.GONE
    }
    fun open(b: Bookmark) { closePanel(); if (inNew) newTab(b.url, incognito) else go(b.url) }
    adapter = LambdaAdapter(emptyList()) { r ->
        val v = row().apply { setPadding(dp(16), dp(8), dp(6), dp(8)); minimumHeight = dp(54); background = ripple(0, withAlpha(p.text, 0x22)) }
        val col = column()
        when (r) {
            is BmRow.Dir -> {
                v.addView(tinted(R.drawable.ic_folder, p.accent), LinearLayout.LayoutParams(dp(26), dp(26)).apply { rightMargin = dp(14) })
                col.addView(label(r.path.substringAfterLast('/'), p.text, 15f))
                v.addView(col, lp(0, -2, 1f))
                v.addView(label("${r.count}", p.dim, 13f).apply { setPadding(0, 0, dp(14), 0) })
                v.setOnClickListener { openBookmarks(r.path, inNew, incognito) }
            }
            is BmRow.Item -> {
                v.addView(bmIcon(st, r.b, 26), LinearLayout.LayoutParams(dp(26), dp(26)).apply { rightMargin = dp(14) })
                col.addView(label(r.b.name(), p.text, 15f))
                col.addView(label(Uri.parse(r.b.url).host?.removePrefix("www.") ?: r.b.url, p.dim, 12f))
                v.addView(col, lp(0, -2, 1f))
                v.addView(label("⋮", p.dim, 20f, bold = true).apply {
                    gravity = Gravity.CENTER; contentDescription = tr("Pārdēvēt") + ", " + tr("Dzēst")
                    setOnClickListener { bookmarkOptions(st, r.b) { refresh() } }
                }, LinearLayout.LayoutParams(dp(44), dp(40)))
                v.setOnClickListener { open(r.b) }
                v.setOnLongClickListener { bookmarkOptions(st, r.b) { refresh() }; true }
            }
        }
        v
    }
    lv.adapter = adapter
    search.addTextChangedListener(object : TextWatcher {
        override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun afterTextChanged(s: Editable?) = refresh()
    })
    body.addView(empty, lp())
    body.addView(lv, lp(h = 0, weight = 1f))
    refresh()
    val v = openPanel(if (path.isEmpty()) "bookmarks" else "bmfolder", path.substringAfterLast('/').ifEmpty { tr("Grāmatzīmes") }, null, body) as LinearLayout
    // mapē "atpakaļ" iet uz vecākmapi (arī telefona poga – sk. onBack)
    bmUp = if (path.isEmpty()) null else { -> openBookmarks(path.substringBeforeLast('/', ""), inNew, incognito) }
    if (path.isNotEmpty()) ((v.getChildAt(0) as LinearLayout).getChildAt(0)).setOnClickListener { bmUp?.invoke() }
}

/** Atvērtās mapes vecākmape */
internal var bmUp: (() -> Unit)? = null

// ---------------- Josla lietotnes augšā (kā datorā) ----------------

fun BrowserActivity.buildBookmarkBar() {
    val box = bookmarkBar
    box.removeAllViews()
    val wrap = box.parent as HorizontalScrollView
    wrap.visibility = if (prefs.bookmarkBar) View.VISIBLE else View.GONE
    if (!prefs.bookmarkBar) return
    wrap.setBackgroundColor(pal.bar)
    val st = store(mode)
    val all = st.bookmarks()
    fun item(text: String, icon: View, onLong: (() -> Unit)?, onClick: (View) -> Unit) = box.addView(row().apply {
        setPadding(dp(8), 0, dp(10), 0)
        background = ripple(0, withAlpha(pal.text, 0x22), dp(8).toFloat())
        addView(icon, LinearLayout.LayoutParams(dp(18), dp(18)).apply { rightMargin = dp(7) })
        addView(label(text, pal.text, 13f).apply { maxWidth = dp(130) })
        setOnClickListener { onClick(it) }
        if (onLong != null) setOnLongClickListener { onLong(); true }
    }, LinearLayout.LayoutParams(-2, dp(36)).apply { rightMargin = dp(2) })
    all.filter { it.dir.isEmpty() }.forEach { b -> item(b.name(), bmIcon(st, b, 18), { bookmarkOptions(st, b) }) { go(b.url) } }
    subFolders(all, "").forEach { d -> item(d, tinted(R.drawable.ic_folder, pal.dim), null) { folderDrop(st, d, it) } }
    if (box.childCount == 0) box.addView(label(tr("Pievieno lapas grāmatzīmēm ar ★ – tās parādīsies šeit"), pal.dim, 12.5f).apply { gravity = Gravity.CENTER_VERTICAL },
        LinearLayout.LayoutParams(-2, dp(36)))
}

/** Mapes saturs zem joslas pogas */
private fun BrowserActivity.folderDrop(st: Store, path: String, anchor: View) {
    popup?.dismiss()
    val all = st.bookmarks()
    val list = column().apply { setPadding(dp(4), dp(4), dp(4), dp(4)) }
    lateinit var pw: PopupWindow
    fun fill(dir: String) {
        list.removeAllViews()
        fun line(text: String, icon: View, onClick: () -> Unit) = list.addView(row().apply {
            setPadding(dp(12), 0, dp(12), 0); minimumHeight = dp(44)
            background = ripple(0, withAlpha(pal.text, 0x22), dp(8).toFloat())
            addView(icon, LinearLayout.LayoutParams(dp(20), dp(20)).apply { rightMargin = dp(12) })
            addView(label(text, pal.text, 14f), lp(0, -2, 1f))
            setOnClickListener { onClick() }
        }, lp())
        if (dir != path) line(dir.substringAfterLast('/'), tinted(R.drawable.ic_back, pal.dim)) { fill(dir.substringBeforeLast('/')) }
        subFolders(all, dir).forEach { d -> line(d.substringAfterLast('/'), tinted(R.drawable.ic_folder, pal.dim)) { fill(d) } }
        // ļoti lielu mapi rāda sarakstā, nevis izvēlnē
        val here = all.filter { it.dir == dir }
        here.take(40).forEach { b -> line(b.name(), bmIcon(st, b, 20)) { pw.dismiss(); go(b.url) } }
        if (here.size > 40) line(tr("Visas grāmatzīmes"), tinted(R.drawable.ic_bookmark, pal.dim)) { pw.dismiss(); openBookmarks(dir) }
    }
    val scroll = ScrollView(this).apply { background = rounded(pal.bar, dp(12).toFloat(), 1, pal.divider); clipToOutline = true; addView(list) }
    pw = PopupWindow(scroll, dp(270), -2, true).apply {
        elevation = dp(10).toFloat(); isOutsideTouchable = true; setBackgroundDrawable(transparent())
        setOnDismissListener { if (popup === this) popup = null }
    }
    fill(path)
    popup = pw
    pw.showAsDropDown(anchor, 0, dp(2))
}

// ---------------- Ikonas ----------------

/** Grāmatzīmju ikonas – ielādē tikai tās, ko tiešām rāda; no pašas vietnes, bez sīkdatnēm */
object BmIcons {
    private val pool = Executors.newFixedThreadPool(3)
    private val ui = Handler(Looper.getMainLooper())
    private val mem = ConcurrentHashMap<String, Bitmap>()
    private fun file(c: Context, st: Store, url: String): File {
        val h = java.security.MessageDigest.getInstance("SHA-256").digest(StartPage.site(url).toByteArray()).take(12).joinToString("") { "%02x".format(it) }
        return File(File(c.filesDir, if (st.mode == Mode.SECRET) "bmicons2" else "bmicons").apply { mkdirs() }, h)
    }

    fun load(c: Context, st: Store, url: String, net: Boolean, show: (Bitmap) -> Unit) {
        if (!url.startsWith("http")) return
        val key = st.mode.key + StartPage.site(url)
        mem[key]?.let { show(it); return }
        val app = c.applicationContext
        pool.execute {
            runCatching {
                val f = file(app, st, url)
                // tukšs fails – vietnei ikonas nav; mēģina vēlreiz pēc nedēļas
                if (net && mem[key] == null && (!f.exists() || f.length() == 0L && System.currentTimeMillis() - f.lastModified() > 7 * 86_400_000L))
                    f.writeBytes(runCatching { StartIcons.load(url) }.getOrNull() ?: ByteArray(0))
                val b = mem[key] ?: f.takeIf { it.length() > 0 }?.let { BitmapFactory.decodeFile(it.path) } ?: return@execute
                mem[key] = b
                ui.post { show(b) }
            }
        }
    }

    /** Lapas ikona, ko atrada pats pārlūks – der, ja vietne to citādi neiedod */
    fun visited(c: Context, st: Store, url: String, icon: Bitmap) = pool.execute {
        runCatching {
            val f = file(c, st, url)
            if (icon.width < 16 || f.length() > 0 || st.bookmarks().none { StartPage.site(it.url) == StartPage.site(url) }) return@execute
            f.outputStream().use { icon.compress(Bitmap.CompressFormat.PNG, 100, it) }
            mem[st.mode.key + StartPage.site(url)] = icon
        }
    }

    fun fromTab(a: BrowserActivity, t: Tab) { t.web?.favicon?.let { visited(a.applicationContext, a.store(t.base), t.url, it.copy(Bitmap.Config.ARGB_8888, false) ?: return) } }
}
