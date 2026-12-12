package dev.jk.brauzer

import android.app.AlertDialog
import android.app.DownloadManager
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Intent
import android.content.res.ColorStateList
import android.net.Uri
import android.text.Editable
import android.text.TextWatcher
import android.text.format.DateUtils
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.BaseAdapter
import android.widget.CheckBox
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ListView
import android.widget.PopupWindow
import android.widget.ScrollView
import android.widget.Switch
import android.widget.TextView

// ======================================================================
//  Burger izvēlne (atveras virs apakšējās joslas)
// ======================================================================

fun BrowserActivity.openMenu() {
    popup?.dismiss()
    address.clearFocus()
    val t = cur ?: return
    val p = pal
    val box = column().apply {
        background = rounded(p.bar, dp(16).toFloat(), 1, p.divider)
        setPadding(dp(6), dp(6), dp(6), dp(6))
    }

    // Navigācijas rinda
    val nav = row()
    val back = iconView(R.drawable.ic_back, p.text).apply {
        alpha = if (t.web?.canGoBack() == true) 1f else 0.35f
        setOnClickListener { t.web?.goBack(); popup?.dismiss() }
    }
    val fwd = iconView(R.drawable.ic_forward, p.text).apply {
        alpha = if (t.web?.canGoForward() == true) 1f else 0.35f
        setOnClickListener { t.web?.goForward(); popup?.dismiss() }
    }
    val loading = t.progress in 1..99
    val reload = iconView(if (loading) R.drawable.ic_close else R.drawable.ic_refresh, p.text).apply {
        setOnClickListener { if (loading) t.web?.stopLoading() else t.web?.reload(); popup?.dismiss() }
    }
    val desk = iconView(R.drawable.ic_desktop, if (t.desktop) p.accent else p.text).apply {
        setOnClickListener { toggleDesktop(t); popup?.dismiss() }
    }
    val share = iconView(R.drawable.ic_share, p.text).apply { setOnClickListener { popup?.dismiss(); share(t) } }
    val st = store(t.base)
    val marked = !isInternal(t.url) && st.isBookmarked(t.url)
    val star = iconView(if (marked) R.drawable.ic_star else R.drawable.ic_star_border, if (marked) p.accent else p.text).apply {
        alpha = if (isInternal(t.url)) 0.35f else 1f
        setOnClickListener {
            popup?.dismiss()
            if (isInternal(t.url)) return@setOnClickListener
            if (marked) { st.removeBookmark(t.url); toast("Noņemts no grāmatzīmēm") }
            else { st.addBookmark(t.url, t.title.ifBlank { Uri.parse(t.url).host ?: t.url }); toast("Pievienots grāmatzīmēm") }
        }
    }
    listOf(back, fwd, reload, star, desk, share).forEach { nav.addView(it, lp(0, dp(44), 1f)) }
    box.addView(nav)
    box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).setMargins(0, dp(4), 0, dp(4)) })

    // "Jauna cilne": klikšķis = jauna cilne, turēt 3 s = pārslēgt režīmu
    box.addView(menuItem(R.drawable.ic_add, "Jauna cilne").apply {
        holdOrClick(BrowserActivity.HOLD_MS, { popup?.dismiss(); newTab(null, false) }, { switchMode() })
    })
    box.addView(menuItem(R.drawable.ic_incognito, "Jauna inkognito cilne").apply {
        setOnClickListener { popup?.dismiss(); newTab(null, true) }
    })
    box.addView(menuItem(R.drawable.ic_history, "Vēsture").apply { setOnClickListener { popup?.dismiss(); openHistory() } })
    val found = visibleMedia(t).size
    box.addView(menuItem(R.drawable.ic_extension, "Paplašinājumi", badge = if (found > 0) "● $found" else null).apply {
        if (found > 0) (getChildAt(childCount - 1) as android.widget.TextView).setTextColor(p.accent)
    }.apply { setOnClickListener { popup?.dismiss(); openExtensions() } })
    box.addView(menuItem(R.drawable.ic_add, "Cilnes", badge = tabs[mode]!!.size.toString()).apply {
        (getChildAt(0) as ImageView).setImageResource(0)
        (getChildAt(0) as ImageView).background = rounded(0, dp(4).toFloat(), dp(2), p.text)
        (getChildAt(0) as ImageView).layoutParams = LinearLayout.LayoutParams(dp(18), dp(18)).apply { rightMargin = dp(16); leftMargin = dp(3) }
        setOnClickListener { popup?.dismiss(); openTabs() }
    })
    box.addView(menuItem(R.drawable.ic_download, "Lejupielādes").apply { setOnClickListener { popup?.dismiss(); openDownloads() } })
    if (!isInternal(t.url)) {
        box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).setMargins(0, dp(4), 0, dp(4)) })
        box.addView(menuItem(R.drawable.ic_select, "Bloķēt elementu").apply { setOnClickListener { popup?.dismiss(); startPicker(t) } })
        val host = t.pageHost
        if (host != null && prefs.adBlock) {
            val item = menuItem(R.drawable.ic_shield, "Bloķētājs šajā vietnē")
            @Suppress("DEPRECATION")
            val sw = android.widget.Switch(this).apply {
                isChecked = !t.siteOff
                isClickable = false
                thumbTintList = ColorStateList(arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()), intArrayOf(p.accent, p.dim))
                trackTintList = ColorStateList(arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()), intArrayOf(withAlpha(p.accent, 0x77), withAlpha(p.dim, 0x55)))
            }
            item.addView(sw)
            item.setOnClickListener {
                val off = !t.siteOff
                st.setAdblockOff(host, off)
                t.siteOff = off
                popup?.dismiss()
                t.web?.reload()
                toast(if (off) "Bloķētājs izslēgts vietnei ${host.removePrefix("www.")}" else "Bloķētājs ieslēgts")
            }
            box.addView(item)
        }
        box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).setMargins(0, dp(4), 0, dp(4)) })
    }
    box.addView(menuItem(R.drawable.ic_settings, "Iestatījumi").apply { setOnClickListener { popup?.dismiss(); openSettings() } })

    showUpPopup(box, dp(290).coerceAtMost(resources.displayMetrics.widthPixels - dp(16)))
}

