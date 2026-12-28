package dev.jk.brauzer

import android.os.Bundle
import android.webkit.WebView

class Tab(
    val base: Mode,
    val incognito: Boolean,
    var url: String,
    var title: String,
    var desktop: Boolean,
) {
    val id: Long = nextId++
    /** Stabils id (saglabājas starp palaišanām) – priekšskatījuma failam */
    var uid: String = java.util.UUID.randomUUID().toString().replace("-", "")
    /** Pēc ielādes jāatrod un jāiezīmē šis teksts (QR saite ar vietu lapā) */
    var pendingFind: String? = null
    /** Ciļņu grupas id vai null */
    var group: String? = null
    /** Piesprausta – vienmēr augšā, ar vilkšanu neaizveras; atsprauž tikai izvēlnē */
    var pinned = false
    /** Lapas priekšskatījums ciļņu režģim */
    var thumb: android.graphics.Bitmap? = null

    /** Dzīvs WebView vai null (fona cilnes tiek "iemidzinātas", lai taupītu RAM). */
    var web: WebView? = null
    /** Iemidzinātas cilnes navigācijas vēsture (atpakaļ/uz priekšu). */
    var state: Bundle? = null
    var lastUsed: Long = 0L
    var progress: Int = 100
    var blocked: Int = 0
    /** Cilne, no kuras šī atvērta (target=_blank) – "atpakaļ" to aizver un atgriežas. */
    var parent: Tab? = null
    var pwAskedFor: String? = null
    /** Pēdējais lapā ievadītais lietotājs (pieteikšanās divos soļos): vietne, lietotājs, laiks */
    var pwUser: Triple<String, String, Long>? = null
    /** Paroles, par kurām atbildēts «Nē» – šajā cilnē vairs nejautā */
    val pwNo = HashSet<String>()
    /** Atļaujas «tikai šoreiz» un inkognito: "vietne veids" */
    val perms = HashMap<String, Boolean>()
    /** Galvenās lapas hosts (bloķētājam: trešās puses noteikšana, $domain=) */
    @Volatile var pageHost: String? = null
    /** Bloķētājs šai vietnei izslēgts */
    @Volatile var siteOff: Boolean = false
    var overlays: Int = 0
    /** Jaunās cilnes lapas atslēga: ziņas pieņem tikai no lapas, ko ierakstījis pats Brauzer ("" – cita lapa) */
    var startKey = ""
    /** Bloķētie domēni šajā lapā (panelim) – pieprasījumi nāk no fona pavediena */
    val blockedHosts = java.util.concurrent.ConcurrentHashMap<String, Int>()
    /** Sīkdatņu logs šajā lapā: "" | "rejected" | "accepted" */
    var consent: String = ""
    /** Jau ierakstīts vietnes statistikā (lai pieskaitītu tikai starpību) */
    /** Šai vietnei logus neaizver (lietotāja izņēmums) */
    @Volatile var consentOff = false
    var statBlocked = 0; var statPopups = 0; var statConsent = ""
    var cookies: android.webkit.CookieManager? = null
    /** Lapā atrastais lejupielādējamais saturs (url -> ieraksts), tikai UI pavedienā */
    val media = LinkedHashMap<String, MediaItem>()
    /** HLS variantu saraksti (lai nerādītu katru kvalitāti atsevišķi) */
    val mediaChildren = HashSet<String>()
    /** Mapes, no kurām nāk daudzi faili (segmenti) – tās ignorē */
    val mediaDirs = HashMap<String, Int>()
    /** Paplašinājumu skripti šajā WebView (lai tos var noņemt, izslēdzot paplašinājumu) */
    val extScripts = ArrayList<androidx.webkit.ScriptHandler>()

    companion object { private var nextId = 1L }
}

/** Ciļņu grupa (kā Chrome/Brave/Opera). */
class TabGroup(val id: String, var name: String, var color: Int) {
    companion object {
        val COLORS = intArrayOf(0xFF3B82F6.toInt(), 0xFF22C55E.toInt(), 0xFFF59E0B.toInt(), 0xFFEF4444.toInt(),
            0xFFA855F7.toInt(), 0xFF14B8A6.toInt(), 0xFFEC4899.toInt(), 0xFF64748B.toInt())
    }
}
