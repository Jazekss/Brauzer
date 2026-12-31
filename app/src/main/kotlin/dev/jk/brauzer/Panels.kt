package dev.jk.brauzer

import android.os.Build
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
    val share = iconView(R.drawable.ic_share, p.text).apply {
        setOnClickListener { popup?.dismiss(); share(t) }
        setOnLongClickListener { popup?.dismiss(); shareQr(t); true }
    }
    val st = store(t.base)
    val marked = !isInternal(t.url) && st.isBookmarked(t.url)
    val star = iconView(if (marked) R.drawable.ic_star else R.drawable.ic_star_border, if (marked) p.accent else p.text).apply {
        alpha = if (isInternal(t.url)) 0.35f else 1f
        setOnClickListener {
            popup?.dismiss()
            if (isInternal(t.url)) return@setOnClickListener
            if (marked) { st.removeBookmark(t.url); toast(tr("Noņemts no grāmatzīmēm")); bookmarksChanged() }
            else bookmarkPage(t)
        }
    }
    listOf(back, fwd, reload, star, desk, share).forEach { nav.addView(it, lp(0, dp(44), 1f)) }
    box.addView(nav)
    box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).setMargins(0, dp(4), 0, dp(4)) })

    Updates.available(this)?.let { v ->
        box.addView(menuItem(R.drawable.ic_download, tr("Atjaunināt uz {0}", v)).apply {
            (getChildAt(0) as ImageView).imageTintList = ColorStateList.valueOf(p.accent)
            (getChildAt(1) as TextView).setTextColor(p.accent)
            setOnClickListener { popup?.dismiss(); Updates.offer(this@openMenu, v) }
        })
    }
    // "Jauna cilne": klikšķis = jauna cilne, turēt 3 s = pārslēgt režīmu
    box.addView(menuItem(R.drawable.ic_add, tr("Jauna cilne")).apply {
        holdOrClick(BrowserActivity.HOLD_MS, { popup?.dismiss(); newTab(null, false, sameGroup = true) }, { switchMode() })
    })
    if (mode != Mode.SECRET) box.addView(menuItem(R.drawable.ic_incognito, tr("Jauna inkognito cilne")).apply {
        setOnClickListener { popup?.dismiss(); newTab(null, true) }
    })
    box.addView(menuItem(R.drawable.ic_star, tr("Grāmatzīmes")).apply { setOnClickListener { popup?.dismiss(); openBookmarks() } })
    box.addView(menuItem(R.drawable.ic_history, tr("Vēsture")).apply { setOnClickListener { popup?.dismiss(); openHistory() } })
    val found = visibleMedia(t).size
    box.addView(menuItem(R.drawable.ic_extension, tr("Paplašinājumi"), badge = if (found > 0) "● $found" else null).apply {
        if (found > 0) (getChildAt(childCount - 1) as android.widget.TextView).setTextColor(p.accent)
    }.apply { setOnClickListener { popup?.dismiss(); openExtensions() } })
    if (mode == Mode.SECRET) VaultExt.list(this).filter { it.on && it.action.isNotEmpty() }.forEach { e ->
        box.addView(menuItem(R.drawable.ic_extension, e.name).apply { setOnClickListener { popup?.dismiss(); VaultExt.run(this@openMenu, e) } })
    }
    box.addView(menuItem(R.drawable.ic_add, tr("Cilnes"), badge = tabs[mode]!!.size.toString()).apply {
        (getChildAt(0) as ImageView).setImageResource(0)
        (getChildAt(0) as ImageView).background = rounded(0, dp(4).toFloat(), dp(2), p.text)
        (getChildAt(0) as ImageView).layoutParams = LinearLayout.LayoutParams(dp(18), dp(18)).apply { rightMargin = dp(16); leftMargin = dp(3) }
        setOnClickListener { popup?.dismiss(); openTabs() }
    })
    if (mode != Mode.SECRET && Music.active) box.addView(menuItem(R.drawable.ic_headphones, tr("Mūzika"), badge = if (Music.on) "●" else null).apply {
        setOnClickListener { popup?.dismiss(); Music.show(this@openMenu) }
    })
    if (mode != Mode.SECRET && Sync.on(this) && Sync.received(this).isNotEmpty())
        box.addView(menuItem(R.drawable.ic_download, tr("Atsūtītās saites"), badge = Sync.unseen(this).takeIf { it > 0 }?.let { "● $it" }).apply {
            if (childCount > 2) (getChildAt(childCount - 1) as android.widget.TextView).setTextColor(p.accent)
            setOnClickListener { popup?.dismiss(); openReceived() }
        })
    if (mode != Mode.SECRET && Sync.on(this) && synchronized(Sync.otherTabs) { Sync.otherTabs.isNotEmpty() })
        box.addView(menuItem(R.drawable.ic_desktop, tr("Cilnes citās ierīcēs")).apply { setOnClickListener { popup?.dismiss(); openOtherTabs() } })
    box.addView(menuItem(R.drawable.ic_download, tr("Lejupielādes"), badge = dlBadge()).apply {
        if (childCount > 2) (getChildAt(childCount - 1) as android.widget.TextView).setTextColor(p.accent)
        setOnClickListener { popup?.dismiss(); openDownloads() }
    })
    box.addView(menuItem(R.drawable.ic_qr, tr("Skenēt QR")).apply { setOnClickListener { popup?.dismiss(); scanQr() } })
    box.addView(menuItem(R.drawable.ic_bookmark, tr("Lasīt vēlāk")).apply { setOnClickListener { popup?.dismiss(); openSaved() } })
    box.addView(menuItem(R.drawable.ic_eye, tr("Lapu sargi"), badge = st.watches().count { it.unseen }.takeIf { it > 0 }?.let { "● $it" }).apply {
        if (childCount > 2) (getChildAt(childCount - 1) as android.widget.TextView).setTextColor(p.accent)
        setOnClickListener { popup?.dismiss(); openWatches() }
    })
    if (!isInternal(t.url)) {
        box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).setMargins(0, dp(4), 0, dp(4)) })
        box.addView(menuItem(R.drawable.ic_article, tr("Lasīšanas režīms")).apply { setOnClickListener { popup?.dismiss(); openReaderFromPage(t) } })
        box.addView(menuItem(R.drawable.ic_globe, tr("Tulkot lapu")).apply { setOnClickListener { popup?.dismiss(); translatePage(t) } })
        box.addView(menuItem(R.drawable.ic_globe, tr("Tulkotājs")).apply { setOnClickListener { popup?.dismiss(); openTranslator() } })
        box.addView(menuItem(R.drawable.ic_headphones, tr("Lasi man priekšā")).apply { setOnClickListener { popup?.dismiss(); openReaderFromPage(t) { a -> openReader(a, t); readerPlayNow(a, t) } } })
        if (!t.incognito) box.addView(menuItem(R.drawable.ic_bookmark, tr("Saglabāt lasīšanai vēlāk")).apply { setOnClickListener { popup?.dismiss(); saveForLater(t) } })
        box.addView(menuItem(R.drawable.ic_eye, tr("Sekot izmaiņām lapā")).apply { setOnClickListener { popup?.dismiss(); startWatchPicker(t) } })
        box.addView(menuItem(R.drawable.ic_qr, tr("Kopīgot ar QR kodu")).apply { setOnClickListener { popup?.dismiss(); shareQr(t) } })
        if (Sync.on(this) && !t.incognito && mode != Mode.SECRET) box.addView(menuItem(R.drawable.ic_desktop, tr("Atvērt datorā")).apply {
            setOnClickListener { popup?.dismiss(); Sync.send(this@openMenu, "tab", t.title, "", t.url) { ok -> toast(if (ok) tr("Nosūtīts uz datoru") else tr("Neizdevās nosūtīt")) } }
        })
        box.addView(menuItem(R.drawable.ic_select, tr("Bloķēt elementu")).apply { setOnClickListener { popup?.dismiss(); startPicker(t) } })
        val host = t.pageHost
        if (host != null && prefs.adBlock) {
            val item = menuItem(R.drawable.ic_shield, tr("Bloķētājs šajā vietnē"))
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
                toast(if (off) tr("Bloķētājs izslēgts vietnei {0}", host.removePrefix("www.")) else tr("Bloķētājs ieslēgts"))
            }
            box.addView(item)
        }
        box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).setMargins(0, dp(4), 0, dp(4)) })
    }
    box.addView(menuItem(R.drawable.ic_settings, tr("Iestatījumi")).apply { setOnClickListener { popup?.dismiss(); openSettings() } })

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
    box.addView(label(tr("Iestatījumi"), p.text, 17f, bold = true).apply { setPadding(0, 0, 0, dp(8)) })

    box.addView(section(tr("Valoda")))
    val langSel = prefs.lang
    box.addView(label((if (langSel.isBlank()) tr("Pēc sistēmas") + " · " else "") + (L.LANGS[L.code] ?: L.code) + "  ▾", p.accent, 14.5f).apply {
        setPadding(0, dp(6), 0, dp(10))
        setOnClickListener { pickLanguage() }
    })

    box.addView(section(tr("Tēma")))
    box.addView(segmented(listOf(tr("Sistēma"), tr("Gaišā"), tr("Tumšā")), prefs.theme) { prefs.theme = it; applyTheme(rebuildWebs = true); openSettings() })
    box.addView(section(tr("Meklētājs")))
    box.addView(segmented(listOf("Google", "DuckDuckGo", "Bing"), prefs.engine) { prefs.engine = it })

    if (mode != Mode.SECRET) {
        box.addView(section(tr("Jauna cilne")))
        box.addView(switchRow(tr("Jaunās cilnes lapa"), prefs.startOn) { prefs.startOn = it; cur?.let { t -> if (isInternal(t.url)) t.web?.reload() } })
    }

    box.addView(section(tr("Grāmatzīmes")))
    box.addView(switchRow(tr("Grāmatzīmju josla augšā"), prefs.bookmarkBar) { prefs.bookmarkBar = it; buildBookmarkBar() })

    box.addView(section(tr("Bloķētājs")))
    box.addView(switchRow(tr("Reklāmu un izsekotāju bloķētājs"), prefs.adBlock) { prefs.adBlock = it; cur?.web?.reload() })
    box.addView(switchRow(tr("Aizvērt uznirstošos logus automātiski"), prefs.killOverlays) { prefs.killOverlays = it })

    box.addView(section(tr("Lēnais internets")))
    box.addView(segmented(listOf(tr("Izslēgts"), tr("Taupīgais"), tr("Minimālais")), prefs.liteLevel) { prefs.liteLevel = it; updateLite(reloadCurrent = true) })
    box.addView(label(tr("Ja tīkls lēns:"), pal.dim, 13f).apply { setPadding(0, dp(10), 0, dp(4)) })
    box.addView(segmented(listOf(tr("Jautāt"), tr("Automātiski"), tr("Neko")), prefs.liteAuto) { prefs.liteAuto = it; updateLite() })
    box.addView(checkRow(tr("Taupīgajā režīmā neielādēt attēlus"), prefs.liteNoImages) { prefs.liteNoImages = it })
    box.addView(buttonRow(tr("Datu patēriņš un mobilo datu limits") + (prefs.dataLimitMb.takeIf { it > 0 }?.let { " ($it MB)" } ?: "")) { popup?.dismiss(); openDataUsage() })

    box.addView(section(tr("Pārlūkošana")))
    box.addView(switchRow("JavaScript", prefs.javascript) { prefs.javascript = it; applySettingsAll() })
    box.addView(switchRow(tr("Tumšais režīms lapām"), prefs.darkPages) { prefs.darkPages = it; applySettingsAll() })
    box.addView(checkRow(tr("Jaunas cilnes datora skatā"), prefs.desktopDefault) { prefs.desktopDefault = it })

    box.addView(section(tr("Paroles")))
    box.addView(switchRow(tr("Piedāvāt saglabāt paroles"), prefs.savePasswords) { prefs.savePasswords = it })
    box.addView(buttonRow(tr("Saglabātās paroles")) { popup?.dismiss(); openPasswords() })

    box.addView(section(tr("Sinhronizācija")))
    if (!Sync.on(this)) {
        box.addView(label(tr("Grāmatzīmes, paroles, paslēptie elementi un atvērtās cilnes kopā ar datoru. Viss tiek šifrēts telefonā."), pal.dim, 12.5f, lines = 3))
        box.addView(buttonRow(tr("Skenēt QR no datora")) { popup?.dismiss(); scanQr() })
        box.addView(buttonRow(tr("Ielīmēt kodu")) { popup?.dismiss(); pasteSyncCode() })
        box.addView(buttonRow(tr("Ieslēgt (pirmā ierīce)")) { popup?.dismiss(); Sync.enable(this, null)?.let { toast(it) }; Sync.now(this) { openSettings() } })
    } else {
        val last = Sync.lastSync(this).takeIf { it > 0 }?.let { java.text.SimpleDateFormat("dd.MM. HH:mm", java.util.Locale.ROOT).format(java.util.Date(it)) } ?: "—"
        box.addView(label(tr("Ieslēgta · pēdējo reizi {0}", last) + Sync.lastError(this).takeIf { it.isNotEmpty() }?.let { "\n⚠ $it" }.orEmpty(), pal.dim, 12.5f, lines = 3))
        box.addView(buttonRow(tr("Sinhronizēt tagad")) {
            Sync.now(this) { e -> toast(if (e == null) tr("Sinhronizēts") else tr("Neizdevās: {0}", e)); if (popup?.isShowing == true) openSettings() }
        })
        box.addView(switchRow(tr("Sinhronizēt vēsturi"), prefs.syncHistory) { prefs.syncHistory = it; if (it) Sync.now(this) {} })
        box.addView(buttonRow(tr("Ierīces")) { openDevices() })
        box.addView(buttonRow(tr("Kopēt kodu citai ierīcei")) {
            getSystemService(android.content.ClipboardManager::class.java).setPrimaryClip(android.content.ClipData.newPlainText("sync", Sync.pairCode(this)))
            toast(tr("Kods nokopēts – nerādi to citiem"))
        })
        box.addView(buttonRow(tr("Izslēgt šajā telefonā")) { confirm(tr("Izslēgt sinhronizāciju šajā telefonā? Dati paliek.")) { Sync.disable(this); popup?.dismiss(); openSettings() } })
        box.addView(buttonRow(tr("Dzēst visu no servera")) {
            confirm(tr("Dzēst visus sinhronizētos datus no servera? Sinhronizācija izslēgsies visās ierīcēs.")) {
                Sync.wipeServer(this) { e -> toast(if (e == null) tr("Dati no servera izdzēsti") else tr("Neizdevās: {0}", e)) }
            }
        })
    }

    box.addView(section(tr("Ātri paslēpt inkognito")))
    box.addView(label(tr("Uzreiz atgriežas pie parastajām cilnēm. Darbojas arī, ilgi turot ciļņu pogu."), pal.dim, 12.5f, lines = 2))
    box.addView(switchRow(tr("Apgriežot telefonu ar ekrānu uz leju"), prefs.panicFlip) { prefs.panicFlip = it; panicSensor.stop(); panicSensor.start() })
    box.addView(switchRow(tr("Sakratot telefonu"), prefs.panicShake) { prefs.panicShake = it; panicSensor.stop(); panicSensor.start() })

    box.addView(section(tr("Atjauninājumi")))
    box.addView(switchRow(tr("Automātiski meklēt jaunu versiju"), prefs.updateCheck) { prefs.updateCheck = it })
    box.addView(buttonRow(Updates.available(this)?.let { tr("Instalēt versiju {0}", it) } ?: tr("Pārbaudīt tagad")) {
        popup?.dismiss()
        val v = Updates.available(this)
        if (v != null) Updates.offer(this, v) else Updates.check(this, manual = true)
    })

    box.addView(buttonRow(tr("Mājaslapa – visas JKapps lietotnes")) { popup?.dismiss(); newTab(Updates.SITE_URL, false, focus = false) })
    box.addView(buttonRow(tr("GitHub lapa")) { popup?.dismiss(); newTab(Updates.GITHUB_URL, false, focus = false) })

    box.addView(section(tr("Dati")))
    box.addView(buttonRow(tr("Notīrīt vēsturi")) {
        confirm(tr("Notīrīt visu pārlūkošanas vēsturi?")) { store(mode).clearHistory(); StartPage.refreshLinks(applicationContext, store(Mode.NORMAL)); toast(tr("Vēsture notīrīta")) }
    })
    box.addView(buttonRow(tr("Notīrīt sīkdatnes un kešu")) {
        confirm(tr("Izdzēst sīkdatnes, vietņu datus un kešu? Tiksi izrakstīts no vietnēm.")) {
            clearSiteData(mode); toast(tr("Notīrīts"))
        }
    })
    // Apakšā: kafijas poga pa kreisi, autors un versija pa labi
    val foot = row().apply { setPadding(0, dp(16), 0, dp(2)); gravity = Gravity.CENTER_VERTICAL }
    foot.addView(label("☕  " + tr("Uzsauc kafiju"), p.bar, 13.5f, bold = true).apply {
        setPadding(dp(14), dp(8), dp(16), dp(8))
        background = ripple(0xFFF59E0B.toInt(), withAlpha(p.bar, 0x44), dp(18).toFloat())
        setTextColor(0xFF1F1300.toInt())
        setOnClickListener { popup?.dismiss(); newTab(Updates.COFFEE_URL, false, focus = false) }
    })
    foot.addView(View(this), lp(0, 1, 1f))
    val info = column().apply { gravity = Gravity.END }
    info.addView(label(tr("Izstrādāja {0}", Updates.AUTHOR), p.dim, 12f).apply { gravity = Gravity.END })
    info.addView(label("Brauzer ${versionName()}", p.dim, 12f).apply { gravity = Gravity.END })
    foot.addView(info)
    box.addView(foot)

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