private fun BrowserActivity.menuItem(icon: Int, text: String, badge: String? = null): LinearLayout {
    val r = row().apply {
        setPadding(dp(14), 0, dp(14), 0)
        minimumHeight = dp(46)
        background = ripple(0, withAlpha(pal.text, 0x22), dp(10).toFloat())
        isClickable = true
    }
    r.addView(ImageView(this).apply { setImageResource(icon); imageTintList = ColorStateList.valueOf(pal.text) },
        LinearLayout.LayoutParams(dp(22), dp(22)).apply { rightMargin = dp(14) })
    r.addView(label(text, pal.text, 15f), lp(0, -2, 1f))
    if (badge != null) r.addView(label(badge, pal.dim, 13f))
    return r
}

/** Popup, kas "izbrauc" uz augšu no apakšējās joslas labās puses. */
fun BrowserActivity.showUpPopup(content: View, widthPx: Int, maxHeightFrac: Float = 0.8f) {
    val scroll = ScrollView(this).apply { isVerticalScrollBarEnabled = false; addView(content) }
    val maxH = ((root.height - root.paddingTop - root.paddingBottom - bar.height) * maxHeightFrac).toInt()
    content.measure(View.MeasureSpec.makeMeasureSpec(widthPx, View.MeasureSpec.EXACTLY), View.MeasureSpec.UNSPECIFIED)
    val h = minOf(content.measuredHeight, maxH)
    val pw = PopupWindow(scroll, widthPx, h, true).apply {
        elevation = dp(12).toFloat()
        setBackgroundDrawable(transparent())
        isOutsideTouchable = true
        animationStyle = android.R.style.Animation_Dialog
        setOnDismissListener { if (popup === this) popup = null }
    }
    popup = pw
    pw.showAtLocation(root, Gravity.BOTTOM or Gravity.END, dp(8), root.paddingBottom + bar.height + dp(4))
}

// ======================================================================
//  Iestatījumi – izvēlne uz augšu ar slēdžiem un rūtiņām
// ======================================================================

