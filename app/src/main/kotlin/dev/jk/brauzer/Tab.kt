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
    /** Galvenās lapas hosts (bloķētājam: trešās puses noteikšana, $domain=) */
    @Volatile var pageHost: String? = null
    /** Bloķētājs šai vietnei izslēgts */
    @Volatile var siteOff: Boolean = false
    var overlays: Int = 0
    var cookies: android.webkit.CookieManager? = null

    companion object { private var nextId = 1L }
}
