package dev.jk.brauzer

import android.Manifest
import android.app.AlertDialog
import android.content.Intent
import android.content.pm.PackageManager
import android.location.LocationManager
import android.net.Uri
import android.provider.Settings
import android.view.Gravity
import android.view.View
import android.webkit.GeolocationPermissions
import android.webkit.PermissionRequest
import android.widget.LinearLayout
import android.widget.ScrollView

/** Vietņu atļaujas (atrašanās vieta, kamera, mikrofons u.c.): jautā, atceras un ļauj mainīt vietnes panelī */
enum class SitePerm(val key: String, val res: String, vararg val android: String) {
    GEO("geo", "", Manifest.permission.ACCESS_FINE_LOCATION, Manifest.permission.ACCESS_COARSE_LOCATION),
    CAM("cam", PermissionRequest.RESOURCE_VIDEO_CAPTURE, Manifest.permission.CAMERA),
    MIC("mic", PermissionRequest.RESOURCE_AUDIO_CAPTURE, Manifest.permission.RECORD_AUDIO),
    MIDI("midi", PermissionRequest.RESOURCE_MIDI_SYSEX),
    DRM("drm", PermissionRequest.RESOURCE_PROTECTED_MEDIA_ID);

    val title: String get() = when (this) {
        GEO -> tr("Atrašanās vieta"); CAM -> tr("Kamera"); MIC -> tr("Mikrofons")
        MIDI -> tr("Mūzikas ierīces (MIDI)"); DRM -> tr("Aizsargāts video (DRM)")
    }
}

const val REQ_PERM = 91

private fun BrowserActivity.has(p: SitePerm): Boolean = p.android.isEmpty() || p.android.any { checkSelfPermission(it) == PackageManager.PERMISSION_GRANTED }

/** Atļaut / liegt: vispirms saglabātā izvēle, tad jautājums, tad telefona paša atļauja. done – ko drīkst dot vietnei. */
fun BrowserActivity.askSitePerms(t: Tab, host: String, kinds: List<SitePerm>, done: (Set<SitePerm>) -> Unit) {
    val site = host.removePrefix("www.")
    val st = store(t.base)
    val state = kinds.associateWith { t.perms["$site ${it.key}"] ?: if (t.incognito) null else st.sitePerm(site, it.key) }
    val ok = state.filterValues { it == true }.keys
    val ask = state.filterValues { it == null }.keys
    if (ask.isEmpty()) { systemPerms(ok, done); return }
    // jautā tikai redzamā cilne, un vienlaikus tikai viens jautājums
    if (t !== cur || permDialog != null || isFinishing) { done(ok.filter { has(it) }.toSet()); return }
    var answered = false
    fun answer(allow: Boolean, keep: Boolean) {
        answered = true; permDialog?.dismiss(); permDialog = null
        ask.forEach { if (keep && !t.incognito) st.setSitePerm(site, it.key, allow) else if (allow) t.perms["$site ${it.key}"] = true }
        if (!allow && keep) toast(tr("Bloķēts. To var mainīt, pieskaroties ikonai adreses joslā."))
        systemPerms(if (allow) ok + ask else ok, done)
    }
    val b = AlertDialog.Builder(this, dialogTheme())
        .setTitle(tr("Vietne {0} lūdz piekļuvi", site))
        .setMessage(ask.joinToString("\n") { "•  " + it.title })
    if (t.incognito) b.setPositiveButton(tr("Atļaut")) { _, _ -> answer(true, false) }.setNegativeButton(tr("Neatļaut")) { _, _ -> answer(false, false) }
    else b.setPositiveButton(tr("Atļaut")) { _, _ -> answer(true, true) }.setNeutralButton(tr("Tikai šoreiz")) { _, _ -> answer(true, false) }.setNegativeButton(tr("Bloķēt")) { _, _ -> answer(false, true) }
    permDialog = b.setOnDismissListener { permDialog = null; if (!answered) { answered = true; systemPerms(ok, done) } }.show()
}

