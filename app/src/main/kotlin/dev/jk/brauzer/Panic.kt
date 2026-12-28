package dev.jk.brauzer

import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import kotlin.math.sqrt

/**
 * "Ātri paslēpt": apgriežot telefonu ar ekrānu uz leju vai sakratot to, pārlūks uzreiz
 * atgriežas pie parastajām cilnēm (no inkognito un no otra režīma). Bez paziņojumiem un skaņām.
 */
class Panic(private val a: BrowserActivity) : SensorEventListener {
    private val sm = a.getSystemService(SensorManager::class.java)
    private var faceDownSince = 0L
    private var lastShake = 0L
    private var shakes = 0
    private var lastFire = 0L

    fun start() {
        if (!a.prefs.panicFlip && !a.prefs.panicShake) return
        sm?.getDefaultSensor(Sensor.TYPE_ACCELEROMETER)?.let { sm.registerListener(this, it, SensorManager.SENSOR_DELAY_UI) }
    }

    fun stop() = sm?.unregisterListener(this)

    override fun onSensorChanged(e: SensorEvent) {
        val (x, y, z) = Triple(e.values[0], e.values[1], e.values[2])
        val now = System.currentTimeMillis()
        if (a.prefs.panicFlip) {
            if (z < -8.3f && kotlin.math.abs(x) < 3f && kotlin.math.abs(y) < 3f) {
                if (faceDownSince == 0L) faceDownSince = now
                else if (now - faceDownSince > 350) fire(now)
            } else faceDownSince = 0L
        }
        if (a.prefs.panicShake) {
            val g = sqrt(x * x + y * y + z * z) / SensorManager.GRAVITY_EARTH
            if (g > 2.6f) {
                if (now - lastShake > 120) { shakes = if (now - lastShake < 600) shakes + 1 else 1; lastShake = now }
                if (shakes >= 3) { shakes = 0; fire(now) }
            }
        }
    }

    private fun fire(now: Long) {
        if (now - lastFire < 1500) return
        lastFire = now
        a.runOnUiThread { a.panic() }
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) {}
}

/** Paslēpj visu, kas nav parastās cilnes. Ja nav ko slēpt – neko nedara. */
fun BrowserActivity.panic() {
    if (mode != Mode.SECRET && cur?.incognito != true) return
    popup?.dismiss()
    lockPasswords(); permDialog?.dismiss()
    if (pickerTab != null) stopPicker()
    closePanel()
    address.clearFocus()
    if (mode == Mode.SECRET) switchMode()
    val c = cur
    if (c?.incognito == true) {
        c.web?.onPause()
        val normal = tabs[mode]!!.lastOrNull { !it.incognito }
        if (normal != null) showTab(normal) else newTab(null, false, focus = false)
    }
}
