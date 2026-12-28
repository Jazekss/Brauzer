package dev.jk.brauzer

import android.content.res.ColorStateList
import android.net.Uri
import android.view.Gravity
import android.view.View
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView

/**
 * Vietnes informācija (tāpat kā Windows): adreses joslas zīme ar bloķēto skaitu un 🍪,
 * panelis ar bloķētāju / sīkdatņu logiem šai vietnei un sadaļa «Vietnes» ar visām vietnēm.
 * Inkognito un slepenajā režīmā statistika netiek pierakstīta.
 */

private fun Tab.recordable() = !incognito && base != Mode.SECRET

/** Pieskaita šīs lapas skaitītājus vietnes statistikai (tikai starpību kopš pēdējās reizes) */
fun BrowserActivity.flushSite(t: Tab) {
    val host = t.pageHost ?: return
    if (!t.recordable() || isInternal(t.url)) return
    val db = t.blocked - t.statBlocked
    val dp = t.overlays - t.statPopups
    val c = t.consent.takeIf { it.isNotEmpty() && it != t.statConsent }
    if (db <= 0 && dp <= 0 && c == null) return
    t.statBlocked = t.blocked; t.statPopups = t.overlays; if (c != null) t.statConsent = c
    val st = store(t.base)
    Thread { runCatching { st.recordSite(host, db.coerceAtLeast(0), c, dp.coerceAtLeast(0)) } }.start()
}

fun BrowserActivity.updateSiteBadge(t: Tab) {
    val b = siteBadge
    val host = t.pageHost
    if (host == null || isInternal(t.url) || address.hasFocus()) { b.visibility = View.GONE; return }
    val adOn = prefs.adBlock
    val cookieMark = t.consent.isNotEmpty() || t.overlays > 0 || t.consentOff
    if ((!adOn || (t.blocked == 0 && !t.siteOff)) && !cookieMark) { b.visibility = View.GONE; return }
    val parts = mutableListOf<String>()
    if (adOn && t.siteOff) parts += tr("izsl.") else if (adOn && t.blocked > 0) parts += t.blocked.toString()
    if (cookieMark) parts += "🍪"
    b.text = parts.joinToString(" ")
    b.alpha = if (t.siteOff) 0.6f else 1f
    b.visibility = View.VISIBLE
}

private fun BrowserActivity.switchRow(box: LinearLayout, title: String, desc: String, on: Boolean, change: (Boolean) -> Unit) {
    val p = pal
    val r = row().apply { gravity = Gravity.CENTER_VERTICAL; setPadding(0, dp(10), 0, dp(4)) }
    val col = column()
    col.addView(label(title, p.text, 15f, bold = true))
    if (desc.isNotEmpty()) col.addView(label(desc, p.dim, 12.5f, lines = 3))
    r.addView(col, lp(0, -2, 1f))
    @Suppress("DEPRECATION")
    val sw = android.widget.Switch(this).apply {
        isChecked = on
        thumbTintList = ColorStateList(arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()), intArrayOf(p.accent, p.dim))
        trackTintList = ColorStateList(arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf()), intArrayOf(withAlpha(p.accent, 0x77), withAlpha(p.dim, 0x55)))
        setOnCheckedChangeListener { _, c -> change(c) }
    }
    r.addView(sw)
    box.addView(r)
}

private fun BrowserActivity.linkBtn(text: String, onClick: () -> Unit): TextView = label(text, pal.accent, 14.5f, bold = true).apply {
    setPadding(dp(4), dp(10), dp(4), dp(10))
    background = ripple(0, withAlpha(pal.accent, 0x22), dp(8).toFloat())
    setOnClickListener { onClick() }
}