fun BrowserActivity.pickLanguage() {
    popup?.dismiss()
    val codes = listOf("") + L.LANGS.keys
    val names = codes.map { if (it.isBlank()) tr("Pēc sistēmas") else L.LANGS[it]!! }.toTypedArray()
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Valoda"))
        .setSingleChoiceItems(names, codes.indexOf(prefs.lang).coerceAtLeast(0)) { d, i ->
            d.dismiss()
            if (codes[i] == prefs.lang) return@setSingleChoiceItems
            prefs.lang = codes[i]
            L.init(this)
            Mode.entries.forEach { saveTabs(it) }
            recreate()
        }
        .show()
}

fun BrowserActivity.confirm(msg: String, onYes: () -> Unit) {
    AlertDialog.Builder(this, dialogTheme())
        .setMessage(msg)
        .setPositiveButton(tr("Jā")) { _, _ -> onYes() }
        .setNegativeButton(tr("Atcelt"), null)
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
    if (panel?.tag == "reader") readerDetached()
    if (!keepUndo) closedTabs.clear() // «Atsaukt» darbojas, līdz aizver ciļņu lapu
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

// ---------------- Vēsture ----------------

fun BrowserActivity.openHistory() {
    val st = store(mode)
    val body = column()
    val search = EditText(this).apply {
        hint = tr("Meklēt vēsturē")
        setSingleLine()
        textSize = 14.5f
        setTextColor(pal.text); setHintTextColor(pal.dim)
        background = rounded(pal.field, dp(20).toFloat(), 1, pal.divider)
        setPadding(dp(16), dp(10), dp(16), dp(10))
        importantForAutofill = View.IMPORTANT_FOR_AUTOFILL_NO
    }
    body.addView(search, lp().apply { setMargins(dp(12), dp(10), dp(12), dp(6)) })
    // ierīču filtrs – tikai, ja vēsturē ir ieraksti no citām ierīcēm (sinhronizācija)
    var devFilter: String? = null // null – visas, "" – šis telefons, citādi ierīces id
    val devs = if (mode == Mode.NORMAL) st.historyLatest(0).filter { it.dev.isNotEmpty() }.groupBy { it.dev }
        .map { (id, l) -> id to (l.firstOrNull { it.devName.isNotEmpty() }?.devName ?: tr("cita ierīce")) }.sortedBy { it.second } else emptyList()
    lateinit var refreshFn: () -> Unit
    if (devs.isNotEmpty()) {
        val opts = listOf<Pair<String?, String>>(null to tr("Visas ierīces"), "" to tr("Šis telefons")) + devs
        val chips = row().apply { setPadding(dp(12), 0, dp(12), dp(4)) }
        val views = ArrayList<android.widget.TextView>()
        fun paint() = opts.forEachIndexed { i, o -> val on = o.first == devFilter
            views[i].setTextColor(if (on) pal.bg else pal.text); views[i].background = rounded(if (on) pal.accent else pal.field, dp(16).toFloat(), if (on) 0 else 1, pal.divider) }
        for (o in opts) {
            val tv = label(o.second, pal.text, 13f).apply {
                setPadding(dp(12), dp(6), dp(12), dp(6)); maxLines = 1
                setOnClickListener { devFilter = o.first; paint(); refreshFn() }
            }
            views += tv
            chips.addView(tv, LinearLayout.LayoutParams(-2, -2).apply { rightMargin = dp(6) })
        }
        paint()
        body.addView(android.widget.HorizontalScrollView(this).apply { isHorizontalScrollBarEnabled = false; addView(chips) })
    }
    val lv = ListView(this).apply { divider = null; selector = transparent() }
    val empty = emptyText(tr("Vēsture ir tukša.\nTā tiek glabāta 30 dienas."))
    lateinit var adapter: LambdaAdapter<HistoryItem>
    fun refresh() {
        adapter.items = st.history(search.text.toString()).let { l -> devFilter?.let { f -> l.filter { it.dev == f } } ?: l }
        adapter.notifyDataSetChanged()
        empty.visibility = if (adapter.items.isEmpty()) View.VISIBLE else View.GONE
    }
    adapter = LambdaAdapter(emptyList()) { h ->
        listRow(R.drawable.ic_history, h.title.ifBlank { h.url },
            DateUtils.getRelativeTimeSpanString(h.ts).toString() + " · " + (Uri.parse(h.url).host ?: h.url) +
                (if (h.dev.isNotEmpty()) " · " + h.devName.ifEmpty { tr("cita ierīce") } else ""),
            { closePanel(); cur?.let { load(it, h.url) } },
            { st.deleteHistory(h.id); refresh() })
    }
    refreshFn = { refresh() }
    lv.adapter = adapter
    body.addView(empty)
    body.addView(lv, lp(h = 0, weight = 1f))
    search.addTextChangedListener(object : TextWatcher {
        override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun afterTextChanged(s: Editable?) = refresh()
    })
    refresh()
    openPanel("history", tr("Vēsture"), tr("Notīrīt") to {
        confirm(tr("Notīrīt visu vēsturi?")) { st.clearHistory(); refresh() }
    }, body)
}

// ---------------- Lejupielādes ----------------

fun BrowserActivity.openDownloads() {
    val st = store(mode)
    val dm = getSystemService(DownloadManager::class.java)
    val body = column()
    val lv = ListView(this).apply { divider = null; selector = transparent() }
    val empty = emptyText(tr("Lejupielāžu vēl nav."))
    lateinit var adapter: LambdaAdapter<DownloadItem>
    fun status(id: Long): String = runCatching {
        dm.query(DownloadManager.Query().setFilterById(id)).use { c ->
            if (!c.moveToFirst()) return@use tr("Fails izdzēsts")
            val s = c.getInt(c.getColumnIndexOrThrow(DownloadManager.COLUMN_STATUS))
            val done = c.getLong(c.getColumnIndexOrThrow(DownloadManager.COLUMN_BYTES_DOWNLOADED_SO_FAR))
            val total = c.getLong(c.getColumnIndexOrThrow(DownloadManager.COLUMN_TOTAL_SIZE_BYTES))
            val size = android.text.format.Formatter.formatShortFileSize(this, if (total > 0) total else done)
            when (s) {
                DownloadManager.STATUS_SUCCESSFUL -> tr("Pabeigts") + " · $size"
                DownloadManager.STATUS_FAILED -> tr("Neizdevās")
                DownloadManager.STATUS_PAUSED -> tr("Pauzēts")
                else -> if (total > 0) tr("Lejupielādē {0}%", done * 100 / total) else tr("Lejupielādē…")
            }
        }
    }.getOrDefault("")
    fun statusOf(d: DownloadItem): String {
        if (d.dmId >= 0) return status(d.dmId)
        HlsService.status[d.dmId]?.let { return it }
        return if (d.url.startsWith("content://")) tr("Pabeigts") else tr("Pārtraukts")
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
                }.onFailure { toast(tr("Nav lietotnes, ar ko atvērt")) }
                else if (HlsService.status[d.dmId]?.startsWith(tr("Lejupielādē")) == true || HlsService.status[d.dmId] == "Gaida…")
                    confirm(tr("Atcelt lejupielādi?")) { HlsService.cancel(d.dmId); refresh() }
                else toast(HlsService.status[d.dmId] ?: tr("Fails nav pieejams"))
                return@listRow
            }
            val uri = dm.getUriForDownloadedFile(d.dmId)
            if (uri == null) toast(tr("Fails nav pieejams"))
            else runCatching {
                startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(uri, dm.getMimeTypeForDownloadedFile(d.dmId))
                    .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
            }.onFailure { toast(tr("Nav lietotnes, ar ko atvērt")) }
        }, { st.deleteDownload(d.dmId); refresh() })
    }
    lv.adapter = adapter
    body.addView(empty)
    body.addView(lv, lp(h = 0, weight = 1f))
    refresh()
    openPanel("downloads", tr("Lejupielādes"), tr("Mape") to {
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
    header(R.drawable.ic_shield, tr("Reklāmu bloķētājs"),
        tr("Bloķē reklāmas un izsekotājus vēl pirms ielādes.\nŠajā lapā bloķēti: {0} · šomēnes: {1}", t?.blocked ?: 0, prefs.statBlocked + Stats.blocked.get()),
        prefs.adBlock) { prefs.adBlock = it; t?.web?.reload() }
    box.addView(label(tr("Vietnes") + " ›", p.accent, 14.5f, bold = true).apply {
        setPadding(dp(40), dp(8), 0, dp(10))
        setOnClickListener { openSites() }
    })
    Filters.LISTS.forEach { l ->
        check(l.name, l.id in prefs.lists) { on ->
            prefs.lists = if (on) prefs.lists + l.id else prefs.lists - l.id
            Thread { Filters.load(applicationContext, prefs.lists); if (on) Filters.update(applicationContext, setOf(l.id), force = false) }.start()
        }
    }
    val last = Filters.lastUpdate(this)
    val info = label(tr("Noteikumi: {0} · atjaunināts: ", Filters.ruleCount()) +
        (if (last == 0L) tr("vēl nav") else DateUtils.getRelativeTimeSpanString(last).toString()), p.dim, 12.5f).apply { setPadding(dp(40), dp(4), 0, 0) }
    box.addView(info)
    box.addView(label(tr("Atjaunināt sarakstus tagad"), p.accent, 14f).apply {
        setPadding(dp(40), dp(10), 0, dp(10))
        setOnClickListener {
            if (Filters.updating) return@setOnClickListener
            info.text = tr("Lejupielādē…")
            Thread {
                Filters.update(applicationContext, prefs.lists, force = true)
                runOnUiThread { info.text = tr("Noteikumi: {0} · atjaunināts tikko", Filters.ruleCount()) }
            }.start()
        }
    })
    box.addView(hline(this, p.divider))

    header(R.drawable.ic_close, tr("Uznirstošo logu aizvērējs"),
        tr("Automātiski paslēpj lielus logus, kas pārklāj lapu (abonēšanas, sīkdatņu u.c.), ja tie parādās paši – nevis pēc tava pieskāriena."),
        prefs.killOverlays) { prefs.killOverlays = it }
    box.addView(hline(this, p.divider))

    // ---- Mani bloķētie elementi ----
    val st = store(mode)
    val rules = st.allRules().filter { it.selector != UNLOCK_SCROLL }
    header(R.drawable.ic_select, tr("Mani bloķētie elementi"),
        if (rules.isEmpty()) tr("Turi pirkstu uz lapas elementa vai izvēlnē izvēlies \"Bloķēt elementu\".") else "${rules.size} noteikumi", null) {}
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
    val lvlName = arrayOf(tr("izslēgts"), tr("taupīgais"), tr("minimālais"))[liteLevel]
    header(R.drawable.ic_bolt, tr("Lēnā interneta režīms"),
        tr("Pašlaik: {0}", lvlName) + (if (net.slow) tr(" · tīkls lēns") else "") +
            tr("\nMinimālajā režīmā šomēnes ietaupīts: ") + android.text.format.Formatter.formatShortFileSize(this, prefs.statSaved + Stats.saved.get()),
        null) {}
    box.addView(hline(this, p.divider))

    header(R.drawable.ic_desktop, tr("Tumšais režīms lapām"),
        tr("Pārkrāso gaišas lapas tumšā tēmā (strādā, ja ieslēgta tumšā tēma)."), prefs.darkPages) { prefs.darkPages = it; applySettingsAll() }

    box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).topMargin = dp(10) })

    // ---- Paplašinājumi (iebūvētie + instalētie) ----
    box.addView(label(tr("PAPLAŠINĀJUMI"), p.accent, 12f, bold = true).apply { letterSpacing = 0.08f; setPadding(0, dp(18), 0, dp(2)) })
    Extensions.all.forEach { e ->
        val sub = buildString {
            append("v").append(e.version)
            if (e.builtin) append(tr(" · iebūvēts")) else if (e.author.isNotBlank()) append(" · ").append(e.author)
            if (e.description.isNotBlank()) append("\n").append(e.description)
        }
        header(if (e.permissions.contains("media")) R.drawable.ic_download else R.drawable.ic_extension, e.name, sub,
            Extensions.isEnabled(this, e.id)) { on -> Extensions.setEnabled(this, e.id, on); refreshExtensions() }
        if (e.permissions.contains("media") && Extensions.isEnabled(this, e.id)) {
            val n = visibleMedia(t).size
            box.addView(label(if (n > 0) tr("Šajā lapā atrasti {0} faili – spied lejupielādes pogu virs adreses joslas.", n) else tr("Šajā lapā lejupielādējams saturs nav atrasts."),
                if (n > 0) p.accent else p.dim, 12.5f, lines = 2).apply { setPadding(dp(40), 0, 0, dp(4)) })
        }
        if (e.action.isNotEmpty() && Extensions.isEnabled(this, e.id)) box.addView(label(tr("Palaist šajā lapā"), p.accent, 14f, bold = true).apply {
            setPadding(dp(40), dp(8), dp(16), dp(8)); background = ripple(0, withAlpha(p.accent, 0x22), dp(8).toFloat()); setOnClickListener { runExtAction(e) }
        })
        if (!e.builtin) box.addView(label(tr("Noņemt"), 0xFFE53935.toInt(), 13.5f).apply {
            setPadding(dp(40), dp(4), 0, dp(8))
            setOnClickListener { confirm(tr("Noņemt paplašinājumu \"{0}\"?", e.name)) { Extensions.remove(applicationContext, e.id); refreshExtensions(); openExtensions() } }
        })
    }
    if (mode == Mode.SECRET) VaultExt.list(this).forEach { e ->
        header(R.drawable.ic_extension, e.name, "v${e.version}\n${e.description}", e.on) { on -> VaultExt.set(this, e, on); refreshExtensions() }
        if (e.on && e.action.isNotEmpty()) box.addView(label(tr("Atvērt"), p.accent, 14f, bold = true).apply {
            setPadding(dp(40), dp(8), dp(16), dp(8)); background = ripple(0, withAlpha(p.accent, 0x22), dp(8).toFloat()); setOnClickListener { VaultExt.run(this@openExtensions, e) }
        })
        box.addView(label(tr("Noņemt"), 0xFFE53935.toInt(), 13.5f).apply {
            setPadding(dp(40), dp(4), 0, dp(8))
            setOnClickListener { confirm(tr("Noņemt paplašinājumu \"{0}\"?", e.name)) { VaultExt.remove(this@openExtensions, e); refreshExtensions(); openExtensions() } }
        })
    }
    box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).topMargin = dp(12) })
    val store = row().apply {
        setPadding(0, dp(14), 0, dp(14))
        background = ripple(0, withAlpha(p.accent, 0x22), dp(10).toFloat())
        isClickable = true
        setOnClickListener { closePanel(); newTab(ExtStore.URL, false, focus = false) }
    }
    store.addView(ImageView(this).apply { setImageResource(R.drawable.ic_extension); imageTintList = ColorStateList.valueOf(p.accent) },
        LinearLayout.LayoutParams(dp(26), dp(26)).apply { rightMargin = dp(14) })
    val storeCol = column()
    storeCol.addView(label(tr("Paplašinājumu veikals"), p.accent, 15f, bold = true))
    storeCol.addView(label(tr("Rīki, ko pievienot ar vienu pieskārienu"), p.dim, 12.5f))
    store.addView(storeCol, lp(0, -2, 1f))
    box.addView(store)
    val add = row().apply {
        setPadding(0, dp(14), 0, dp(14))
        background = ripple(0, withAlpha(p.accent, 0x22), dp(10).toFloat())
        isClickable = true
        setOnClickListener { pickExtensionFile() }
    }
    add.addView(ImageView(this).apply { setImageResource(R.drawable.ic_add); imageTintList = ColorStateList.valueOf(p.accent) },
        LinearLayout.LayoutParams(dp(26), dp(26)).apply { rightMargin = dp(14) })
    val addCol = column()
    addCol.addView(label(tr("Pievienot paplašinājumu no ierīces"), p.accent, 15f, bold = true))
    addCol.addView(label(tr(".zip fails ar manifest.json"), p.dim, 12.5f))
    add.addView(addCol, lp(0, -2, 1f))
    box.addView(add)
    openPanel("ext", tr("Paplašinājumi"), null, ScrollView(this).apply { addView(box) })
}

