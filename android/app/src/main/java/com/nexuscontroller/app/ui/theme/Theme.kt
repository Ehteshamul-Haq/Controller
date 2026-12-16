package com.nexuscontroller.app.ui.theme

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.graphics.toArgb

data class ControllerPalette(
    val name: String,
    val bgPrimary: Color,
    val bgCard: Color,
    val bgElevated: Color,
    val borderSubtle: Color,
    val accent: Color,
    val accentBright: Color,
    val onAccent: Color,
    val textPrimary: Color,
    val textSecondary: Color,
    val textMuted: Color,
    val isLight: Boolean = false
)

object ThemeRegistry {
    val presets: List<ControllerPalette> = listOf(
        ControllerPalette("Midnight", Color(0xFF090C10), Color(0xFF12171F), Color(0xFF1A222D), Color(0xFF243040), Color(0xFF10B981), Color(0xFF4ADE80), Color(0xFF04120C), Color(0xFFF3F4F6), Color(0xFFB4BCC8), Color(0xFF8892A0)),
        ControllerPalette("Graphite", Color(0xFF121316), Color(0xFF1B1E23), Color(0xFF252A32), Color(0xFF343A46), Color(0xFF10B981), Color(0xFF34D399), Color(0xFF04120C), Color(0xFFF3F4F6), Color(0xFFB8BEC9), Color(0xFF8A919E)),
        ControllerPalette("Emerald",  Color(0xFF07120E), Color(0xFF0E2019), Color(0xFF152E24), Color(0xFF214537), Color(0xFF10B981), Color(0xFF6EE7B7), Color(0xFF04120C), Color(0xFFECFDF5), Color(0xFFA7F3D0), Color(0xFF6EE7B7)),
        ControllerPalette("Ocean",    Color(0xFF071019), Color(0xFF101E2E), Color(0xFF172B42), Color(0xFF233F5E), Color(0xFF0EA5E9), Color(0xFF38BDF8), Color(0xFF031522), Color(0xFFF0F9FF), Color(0xFFBAE6FD), Color(0xFF7DD3FC)),
        ControllerPalette("Violet",   Color(0xFF0E0A16), Color(0xFF1A1429), Color(0xFF251D3A), Color(0xFF362A54), Color(0xFF8B5CF6), Color(0xFFA78BFA), Color.White,       Color(0xFFF5F3FF), Color(0xFFDDD6FE), Color(0xFFA78BFA)),
        ControllerPalette("Crimson",  Color(0xFF14090B), Color(0xFF231116), Color(0xFF31181F), Color(0xFF49242E), Color(0xFFEF4444), Color(0xFFF87171), Color.White,       Color(0xFFFEF2F2), Color(0xFFFECACA), Color(0xFFFCA5A5)),
        ControllerPalette("Light",    Color(0xFFF3F4F6), Color(0xFFFFFFFF), Color(0xFFE5E7EB), Color(0xFFD1D5DB), Color(0xFF059669), Color(0xFF10B981), Color.White,       Color(0xFF111827), Color(0xFF374151), Color(0xFF6B7280), isLight = true)
    )

    fun colorToHex(color: Color): String =
        String.format("#%06X", 0xFFFFFF and color.toArgb())

    fun parseColorSafe(hex: String?, fallback: Color): Color {
        if (hex.isNullOrBlank()) return fallback
        return try {
            val cleaned = if (hex.trim().startsWith("#")) hex.trim() else "#${hex.trim()}"
            Color(android.graphics.Color.parseColor(cleaned))
        } catch (_: Exception) {
            fallback
        }
    }

    fun contrastOn(background: Color): Color =
        if (background.luminance() > 0.36f) Color(0xFF04120C) else Color.White

    fun resolve(themeName: String, customAccentHex: String?): ControllerPalette {
        val base = presets.firstOrNull { it.name.equals(themeName, ignoreCase = true) } ?: presets[0]
        val hasValidCustom = !customAccentHex.isNullOrBlank() &&
            parseColorSafe(customAccentHex, Color.Unspecified) != Color.Unspecified
        val accent = if (hasValidCustom) parseColorSafe(customAccentHex, base.accent) else base.accent
        val accentBright = if (hasValidCustom) accent else base.accentBright
        return base.copy(
            accent = accent,
            accentBright = accentBright,
            onAccent = contrastOn(accent)
        )
    }
}

val LocalControllerPalette = staticCompositionLocalOf { ThemeRegistry.presets[0] }

object StatusColors {
    val Red = Color(0xFFEF4444)
    val Amber = Color(0xFFF59E0B)
}

@Composable
fun ControllerTheme(
    themeName: String = "Midnight",
    customAccentHex: String? = null,
    content: @Composable () -> Unit
) {
    val palette = ThemeRegistry.resolve(themeName, customAccentHex)
    val scheme = if (palette.isLight) {
        lightColorScheme(
            primary = palette.accent,
            onPrimary = palette.onAccent,
            secondary = palette.accentBright,
            background = palette.bgPrimary,
            surface = palette.bgCard,
            surfaceVariant = palette.bgElevated,
            onBackground = palette.textPrimary,
            onSurface = palette.textPrimary,
            onSurfaceVariant = palette.textSecondary,
            outline = palette.borderSubtle
        )
    } else {
        darkColorScheme(
            primary = palette.accent,
            onPrimary = palette.onAccent,
            secondary = palette.accentBright,
            background = palette.bgPrimary,
            surface = palette.bgCard,
            surfaceVariant = palette.bgElevated,
            onBackground = palette.textPrimary,
            onSurface = palette.textPrimary,
            onSurfaceVariant = palette.textSecondary,
            outline = palette.borderSubtle
        )
    }

    CompositionLocalProvider(LocalControllerPalette provides palette) {
        MaterialTheme(
            colorScheme = scheme,
            content = content
        )
    }
}
