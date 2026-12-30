package dev.jk.brauzer

import android.app.Dialog
import android.app.KeyguardManager
import android.content.ClipData
import android.content.ClipboardManager
import android.content.res.ColorStateList
import android.hardware.biometrics.BiometricManager
import android.hardware.biometrics.BiometricPrompt
import android.os.Build
import android.os.CancellationSignal
import android.os.SystemClock
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.WindowManager
import android.view.inputmethod.EditorInfo
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ListView
import android.widget.ScrollView
import android.widget.TextView

/** Paroļu pārvaldnieks: saraksts, labošana (pēc pirksta / PIN / figūras) un jautājums «Saglabāt paroli?» */

private var verifiedUntil = 0L

/** Aizmirst apstiprinājumu (ātrā paslēpšana, režīma maiņa) un aizver atvērto logu ar paroli */
fun BrowserActivity.lockPasswords() {
    verifiedUntil = 0
    secureDialog?.dismiss(); secureDialog = null
}

/** Pirksts, seja vai telefona PIN / figūra / parole. Der 1 minūti. */
fun BrowserActivity.verifyUser(why: String, ok: () -> Unit) {
    if (SystemClock.elapsedRealtime() < verifiedUntil) { ok(); return }
    if (!getSystemService(KeyguardManager::class.java).isDeviceSecure) {
        // nav ar ko pārbaudīt – pasaka, kā paroles pasargāt
        android.widget.Toast.makeText(this, tr("Telefonam nav ekrāna bloķēšanas. Uzliec PIN, figūru vai pirkstu, lai paroles būtu drošībā."), android.widget.Toast.LENGTH_LONG).show()
        ok(); return
    }
    val b = BiometricPrompt.Builder(this).setTitle(tr("Saglabātās paroles")).setSubtitle(why)
    if (Build.VERSION.SDK_INT >= 30) b.setAllowedAuthenticators(BiometricManager.Authenticators.BIOMETRIC_WEAK or BiometricManager.Authenticators.DEVICE_CREDENTIAL)
    else @Suppress("DEPRECATION") b.setDeviceCredentialAllowed(true)
    runCatching {
        b.build().authenticate(CancellationSignal(), mainExecutor, object : BiometricPrompt.AuthenticationCallback() {
            override fun onAuthenticationSucceeded(result: BiometricPrompt.AuthenticationResult?) {
                verifiedUntil = SystemClock.elapsedRealtime() + 60_000
                if (!isFinishing) ok()
            }
            override fun onAuthenticationError(code: Int, msg: CharSequence?) {
                if (code != BiometricPrompt.BIOMETRIC_ERROR_USER_CANCELED && code != BiometricPrompt.BIOMETRIC_ERROR_CANCELED && msg != null) toast(msg.toString())
            }
        })
    }.onFailure { toast(tr("Neizdevās pārbaudīt, ka tas esi tu")) }
}

/** Sistēmas Autofill (Google, Samsung Pass) šo lauku neredz. Ar importantForAutofill vien nepietiek: Android 14+ paroles laukus piedāvā saglabāt tik un tā. */
private class PrivateInput(c: android.content.Context) : EditText(c) {
    override fun getAutofillType() = View.AUTOFILL_TYPE_NONE
    override fun getAutofillValue(): android.view.autofill.AutofillValue? = null
}

/** Ievades lauks dialogos – tēmas krāsās (sistēmas dialogā teksts tumšajā tēmā citādi ir tumšs uz tumša) */
fun BrowserActivity.dialogInput(text: String = "", hintText: String = ""): EditText = PrivateInput(this).apply {
    setTextColor(pal.text); setHintTextColor(withAlpha(pal.dim, 0xAA))
    textSize = 15.5f
    setText(text); hint = hintText
    setSingleLine()
    background = rounded(pal.field, dp(10).toFloat(), 1, pal.divider)
    setPadding(dp(12), dp(11), dp(12), dp(11))
    importantForAutofill = View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS
}