// ======================================================================
//  Sinhronizācija
// ======================================================================

fun BrowserActivity.joinSync(code: String) {
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Sinhronizācija"))
        .setMessage(tr("Pievienot šo telefonu sinhronizācijai? Grāmatzīmes, paroles un paslēptie elementi tiks apvienoti ar pārējām ierīcēm."))
        .setPositiveButton(tr("Pievienot")) { _, _ ->
            val err = Sync.enable(this, code)
            if (err != null) { toast(err); return@setPositiveButton }
            toast(tr("Sinhronizē…"))
            Sync.now(this) { e -> toast(if (e == null) tr("Sinhronizēts") else tr("Neizdevās: {0}", e)) }
        }
        .setNegativeButton(tr("Atcelt"), null)
        .show()
}

fun BrowserActivity.pasteSyncCode() {
    val clip = runCatching { getSystemService(android.content.ClipboardManager::class.java).primaryClip?.getItemAt(0)?.text?.toString() }.getOrNull().orEmpty()
    val input = dialogInput(if (Sync.isPairCode(clip)) clip else "", "BZSYNC1|…")
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Sinhronizācijas kods"))
        .setView(input)
        .setPositiveButton("OK") { _, _ -> val c = input.text.toString(); if (Sync.isPairCode(c)) joinSync(c) else toast(tr("Nederīgs sinhronizācijas kods")) }
        .setNegativeButton(tr("Atcelt"), null)
        .show()
}

