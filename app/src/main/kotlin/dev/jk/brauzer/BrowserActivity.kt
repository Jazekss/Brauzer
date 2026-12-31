package dev.jk.brauzer

import android.annotation.SuppressLint
import android.app.Activity
import android.app.AlertDialog
import android.app.DownloadManager
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.content.res.ColorStateList
import android.content.res.Configuration
import android.graphics.Bitmap
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.os.Message
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.ContextThemeWrapper
import android.view.Gravity
import android.view.KeyEvent
import android.view.View
import android.view.ViewGroup
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.webkit.CookieManager
import android.webkit.GeolocationPermissions
import android.webkit.PermissionRequest
import android.webkit.URLUtil
import android.webkit.ValueCallback
import android.webkit.WebChromeClient
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.PopupWindow
import android.widget.ProgressBar
import android.widget.TextView
import android.widget.Toast
import android.window.OnBackInvokedDispatcher
import androidx.webkit.ProfileStore
import androidx.webkit.WebSettingsCompat
import androidx.webkit.WebViewCompat
import androidx.webkit.WebViewFeature
import org.json.JSONObject

class BrowserActivity : Activity() {

    lateinit var prefs: Prefs
    private val stores = HashMap<Mode, Store>()
    fun store(m: Mode): Store = stores.getOrPut(m) { Store(applicationContext, m).also { it.pruneHistory(30) } }

    var mode = Mode.NORMAL
    val tabs = hashMapOf(Mode.NORMAL to ArrayList<Tab>(), Mode.SECRET to ArrayList())
    /** Arhivētās (iemidzinātās) cilnes – nav ciļņu sarakstā, mostas atverot vai izņemot */
    val archive = hashMapOf(Mode.NORMAL to ArrayList<Tab>(), Mode.SECRET to ArrayList())
    val groups = hashMapOf(Mode.NORMAL to LinkedHashMap<String, TabGroup>(), Mode.SECRET to LinkedHashMap())
    private val loaded = HashSet<Mode>()
    val current = HashMap<Mode, Tab?>()
    val cur: Tab? get() = current[mode]

    val multiProfile by lazy { WebViewFeature.isFeatureSupported(WebViewFeature.MULTI_PROFILE) }
    val msgListener by lazy { WebViewFeature.isFeatureSupported(WebViewFeature.WEB_MESSAGE_LISTENER) }
    private val docStart by lazy { WebViewFeature.isFeatureSupported(WebViewFeature.DOCUMENT_START_SCRIPT) }
    val docStartSupported get() = msgListener && docStart

    lateinit var net: NetMonitor
    /** Aktīvais lēnā interneta līmenis: 0 = parasts, 1 = taupīgais, 2 = minimālais */
    @Volatile var liteLevel = 0
    /** Šīs sesijas atbilde uz jautājumu "tīkls lēns – ieslēgt?" */
    var sessionLite: Int? = null
    var liteAsked = false
    val liteActive get() = liteLevel > 0

    // ---- skati ----
    lateinit var root: FrameLayout
    private lateinit var column: LinearLayout
    private lateinit var webHolder: FrameLayout
    private lateinit var splash: LinearLayout
    lateinit var bar: LinearLayout
    private lateinit var fieldBox: LinearLayout
    private lateinit var siteIcon: ImageView
    /** Bloķēto skaits / 🍪 adreses joslā – atver vietnes paneli */
    lateinit var siteBadge: TextView
    lateinit var address: EditText
    private lateinit var tabsBtn: TextView
    private lateinit var menuBtn: ImageView
    private lateinit var progress: ProgressBar
    lateinit var suggestBox: LinearLayout
    lateinit var suggestWrap: LinearLayout
    lateinit var suggestScroll: MaxHeightScrollView
    lateinit var bookmarkStrip: LinearLayout
    lateinit var bookmarkBar: LinearLayout
    lateinit var pickerBox: LinearLayout
    private lateinit var promptBox: LinearLayout
    var pickerTab: Tab? = null
    /** Iezīmētājs izvēlas elementu izmaiņu sargam (nevis slēpšanai) */
    var pickerForWatch = false
    lateinit var mediaBtn: FrameLayout
    lateinit var pullIcon: ImageView
    lateinit var navIcon: ImageView
    lateinit var updateDot: View
    lateinit var dlTrack: FrameLayout
    lateinit var dlBar: View
    var dlWatching = false
    var dlWasActive = false
    var dlAnim: android.animation.ValueAnimator? = null
    val hideDl = Runnable { dlTrack.visibility = View.GONE }
    private lateinit var reloadBtn: ImageView
    lateinit var mediaIcon: ImageView
    lateinit var mediaCount: TextView
    var touchX = 0f
    var touchY = 0f

    var pal: Palette = Palette.of(Mode.NORMAL, false, false)
    var popup: PopupWindow? = null
    /** Atvērts pilnekrāna panelis (vēsture, cilnes, ...) – aizveras ar "atpakaļ". */
    var panel: View? = null
    /** Atvērtais logs ar paroli (ātrā paslēpšana to aizver) un vietnes atļaujas jautājums */
    var secureDialog: android.app.Dialog? = null
    var permDialog: android.app.Dialog? = null
    var permResult: (() -> Unit)? = null
    private var customView: View? = null
    private var customCallback: WebChromeClient.CustomViewCallback? = null
    private var fileCallback: ValueCallback<Array<Uri>>? = null

    lateinit var uaMobile: String
    private lateinit var uaDesktop: String

    companion object {
        const val NEWTAB = "file:///android_asset/newtab.html"
        const val MAX_LIVE = 4
        const val HOLD_MS = 3000L
        private const val REQ_FILE = 41
    }

    // ================= Dzīves cikls =================

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        prefs = Prefs(this)
        StartPage.activity = java.lang.ref.WeakReference(this)
        Updater.cleanup(this)

        val def = WebSettings.getDefaultUserAgent(this)
        uaMobile = def.replace("; wv", "").replace(Regex("Version/\\d+\\.\\d+ "), "")
        uaDesktop = uaMobile.replace(Regex("\\(Linux; Android[^)]*\\)"), "(X11; Linux x86_64)").replace(" Mobile", "")

        // Inkognito profili nekad nepārdzīvo aplikācijas restartu
        if (multiProfile) Mode.entries.forEach { m -> runCatching { ProfileStore.getInstance().deleteProfile(m.incognitoProfile) } }

        buildUi()
        setupEdgeToEdge()
        Extensions.load(applicationContext)
        mediaSniff = Extensions.hasPermission(this, "media")

        net = NetMonitor(this) { updateLite() }
        net.start()
        updateLite()
        // Filtru saraksti: ielāde no diska + atjaunināšana reizi nedēļā (ne lēnā tīklā)
        Thread {
            Filters.load(applicationContext, prefs.lists)
            if (!net.slow && !net.offline) Filters.update(applicationContext, prefs.lists, force = false)
        }.start()

        // Vienmēr startē parastajā režīmā
        loadMode(Mode.NORMAL)
        applyTheme()
        // Atjaunojot (no nesenajiem / pēc procesa beigām) Android atkal iedod sākotnējo saiti – to vairs neatver,
        // citādi jau aizvērta cilne atgriežas
        val replay = savedInstanceState != null || (intent.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY) != 0 ||
            (intent.action == Intent.ACTION_VIEW && intent.dataString != null && intent.dataString == prefs.lastIntentUrl)
        if (replay || !handleIntent(intent)) {
            val list = tabs[Mode.NORMAL]!!
            if (list.isEmpty()) newTab(null, false) else showTab(current[Mode.NORMAL] ?: list.last())
        }