private val HIDDEN = Regex("[\\u0000-\\u001F\\u007F\\u00A0\\u00AD\\u200B-\\u200F\\u2028-\\u202F\\u2060\\uFEFF]")
/** Neredzamas zīmes vai atstarpe malās – vietne tādu paroli var neatzīt, lai gan izskatās pareiza */
fun oddChars(s: String) = HIDDEN.containsMatchIn(s) || s != s.trim()
fun cleanChars(s: String) = s.replace(HIDDEN, "").trim()

/**
 * Logs ar lietotāju un paroli. host == null – jauna parole (jāievada arī vietne).
 * onSave(vietne, lietotājs, parole); onDelete – tikai esošai.
 */
fun BrowserActivity.credentialDialog(title: String, host: String?, user: String, pass: String, focusUser: Boolean, onDelete: (() -> Unit)? = null, onSave: (String, String, String) -> Unit) {
    val p = pal
    val d = Dialog(this)
    d.requestWindowFeature(android.view.Window.FEATURE_NO_TITLE)
    val box = column().apply { background = rounded(p.bar, dp(18).toFloat(), 1, p.divider); setPadding(dp(20), dp(18), dp(20), dp(12)) }
    box.addView(label(title, p.text, 17f, bold = true, lines = 2))
    fun cap(s: String) = box.addView(label(s, p.dim, 12.5f).apply { setPadding(dp(2), dp(12), 0, dp(4)) })
    val hostIn = if (host == null) { cap(tr("Vietne")); dialogInput("", "example.com").also { it.inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI; box.addView(it, lp()) } } else null
    cap(tr("Lietotājvārds vai e-pasts"))
    val noLearn = EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING
    val userIn = dialogInput(user).apply { inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_EMAIL_ADDRESS or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS; imeOptions = EditorInfo.IME_ACTION_NEXT or noLearn; contentDescription = tr("Lietotājvārds vai e-pasts") }
    box.addView(userIn, lp())
    cap(tr("Parole"))
    val hidden = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD
    val shown = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
    val passIn = dialogInput(pass).apply { inputType = hidden; imeOptions = EditorInfo.IME_ACTION_DONE or noLearn; contentDescription = tr("Parole") }
    val pr = row()
    pr.addView(passIn, lp(0, -2, 1f))
    var open = false
    pr.addView(iconView(R.drawable.ic_eye, p.dim, 42, 11).apply {
        contentDescription = tr("Rādīt paroli")
        setOnClickListener {
            open = !open
            val at = passIn.selectionEnd
            passIn.inputType = if (open) shown else hidden
            passIn.setSelection(at.coerceIn(0, passIn.length()))
            imageTintList = ColorStateList.valueOf(if (open) p.accent else p.dim)
            contentDescription = if (open) tr("Paslēpt paroli") else tr("Rādīt paroli")
        }
    })
    if (host != null && pass.isNotEmpty()) pr.addView(iconView(R.drawable.ic_article, p.dim, 42, 11).apply {
        contentDescription = tr("Kopēt paroli")
        setOnClickListener {
            val clip = ClipData.newPlainText("parole", passIn.text.toString())
            clip.description.extras = android.os.PersistableBundle().apply { putBoolean("android.content.extra.IS_SENSITIVE", true) }
            getSystemService(ClipboardManager::class.java).setPrimaryClip(clip)
            toast(tr("Parole nokopēta"))
        }
    })
    box.addView(pr, lp())
    // Brīdinājums par liekām zīmēm ar vienu labojumu
    val odd = label(tr("Datos ir atstarpe malā vai neredzama zīme – vietne tos var neatzīt. Pieskaries, lai noņemtu."), p.accent, 12.5f, lines = 3).apply {
        setPadding(dp(2), dp(8), 0, 0)
        setOnClickListener { userIn.setText(cleanChars(userIn.text.toString())); passIn.setText(cleanChars(passIn.text.toString())) }
    }
    box.addView(odd, lp())
    fun check() { odd.visibility = if (oddChars(passIn.text.toString()) || oddChars(userIn.text.toString())) View.VISIBLE else View.GONE }
    val tw = object : TextWatcher {
        override fun afterTextChanged(s: Editable?) = check()
        override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
    }
    userIn.addTextChangedListener(tw); passIn.addTextChangedListener(tw); check()

    fun btn(t: String, accent: Boolean, act: () -> Unit) = label(t, if (accent) p.accent else p.dim, 14.5f, bold = accent).apply {
        setPadding(dp(12), dp(11), dp(12), dp(11)); background = ripple(0, withAlpha(p.accent, 0x33), dp(8).toFloat()); setOnClickListener { act() }
    }
    val btns = row().apply { setPadding(0, dp(12), 0, 0) }
    if (onDelete != null && host != null) btns.addView(btn(tr("Dzēst"), false) { confirm(tr("Dzēst paroli vietnei {0}?", host)) { d.dismiss(); onDelete() } })
    btns.addView(View(this), lp(0, 1, 1f))
    btns.addView(btn(tr("Atcelt"), false) { d.dismiss() })
    btns.addView(btn(tr("Saglabāt"), true) {
        val h = host ?: hostOf(hostIn!!.text.toString())
        val n = passIn.text.toString()
        when {
            h == null -> { hostIn?.requestFocus(); toast(tr("Ievadi vietnes adresi")) }
            n.isEmpty() -> { passIn.requestFocus(); toast(tr("Ievadi paroli")) }
            else -> { d.dismiss(); onSave(h, userIn.text.toString(), n); toast(tr("Parole saglabāta")) }
        }
    })
    box.addView(btns, lp())

    d.setContentView(ScrollView(this).apply { addView(box) })
    d.window?.apply {
        setBackgroundDrawable(transparent())
        setLayout(minOf(resources.displayMetrics.widthPixels - dp(24), dp(460)), -2)
        decorView.importantForAutofill = View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS // lai Google paroļu pārvaldnieks neprasa šo paroli saglabāt pie sevis
        addFlags(WindowManager.LayoutParams.FLAG_SECURE) // paroles neparādās ekrānuzņēmumos
        @Suppress("DEPRECATION")
        setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE or if (focusUser) WindowManager.LayoutParams.SOFT_INPUT_STATE_VISIBLE else WindowManager.LayoutParams.SOFT_INPUT_STATE_HIDDEN)
    }
    secureDialog?.dismiss()
    secureDialog = d
    d.setOnDismissListener { getSystemService(android.view.autofill.AutofillManager::class.java)?.cancel(); if (secureDialog === d) secureDialog = null }
    d.show()
    (if (focusUser) hostIn ?: userIn else box.apply { isFocusableInTouchMode = true }).requestFocus()
}