fun BrowserActivity.openSettings() {
    popup?.dismiss()
    val p = pal
    val box = column().apply {
        background = rounded(p.bar, dp(16).toFloat(), 1, p.divider)
        setPadding(dp(16), dp(12), dp(12), dp(12))
    }
    box.addView(label("Iestatījumi", p.text, 17f, bold = true).apply { setPadding(0, 0, 0, dp(8)) })

    box.addView(section("Tēma"))
    box.addView(segmented(listOf("Sistēma", "Gaišā", "Tumšā"), prefs.theme) { prefs.theme = it; applyTheme(rebuildWebs = true); openSettings() })
    box.addView(section("Meklētājs"))
    box.addView(segmented(listOf("Google", "DuckDuckGo", "Bing"), prefs.engine) { prefs.engine = it })

    box.addView(section("Bloķētājs"))
    box.addView(switchRow("Reklāmu un izsekotāju bloķētājs", prefs.adBlock) { prefs.adBlock = it; cur?.web?.reload() })
    box.addView(switchRow("Aizvērt uznirstošos logus automātiski", prefs.killOverlays) { prefs.killOverlays = it })

    box.addView(section("Lēnais internets"))
    box.addView(segmented(listOf("Izslēgts", "Taupīgais", "Minimālais"), prefs.liteLevel) { prefs.liteLevel = it; updateLite(reloadCurrent = true) })
    box.addView(label("Ja tīkls lēns:", pal.dim, 13f).apply { setPadding(0, dp(10), 0, dp(4)) })
    box.addView(segmented(listOf("Jautāt", "Automātiski", "Neko"), prefs.liteAuto) { prefs.liteAuto = it; updateLite() })
    box.addView(checkRow("Taupīgajā režīmā neielādēt attēlus", prefs.liteNoImages) { prefs.liteNoImages = it })

    box.addView(section("Pārlūkošana"))
    box.addView(switchRow("JavaScript", prefs.javascript) { prefs.javascript = it; applySettingsAll() })
    box.addView(switchRow("Tumšais režīms lapām", prefs.darkPages) { prefs.darkPages = it; applySettingsAll() })
    box.addView(checkRow("Jaunas cilnes datora skatā", prefs.desktopDefault) { prefs.desktopDefault = it })

    box.addView(section("Paroles"))
    box.addView(switchRow("Piedāvāt saglabāt paroles", prefs.savePasswords) { prefs.savePasswords = it })
    box.addView(buttonRow("Saglabātās paroles") { popup?.dismiss(); openPasswords() })

    box.addView(section("Dati (tikai šim režīmam)"))
    box.addView(buttonRow("Notīrīt vēsturi") {
        confirm("Notīrīt visu vēsturi šajā režīmā?") { store(mode).clearHistory(); toast("Vēsture notīrīta") }
    })
    box.addView(buttonRow("Notīrīt sīkdatnes un kešu") {
        confirm("Izdzēst sīkdatnes, vietņu datus un kešu šajā režīmā? Tiksi izrakstīts no vietnēm.") {
            clearSiteData(mode); toast("Notīrīts")
        }
    })
    box.addView(label("Brauzer ${versionName()}", p.dim, 12f).apply { setPadding(0, dp(12), 0, 0) })

    showUpPopup(box, (resources.displayMetrics.widthPixels - dp(16)).coerceAtMost(dp(420)))
}

private fun BrowserActivity.versionName(): String =
    runCatching { packageManager.getPackageInfo(packageName, 0).versionName }.getOrNull() ?: ""

private fun BrowserActivity.section(t: String) = label(t.uppercase(), pal.accent, 11f, bold = true).apply {
    setPadding(0, dp(14), 0, dp(4)); letterSpacing = 0.08f
}

private fun BrowserActivity.switchRow(text: String, value: Boolean, onChange: (Boolean) -> Unit): View {
    val r = row().apply { minimumHeight = dp(44) }
    r.addView(label(text, pal.text, 14.5f, lines = 2), lp(0, -2, 1f))
    @Suppress("DEPRECATION")
    val sw = Switch(this).apply {
        isChecked = value
        thumbTintList = ColorStateList(arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()), intArrayOf(pal.accent, pal.dim))
        trackTintList = ColorStateList(arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()), intArrayOf(withAlpha(pal.accent, 0x77), withAlpha(pal.dim, 0x55)))
        setOnCheckedChangeListener { _, c -> onChange(c) }
    }
    r.addView(sw)
    r.setOnClickListener { sw.toggle() }
    return r
}

private fun BrowserActivity.checkRow(text: String, value: Boolean, onChange: (Boolean) -> Unit): View {
    val cb = CheckBox(this).apply {
        this.text = text
        isChecked = value
        setTextColor(pal.text)
        textSize = 14f
        buttonTintList = ColorStateList.valueOf(pal.accent)
        setOnCheckedChangeListener { _, c -> onChange(c) }
        minimumHeight = dp(40)
    }
    return cb
}

private fun BrowserActivity.buttonRow(text: String, onClick: () -> Unit) = label(text, pal.accent, 14.5f).apply {
    setPadding(0, dp(11), 0, dp(11))
    background = ripple(0, withAlpha(pal.accent, 0x22), dp(8).toFloat())
    setOnClickListener { onClick() }
}

private fun BrowserActivity.segmented(options: List<String>, selected: Int, onPick: (Int) -> Unit): View {
    val r = row().apply { background = rounded(pal.field, dp(10).toFloat(), 1, pal.divider); setPadding(dp(3), dp(3), dp(3), dp(3)) }
    val views = ArrayList<TextView>()
    fun paint(sel: Int) = views.forEachIndexed { i, v ->
        v.setTextColor(if (i == sel) pal.bar else pal.text)
        v.background = if (i == sel) rounded(pal.accent, dp(8).toFloat()) else ripple(0, withAlpha(pal.text, 0x22), dp(8).toFloat())
    }
    options.forEachIndexed { i, o ->
        val v = label(o, pal.text, 13.5f).apply {
            gravity = Gravity.CENTER
            setPadding(0, dp(8), 0, dp(8))
            setOnClickListener { paint(i); onPick(i) }
        }
        views += v
        r.addView(v, lp(0, -2, 1f))
    }
    paint(selected)
    return r
}