fun BrowserActivity.openOtherTabs() {
    val devs = synchronized(Sync.otherTabs) { Sync.otherTabs.sortedByDescending { it.time }.toList() }
    val rows = ArrayList<Pair<String, String?>>()
    for (d in devs) {
        rows += ("— " + d.name + " (" + d.tabs.size + ")") to null
        d.tabs.take(80).forEach { (u, ti) -> rows += ("   " + ti.ifBlank { u }) to u }
    }
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Cilnes citās ierīcēs"))
        .setItems(rows.map { it.first }.toTypedArray()) { _, i -> rows[i].second?.let { newTab(it, false) } }
        .setNegativeButton(tr("Aizvērt"), null)
        .show()
}

/** Neuzkrītošs punkts uz izvēlnes pogas, ja ir neredzētas atsūtītas saites (bez sistēmas paziņojumiem) */
fun BrowserActivity.refreshSyncDot() {
    if (Updates.available(this) != null) return // atjauninājuma punkts svarīgāks
    val n = if (mode == Mode.NORMAL && Sync.on(this)) Sync.unseen(this) else 0
    updateDot.background = rounded(pal.accent, dp(5).toFloat())
    updateDot.alpha = 1f
    updateDot.visibility = if (n > 0) View.VISIBLE else View.GONE
}