/** Telefona atļaujas pašam Brauzer – prasa tikai tad, kad vietnei tās tiešām vajag */
private fun BrowserActivity.systemPerms(want: Set<SitePerm>, done: (Set<SitePerm>) -> Unit) {
    val missing = want.filterNot { has(it) }
    fun finish() {
        val got = want.filter { has(it) }.toSet()
        if (SitePerm.GEO in got && getSystemService(LocationManager::class.java)?.isLocationEnabled == false)
            settingsHint(tr("Telefonā ir izslēgta atrašanās vieta."), Intent(Settings.ACTION_LOCATION_SOURCE_SETTINGS))
        done(got)
    }
    if (missing.isEmpty()) { finish(); return }
    if (permResult != null) { done(want.filter { has(it) }.toSet()); return }
    permResult = {
        val still = missing.filterNot { has(it) }
        // Android vairs nejautā (iepriekš liegts) – uz iestatījumiem
        if (still.isNotEmpty() && still.none { p -> p.android.any { shouldShowRequestPermissionRationale(it) } })
            settingsHint(tr("Telefons neļauj Brauzer lietot: {0}", still.joinToString { it.title }), Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", packageName, null)))
        finish()
    }
    requestPermissions(missing.flatMap { it.android.toList() }.toTypedArray(), REQ_PERM)
}

private fun BrowserActivity.settingsHint(msg: String, i: Intent) {
    AlertDialog.Builder(this, dialogTheme()).setMessage(msg)
        .setPositiveButton(tr("Atvērt iestatījumus")) { _, _ -> runCatching { startActivity(i) } }
        .setNegativeButton(tr("Atcelt"), null).show()
}

fun BrowserActivity.onSitePermission(t: Tab, r: PermissionRequest) {
    val kinds = SitePerm.entries.filter { it.res.isNotEmpty() && it.res in r.resources }
    val host = r.origin.host
    if (kinds.isEmpty() || host == null) { r.deny(); return }
    askSitePerms(t, host, kinds) { got -> runCatching { if (got.isEmpty()) r.deny() else r.grant(got.map { it.res }.toTypedArray()) } }
}

fun BrowserActivity.onSiteLocation(t: Tab, origin: String, cb: GeolocationPermissions.Callback) {
    val u = Uri.parse(origin); val host = u.host
    if (host == null || u.scheme != "https" && host != "localhost") { cb.invoke(origin, false, false); return }
    askSitePerms(t, host, listOf(SitePerm.GEO)) { got -> cb.invoke(origin, SitePerm.GEO in got, false) }
}

/** Vietnes atļaujas, paroles un dati (vietnes panelī un sadaļā «Vietnes») */
fun BrowserActivity.siteManageRows(box: LinearLayout, host: String, t: Tab?) {
    val p = pal; val site = host.removePrefix("www."); val st = store(t?.base ?: mode)
    fun head(s: String) = box.addView(label(s, p.dim, 13f, bold = true).apply { setPadding(0, dp(14), 0, dp(2)) })
    fun line(left: String, right: String, on: Boolean, act: (View) -> Unit) {
        val r = row().apply { gravity = Gravity.CENTER_VERTICAL; setPadding(0, dp(10), 0, dp(10)); background = ripple(0, withAlpha(p.accent, 0x22), dp(8).toFloat()); setOnClickListener { act(it) } }
        r.addView(label(left, p.text, 14.5f), lp(0, -2, 1f))
        r.addView(label(right, if (on) p.accent else p.dim, 13.5f, bold = on).apply { tag = "value" })
        box.addView(r)
    }
    head(tr("Atļaujas"))
    val names = listOf(tr("Jautāt"), tr("Atļauts"), tr("Bloķēts"))
    SitePerm.entries.forEach { k ->
        val v = st.sitePerm(site, k.key)
        if (v == null && k.ordinal > 2) return@forEach
        line(k.title, names[when (v) { null -> 0; true -> 1; else -> 2 }], v != null) { row ->
            AlertDialog.Builder(this, dialogTheme()).setTitle(k.title)
                .setSingleChoiceItems(names.toTypedArray(), when (st.sitePerm(site, k.key)) { null -> 0; true -> 1; else -> 2 }) { d, i ->
                    st.setSitePerm(site, k.key, when (i) { 0 -> null; 1 -> true; else -> false })
                    t?.perms?.remove("$site ${k.key}")
                    row.findViewWithTag<android.widget.TextView>("value").apply { text = names[i]; setTextColor(if (i > 0) p.accent else p.dim) }
                    d.dismiss()
                }.show()
        }
    }
    head(tr("Paroles"))
    val creds = (st.passwordsFor(host) + st.relatedPasswords(host)).distinct()
    if (creds.isEmpty()) box.addView(label(tr("Šai vietnei paroļu nav"), p.dim, 14f).apply { setPadding(0, dp(6), 0, dp(6)) })
    creds.forEach { c -> box.addView(credentialRow(c, showHost = c.host.removePrefix("www.") != site) { popup?.dismiss(); editCredential(st, c) {} }.apply { setPadding(0, dp(10), 0, dp(10)) }) }
    head(tr("Vietnes dati"))
    line(tr("Dzēst sīkdatnes un datus"), "", false) {
        confirm(tr("Dzēst vietnes {0} datus? Tevi tajā atteiks no konta.", site)) {
            popup?.dismiss()
            clearSiteStorage(t ?: Tab(mode, false, "", "", false), host)
            toast(tr("Vietnes dati izdzēsti"))
            t?.web?.reload()
        }
    }
}

/** Vietnes pārvaldības logs no sadaļas «Vietnes» */
fun BrowserActivity.openSiteManage(host: String) {
    val box = column().apply { background = rounded(pal.bar, dp(16).toFloat(), 1, pal.divider); setPadding(dp(18), dp(14), dp(18), dp(12)) }
    box.addView(label(host, pal.text, 17f, bold = true))
    siteManageRows(box, host, null)
    showUpPopup(ScrollView(this).apply { addView(box) }, dp(330).coerceAtMost(resources.displayMetrics.widthPixels - dp(16)))
}