fun BrowserActivity.confirm(msg: String, onYes: () -> Unit) {
    AlertDialog.Builder(this, dialogTheme())
        .setMessage(msg)
        .setPositiveButton("Jā") { _, _ -> onYes() }
        .setNegativeButton("Atcelt", null)
        .show()
}

// ======================================================================
//  Pilnekrāna paneļi
// ======================================================================

/** Atver paneli virs lapas: galvene ar "atpakaļ", virsrakstu un papildu darbību. */
fun BrowserActivity.openPanel(tag: String, title: String, action: Pair<String, () -> Unit>? = null, body: View): View {
    closePanel()
    hideKeyboard()
    val p = pal
    val v = column().apply {
        setBackgroundColor(p.bg)
        isClickable = true
        this.tag = tag
    }
    val head = row().apply { setPadding(dp(4), dp(4), dp(8), dp(4)); setBackgroundColor(p.bar) }
    head.addView(iconView(R.drawable.ic_back, p.text).apply { setOnClickListener { closePanel() } })
    head.addView(label(title, p.text, 18f, bold = true).apply { setPadding(dp(8), 0, 0, 0) }, lp(0, -2, 1f))
    if (action != null) head.addView(label(action.first, p.accent, 14f, bold = true).apply {
        setPadding(dp(12), dp(10), dp(12), dp(10))
        background = ripple(0, withAlpha(p.accent, 0x22), dp(8).toFloat())
        setOnClickListener { action.second() }
    })
    v.addView(head)
    v.addView(hline(this, p.divider))
    v.addView(body, lp(h = 0, weight = 1f))
    root.addView(v, FrameLayout.LayoutParams(-1, -1))
    panel = v
    return v
}

fun BrowserActivity.closePanel() {
    panel?.let { root.removeView(it) }
    panel = null
}

private fun BrowserActivity.emptyText(t: String) = label(t, pal.dim, 14f, lines = 0).apply {
    gravity = Gravity.CENTER; setPadding(dp(24), dp(48), dp(24), dp(48))
}

/** Vienkāršs saraksta adapteris, kas skatus būvē ar lambdu. */
class LambdaAdapter<T>(var items: List<T>, val bind: (T) -> View) : BaseAdapter() {
    override fun getCount() = items.size
    override fun getItem(position: Int) = items[position]
    override fun getItemId(position: Int) = position.toLong()
    override fun getView(position: Int, convertView: View?, parent: ViewGroup?) = bind(items[position])
}

private fun BrowserActivity.listRow(icon: Int, title: String, sub: String, onClick: () -> Unit, onRemove: (() -> Unit)?): View {
    val p = pal
    val r = row().apply {
        setPadding(dp(16), dp(10), dp(6), dp(10))
        background = ripple(0, withAlpha(p.text, 0x22))
        setOnClickListener { onClick() }
    }
    r.addView(ImageView(this).apply { setImageResource(icon); imageTintList = ColorStateList.valueOf(p.dim) },
        LinearLayout.LayoutParams(dp(20), dp(20)).apply { rightMargin = dp(14) })
    val col = column()
    col.addView(label(title, p.text, 14.5f))
    col.addView(label(sub, p.dim, 12f))
    r.addView(col, lp(0, -2, 1f))
    if (onRemove != null) r.addView(iconView(R.drawable.ic_close, p.dim, 40, 11).apply { setOnClickListener { onRemove() } })
    return r
}

// ---------------- Cilnes ----------------