/** Pieskāriens zīmei adreses joslā */
fun BrowserActivity.openSitePanel(t: Tab) {
    val host = t.pageHost ?: return
    val h = host.removePrefix("www.")
    val p = pal
    val st = store(t.base)
    val box = column().apply {
        background = rounded(p.bar, dp(16).toFloat(), 1, p.divider)
        setPadding(dp(18), dp(14), dp(18), dp(10))
    }
    box.addView(label(h, p.text, 17f, bold = true))

    // --- Reklāmu bloķētājs ---
    if (prefs.adBlock) {
        box.addView(label(tr("Reklāmu bloķētājs"), p.dim, 13f, bold = true).apply { setPadding(0, dp(12), 0, dp(2)) })
        box.addView(label(if (t.siteOff) tr("Šajā vietnē bloķētājs ir izslēgts.") else tr("Šajā lapā bloķēti: {0}", t.blocked), p.text, 14f, lines = 2))
        if (!t.siteOff) t.blockedHosts.entries.sortedByDescending { it.value }.take(5).forEach { (d, n) ->
            val r = row()
            r.addView(label(d, p.dim, 13f), lp(0, -2, 1f))
            r.addView(label(n.toString(), p.dim, 13f))
            box.addView(r)
        }
        switchRow(box, tr("Bloķēt šajā vietnē"), tr("Izslēdz, ja lapa bez bloķētāja strādā labāk"), !t.siteOff) { on ->
            popup?.dismiss()
            st.setAdblockOff(host, !on)
            t.siteOff = !on
            toast(if (on) tr("Bloķētājs ieslēgts") else tr("Bloķētājs izslēgts vietnei {0}", h))
            t.web?.reload()
        }
    }

    // --- Sīkdatņu un uznirstošie logi ---
    val off = st.consentOff(host)
    t.consentOff = off
    box.addView(label(tr("Sīkdatņu un uznirstošie logi"), p.dim, 13f, bold = true).apply { setPadding(0, dp(14), 0, dp(2)) })
    box.addView(label(when {
        off -> tr("Šajā vietnē logus neaizver – vari tos apstiprināt pats.")
        t.consent == "accepted" -> tr("Sīkdatņu logs apstiprināts (noraidīt nevarēja)")
        t.consent == "rejected" -> tr("Sīkdatņu logs noraidīts")
        else -> tr("Sīkdatņu logs šajā lapā nav atrasts")
    }, p.text, 14f, lines = 3))
    if (t.overlays > 0) box.addView(label(tr("Aizvērti uznirstošie logi: {0}", t.overlays), p.text, 14f))
    switchRow(box, tr("Aizvērt logus šajā vietnē"), tr("Izslēdz, ja lapa bez tā nestrādā – logs parādīsies, un to varēsi apstiprināt pats"), !off) { on ->
        popup?.dismiss()
        st.setConsentOff(host, !on)
        t.consentOff = !on
        refreshExtensions(reload = false)
        t.web?.reload()
    }
    box.addView(linkBtn(tr("Rādīt sīkdatņu logu vēlreiz")) {
        popup?.dismiss()
        clearSiteCookies(t, host)
        if (!st.consentOff(host)) { st.setConsentOff(host, true); refreshExtensions(reload = false) }
        t.web?.reload()
    })
    siteManageRows(box, host, t)
    box.addView(hline(this, p.divider).apply { (layoutParams as LinearLayout.LayoutParams).setMargins(0, dp(6), 0, dp(2)) })
    box.addView(linkBtn(tr("Visas vietnes…")) { popup?.dismiss(); openSites() })
    showUpPopup(ScrollView(this).apply { addView(box) }, dp(330).coerceAtMost(resources.displayMetrics.widthPixels - dp(16)))
}

/** Izdzēš vietnes sīkdatnes (arī pieteikšanos), lai tā jautā no jauna */
internal fun BrowserActivity.clearSiteCookies(t: Tab, host: String) {
    val cm = t.cookies ?: android.webkit.CookieManager.getInstance()
    val base = host.removePrefix("www.")
    for (u in listOf("https://$host/", "https://$base/", "https://www.$base/")) {
        val all = cm.getCookie(u) ?: continue
        all.split(';').map { it.substringBefore('=').trim() }.filter { it.isNotEmpty() }.forEach { name ->
            for (dom in listOf("", "; Domain=$base", "; Domain=.$base")) cm.setCookie(u, "$name=; Max-Age=0; Path=/$dom")
        }
    }
    cm.flush()
}