        if (Build.VERSION.SDK_INT >= 33) {
            onBackInvokedDispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT) { handleBack() }
        }
        Updates.schedule(this)
        if (!multiProfile) toast(tr("Šī WebView versija neatbalsta atsevišķus profilus – atjauno Android System WebView"))
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        handleIntent(intent)
    }

    private fun handleIntent(i: Intent?): Boolean {
        i ?: return false
        if (i.getBooleanExtra("bz_player", false)) { i.removeExtra("bz_player"); Music.show(this); return cur != null }
        i.getStringExtra("bz_watch")?.let { id ->
            // No paziņojuma: atver lapu tikai tad, ja sargs ir no pašreizējā režīma
            val m = Mode.entries.firstOrNull { it.key == i.getStringExtra("bz_mode") }
            if (m == mode) store(m).watches().firstOrNull { it.uuid == id }?.let { w -> store(m).seenWatch(id); newTab(w.url, false) }
            return true
        }
        val url = when (i.action) {
            Intent.ACTION_VIEW -> i.dataString?.also { prefs.lastIntentUrl = it }
            Intent.ACTION_WEB_SEARCH -> i.getStringExtra("query")?.let { resolve(it) }
            else -> null
        } ?: return false
        popup?.dismiss(); closePanel() // citādi lapa atvērtos zem atvērtā paneļa
        newTab(url, cur?.incognito == true)
        return true
    }

    override fun onPause() {
        super.onPause()
        panicSensor.stop()
        root.removeCallbacks(usageTicker)
        root.removeCallbacks(syncTicker)
        Usage.tick(this); Usage.flush(this)
        cur?.web?.onPause()
        saveAll()
        prefs.addStats(Stats.blocked.getAndSet(0), Stats.saved.getAndSet(0))
        flushCookies()
    }

    val panicSensor by lazy { Panic(this) }
    private val usageTicker = object : Runnable {
        override fun run() { Usage.tick(this@BrowserActivity); root.postDelayed(this, 3000) }
    }

    override fun onResume() {
        super.onResume()
        Updater.resume(this)
        cur?.web?.onResume()
        panicSensor.start()
        Usage.resetBaseline()
        WatchJob.schedule(this)
        root.post(usageTicker)
        watchDownloads()
        Sync.onChanged = { refreshSyncDot() }
        Sync.kick(this)
        refreshSyncDot()
        root.removeCallbacks(syncTicker); root.postDelayed(syncTicker, 180_000)
    }

    private val syncTicker = object : Runnable {
        override fun run() { if (!isFinishing) { Sync.kick(this@BrowserActivity); root.postDelayed(this, 180_000) } }
    }

    /** Teksta atlases izvēlnē (Copy, Select all, Share…) – "Note+ datorā", ja ieslēgta sinhronizācija */
    override fun onActionModeStarted(mode: android.view.ActionMode) {
        super.onActionModeStarted(mode)
        val t = cur ?: return
        val w = t.web ?: return
        if (!w.hasFocus()) return
        if (mode.menu.findItem(0x74726e73) == null) mode.menu.add(0, 0x74726e73, 40, tr("Tulkot")).setOnMenuItemClickListener {
            w.evaluateJavascript("String(getSelection())") { r ->
                val text = runCatching { org.json.JSONArray("[$r]").getString(0) }.getOrDefault("")
                if (text.isNotBlank()) openTranslator(text.trim())
            }
            mode.finish(); true
        }
        if (!Sync.on(this) || t.incognito || this.mode == Mode.SECRET) return
        if (mode.menu.findItem(0x6e6f7465) != null) return
        mode.menu.add(0, 0x6e6f7465, 50, tr("Note+ datorā")).setOnMenuItemClickListener {
            w.evaluateJavascript("String(getSelection())") { r ->
                val text = runCatching { org.json.JSONArray("[$r]").getString(0) }.getOrDefault("")
                if (text.isNotBlank()) Sync.send(this, "Note+", t.title, text, t.url) { ok -> toast(if (ok) tr("Nosūtīts uz datoru – Note+") else tr("Neizdevās nosūtīt")) }
            }
            mode.finish(); true
        }
    }

    override fun onDestroy() {
        net.stop()
        Music.stop()
        tabs.values.flatten().forEach { it.web?.destroy(); it.web = null }
        super.onDestroy()
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        if (prefs.theme == 0) applyTheme(rebuildWebs = true)
    }

    @Deprecated("Deprecated in Java")
    override fun onBackPressed() { handleBack() }

    fun handleBack(askPage: Boolean = true) {
        val t = cur
        // jaunajā cilnē «atpakaļ» vispirms aizver tās izvēlni vai kārtošanu
        val w = t?.web
        if (askPage && w != null && t.startKey.isNotEmpty() && isInternal(w.url ?: "") && !Music.shown && customView == null && popup?.isShowing != true && panel == null && !address.hasFocus()) {
            w.evaluateJavascript("!!(window.__bzBack&&__bzBack())") { if (it != "true") handleBack(false) }
            return
        }
        when {
            Music.shown -> Music.hide()
            customView != null -> customCallback?.onCustomViewHidden()
            pickerTab != null -> stopPicker()
            popup?.isShowing == true -> popup?.dismiss()
            panel?.tag == "tabgroup" -> openTabs(cur?.incognito == true)
            panel?.tag == "bmfolder" && bmUp != null -> bmUp?.invoke()
            panel != null -> closePanel()
            address.hasFocus() -> address.clearFocus()
            t?.web?.canGoBack() == true -> t.web!!.goBack()
            t?.parent != null && tabs[mode]!!.contains(t.parent!!) -> { val p = t.parent!!; closeTab(t); showTab(p) }
            else -> moveTaskToBack(true)
        }
    }

    // ================= UI =================

    @SuppressLint("SetTextI18n")
    private fun buildUi() {
        root = FrameLayout(this)
        column = column()
        root.addView(column, FrameLayout.LayoutParams(-1, -1))

        bookmarkBar = row().apply { setPadding(dp(6), dp(2), dp(6), dp(2)) }
        column.addView(android.widget.HorizontalScrollView(this).apply { isHorizontalScrollBarEnabled = false; visibility = View.GONE; addView(bookmarkBar) }, lp())

        webHolder = FrameLayout(this)
        // Kamēr lapa vēl nav uzzīmēta (palaižot pārlūku) – logo un nosaukums, nevis tukšs pelēks laukums
        splash = column().apply {
            gravity = Gravity.CENTER
            addView(ImageView(this@BrowserActivity).apply { setImageResource(R.drawable.ic_launcher_fg); scaleType = ImageView.ScaleType.FIT_CENTER },
                LinearLayout.LayoutParams(dp(132), dp(132)))
            addView(label("Brauzer", 0, 26f).apply { gravity = Gravity.CENTER; letterSpacing = 0.08f }, lp())
            setPadding(0, 0, 0, dp(120))
        }
        webHolder.addView(splash, FrameLayout.LayoutParams(-1, -1))
        val webArea = FrameLayout(this)
        webArea.addView(webHolder, FrameLayout.LayoutParams(-1, -1))
        buildMediaButton(webArea)
        buildPullIndicator(webArea)
        column.addView(webArea, lp(h = 0, weight = 1f))

        promptBox = column().apply { visibility = View.GONE }
        column.addView(promptBox, lp())

        pickerBox = column().apply { visibility = View.GONE }
        column.addView(pickerBox, lp())

        // Ieteikumi (vēsture, ritināmi, redzami ~5) + grāmatzīmju josla tieši virs adreses joslas
        suggestWrap = column().apply { visibility = View.GONE }
        suggestBox = column()
        suggestScroll = MaxHeightScrollView(this, dp(5 * 52)).apply { isVerticalScrollBarEnabled = true; addView(suggestBox) }
        suggestWrap.addView(suggestScroll, lp())
        bookmarkStrip = row().apply { setPadding(dp(8), dp(6), dp(8), dp(6)) }
        suggestWrap.addView(android.widget.HorizontalScrollView(this).apply {
            isHorizontalScrollBarEnabled = false; addView(bookmarkStrip)
        }, lp())
        column.addView(suggestWrap, lp())

        progress = ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal).apply {
            max = 100; visibility = View.INVISIBLE
        }
        column.addView(progress, lp(h = dp(2)))

        bar = row().apply { setPadding(dp(8), dp(6), dp(4), dp(6)) }
        column.addView(bar, lp())

        fieldBox = row().apply { setPadding(dp(2), 0, dp(4), 0) }
        // pieskāriens – vietnes panelis (atļaujas, paroles, dati)
        siteIcon = ImageView(this).apply {
            setImageResource(R.drawable.ic_search); setPadding(dp(8), dp(12), dp(4), dp(12))
            contentDescription = tr("Vietnes informācija")
            setOnClickListener { cur?.let { if (!isInternal(it.url)) openSitePanel(it) else focusAddress() } }
        }
        fieldBox.addView(siteIcon, LinearLayout.LayoutParams(dp(30), dp(42)))
        address = EditText(this).apply {
            background = null
            setSingleLine()
            textSize = 15f
            hint = tr("Meklē vai ieraksti adresi")
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
            imeOptions = EditorInfo.IME_ACTION_GO or EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING
            setSelectAllOnFocus(true)
            setPadding(dp(4), dp(9), dp(4), dp(9))
            importantForAutofill = View.IMPORTANT_FOR_AUTOFILL_NO
        }
        fieldBox.addView(address, lp(0, -2, 1f))
        siteBadge = label("", 0, 12f).apply {
            visibility = View.GONE
            setPadding(dp(8), dp(3), dp(8), dp(3))
            setCompoundDrawablesRelativeWithIntrinsicBounds(R.drawable.ic_shield, 0, 0, 0)
            compoundDrawablePadding = dp(4)
            setOnClickListener { cur?.let { openSitePanel(it) } }
        }
        fieldBox.addView(siteBadge, LinearLayout.LayoutParams(-2, -2).apply { rightMargin = dp(2) })
        reloadBtn = iconView(R.drawable.ic_refresh, 0, 36, 8).apply {
            contentDescription = tr("Pārlādēt")
            setOnClickListener { cur?.let { t -> if (t.progress in 1..99) t.web?.stopLoading() else t.web?.reload() } }
        }
        fieldBox.addView(reloadBtn)
        bar.addView(fieldBox, lp(0, dp(42), 1f))

        tabsBtn = label("1", 0, 13f, bold = true).apply {
            gravity = Gravity.CENTER
            isClickable = true
        }
        val tabsWrap = FrameLayout(this).apply {
            addView(tabsBtn, FrameLayout.LayoutParams(dp(24), dp(24), Gravity.CENTER))
            setOnClickListener { openTabs() }
        }
        tabsBtn.setOnClickListener { openTabs() }
        attachTabSwipe(address, fieldBox, tabsWrap, tabsBtn)
        // Ilgi turot ciļņu pogu – ātri paslēpt (neredzama funkcija)
        tabsBtn.setOnLongClickListener { if (mode == Mode.SECRET || cur?.incognito == true) { panic(); true } else false }
        tabsWrap.setOnLongClickListener { tabsBtn.performLongClick() }
        bar.addView(tabsWrap, LinearLayout.LayoutParams(dp(44), dp(44)).apply { leftMargin = dp(4) })

        menuBtn = iconView(R.drawable.ic_menu, 0)
        menuBtn.setOnClickListener { openMenu() }
        updateDot = View(this).apply { visibility = View.GONE }
        dlTrack = FrameLayout(this).apply { visibility = View.GONE; clipChildren = true; clipToOutline = true }
        dlBar = View(this)
        dlTrack.addView(dlBar, FrameLayout.LayoutParams(0, FrameLayout.LayoutParams.MATCH_PARENT))
        bar.addView(FrameLayout(this).apply {
            addView(menuBtn)
            addView(updateDot, FrameLayout.LayoutParams(dp(10), dp(10), Gravity.TOP or Gravity.END).apply { setMargins(0, dp(8), dp(6), 0) })
            addView(dlTrack, FrameLayout.LayoutParams(dp(22), dp(3), Gravity.BOTTOM or Gravity.CENTER_HORIZONTAL).apply { bottomMargin = dp(5) })
        })

        address.setOnEditorActionListener { _, id, ev ->
            if (id == EditorInfo.IME_ACTION_GO || (ev?.keyCode == KeyEvent.KEYCODE_ENTER && ev.action == KeyEvent.ACTION_DOWN)) {
                go(address.text.toString()); true
            } else false
        }
        address.setOnFocusChangeListener { _, has ->
            if (has) {
                val u = cur?.url ?: ""
                address.setText(if (isInternal(u)) "" else u)
                address.selectAll()
                buildBookmarkStrip()
                showSuggestions(address.text.toString())
                // svaigas citu ierīču lapas: sinhronizē un pārzīmē ieteikumus, ja lietotājs vēl neko nav rakstījis
                Sync.kickNow(this) { if (address.hasFocus()) { val q = address.text.toString(); if (q.isEmpty() || q == cur?.url) showSuggestions(q) } }
            } else {
                hideKeyboard()
                suggestWrap.visibility = View.GONE
                updateBar()
            }
        }
        address.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun afterTextChanged(s: Editable?) { if (address.hasFocus()) showSuggestions(s.toString()) }
        })

        setContentView(root)
    }

    private fun setupEdgeToEdge() {
        if (Build.VERSION.SDK_INT >= 30) window.setDecorFitsSystemWindows(false)
        else {
            @Suppress("DEPRECATION")
            window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_LAYOUT_STABLE or
                View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
        }
        root.setOnApplyWindowInsetsListener { v, ins ->
            if (customView != null) { v.setPadding(0, 0, 0, 0); return@setOnApplyWindowInsetsListener ins }
            if (Build.VERSION.SDK_INT >= 30) {
                val s = ins.getInsets(WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout())
                val ime = ins.getInsets(WindowInsets.Type.ime())
                v.setPadding(s.left, s.top, s.right, maxOf(s.bottom, ime.bottom))
            } else {
                @Suppress("DEPRECATION")
                v.setPadding(ins.systemWindowInsetLeft, ins.systemWindowInsetTop, ins.systemWindowInsetRight, ins.systemWindowInsetBottom)
            }
            // Atstarpes jau ņemtas vērā ar padding – WebView tās nedrīkst saņemt vēlreiz
            // (citādi lapas pievieno tukšu safe-area joslu apakšā).
            if (Build.VERSION.SDK_INT >= 30) WindowInsets.CONSUMED
            else @Suppress("DEPRECATION") ins.consumeSystemWindowInsets()
        }
    }

    fun isDark(): Boolean = when (prefs.theme) {
        1 -> false
        2 -> true
        else -> (resources.configuration.uiMode and Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES
    }

    /** Pārkrāso visu atbilstoši režīmam (parastais / slepenais / inkognito) un tēmai. */
    fun applyTheme(rebuildWebs: Boolean = false) {
        val incog = cur?.incognito == true
        val newPal = Palette.of(mode, incog, isDark())
        val darkChanged = newPal.dark != pal.dark
        pal = newPal
        root.setBackgroundColor(pal.bar)
        webHolder.setBackgroundColor(pal.bg)
        (splash.getChildAt(1) as? TextView)?.setTextColor(pal.text)
        bar.setBackgroundColor(pal.bar)
        fieldBox.background = rounded(pal.field, dp(21).toFloat(), 1, pal.divider)
        address.setTextColor(pal.text)
        address.setHintTextColor(pal.dim)
        address.highlightColor = withAlpha(pal.accent, 0x55)
        tabsBtn.setTextColor(pal.text)
        tabsBtn.background = rounded(0, dp(6).toFloat(), dp(2), pal.text)
        (tabsBtn.parent as View).background = ripple(0, withAlpha(pal.text, 0x30), dp(22).toFloat())
        menuBtn.imageTintList = ColorStateList.valueOf(pal.text)
        menuBtn.background = ripple(0, withAlpha(pal.text, 0x30), dp(22).toFloat())
        progress.progressTintList = ColorStateList.valueOf(pal.accent)
        progress.progressBackgroundTintList = ColorStateList.valueOf(0)
        suggestWrap.setBackgroundColor(pal.bar)
        promptBox.setBackgroundColor(pal.bar)
        pickerBox.setBackgroundColor(pal.bar)
        styleMediaButton()
        buildBookmarkBar()

        val light = !pal.dark
        if (Build.VERSION.SDK_INT >= 30) {
            val f = WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS or WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS
            window.insetsController?.setSystemBarsAppearance(if (light) f else 0, f)
        } else {
            @Suppress("DEPRECATION")
            window.decorView.systemUiVisibility = if (light)
                window.decorView.systemUiVisibility or View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR or View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR
            else window.decorView.systemUiVisibility and (View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR or View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR).inv()
        }

        // Slepenajā režīmā un inkognito: aizliegt ekrānuzņēmumus un priekšskatījumu "Nesenajās lietotnēs"
        if (mode == Mode.SECRET || incog) window.addFlags(WindowManager.LayoutParams.FLAG_SECURE)
        else window.clearFlags(WindowManager.LayoutParams.FLAG_SECURE)

        // Lapu tumšā/gaišā shēma ir piesaistīta WebView kontekstam – mainoties, pārbūvējam dzīvos WebView
        if (rebuildWebs || darkChanged) {
            val c = cur
            tabs.values.flatten().filter { it.web != null && it !== c }.forEach { sleepTab(it) }
            if (c?.web != null && (c.web!!.context as? ContextThemeWrapper)?.let { webIsDark(it) != pal.dark } == true) {
                sleepTab(c); showTab(c)
            }
        }
        updateBar()
    }

    private fun webIsDark(ctx: Context): Boolean {
        val a = ctx.obtainStyledAttributes(intArrayOf(android.R.attr.isLightTheme))
        val light = a.getBoolean(0, true); a.recycle()
        return !light
    }

    fun updateBar() {
        val t = cur ?: return
        if (!address.hasFocus()) {
            address.setText(displayUrl(t.url))
        }
        val icon = when {
            liteActive -> R.drawable.ic_bolt
            t.incognito -> R.drawable.ic_incognito
            t.url.startsWith("https://") -> R.drawable.ic_lock
            isInternal(t.url) -> R.drawable.ic_search
            else -> R.drawable.ic_globe
        }
        siteIcon.setImageResource(icon)
        siteIcon.imageTintList = ColorStateList.valueOf(if (liteActive) pal.accent else pal.dim)
        siteIcon.alpha = if (liteLevel >= 2) 1f else 0.9f
        val group = tabs[mode]!!.count { it.incognito == t.incognito }
        tabsBtn.text = if (group > 99) ":D" else group.toString()
        val loadingNow = t.progress in 1..99
        reloadBtn.setImageResource(if (loadingNow) R.drawable.ic_close else R.drawable.ic_refresh)
        reloadBtn.imageTintList = ColorStateList.valueOf(pal.dim)
        reloadBtn.visibility = if (address.hasFocus() || isInternal(t.url)) View.GONE else View.VISIBLE
        progress.progress = t.progress
        progress.visibility = if (t.progress in 1..99) View.VISIBLE else View.INVISIBLE
        siteBadge.setTextColor(pal.dim)
        siteBadge.background = rounded(withAlpha(pal.text, 0x14), dp(10).toFloat())
        siteBadge.compoundDrawablesRelative[0]?.let { d -> d.setBounds(0, 0, dp(13), dp(13)); d.setTint(pal.accent); siteBadge.setCompoundDrawablesRelative(d, null, null, null) }
        updateSiteBadge(t)
    }

    private fun displayUrl(u: String): String {
        if (isInternal(u)) return ""
        val uri = Uri.parse(u)
        val host = uri.host ?: return u
        return host.removePrefix("www.")
    }

    fun isInternal(u: String) = u.isEmpty() || u.startsWith(NEWTAB) || u == "about:blank"

    // ================= Adreses josla =================

    fun resolve(input: String): String {
        val t = input.trim()
        if (t.isEmpty()) return NEWTAB
        if (t.contains(' ')) return prefs.searchUrl(t)
        if (Regex("^[a-zA-Z][a-zA-Z0-9+.-]*://").containsMatchIn(t) || t.startsWith("about:") || t.startsWith("data:")) return t
        if (Regex("^(localhost|\\d{1,3}(\\.\\d{1,3}){3})(:\\d+)?(/.*)?$").matches(t)) return "http://$t"
        if (Regex("^[\\w-]+(\\.[\\w-]+)+(:\\d+)?([/?#].*)?$").matches(t) && !t.endsWith(".")) return "https://$t"
        return prefs.searchUrl(t)
    }

    fun go(input: String) {
        val url = resolve(input)
        address.clearFocus()
        val t = cur ?: run { newTab(url, false); return }
        load(t, url)
    }

    fun load(t: Tab, url: String) {
        t.url = url
        val w = t.web
        if (w == null) { t.state = null; if (t === cur) showTab(t) }
        else w.loadUrl(url)
        if (t === cur) updateBar()
    }

    fun hideKeyboard() {
        getSystemService(InputMethodManager::class.java)?.hideSoftInputFromWindow(address.windowToken, 0)
    }

    fun focusAddress() {
        address.requestFocus()
        address.post { getSystemService(InputMethodManager::class.java)?.showSoftInput(address, InputMethodManager.SHOW_IMPLICIT) }
    }

    // ================= Režīmi =================

    private fun loadMode(m: Mode) {
        if (!loaded.add(m)) return
        val (saved, idx) = store(m).loadTabs()
        val list = tabs[m]!!
        loadGroups(m)
        saved.forEach { s ->
            // Parastā režīma inkognito cilnes nekad netiek saglabātas; slepenajā tās paliek, līdz tās aizver
            if (s.incognito && m != Mode.SECRET) return@forEach
            (if (s.archived) archive[m]!! else list) += Tab(m, s.incognito, s.url, s.title, s.desktop).also { t ->
                s.uid?.let { t.uid = it }
                t.pinned = s.pinned
                t.group = s.group?.takeIf { it in groups[m]!! }
            }
        }
        current[m] = list.getOrNull(idx) ?: list.lastOrNull()
    }

    /** Pārslēdz parasto <-> slepeno režīmu. Abu režīmu cilnes paliek atvērtas. */
    fun switchMode() {
        popup?.dismiss(); Music.hide()
        lockPasswords(); permDialog?.dismiss()
        promptBox.visibility = View.GONE; promptBox.removeAllViews()
        saveTabs(mode)
        cur?.web?.let { it.onPause(); webHolder.removeView(it) }
        mode = mode.other()
        loadMode(mode)
        val list = tabs[mode]!!
        val t = current[mode] ?: list.lastOrNull()
        if (t == null) newTab(null, false, focus = false) else showTab(t)
        applyTheme()
        if (panel?.tag == "tabs") { closePanel(); openTabs() } else closePanel()
    }

    // ================= Cilnes =================

    fun newTab(url: String?, incognito: Boolean, focus: Boolean = url == null, parent: Tab? = null, sameGroup: Boolean = false): Tab {
        // Slepenajā režīmā atsevišķa inkognito nav – slepenās cilnes jau ir nošķirtas no parastajām
        val t = Tab(mode, incognito && mode != Mode.SECRET, url ?: NEWTAB, "", prefs.desktopDefault)
        t.parent = parent
        if (url != null && ":~:" in url) t.pendingFind = textFragment(url) // saite ar vietu lapā (QR no datora)
        val c = cur
        insertTab(t, c, sameGroup)
        showTab(t)
        scheduleSave(mode)
        // jaunās cilnes lapa redzama uzreiz; tastatūra atveras, pieskaroties adresei
        if (focus && (url != null || t.incognito || mode == Mode.SECRET && !StartPage.hasPins(this, store(mode)) || !StartPage.on(this, t))) focusAddress()
        return t
    }

    /** Ieliek cilni aiz `from`; ar sameGroup – tajā pašā grupā. Piespraustās paliek priekšā, grupas netiek pāršķeltas. */
    fun insertTab(t: Tab, from: Tab?, sameGroup: Boolean) {
        val list = tabs[t.base]!!
        val i = if (from == null) -1 else list.indexOf(from)
        if (i < 0) { list.add(t); return }
        if (sameGroup && from!!.incognito == t.incognito) t.group = from.group
        val at = if (from!!.group != null && t.group == null) list.indexOfLast { it.group == from.group } + 1 else i + 1
        list.add(maxOf(at, list.indexOfLast { it.pinned } + 1), t)
    }

    fun showTab(t: Tab) {
        if (pickerTab != null && pickerTab !== t) stopPicker()
        val prev = cur
        if (prev !== t && prev != null) Usage.tick(this)
        if (prev !== t) prev?.let { captureThumb(it) }
        if (prev !== t) prev?.web?.let { it.onPause(); webHolder.removeView(it) }
        current[t.base] = t
        t.lastUsed = System.currentTimeMillis()
        val w = t.web ?: createWeb(t).also { w ->
            t.web = w
            val st = t.state
            if (st != null && w.restoreState(st) != null) { t.state = null }
            else w.loadUrl(t.url.ifEmpty { NEWTAB }.let { if (it.startsWith(NEWTAB)) newtabUrl(t) else it })
        }
        if (w.parent !== webHolder) { (w.parent as? ViewGroup)?.removeView(w); webHolder.addView(w, FrameLayout.LayoutParams(-1, -1)) }
        w.onResume()
        trimLive()
        if (prev?.incognito != t.incognito || prev?.base != t.base) applyTheme() else updateBar()
        updateMediaButton()
    }

    private fun newtabUrl(t: Tab) = NEWTAB + when { t.incognito -> "#incog"; t.base == Mode.SECRET -> "#secret"; StartPage.on(this, t) -> "#s"; else -> "" }

    /** Atstāj dzīvus tikai MAX_LIVE WebView; pārējos iemidzina (saglabā vēsturi, atbrīvo RAM). */
    private fun trimLive() {
        val live = tabs.values.flatten().filter { it.web != null && it !== cur }.sortedByDescending { it.lastUsed }
        live.drop(MAX_LIVE - 1).forEach { sleepTab(it) }
    }

    fun sleepTab(t: Tab) {
        val w = t.web ?: return
        val b = Bundle()
        if (w.saveState(b) != null) t.state = b
        t.url = w.url ?: t.url
        (w.parent as? ViewGroup)?.removeView(w)
        w.stopLoading()
        w.destroy()
        t.web = null
    }

    fun closeTab(t: Tab) {
        val list = tabs[t.base]!!
        val idx = list.indexOf(t)
        if (idx < 0) return
        list.removeAt(idx)
        t.web?.let { webHolder.removeView(it); it.stopLoading(); it.destroy() }
        t.web = null
        dropThumb(t)
        if (t.incognito && list.none { it.incognito }) wipeIncognito(t.base)
        leftList(t, idx)
    }

    /** Arhivē: cilne aizmieg un pazūd no ciļņu saraksta */
    fun archiveTab(t: Tab) {
        val list = tabs[t.base]!!
        val idx = list.indexOf(t)
        if (idx < 0 || t.incognito) return
        thumbOf(t)
        if (t === cur) captureThumb(t)
        sleepTab(t)
        list.removeAt(idx)
        archive[t.base]!!.add(0, t)
        val g = t.group
        t.group = null; t.pinned = false; t.parent = null
        leftList(t, idx, g)
    }

    fun unarchiveTab(t: Tab) {
        if (!archive[t.base]!!.remove(t)) return
        tabs[t.base]!!.add(t)
        updateBar(); saveTabs(t.base)
    }

    /** Cilne vairs nav sarakstā (vieta idx): sakārto grupu, saites un izvēlas nākamo */
    private fun leftList(t: Tab, idx: Int, group: String? = t.group) {
        val list = tabs[t.base]!!
        group?.let { g -> if (list.none { it.group == g }) groups[t.base]!!.remove(g) }
        tabs.values.flatten().filter { it.parent === t }.forEach { it.parent = null }
        if (current[t.base] === t) {
            current[t.base] = null
            if (t.base == mode) {
                val same = list.filter { it.incognito == t.incognito }
                val next = same.getOrNull(minOf(idx, same.size - 1).coerceAtLeast(0))
                    ?: list.lastOrNull { !it.incognito } ?: list.lastOrNull()
                if (next != null) showTab(next) else newTab(null, false, focus = false)
            }
        } else updateBar()
        saveTabs(t.base)
    }

    fun closeAll(incognito: Boolean) {
        // piespraustās paliek
        tabs[mode]!!.filter { it.incognito == incognito && !it.pinned }.toList().forEach { closeTab(it) }
    }

    private fun wipeIncognito(m: Mode) {
        if (!multiProfile) return
        root.postDelayed({
            if (tabs[m]!!.none { it.incognito }) runCatching { ProfileStore.getInstance().deleteProfile(m.incognitoProfile) }
        }, 600)
    }

    fun saveTabs(m: Mode) {
        if (m !in loaded) return
        val list = tabs[m]!!.filter { !it.incognito || m == Mode.SECRET }
        list.forEach { t -> t.web?.url?.let { t.url = it }; t.web?.title?.let { if (it.isNotBlank()) t.title = it } }
        val c = current[m]
        store(m).saveTabs(list.map { SavedTab(it.url, it.title, it.desktop, it.uid, it.group, it.incognito, it.pinned) } +
            archive[m]!!.map { SavedTab(it.url, it.title, it.desktop, it.uid, null, false, archived = true) }, list.indexOf(c).coerceAtLeast(0))
        saveGroups(m)
    }

    private fun saveAll() = loaded.forEach { saveTabs(it) }

    private val pendingSave = HashSet<Mode>()
    /** Saglabā cilnes nedaudz vēlāk (apvieno vairākas izmaiņas), lai tās nepazūd arī pēc avārijas. */
    fun scheduleSave(m: Mode) {
        if (!pendingSave.add(m)) return
        root.postDelayed({ pendingSave.remove(m); saveTabs(m) }, 1500)
    }

    fun profileName(t: Tab) = if (t.incognito) t.base.incognitoProfile else t.base.profile

    fun cookies(t: Tab): CookieManager = t.cookies ?: cookiesFor(t).also { t.cookies = it }

    private fun cookiesFor(t: Tab): CookieManager =
        if (multiProfile) ProfileStore.getInstance().getOrCreateProfile(profileName(t)).cookieManager
        else CookieManager.getInstance()

    private fun flushCookies() {
        runCatching { loaded.forEach { m -> cookies(Tab(m, false, "", "", false)).flush() } }
    }

    /** Vienas vietnes sīkdatnes un glabātuve */
    fun clearSiteStorage(t: Tab, host: String) {
        clearSiteCookies(t, host)
        val ws = if (multiProfile) ProfileStore.getInstance().getOrCreateProfile(profileName(t)).webStorage else android.webkit.WebStorage.getInstance()
        val base = host.removePrefix("www.")
        for (h in setOf(host, base, "www.$base")) for (s in listOf("https", "http")) ws.deleteOrigin("$s://$h")
    }

    fun clearSiteData(m: Mode) {
        val t = Tab(m, false, "", "", false)
        cookies(t).removeAllCookies(null)
        if (multiProfile) ProfileStore.getInstance().getOrCreateProfile(m.profile).webStorage.deleteAllData()
        else android.webkit.WebStorage.getInstance().deleteAllData()
        tabs[m]!!.firstOrNull { it.web != null }?.web?.clearCache(true)
            ?: cur?.web?.takeIf { cur?.base == m }?.clearCache(true)
    }

    // ================= WebView =================

    @SuppressLint("SetJavaScriptEnabled")
    private fun createWeb(t: Tab): WebView {
        val dark = t.incognito || isDark()
        val ctx = ContextThemeWrapper(this, if (dark) R.style.Web_Dark else R.style.Web_Light)
        val w = BzWebView(ctx)
        if (multiProfile) WebViewCompat.setProfile(w, profileName(t))
        // caurspīdīgs, līdz lapa parādās (zem tā – logo); pēc tam lapas fona krāsa
        w.setBackgroundColor(0)
        w.isVerticalScrollBarEnabled = false
        applySettings(w, t)
        // Slepenajā režīmā / inkognito sistēmas Autofill (Google, Samsung Pass u.c.) neredz šīs lapas.
        // Ja ieslēgts paša pārlūka paroļu pārvaldnieks, sistēmas Autofill arī izslēdz, lai abi nepildītu laukus pa virsu viens otram.
        w.importantForAutofill = if (t.base == Mode.SECRET || t.incognito || prefs.savePasswords) View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS
        else View.IMPORTANT_FOR_AUTOFILL_AUTO

        w.webViewClient = Client(t)
        w.webChromeClient = Chrome(t)
        w.setDownloadListener { url, ua, cd, mime, _ -> startDownload(t, url, ua, cd, mime) }
        t.cookies = cookiesFor(t)
        if (msgListener) {
            WebViewCompat.addWebMessageListener(w, "BzPw", setOf("*")) { view, msg, origin, isMain, _ ->
                if (isMain) onPwMessage(t, view, msg.data ?: "", origin)
            }
            WebViewCompat.addWebMessageListener(w, "BzC", setOf("*")) { _, msg, origin, isMain, reply ->
                onCoreMessage(t, msg.data ?: "", origin, isMain, reply)
            }
            WebViewCompat.addWebMessageListener(w, "BzExt", setOf("*")) { _, msg, _, _, _ ->
                onExtMessage(t, msg.data ?: "")
            }
            // paplašinājumu veikals – tikai mūsu vietnē
            WebViewCompat.addWebMessageListener(w, "BzStore", setOf("https://jkdizains.lv", "https://www.jkdizains.lv")) { _, msg, _, isMain, _ -> if (isMain) onStoreMessage(t, msg.data ?: "") }
            // poga «Straumēt uz TV» video stūrī (ziņu sūta tikai galvenā lapa)
            WebViewCompat.addWebMessageListener(w, "BzCast", setOf("*")) { _, msg, _, isMain, _ ->
                if (isMain) onCastMessage(t, msg.data ?: "")
            }
            // jaunās cilnes lapa (pieņem tikai ar tās atslēgu)
            WebViewCompat.addWebMessageListener(w, "BzNew", setOf("*")) { _, msg, _, isMain, _ -> if (isMain) StartPage.onMessage(this, t, msg.data ?: "") }
            if (docStart) {
                WebViewCompat.addDocumentStartJavaScript(w, Scripts.CORE, setOf("*"))
                WebViewCompat.addDocumentStartJavaScript(w, Scripts.PASSWORDS, setOf("*"))
                WebViewCompat.addDocumentStartJavaScript(w, Scripts.PWEYE, setOf("*"))
                WebViewCompat.addDocumentStartJavaScript(w, Scripts.SITEFIX, setOf("*"))
                WebViewCompat.addDocumentStartJavaScript(w, Scripts.CASTBTN, setOf("*"))
                // jkdizains.lv atpazīst Brauzer (nerāda "izmēģini Brauzer", rāda Windows versiju); WebView to ievieto tikai šajā vietnē
                WebViewCompat.addDocumentStartJavaScript(w, Scripts.siteBridge(runCatching { packageManager.getPackageInfo(packageName, 0).versionName }.getOrNull() ?: ""), setOf("https://jkdizains.lv", "https://www.jkdizains.lv"))
                if (prefs.adBlock) WebViewCompat.addDocumentStartJavaScript(w, Scripts.ADSKIP, setOf("*"))
                installExtScripts(w, t)
            }
        }
        // Turēšanas izvēlne (saites, attēli, "Bloķēt elementu")
        w.setOnTouchListener { _, e ->
            if (e.actionMasked == android.view.MotionEvent.ACTION_DOWN) { touchX = e.x; touchY = e.y }
            handlePull(t, w, e)
            false
        }
        w.setOnLongClickListener { v -> onWebLongPress(t, v as WebView) }
        return w
    }

    @SuppressLint("SetJavaScriptEnabled")
    fun applySettings(w: WebView, t: Tab) {
        val s = w.settings
        s.javaScriptEnabled = prefs.javascript && liteLevel < 2
        s.blockNetworkImage = liteLevel >= 2
        s.domStorageEnabled = true
        s.loadWithOverviewMode = true
        s.useWideViewPort = true
        s.builtInZoomControls = true
        s.displayZoomControls = false
        s.setSupportZoom(true)
        s.setSupportMultipleWindows(true)
        s.javaScriptCanOpenWindowsAutomatically = false
        s.mediaPlaybackRequiresUserGesture = true
        s.mixedContentMode = WebSettings.MIXED_CONTENT_COMPATIBILITY_MODE
        s.allowFileAccess = false
        s.allowContentAccess = false
        s.offscreenPreRaster = false
        s.userAgentString = if (t.desktop) uaDesktop else uaMobile
        s.cacheMode = if (liteLevel > 0 || net.offline) WebSettings.LOAD_CACHE_ELSE_NETWORK else WebSettings.LOAD_DEFAULT
        if (WebViewFeature.isFeatureSupported(WebViewFeature.REQUESTED_WITH_HEADER_ALLOW_LIST))
            WebSettingsCompat.setRequestedWithHeaderOriginAllowList(s, emptySet())
        if (WebViewFeature.isFeatureSupported(WebViewFeature.ALGORITHMIC_DARKENING))
            WebSettingsCompat.setAlgorithmicDarkeningAllowed(s, prefs.darkPages)
    }

    fun applySettingsAll() = tabs.values.flatten().forEach { t -> t.web?.let { applySettings(it, t) } }

    /** Pārrēķina lēnā interneta līmeni (manuāli / automātiski / pajautāts). */
    fun updateLite(reloadCurrent: Boolean = false) {
        val manual = prefs.liteLevel
        val quota = Usage.quotaLevel(this)
        val lvl = when {
            manual > 0 -> maxOf(manual, quota)
            quota > 0 -> quota
            !net.slow -> 0
            prefs.liteAuto == 1 -> prefs.liteAutoLevel
            prefs.liteAuto == 0 -> sessionLite ?: 0.also { if (::bar.isInitialized) askLite() }
            else -> 0
        }
        val changed = lvl != liteLevel
        liteLevel = lvl
        if (changed) {
            tabs.values.flatten().forEach { t -> t.web?.let { applySettings(it, t) } }
            if (manual == 0 && lvl > 0) toast(if (lvl == 2) tr("Lēns internets – minimālais režīms") else tr("Lēns internets – taupīgais režīms"))
            if (reloadCurrent) cur?.web?.reload()
        } else if (net.offline) {
            tabs.values.flatten().forEach { t -> t.web?.settings?.cacheMode = WebSettings.LOAD_CACHE_ELSE_NETWORK }
        }
        if (::bar.isInitialized) updateBar()
    }

    fun toggleDesktop(t: Tab) {
        t.desktop = !t.desktop
        t.web?.let { applySettings(it, t); it.reload() }
    }

    private inner class Client(val t: Tab) : WebViewClient() {
        override fun shouldOverrideUrlLoading(view: WebView, req: WebResourceRequest): Boolean {
            val u = req.url
            return when (u.scheme?.lowercase()) {
                "http", "https", "about", "data", "blob", "file", "javascript" -> false
                "intent" -> {
                    runCatching {
                        val i = Intent.parseUri(u.toString(), Intent.URI_INTENT_SCHEME)
                        i.addCategory(Intent.CATEGORY_BROWSABLE); i.component = null; i.selector = null
                        try { startActivity(i) } catch (_: ActivityNotFoundException) {
                            i.getStringExtra("browser_fallback_url")?.let { view.loadUrl(it) }
                        }
                    }
                    true
                }
                else -> {
                    if (req.hasGesture()) runCatching { startActivity(Intent(Intent.ACTION_VIEW, u)) }
                        .onFailure { toast(tr("Nav lietotnes šai saitei")) }
                    true
                }
            }
        }

        override fun onPageStarted(view: WebView, url: String, favicon: Bitmap?) {
            if (t === cur) Usage.tick(this@BrowserActivity)
            flushSite(t)
            t.startKey = ""
            t.url = url; t.blocked = 0; t.pwAskedFor = null; t.overlays = 0
            t.blockedHosts.clear(); t.consent = ""; t.statBlocked = 0; t.statPopups = 0; t.statConsent = ""
            t.media.clear(); t.mediaChildren.clear(); t.mediaDirs.clear()
            if (t === cur) updateMediaButton()
            t.pageHost = Uri.parse(url).host
            t.siteOff = t.pageHost?.let { store(t.base).adblockOff(it) } == true
            t.consentOff = t.pageHost?.let { store(t.base).consentOff(it) } == true
            if (pickerTab === t) stopPicker()
            if (t === cur) updateBar()
        }

        override fun onPageCommitVisible(view: WebView, url: String) {
            view.setBackgroundColor(Palette.of(t.base, t.incognito, t.incognito || isDark()).bg)
        }

        override fun onPageFinished(view: WebView, url: String) {
            t.url = url
            if (url.startsWith(NEWTAB)) StartPage.inject(this@BrowserActivity, t, view)
            flushSite(t)
            view.setBackgroundColor(Palette.of(t.base, t.incognito, t.incognito || isDark()).bg)
            view.title?.let { if (it.isNotBlank() && !isInternal(url)) t.title = it }
            if (t.desktop) view.evaluateJavascript(Scripts.DESKTOP, null)
            if (!docStart) injectPw(view)
            t.pendingFind?.let { t.pendingFind = null; view.evaluateJavascript(findTextJs(it), null) }
            if (t === cur) view.postDelayed({ if (t === cur && t.web === view) captureThumb(t) }, 1200)
            if (!isInternal(url)) scheduleSave(t.base)
            if (t === cur) updateBar()
            if (t === cur && t.base == Mode.NORMAL && !t.incognito && !isInternal(url)) Sync.touch(this@BrowserActivity)
        }

        override fun doUpdateVisitedHistory(view: WebView, url: String, isReload: Boolean) {
            t.url = url
            t.pageHost = Uri.parse(url).host
            if (!t.incognito && !isReload && !isInternal(url) && !url.startsWith("data:"))
                store(t.base).addHistory(url, view.title ?: "")
            if (t === cur) { updateBar(); updateMediaButton() }
        }

        override fun shouldInterceptRequest(view: WebView, req: WebResourceRequest): WebResourceResponse? {
            val lvl = liteLevel
            if (req.isForMainFrame) {
                if (lvl < 2) return null
                val c = t.cookies ?: return null
                val res = Minimal.fetch(req, c, uaMobile) ?: return null
                Stats.saved.addAndGet((res.originalBytes - res.outBytes).coerceAtLeast(0).toLong())
                return res.response
            }
            val r = Blocker.filter(req, prefs.adBlock && !t.siteOff, t.pageHost, lvl, prefs.liteNoImages)
            if (r != null) {
                t.blocked++; Stats.blocked.incrementAndGet()
                req.url.host?.removePrefix("www.")?.let { d -> t.blockedHosts.merge(d, 1, Int::plus) }
                if (t === cur && (t.blocked == 1 || t.blocked % 5 == 0)) runOnUiThread { if (t === cur) updateSiteBadge(t) }
            } else if (t.startKey.isEmpty()) sniffMedia(t, req)
            return r
        }

        override fun onRenderProcessGone(view: WebView, detail: android.webkit.RenderProcessGoneDetail): Boolean {
            if (t.web === view) {
                (view.parent as? ViewGroup)?.removeView(view)
                view.destroy(); t.web = null; t.state = null
                if (t === cur) showTab(t)
            }
            return true
        }
    }

    private inner class Chrome(val t: Tab) : WebChromeClient() {
        override fun onProgressChanged(view: WebView, p: Int) {
            val was = t.progress
            t.progress = p
            if (t === cur && (was in 1..99) != (p in 1..99)) updateBar()
            if (p >= 60 && !docStart) injectPw(view)
            if (t === cur) {
                progress.progress = p
                progress.visibility = if (p in 1..99) View.VISIBLE else View.INVISIBLE
            }
        }

        override fun onReceivedTitle(view: WebView, title: String?) {
            if (title.isNullOrBlank()) return
            val u = view.url ?: return
            if (isInternal(u)) return
            t.title = title
            if (!t.incognito) store(t.base).updateHistoryTitle(u, title)
        }

        override fun onReceivedIcon(view: WebView, icon: android.graphics.Bitmap?) {
            val u = view.url ?: return
            if (icon != null && !t.incognito && !isInternal(u) && u.startsWith("http")) {
                StartIcons.visited(applicationContext, store(t.base), u, icon); BmIcons.visited(applicationContext, store(t.base), u, icon)
            }
        }

        override fun onCreateWindow(view: WebView, isDialog: Boolean, isUserGesture: Boolean, resultMsg: Message): Boolean {
            if (!isUserGesture) return false // uznirstošos logus bez lietotāja klikšķa bloķējam
            if (t.base != mode) return false
            val nt = Tab(t.base, t.incognito, "", "", t.desktop).apply { parent = t }
            val w = createWeb(nt)
            nt.web = w
            insertTab(nt, t, sameGroup = true)
            (resultMsg.obj as WebView.WebViewTransport).webView = w
            resultMsg.sendToTarget()
            showTab(nt)
            return true
        }

        override fun onCloseWindow(window: WebView) {
            tabs.values.flatten().firstOrNull { it.web === window }?.let { closeTab(it) }
        }

        override fun onShowCustomView(view: View, callback: CustomViewCallback) {
            if (customView != null) { callback.onCustomViewHidden(); return }
            customView = view; customCallback = callback
            view.setBackgroundColor(0xFF000000.toInt())
            root.addView(view, FrameLayout.LayoutParams(-1, -1))
            root.setPadding(0, 0, 0, 0)
            if (Build.VERSION.SDK_INT >= 30) window.insetsController?.let {
                it.hide(WindowInsets.Type.systemBars())
                it.systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            }
        }

        override fun onHideCustomView() {
            customView?.let { root.removeView(it) }
            customView = null; customCallback = null
            if (Build.VERSION.SDK_INT >= 30) window.insetsController?.show(WindowInsets.Type.systemBars())
            root.requestApplyInsets()
        }

        override fun onShowFileChooser(view: WebView, cb: ValueCallback<Array<Uri>>, params: FileChooserParams): Boolean {
            fileCallback?.onReceiveValue(null)
            fileCallback = cb
            return try {
                @Suppress("DEPRECATION")
                startActivityForResult(params.createIntent(), REQ_FILE); true
            } catch (_: Exception) { fileCallback = null; false }
        }

        override fun onPermissionRequest(request: PermissionRequest) = onSitePermission(t, request)
        override fun onPermissionRequestCanceled(request: PermissionRequest) { permDialog?.dismiss() }
        override fun onGeolocationPermissionsHidePrompt() { permDialog?.dismiss() }

        override fun onGeolocationPermissionsShowPrompt(origin: String, callback: GeolocationPermissions.Callback) {
            onSiteLocation(t, origin, callback)
        }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (requestCode == REQ_PERM) permResult?.let { permResult = null; it() }
    }

    @Deprecated("Deprecated in Java")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        @Suppress("DEPRECATION")
        super.onActivityResult(requestCode, resultCode, data)
        if ((requestCode == REQ_EXT || requestCode == REQ_EXT_VAULT) && resultCode == RESULT_OK) data?.data?.let { onExtensionFile(it, requestCode == REQ_EXT_VAULT) }
        if (requestCode == REQ_FILE) {
            fileCallback?.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(resultCode, data))
            fileCallback = null
        }
    }

    // ================= Lejupielādes =================

    fun startDownload(t: Tab, url: String, ua: String?, cd: String?, mime: String?, referer: String? = null) {
        if (!url.startsWith("http")) { toast(tr("Šo failu nevar lejupielādēt")); return }
        runCatching {
            val name = URLUtil.guessFileName(url, cd, mime)
            val req = DownloadManager.Request(Uri.parse(url))
                .setMimeType(mime)
                .setTitle(name)
                .addRequestHeader("User-Agent", ua ?: uaMobile)
                .setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED)
                .setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, name)
            cookies(t).getCookie(url)?.let { req.addRequestHeader("Cookie", it) }
            if (referer != null && referer.startsWith("http")) req.addRequestHeader("Referer", referer)
            val id = getSystemService(DownloadManager::class.java).enqueue(req)
            if (!t.incognito) store(t.base).addDownload(id, name, url)
            toast(tr("Lejupielādē: {0}", name))
            watchDownloads()
        }.onFailure { toast(tr("Lejupielāde neizdevās")) }
    }

    // ================= Paroles =================

    private fun injectPw(view: WebView) {
        if (!prefs.javascript) return
        if (msgListener) view.evaluateJavascript(Scripts.PASSWORDS, null)
        view.evaluateJavascript(Scripts.PWEYE, null)
        view.evaluateJavascript(Scripts.SITEFIX, null)
        if (prefs.adBlock) view.evaluateJavascript(Scripts.ADSKIP, null)
    }

    private fun onPwMessage(t: Tab, view: WebView, data: String, origin: Uri) {
        val host = origin.host ?: return
        if (origin.scheme != "https" && host != "localhost") return
        val o = runCatching { JSONObject(data) }.getOrNull() ?: return
        when (o.optString("t")) {
            "user" -> t.pwUser = Triple(siteOf(host), o.optString("u").take(200), System.currentTimeMillis())
            "save" -> {
                if (!prefs.savePasswords || t.incognito) return
                val pass = o.optString("p").take(500)
                if (pass.isEmpty() || isAddress(host, pass)) return // vietnes adrese, nevis parole
                if (pass.equals(host, true) || (view.url ?: "").contains(pass, true) && '.' in pass) return // adrese, nevis parole
                val st = store(t.base)
                val known = st.passwordsFor(host) + st.relatedPasswords(host)
                val recent = t.pwUser?.takeIf { it.first == siteOf(host) && System.currentTimeMillis() - it.third < 300_000 }?.second
                val user = saveUser(known, o.optString("u").take(200), pass, recent) ?: return
                if ("$host\n$pass" in t.pwNo) return
                showSavePrompt(t, host, user, pass, known.any { it.host == host && it.user == user && user.isNotEmpty() })
            }
            "need" -> {
                val cur = view.url?.let { Uri.parse(it).host }
                if (cur != host || t.pwAskedFor == view.url) return
                t.pwAskedFor = view.url
                val (exact, related) = store(t.base).loginsFor(host)
                // tās pašas vietnes citas adreses (saglabāts datorā ar www. u.tml.) – tikai izvēlnē, ar adresi
                if (exact.size == 1) fillPw(view, exact[0], false) else chooseLogin(view, host, exact + related)
            }
            // laukā jau ir cits lietotājs: ja tas ir saglabāts – viņa parole, citādi izvēle
            "other" -> {
                if (view.url?.let { Uri.parse(it).host } != host) return
                val (exact, related) = store(t.base).loginsFor(host)
                val all = exact + related
                all.firstOrNull { it.user.equals(o.optString("u"), true) }?.let { fillPw(view, it, true) } ?: chooseLogin(view, host, all)
            }
        }
    }

    private fun chooseLogin(view: WebView, host: String, creds: List<Credential>) {
        if (creds.isEmpty()) return
        AlertDialog.Builder(this, dialogTheme())
            .setTitle(tr("Pieteikties vietnē {0}", host))
            .setItems(creds.map { c -> c.user.ifEmpty { tr("(bez lietotājvārda)") } + if (c.host != host) "  ·  ${c.host}" else "" }.toTypedArray()) { _, i ->
                // pa to laiku lapa var būt nomainījusies – paroli dod tikai tai vietnei, par kuru jautāts
                if (view.url?.let { Uri.parse(it).host } == host) fillPw(view, creds[i], true)
            }
            .setNegativeButton(tr("Atcelt"), null)
            .show()
    }

    private fun fillPw(view: WebView, c: Credential, force: Boolean) {
        view.evaluateJavascript("window.__bzFill&&window.__bzFill(${JSONObject.quote(c.user)},${JSONObject.quote(c.pass)},$force)", null)
    }

    private fun showSavePrompt(t: Tab, host: String, user: String, pass: String, update: Boolean) {
        promptBox.removeAllViews()
        val box = column().apply { setPadding(dp(14), dp(10), dp(8), dp(6)) }
        val r = row()
        r.addView(ImageView(this).apply { setImageResource(R.drawable.ic_key); imageTintList = ColorStateList.valueOf(pal.accent) },
            LinearLayout.LayoutParams(dp(20), dp(20)).apply { rightMargin = dp(12) })
        val col = column()
        col.addView(label(if (update) tr("Atjaunināt paroli vietnei {0}?", host) else tr("Saglabāt paroli vietnei {0}?", host), pal.text, 14f, bold = true, lines = 2))
        // Lietotājs un paroles garums (punktos) – lai nevar sajaukt adresi ar paroli
        col.addView(label(user.ifEmpty { tr("Lietotājs lapā nav atrasts – pievieno to") } + " · " + "•".repeat(pass.length.coerceIn(1, 12)), if (user.isEmpty()) pal.accent else pal.dim, 12.5f, lines = 2))
        r.addView(col, lp(0, -2, 1f))
        box.addView(r)
        fun hide() { promptBox.visibility = View.GONE; promptBox.removeAllViews() }
        val st = store(t.base)
        fun btn(s: String, main: Boolean, act: () -> Unit) = label(s, if (main) pal.accent else pal.dim, 14f, bold = main).apply {
            setPadding(dp(12), dp(9), dp(12), dp(9)); background = ripple(0, withAlpha(pal.accent, 0x33), dp(8).toFloat()); setOnClickListener { act() }
        }
        val edit = { hide(); credentialDialog(host, host, user, pass, user.isEmpty()) { _, u, n -> st.replacePassword(host, u, u, n) } }
        val btns = row().apply { gravity = Gravity.END }
        btns.addView(btn(tr("Nē"), false) { t.pwNo += "$host\n$pass"; hide() })
        // bez lietotāja galvenā poga ir «Pievienot lietotāju»
        btns.addView(btn(if (user.isEmpty()) tr("Pievienot lietotāju") else tr("Labot"), user.isEmpty(), edit))
        btns.addView(btn(tr("Saglabāt"), user.isNotEmpty()) { st.replacePassword(host, user, user, pass); hide(); toast(tr("Parole saglabāta")) })
        box.addView(btns, lp())
        promptBox.addView(hline(this, pal.divider))
        promptBox.addView(box)
        promptBox.visibility = View.VISIBLE
        val stamp = System.nanoTime().also { promptBox.tag = it }
        promptBox.postDelayed({ if (promptBox.tag == stamp) hide() }, 60_000)
    }

    // ================= Palīgi =================

    fun dialogTheme() = if (pal.dark) android.R.style.Theme_DeviceDefault_Dialog_Alert
    else android.R.style.Theme_DeviceDefault_Light_Dialog_Alert

    fun toast(s: String) = Toast.makeText(this, s, Toast.LENGTH_SHORT).show()

    fun share(t: Tab) {
        if (isInternal(t.url)) return
        startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).apply {
            type = "text/plain"; putExtra(Intent.EXTRA_TEXT, t.url); putExtra(Intent.EXTRA_SUBJECT, t.title)
        }, null))
    }

}

/** Bloķēšanas statistika (tiek saglabāta onPause). */
object Stats {
    val blocked = java.util.concurrent.atomic.AtomicLong()
    val saved = java.util.concurrent.atomic.AtomicLong()
}