fun BrowserActivity.openTabs(showIncognito: Boolean = cur?.incognito == true) {
    popup?.dismiss()
    address.clearFocus()
    val p = Palette.of(mode, showIncognito, isDark())
    val list = tabs[mode]!!.filter { it.incognito == showIncognito }

    val body = column()
    // Pārslēgs: Cilnes / Inkognito
    val toggle = row().apply { setPadding(dp(12), dp(10), dp(12), dp(6)) }
    fun pill(text: String, active: Boolean, onClick: () -> Unit) = label(text, if (active) p.bar else p.text, 14f, bold = true).apply {
        gravity = Gravity.CENTER
        setPadding(dp(16), dp(8), dp(16), dp(8))
        background = if (active) rounded(p.accent, dp(18).toFloat()) else rounded(0, dp(18).toFloat(), 1, p.divider)
        setOnClickListener { onClick() }
    }
    val nN = tabs[mode]!!.count { !it.incognito }
    val nI = tabs[mode]!!.count { it.incognito }
    toggle.addView(pill("Cilnes $nN", !showIncognito) { if (showIncognito) openTabs(false) })
    toggle.addView(View(this), LinearLayout.LayoutParams(dp(8), 1))
    toggle.addView(pill("Inkognito $nI", showIncognito) { if (!showIncognito) openTabs(true) })
    body.addView(toggle)

    val scroll = ScrollView(this)
    val listBox = column().apply { setPadding(dp(12), dp(6), dp(12), dp(12)) }
    if (list.isEmpty()) listBox.addView(label(if (showIncognito) "Nav atvērtu inkognito cilņu.\nInkognito nesaglabā vēsturi, sīkdatnes un paroles." else "Nav atvērtu cilņu.",
        p.dim, 14f, lines = 0).apply { gravity = Gravity.CENTER; setPadding(dp(16), dp(40), dp(16), dp(40)) })
    list.forEach { t ->
        val isCur = t === cur
        val card = row().apply {
            setPadding(dp(14), dp(12), dp(4), dp(12))
            background = rounded(p.field, dp(14).toFloat(), if (isCur) dp(2) else 1, if (isCur) p.accent else p.divider)
            setOnClickListener { closePanel(); showTab(t) }
        }
        val col = column()
        val title = t.title.ifBlank { if (isInternal(t.url)) "Jauna cilne" else t.url }
        col.addView(label(title, p.text, 14.5f, bold = isCur))
        col.addView(label(if (isInternal(t.url)) "" else (Uri.parse(t.url).host ?: t.url), p.dim, 12f))
        card.addView(col, lp(0, -2, 1f))
        card.addView(iconView(R.drawable.ic_close, p.dim, 40, 11).apply {
            setOnClickListener {
                closeTab(t)
                if (tabs[mode]!!.any { it.incognito == showIncognito }) openTabs(showIncognito) else { closePanel() }
            }
        })
        listBox.addView(card, lp().apply { bottomMargin = dp(8) })
    }
    scroll.addView(listBox)
    body.addView(scroll, lp(h = 0, weight = 1f))

    // Apakšā: liela "+" poga. Klikšķis = jauna cilne; turēt 3 s = otrs režīms.
    val bottom = FrameLayout(this).apply { setPadding(0, dp(8), 0, dp(12)) }
    val plus = ImageView(this).apply {
        setImageResource(R.drawable.ic_add)
        imageTintList = ColorStateList.valueOf(p.bar)
        setPadding(dp(14), dp(14), dp(14), dp(14))
        background = ripple(p.accent, withAlpha(p.bar, 0x55), dp(28).toFloat())
        elevation = dp(4).toFloat()
        holdOrClick(BrowserActivity.HOLD_MS, { closePanel(); newTab(null, showIncognito) }, { switchMode() })
    }
    bottom.addView(plus, FrameLayout.LayoutParams(dp(56), dp(56), Gravity.CENTER))
    body.addView(bottom)

    val v = openPanel("tabs", if (showIncognito) "Inkognito" else "Cilnes",
        if (list.isNotEmpty()) "Aizvērt visas" to {
            confirm("Aizvērt visas ${if (showIncognito) "inkognito " else ""}cilnes?") { closeAll(showIncognito); closePanel() }
        } else null, body)
    // paneļa krāsas pēc izvēlētās grupas
    v.setBackgroundColor(p.bg)
    ((v as LinearLayout).getChildAt(0)).setBackgroundColor(p.bar)
    ((v.getChildAt(0) as LinearLayout).getChildAt(0) as ImageView).imageTintList = ColorStateList.valueOf(p.text)
    ((v.getChildAt(0) as LinearLayout).getChildAt(1) as TextView).setTextColor(p.text)
}

// ---------------- Vēsture ----------------

fun BrowserActivity.openHistory() {
    val st = store(mode)
    val body = column()
    val search = EditText(this).apply {
        hint = "Meklēt vēsturē"
        setSingleLine()
        textSize = 14.5f
        setTextColor(pal.text); setHintTextColor(pal.dim)
        background = rounded(pal.field, dp(20).toFloat(), 1, pal.divider)
        setPadding(dp(16), dp(10), dp(16), dp(10))
        importantForAutofill = View.IMPORTANT_FOR_AUTOFILL_NO
    }
    body.addView(search, lp().apply { setMargins(dp(12), dp(10), dp(12), dp(6)) })
    val lv = ListView(this).apply { divider = null; selector = transparent() }
    val empty = emptyText("Vēsture ir tukša.\nTā tiek glabāta 30 dienas.")
    lateinit var adapter: LambdaAdapter<HistoryItem>
    fun refresh() {
        adapter.items = st.history(search.text.toString())
        adapter.notifyDataSetChanged()
        empty.visibility = if (adapter.items.isEmpty()) View.VISIBLE else View.GONE
    }
    adapter = LambdaAdapter(emptyList()) { h ->
        listRow(R.drawable.ic_history, h.title.ifBlank { h.url },
            DateUtils.getRelativeTimeSpanString(h.ts).toString() + " · " + (Uri.parse(h.url).host ?: h.url),
            { closePanel(); cur?.let { load(it, h.url) } },
            { st.deleteHistory(h.id); refresh() })
    }
    lv.adapter = adapter
    body.addView(empty)
    body.addView(lv, lp(h = 0, weight = 1f))
    search.addTextChangedListener(object : TextWatcher {
        override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun afterTextChanged(s: Editable?) = refresh()
    })
    refresh()
    openPanel("history", "Vēsture", "Notīrīt" to {
        confirm("Notīrīt visu vēsturi šajā režīmā?") { st.clearHistory(); refresh() }
    }, body)
}