fun BrowserActivity.openReceived() {
    val list = Sync.received(this)
    Sync.markSeen(this); refreshSyncDot()
    if (list.isEmpty()) { toast(tr("Nav atsūtītu saišu")); return }
    val fmt = java.text.SimpleDateFormat("dd.MM. HH:mm", java.util.Locale.ROOT)
    AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Atsūtītās saites"))
        .setItems(list.map { (it.title.ifBlank { it.url }) + "\n" + it.from + " · " + fmt.format(java.util.Date(it.time)) }.toTypedArray()) { _, i ->
            Sync.removeReceived(this, list[i].key); newTab(list[i].url, false)
        }
        .setNeutralButton(tr("Notīrīt")) { _, _ -> Sync.removeReceived(this, null) }
        .setNegativeButton(tr("Aizvērt"), null)
        .show()
}

/** Ierīču pārvaldnieks: nosaukums (šifrēts, no ierīcēm) + kad pievienota/redzēta un aptuvenā vieta (no servera) */
fun BrowserActivity.openDevices() {
    toast(tr("Ielādē…"))
    Sync.devices(this) { info ->
        val fmt = java.text.SimpleDateFormat("dd.MM.yyyy HH:mm", java.util.Locale.ROOT)
        fun w(ms: Long) = if (ms > 0) fmt.format(java.util.Date(ms)) else "—"
        fun place(i: Sync.DevInfo?) = listOfNotNull(i?.city?.takeIf { it.isNotEmpty() }, i?.country?.takeIf { it.isNotEmpty() }).joinToString(", ")
        fun sub(i: Sync.DevInfo?, seen: Long, tabs: Int): String {
            val p = ArrayList<String>()
            if (i != null) p += tr("pievienota {0}", w(i.first))
            p += tr("redzēta {0}", w(maxOf(seen, i?.last ?: 0)))
            place(i).takeIf { it.isNotEmpty() }?.let { p += it }
            if (tabs >= 0) p += tr("cilnes: {0}", tabs)
            return p.joinToString(" · ")
        }
        val me = Sync.deviceId(this)
        val rows = ArrayList<Triple<String, String, String?>>() // virsraksts, apraksts, atslēdzamās ierīces id
        rows += Triple(Build.MODEL + " (" + tr("šī ierīce") + ")", sub(info?.firstOrNull { it.dev == me }, Sync.lastSync(this), -1), null)
        val shown = hashSetOf(me)
        synchronized(Sync.otherTabs) { Sync.otherTabs.sortedByDescending { it.time }.toList() }.forEach { d ->
            shown += d.id
            val i = info?.firstOrNull { it.dev == d.id }
            if (i?.revoked != true) rows += Triple(d.name, sub(i, d.time, d.tabs.size), d.id)
        }
        info?.filter { it.dev !in shown && !it.revoked }?.forEach { rows += Triple(tr("Nezināma ierīce"), sub(it, 0, -1), it.dev) }

        val box = column().apply { setPadding(dp(20), dp(8), dp(20), dp(4)) }
        var dlg: AlertDialog? = null
        rows.forEach { (title, s, id) ->
            val r = row().apply { setPadding(0, dp(8), 0, dp(8)) }
            val col = column()
            col.addView(label(title, pal.text, 15f, bold = true))
            col.addView(label(s, pal.dim, 12.5f, lines = 3))
            r.addView(col, lp(0, -2, 1f))
            if (id != null) r.addView(label(tr("Atslēgt"), pal.accent, 14f, bold = true).apply {
                setPadding(dp(12), dp(8), 0, dp(8))
                setOnClickListener {
                    confirm(tr("Atslēgt ierīci \"{0}\" no sinhronizācijas? Tā vairs nesaņems un nesūtīs datus. Ja ierīce ir pazaudēta, labāk izdzēs visu no servera un pāro ierīces no jauna – tad vecais kods vairs neder.", title)) {
                        Sync.revoke(this@openDevices, id) { e -> toast(if (e == null) tr("Ierīce atslēgta") else tr("Neizdevās: {0}", e)); dlg?.dismiss(); if (e == null) openDevices() }
                    }
                }
            })
            box.addView(r)
        }
        box.addView(label(tr("Vieta ir aptuvena (pēc IP adreses, ko nosaka Cloudflare); pati IP adrese netiek glabāta"), pal.dim, 11.5f, lines = 3).apply { setPadding(0, dp(8), 0, 0) })
        dlg = AlertDialog.Builder(this, dialogTheme())
            .setTitle(tr("Ierīces ({0})", rows.size))
            .setView(android.widget.ScrollView(this).apply { addView(box) })
            .setNegativeButton(tr("Aizvērt"), null)
            .show()
    }
}
