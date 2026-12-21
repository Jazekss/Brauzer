package dev.jk.brauzer

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.net.Uri
import android.provider.Settings
import java.io.File
import java.net.HttpURLConnection
import java.net.URL

/**
 * Atjauninājuma instalēšana pašā pārlūkā: APK tiek lejupielādēts pārlūka mapē (cache/update),
 * instalēts caur PackageInstaller (Android pats parāda «Atjaunināt?») un pēc tam izdzēsts.
 * Agrāk APK gāja caur lejupielādēm un sistēmas «Atvērt ar…», kur daudzos telefonos nekas nenotika.
 */
object Updater {
    private const val ACTION = "dev.jk.brauzer.UPDATE_STATUS"
    @Volatile var busy = false
    /** URL, ko instalēt, kad lietotājs atgriežas no «Atļaut instalēt no šī avota» */
    private var pendingUrl: String? = null

    private fun dir(ctx: Context) = File(ctx.cacheDir, "update")

    /** Pēc starta: veco atjauninājumu failus vairs nevajag */
    fun cleanup(ctx: Context) { if (!busy) runCatching { dir(ctx).deleteRecursively() } }

    fun start(a: BrowserActivity, url: String) {
        if (busy) { a.toast(tr("Atjauninājums jau tiek lejupielādēts…")); return }
        if (!a.packageManager.canRequestPackageInstalls()) {
            pendingUrl = url
            a.toast(tr("Atļauj Brauzer instalēt atjauninājumus un atgriezies"))
            runCatching {
                a.startActivity(Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + a.packageName)))
            }.onFailure { a.toast(tr("Neizdevās atvērt iestatījumus")) }
            return
        }
        download(a, url)
    }

    /** onResume: ja lietotājs tikko atļāva instalēšanu – turpina */
    fun resume(a: BrowserActivity) {
        val u = pendingUrl ?: return
        if (!a.packageManager.canRequestPackageInstalls()) return
        pendingUrl = null
        download(a, u)
    }

    private fun download(a: BrowserActivity, url: String) {
        busy = true
        val app = a.applicationContext
        a.toast(tr("Lejupielādē atjauninājumu…"))
        Thread {
            val f = File(dir(app).apply { deleteRecursively(); mkdirs() }, "Brauzer-update.apk")
            val ok = runCatching {
                var u = URL(url)
                var c: HttpURLConnection
                var hops = 0
                while (true) {   // GitHub → objects.githubusercontent.com pāradresācija
                    c = u.openConnection() as HttpURLConnection
                    c.instanceFollowRedirects = false
                    c.connectTimeout = 15000; c.readTimeout = 30000
                    c.setRequestProperty("User-Agent", "Brauzer")
                    val code = c.responseCode
                    if (code in 300..399 && hops++ < 6) { u = URL(u, c.getHeaderField("Location")); c.disconnect(); continue }
                    if (code != 200) throw IllegalStateException("HTTP $code")
                    break
                }
                val total = c.contentLengthLong
                var last = 0L
                c.inputStream.use { inp ->
                    f.outputStream().use { out ->
                        val buf = ByteArray(64 * 1024); var n: Int; var done = 0L
                        while (inp.read(buf).also { n = it } > 0) {
                            out.write(buf, 0, n); done += n
                            val now = System.currentTimeMillis()
                            if (total > 0 && now - last > 1500) {
                                last = now
                                val pct = (done * 100 / total).toInt()
                                a.runOnUiThread { if (!a.isDestroyed) a.toast(tr("Lejupielādē atjauninājumu… {0}%", pct)) }
                            }
                        }
                    }
                }
                c.disconnect()
                if (total > 0 && f.length() != total) throw IllegalStateException("short")
                installFile(app, f)
            }.isSuccess
            if (!ok) {
                busy = false
                runCatching { f.delete() }
                a.runOnUiThread { if (!a.isDestroyed) a.toast(tr("Atjauninājumu neizdevās lejupielādēt")) }
            }
        }.start()
    }

    private fun installFile(ctx: Context, f: File) {
        val pi = ctx.packageManager.packageInstaller
        val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL).apply {
            setAppPackageName(ctx.packageName)
            if (android.os.Build.VERSION.SDK_INT >= 31) setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED)
        }
        val id = pi.createSession(params)
        pi.openSession(id).use { s ->
            s.openWrite("base.apk", 0, f.length()).use { out -> f.inputStream().use { it.copyTo(out) }; s.fsync(out) }
            val flags = PendingIntent.FLAG_UPDATE_CURRENT or (if (android.os.Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0)
            val intent = Intent(ACTION).setPackage(ctx.packageName).setClass(ctx, UpdateReceiver::class.java)
            s.commit(PendingIntent.getBroadcast(ctx, id, intent, flags).intentSender)
        }
        runCatching { f.delete() }   // dati jau ir instalēšanas sesijā
    }

    class UpdateReceiver : BroadcastReceiver() {
        override fun onReceive(ctx: Context, i: Intent) {
            when (i.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)) {
                PackageInstaller.STATUS_PENDING_USER_ACTION -> {
                    // Android jautā «Vai atjaunināt šo lietotni?»
                    @Suppress("DEPRECATION")
                    val confirm = (if (android.os.Build.VERSION.SDK_INT >= 33) i.getParcelableExtra(Intent.EXTRA_INTENT, Intent::class.java)
                        else i.getParcelableExtra(Intent.EXTRA_INTENT)) ?: return
                    confirm.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                    runCatching { ctx.startActivity(confirm) }
                }
                PackageInstaller.STATUS_SUCCESS -> { busy = false; runCatching { File(ctx.cacheDir, "update").deleteRecursively() } }
                else -> {
                    busy = false
                    runCatching { File(ctx.cacheDir, "update").deleteRecursively() }
                    val msg = i.getStringExtra(PackageInstaller.EXTRA_STATUS_MESSAGE) ?: ""
                    android.widget.Toast.makeText(ctx, tr("Atjauninājumu neizdevās instalēt") + if (msg.isNotBlank()) ": $msg" else "", android.widget.Toast.LENGTH_LONG).show()
                }
            }
        }
    }
}