// ---------------- Lejupielādes ----------------

fun BrowserActivity.openDownloads() {
    val st = store(mode)
    val dm = getSystemService(DownloadManager::class.java)
    val body = column()
    val lv = ListView(this).apply { divider = null; selector = transparent() }
    val empty = emptyText("Lejupielāžu vēl nav.")
    lateinit var adapter: LambdaAdapter<DownloadItem>
    fun status(id: Long): String = runCatching {
        dm.query(DownloadManager.Query().setFilterById(id)).use { c ->
            if (!c.moveToFirst()) return@use "Fails izdzēsts"
            val s = c.getInt(c.getColumnIndexOrThrow(DownloadManager.COLUMN_STATUS))
            val done = c.getLong(c.getColumnIndexOrThrow(DownloadManager.COLUMN_BYTES_DOWNLOADED_SO_FAR))
            val total = c.getLong(c.getColumnIndexOrThrow(DownloadManager.COLUMN_TOTAL_SIZE_BYTES))
            val size = android.text.format.Formatter.formatShortFileSize(this, if (total > 0) total else done)
            when (s) {
                DownloadManager.STATUS_SUCCESSFUL -> "Pabeigts · $size"
                DownloadManager.STATUS_FAILED -> "Neizdevās"
                DownloadManager.STATUS_PAUSED -> "Pauzēts"
                else -> if (total > 0) "Lejupielādē ${done * 100 / total}%" else "Lejupielādē…"
            }
        }
    }.getOrDefault("")
    fun statusOf(d: DownloadItem): String {
        if (d.dmId >= 0) return status(d.dmId)
        HlsService.status[d.dmId]?.let { return it }
        return if (d.url.startsWith("content://")) "Pabeigts" else "Pārtraukts"
    }
    fun refresh() {
        adapter.items = st.downloads(); adapter.notifyDataSetChanged()
        empty.visibility = if (adapter.items.isEmpty()) View.VISIBLE else View.GONE
    }
    adapter = LambdaAdapter(emptyList()) { d ->
        listRow(R.drawable.ic_download, d.name, statusOf(d), {
            if (d.dmId < 0) {
                if (d.url.startsWith("content://")) runCatching {
                    val uri = Uri.parse(d.url)
                    startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(uri, contentResolver.getType(uri) ?: "video/*")
                        .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
                }.onFailure { toast("Nav lietotnes, ar ko atvērt") }
                else if (HlsService.status[d.dmId]?.startsWith("Lejupielādē") == true || HlsService.status[d.dmId] == "Gaida…")
                    confirm("Atcelt lejupielādi?") { HlsService.cancel(d.dmId); refresh() }
                else toast(HlsService.status[d.dmId] ?: "Fails nav pieejams")
                return@listRow
            }
            val uri = dm.getUriForDownloadedFile(d.dmId)
            if (uri == null) toast("Fails nav pieejams")
            else runCatching {
                startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(uri, dm.getMimeTypeForDownloadedFile(d.dmId))
                    .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
            }.onFailure { toast("Nav lietotnes, ar ko atvērt") }
        }, { st.deleteDownload(d.dmId); refresh() })
    }
    lv.adapter = adapter
    body.addView(empty)
    body.addView(lv, lp(h = 0, weight = 1f))
    refresh()
    openPanel("downloads", "Lejupielādes", "Mape" to {
        runCatching { startActivity(Intent(DownloadManager.ACTION_VIEW_DOWNLOADS)) }
    }, body)
}

// ---------------- Paplašinājumi ----------------