/** Maza ieslēdzama poga (ieslēgta – akcenta krāsā, izslēgta – pelēka, pārsvītrota) */
private fun BrowserActivity.chip(text: String, initial: Boolean, change: (Boolean) -> Unit): TextView {
    var on = initial
    val v = label(text, 0, 12.5f, bold = true).apply { setPadding(dp(10), dp(6), dp(10), dp(6)); gravity = Gravity.CENTER }
    fun paint() {
        v.setTextColor(if (on) pal.accent else pal.dim)
        v.background = rounded(if (on) withAlpha(pal.accent, 0x22) else 0, dp(14).toFloat(), 1, if (on) withAlpha(pal.accent, 0x66) else pal.divider)
        v.paintFlags = if (on) v.paintFlags and android.graphics.Paint.STRIKE_THRU_TEXT_FLAG.inv() else v.paintFlags or android.graphics.Paint.STRIKE_THRU_TEXT_FLAG
        v.contentDescription = text + ": " + (if (on) tr("ieslēgts") else tr("izslēgts"))
    }
    paint()
    v.setOnClickListener { on = !on; paint(); change(on) }
    v.layoutParams = LinearLayout.LayoutParams(-2, -2).apply { leftMargin = dp(6) }
    return v
}

/** Visas vietnes: statistika, slēdži, dzēšana */
fun BrowserActivity.openSites() {
    val p = pal
    val st = store(if (mode == Mode.SECRET) Mode.SECRET else mode)
    val list = column().apply { setPadding(dp(16), dp(8), dp(16), dp(16)) }
    fun fill() {
        list.removeAllViews()
        list.addView(label(tr("Bloķētās reklāmas, sīkdatņu un uznirstošie logi katrā vietnē. Izslēdz, ja vietne bez tā strādā labāk."), p.dim, 13f, lines = 4).apply { setPadding(0, 0, 0, dp(8)) })
        // arī vietnes, kurām ir tikai atļaujas
        val rows = st.sites().let { l -> l + st.sitesWithPerms().filter { h -> l.none { it.host == h } }.map { h -> Store.SiteRow(h, 0, "", 0, false, false) } }
        if (rows.isEmpty()) list.addView(label(tr("Vēl nav informācijas"), p.dim, 14f).apply { setPadding(0, dp(12), 0, 0) })
        rows.take(300).forEach { s ->
            val parts = mutableListOf<String>()
            if (s.blocked > 0) parts += tr("bloķēti {0}", s.blocked)
            if (s.consent == "rejected") parts += tr("sīkdatnes noraidītas")
            if (s.consent == "accepted") parts += tr("sīkdatnes apstiprinātas")
            if (s.popups > 0) parts += tr("logi aizvērti {0}", s.popups)
            // Kompakta rinda: vietne + statistika | «Reklāmas» «Logi» ✕
            val r = row().apply { gravity = Gravity.CENTER_VERTICAL; setPadding(0, dp(8), 0, dp(8)) }
            val info = column().apply { background = ripple(0, withAlpha(p.accent, 0x22), dp(8).toFloat()); setOnClickListener { openSiteManage(s.host) } }
            info.addView(label(s.host, p.text, 15f, bold = true))
            info.addView(label(if (parts.isEmpty()) "—" else parts.joinToString(" · "), p.dim, 12.5f, lines = 2))
            r.addView(info, lp(0, -2, 1f))
            r.addView(chip(tr("Reklāmas"), !s.adOff) { on -> st.setAdblockOff(s.host, !on); cur?.let { if (it.pageHost?.removePrefix("www.") == s.host) it.siteOff = !on } })
            r.addView(chip(tr("Logi"), !s.consentOff) { on -> st.setConsentOff(s.host, !on); cur?.let { if (it.pageHost?.removePrefix("www.") == s.host) it.consentOff = !on }; refreshExtensions(reload = false) })
            r.addView(iconView(R.drawable.ic_close, p.dim, 36, 8).apply {
                contentDescription = tr("Dzēst informāciju un izņēmumus")
                setOnClickListener { st.deleteSite(s.host); st.clearSitePerms(s.host); refreshExtensions(reload = false); fill() }
            })
            list.addView(r)
            list.addView(hline(this, p.divider))
        }
        if (rows.isNotEmpty()) list.addView(linkBtn(tr("Dzēst visu informāciju")) {
            android.app.AlertDialog.Builder(this, dialogTheme())
                .setMessage(tr("Dzēst visu informāciju") + "?")
                .setPositiveButton(tr("Dzēst")) { _, _ -> st.clearSites(); st.clearSitePerms(null); refreshExtensions(reload = false); cur?.siteOff = false; fill() }
                .setNegativeButton(tr("Atcelt"), null).show()
        }.apply { setPadding(dp(4), dp(16), dp(4), dp(10)) })
    }
    fill()
    openPanel("sites", tr("Vietnes"), null, ScrollView(this).apply { addView(list) })
}
