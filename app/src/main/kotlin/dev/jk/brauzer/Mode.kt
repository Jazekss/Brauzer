package dev.jk.brauzer

/**
 * Pārlūka bāzes režīmi. Katram ir savs WebView profils (sīkdatnes, kešs, localStorage),
 * sava datubāze (vēsture, cilnes, paroles, lejupielādes) un sava krāsu palete.
 * Inkognito nav atsevišķs režīms – tā ir cilnes īpašība katrā bāzes režīmā.
 */
enum class Mode(val key: String, val profile: String, val incognitoProfile: String) {
    NORMAL("normal", "Default", "incog_normal"),
    SECRET("secret", "secret", "incog_secret");

    fun other() = if (this == NORMAL) SECRET else NORMAL
}

data class Palette(
    val bg: Int,          // lapas / paneļu fons
    val bar: Int,         // apakšējā josla un statusa josla
    val field: Int,       // adreses lauks
    val text: Int,
    val dim: Int,
    val accent: Int,
    val divider: Int,
    val dark: Boolean,
) {
    companion object {
        fun of(mode: Mode, incognito: Boolean, dark: Boolean): Palette = when {
            incognito -> Palette(
                bg = 0xFF1A1A1D.toInt(), bar = 0xFF2B2B30.toInt(), field = 0xFF3A3A41.toInt(),
                text = 0xFFEDEDF0.toInt(), dim = 0xFFA4A4AD.toInt(), accent = 0xFFC9CBD1.toInt(),
                divider = 0xFF44444B.toInt(), dark = true,
            )
            mode == Mode.SECRET && dark -> Palette(
                bg = 0xFF17111F.toInt(), bar = 0xFF2A1E3A.toInt(), field = 0xFF3A2B4F.toInt(),
                text = 0xFFEDE6F7.toInt(), dim = 0xFFA898BF.toInt(), accent = 0xFFB794F6.toInt(),
                divider = 0xFF45365C.toInt(), dark = true,
            )
            mode == Mode.SECRET -> Palette(
                bg = 0xFFFBF8FF.toInt(), bar = 0xFFEDE3F8.toInt(), field = 0xFFFFFFFF.toInt(),
                text = 0xFF2A1B3D.toInt(), dim = 0xFF7A6890.toInt(), accent = 0xFF7C3AED.toInt(),
                divider = 0xFFD9CBEA.toInt(), dark = false,
            )
            dark -> Palette(
                bg = 0xFF121316.toInt(), bar = 0xFF1E1F22.toInt(), field = 0xFF2B2D31.toInt(),
                text = 0xFFE8E8EA.toInt(), dim = 0xFF9A9CA3.toInt(), accent = 0xFF6EA8FE.toInt(),
                divider = 0xFF34363B.toInt(), dark = true,
            )
            else -> Palette(
                bg = 0xFFFFFFFF.toInt(), bar = 0xFFF2F3F5.toInt(), field = 0xFFFFFFFF.toInt(),
                text = 0xFF1B1B1F.toInt(), dim = 0xFF6B6F76.toInt(), accent = 0xFF2563EB.toInt(),
                divider = 0xFFDDDFE3.toInt(), dark = false,
            )
        }
    }
}