private fun hostOf(s: String): String? {
    val t = s.trim()
    val h = android.net.Uri.parse(if ("://" in t) t else "https://$t").host?.lowercase() ?: return null
    return h.takeIf { it == "localhost" || '.' in it && !it.endsWith('.') && ' ' !in it }
}

/** Labot esošu ierakstu (prasa apstiprinājumu) */
fun BrowserActivity.editCredential(st: Store, c: Credential, done: () -> Unit) {
    verifyUser(tr("Apstiprini, ka tas esi tu, lai redzētu un labotu paroli")) {
        credentialDialog(c.host, c.host, c.user, c.pass, c.user.isEmpty(), { st.deletePassword(c.host, c.user); done() }) { _, u, n ->
            st.replacePassword(c.host, c.user, u, n); done()
        }
    }
}

fun BrowserActivity.openPasswords(query: String = "") {
    val st = store(mode)
    val body = column()
    val lv = ListView(this).apply { divider = null; selector = transparent() }
    val empty = label("", pal.dim, 14f, lines = 0).apply { gravity = Gravity.CENTER; setPadding(dp(24), dp(48), dp(24), dp(48)) }
    val search = dialogInput(query, tr("Meklēt pēc vietnes vai lietotāja"))
    lateinit var adapter: LambdaAdapter<Credential>
    fun refresh() {
        val q = search.text.toString().trim()
        adapter.items = st.allPasswords().filter { q.isEmpty() || it.host.contains(q, true) || it.user.contains(q, true) }
        adapter.notifyDataSetChanged()
        empty.text = if (q.isEmpty()) tr("Saglabātu paroļu nav.\nTās tiek piedāvātas saglabāt, kad piesakies vietnē.") else tr("Nekas netika atrasts")
        empty.visibility = if (adapter.items.isEmpty()) View.VISIBLE else View.GONE
    }
    adapter = LambdaAdapter(emptyList()) { c -> credentialRow(c) { editCredential(st, c) { refresh() } } }
    search.addTextChangedListener(object : TextWatcher {
        override fun afterTextChanged(s: Editable?) = refresh()
        override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
        override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
    })
    lv.adapter = adapter
    body.addView(search, lp().apply { setMargins(dp(12), dp(10), dp(12), dp(6)) })
    body.addView(empty)
    body.addView(lv, lp(h = 0, weight = 1f))
    refresh()
    openPanel("passwords", tr("Paroles"), tr("Pievienot") to {
        credentialDialog(tr("Jauna parole"), null, "", "", true) { h, u, n -> st.replacePassword(h, u, u, n); refresh() }
    }, body)
}