fun BrowserActivity.openExtensions() {
    val p = pal
    val box = column().apply { setPadding(dp(16), dp(8), dp(12), dp(24)) }
    @Suppress("DEPRECATION")
    fun sw(value: Boolean, onChange: (Boolean) -> Unit) = android.widget.Switch(this).apply {
        isChecked = value
        thumbTintList = ColorStateList(arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()), intArrayOf(p.accent, p.dim))
        trackTintList = ColorStateList(arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()), intArrayOf(withAlpha(p.accent, 0x77), withAlpha(p.dim, 0x55)))
        setOnCheckedChangeListener { _, c -> onChange(c) }
    }
    fun header(icon: Int, name: String, desc: String, value: Boolean?, onChange: (Boolean) -> Unit) {
        val r = row().apply { setPadding(0, dp(14), 0, dp(6)) }
        r.addView(ImageView(this).apply { setImageResource(icon); imageTintList = ColorStateList.valueOf(p.accent) },
            LinearLayout.LayoutParams(dp(26), dp(26)).apply { rightMargin = dp(14) })
        val col = column()
        col.addView(label(name, p.text, 15.5f, bold = true))
        col.addView(label(desc, p.dim, 12.5f, lines = 4))
        r.addView(col, lp(0, -2, 1f))
        if (value != null) r.addView(sw(value, onChange))
        box.addView(r)
    }
    fun check(text: String, value: Boolean, onChange: (Boolean) -> Unit) = box.addView(CheckBox(this).apply {
        this.text = text; isChecked = value; setTextColor(p.text); textSize = 13.5f
        buttonTintList = ColorStateList.valueOf(p.accent)
        setOnCheckedChangeListener { _, c -> onChange(c) }
    }, lp().apply { leftMargin = dp(32) })

    // ---- Reklāmu bloķētājs ----
    val t = cur
    header(R.drawable.ic_shield, "Reklāmu bloķētājs",
        "Bloķē reklāmas un izsekotājus vēl pirms ielādes.\nŠajā lapā bloķēti: ${t?.blocked ?: 0} · šomēnes: ${prefs.statBlocked + Stats.blocked.get()}",
        prefs.adBlock) { prefs.adBlock = it; t?.web?.reload() }
    Filters.LISTS.forEach { l ->
        check(l.name, l.id in prefs.lists) { on ->
            prefs.lists = if (on) prefs.lists + l.id else prefs.lists - l.id
            Thread { Filters.load(applicationContext, prefs.lists); if (on) Filters.update(applicationContext, setOf(l.id), force = false) }.start()
        }
    }
    val last = Filters.lastUpdate(this)
    val info = label("Noteikumi: ${Filters.ruleCount()} · atjaunināts: " +
        (if (last == 0L) "vēl nav" else DateUtils.getRelativeTimeSpanString(last).toString()), p.dim, 12.5f).apply { setPadding(dp(40), dp(4), 0, 0) }
    box.addView(info)
    box.addView(label("Atjaunināt sarakstus tagad", p.accent, 14f).apply {
        setPadding(dp(40), dp(10), 0, dp(10))
        setOnClickListener {
            if (Filters.updating) return@setOnClickListener
            info.text = "Lejupielādē…"
            Thread {
                Filters.update(applicationContext, prefs.lists, force = true)
                runOnUiThread { info.text = "Noteikumi: ${Filters.ruleCount()} · atjaunināts tikko" }
            }.start()
        }
    })
    box.addView(hline(this, p.divider))

    header(R.drawable.ic_close, "Uznirstošo logu aizvērējs",
        "Automātiski paslēpj lielus logus, kas pārklāj lapu (abonēšanas, sīkdatņu u.c.), ja tie parādās paši – nevis pēc tava pieskāriena.",
        prefs.killOverlays) { prefs.killOverlays = it }
    box.addView(hline(this, p.divider))

    // ---- Mani bloķētie elementi ----
    val st = store(mode)
    val rules = st.allRules().filter { it.selector != UNLOCK_SCROLL }
    header(R.drawable.ic_select, "Mani bloķētie elementi",
        if (rules.isEmpty()) "Turi pirkstu uz lapas elementa vai izvēlnē izvēlies \"Bloķēt elementu\"." else "${rules.size} noteikumi (šim režīmam)", null) {}
    rules.forEach { r ->
        val row = row().apply { setPadding(dp(40), dp(2), 0, dp(2)) }
        val col = column()
        col.addView(label(r.host, p.text, 13.5f))
        col.addView(label(r.selector, p.dim, 12f, lines = 2).apply { typeface = android.graphics.Typeface.MONOSPACE })
        row.addView(col, lp(0, -2, 1f))
        row.addView(iconView(R.drawable.ic_close, p.dim, 40, 11).apply {
            setOnClickListener {
                st.deleteRule(r.uuid)
                if (st.allRules().none { it.host == r.host && it.selector != UNLOCK_SCROLL })
                    st.allRules().filter { it.host == r.host }.forEach { st.deleteRule(it.uuid) }
                openExtensions()
            }
        })
        box.addView(row)
    }
    box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).topMargin = dp(10) })

    // ---- Lēnais internets ----
    val lvlName = arrayOf("izslēgts", "taupīgais", "minimālais")[liteLevel]
    header(R.drawable.ic_bolt, "Lēnā interneta režīms",
        "Pašlaik: $lvlName" + (if (net.slow) " · tīkls lēns" else "") +
            "\nMinimālajā režīmā šomēnes ietaupīts: " + android.text.format.Formatter.formatShortFileSize(this, prefs.statSaved + Stats.saved.get()),
        null) {}
    box.addView(hline(this, p.divider))

    header(R.drawable.ic_desktop, "Tumšais režīms lapām",
        "Pārkrāso gaišas lapas tumšā tēmā (strādā, ja ieslēgta tumšā tēma).", prefs.darkPages) { prefs.darkPages = it; applySettingsAll() }

    box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).topMargin = dp(10) })

    // ---- Paplašinājumi (iebūvētie + instalētie) ----
    box.addView(label("PAPLAŠINĀJUMI", p.accent, 12f, bold = true).apply { letterSpacing = 0.08f; setPadding(0, dp(18), 0, dp(2)) })
    Extensions.all.forEach { e ->
        val sub = buildString {
            append("v").append(e.version)
            if (e.builtin) append(" · iebūvēts") else if (e.author.isNotBlank()) append(" · ").append(e.author)
            if (e.description.isNotBlank()) append("\n").append(e.description)
        }
        header(if (e.permissions.contains("media")) R.drawable.ic_download else R.drawable.ic_extension, e.name, sub,
            Extensions.isEnabled(this, e.id)) { on -> Extensions.setEnabled(this, e.id, on); refreshExtensions() }
        if (e.permissions.contains("media") && Extensions.isEnabled(this, e.id)) {
            val n = visibleMedia(t).size
            box.addView(label(if (n > 0) "Šajā lapā atrasti $n faili – spied lejupielādes pogu virs adreses joslas." else "Šajā lapā lejupielādējams saturs nav atrasts.",
                if (n > 0) p.accent else p.dim, 12.5f, lines = 2).apply { setPadding(dp(40), 0, 0, dp(4)) })
        }
        if (!e.builtin) box.addView(label("Noņemt", 0xFFE53935.toInt(), 13.5f).apply {
            setPadding(dp(40), dp(4), 0, dp(8))
            setOnClickListener { confirm("Noņemt paplašinājumu \"${e.name}\"?") { Extensions.remove(applicationContext, e.id); refreshExtensions(); openExtensions() } }
        })
    }
    box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).topMargin = dp(12) })
    val add = row().apply {
        setPadding(0, dp(14), 0, dp(14))
        background = ripple(0, withAlpha(p.accent, 0x22), dp(10).toFloat())
        isClickable = true
        setOnClickListener { pickExtensionFile() }
    }
    add.addView(ImageView(this).apply { setImageResource(R.drawable.ic_add); imageTintList = ColorStateList.valueOf(p.accent) },
        LinearLayout.LayoutParams(dp(26), dp(26)).apply { rightMargin = dp(14) })
    val addCol = column()
    addCol.addView(label("Pievienot paplašinājumu no ierīces", p.accent, 15f, bold = true))
    addCol.addView(label(".zip fails ar manifest.json", p.dim, 12.5f))
    add.addView(addCol, lp(0, -2, 1f))
    box.addView(add)
    box.addView(label("Paplašinājumu veikals (telefonam un Windows) – drīzumā.", p.dim, 12.5f, lines = 2).apply { setPadding(dp(40), 0, 0, 0) })
    openPanel("ext", "Paplašinājumi", null, ScrollView(this).apply { addView(box) })
}

// ---------------- Paroles ----------------

fun BrowserActivity.openPasswords() {
    val st = store(mode)
    val body = column()
    val lv = ListView(this).apply { divider = null; selector = transparent() }
    val empty = emptyText("Saglabātu paroļu nav.\nTās tiek piedāvātas saglabāt, kad piesakies vietnē.")
    lateinit var adapter: LambdaAdapter<Credential>
    fun refresh() {
        adapter.items = st.allPasswords(); adapter.notifyDataSetChanged()
        empty.visibility = if (adapter.items.isEmpty()) View.VISIBLE else View.GONE
    }
    adapter = LambdaAdapter(emptyList()) { c ->
        listRow(R.drawable.ic_key, c.host, c.user.ifEmpty { "(bez lietotājvārda)" }, {
            AlertDialog.Builder(this, dialogTheme())
                .setTitle(c.host)
                .setMessage("Lietotājs: ${c.user}\nParole: ${c.pass}")
                .setPositiveButton("Kopēt paroli") { _, _ ->
                    val cm = getSystemService(ClipboardManager::class.java)
                    val clip = ClipData.newPlainText("parole", c.pass)
                    clip.description.extras = android.os.PersistableBundle().apply { putBoolean("android.content.extra.IS_SENSITIVE", true) }
                    cm.setPrimaryClip(clip)
                }
                .setNegativeButton("Aizvērt", null)
                .show()
        }, { confirm("Dzēst paroli vietnei ${c.host}?") { st.deletePassword(c.host, c.user); refresh() } })
    }
    lv.adapter = adapter
    body.addView(empty)
    body.addView(lv, lp(h = 0, weight = 1f))
    refresh()
    openPanel("passwords", "Paroles", null, body)
}