/** «Parole» ir pašas vietnes adrese (gribu.lv vietnē www.gribu.lv) – to laukā ielikusi sistēmas aizpilde */
fun isAddress(host: String, pass: String): Boolean {
    fun n(s: String) = s.trim().lowercase().substringAfter("://").trimEnd('/').removePrefix("www.")
    val p = n(pass); val h = n(host)
    return '.' in p && (p == h || p == siteOf(h))
}

/** Saraksta rinda: vietne, lietotājs un brīdinājums, ja kaut kas nav kārtībā */
fun BrowserActivity.credentialRow(c: Credential, showHost: Boolean = true, onClick: () -> Unit): View {
    val p = pal
    val r = row().apply { setPadding(dp(16), dp(11), dp(12), dp(11)); background = ripple(0, withAlpha(p.text, 0x22)); setOnClickListener { onClick() } }
    r.addView(android.widget.ImageView(this).apply { setImageResource(R.drawable.ic_key); imageTintList = ColorStateList.valueOf(p.dim) },
        LinearLayout.LayoutParams(dp(20), dp(20)).apply { rightMargin = dp(14) })
    val col = column()
    if (showHost) col.addView(label(c.host, p.text, 14.5f))
    val odd = oddChars(c.pass) || oddChars(c.user)
    col.addView(label(c.user.ifEmpty { tr("Nav lietotāja – pieskaries, lai pievienotu") }, if (c.user.isEmpty()) p.accent else if (showHost) p.dim else p.text, if (showHost) 12.5f else 14.5f))
    if (isAddress(c.host, c.pass)) col.addView(label(tr("Te ir vietnes adrese, nevis parole – izdzēs šo ierakstu"), p.accent, 12f, lines = 2))
    else if (odd) col.addView(label(tr("Ir lieka atstarpe vai neredzama zīme"), p.accent, 12f))
    r.addView(col, lp(0, -2, 1f))
    r.addView(label(tr("Labot"), p.accent, 13f, bold = true))
    return r
}

/**
 * Ko darīt ar lapā pamanītu paroli. Atgriež lietotāju, ar kuru to piedāvāt, vai null, ja jautāt nevajag
 * (jau saglabāta, vai lapa to pašu paroli ziņo vēlreiz bez lietotāja).
 */
fun saveUser(known: List<Credential>, user: String, pass: String, recentUser: String?): String? {
    if (user.isNotEmpty()) return if (known.any { it.user == user && it.pass == pass }) null else user
    if (known.any { it.pass == pass }) return null
    return recentUser ?: known.map { it.user }.filter { it.isNotEmpty() }.distinct().singleOrNull() ?: ""
}
