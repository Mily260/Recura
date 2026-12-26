package io.github.mily260.recura.ui.theme

import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Immutable
import androidx.compose.ui.graphics.Color

/**
 * Exact Warm Ledger palette from docs/BRAND.md.
 * Financial rule: all expense amounts use [text] or [textSecondary], never [accent].
 */
@Immutable
data class RecuraColors(
    val background: Color,
    val surfaceLow: Color,
    val surface: Color,
    val raised: Color,
    val active: Color,
    val border: Color,
    val borderStrong: Color,
    val text: Color,
    val textSecondary: Color,
    val textMuted: Color,
    val accent: Color,
    val accentSoft: Color,
    val warning: Color,
    val danger: Color,
    val isDark: Boolean,
)

val LightRecuraColors = RecuraColors(
    background = Color(0xFFFAF8F4),
    surfaceLow = Color(0xFFF5F2EC),
    surface = Color(0xFFFFFFFF),
    raised = Color(0xFFEFECE4),
    active = Color(0xFFE7E2D8),
    border = Color(0xFFDDD7CB),
    borderStrong = Color(0xFFC8C0B1),
    text = Color(0xFF1E1D1B),
    textSecondary = Color(0xFF59554E),
    textMuted = Color(0xFF6D675F),
    accent = Color(0xFF047857),
    accentSoft = Color(0xFFE6F2ED),
    warning = Color(0xFF9A5B00),
    danger = Color(0xFFB42318),
    isDark = false,
)

val DarkRecuraColors = RecuraColors(
    background = Color(0xFF161513),
    surfaceLow = Color(0xFF1C1A18),
    surface = Color(0xFF1E1C1A),
    raised = Color(0xFF24211E),
    active = Color(0xFF2E2A26),
    border = Color(0xFF2F2B27),
    borderStrong = Color(0xFF443E38),
    text = Color(0xFFEFE9DE),
    textSecondary = Color(0xFFB5ADA0),
    textMuted = Color(0xFF948C80),
    accent = Color(0xFF4CC38A),
    accentSoft = Color(0xFF163829),
    warning = Color(0xFFE5A93C),
    danger = Color(0xFFF07167),
    isDark = true,
)

internal val LightMaterialColorScheme = lightColorScheme(
    primary = LightRecuraColors.accent,
    onPrimary = Color.White,
    primaryContainer = LightRecuraColors.accentSoft,
    onPrimaryContainer = LightRecuraColors.accent,
    background = LightRecuraColors.background,
    onBackground = LightRecuraColors.text,
    surface = LightRecuraColors.surface,
    onSurface = LightRecuraColors.text,
    surfaceVariant = LightRecuraColors.surfaceLow,
    onSurfaceVariant = LightRecuraColors.textSecondary,
    surfaceContainerLowest = LightRecuraColors.surface,
    surfaceContainerLow = LightRecuraColors.background,
    surfaceContainer = LightRecuraColors.surfaceLow,
    surfaceContainerHigh = LightRecuraColors.raised,
    surfaceContainerHighest = LightRecuraColors.active,
    outline = LightRecuraColors.borderStrong,
    outlineVariant = LightRecuraColors.border,
    error = LightRecuraColors.danger,
    onError = Color.White,
)

internal val DarkMaterialColorScheme = darkColorScheme(
    primary = DarkRecuraColors.accent,
    onPrimary = Color(0xFF0B2418),
    primaryContainer = DarkRecuraColors.accentSoft,
    onPrimaryContainer = DarkRecuraColors.accent,
    background = DarkRecuraColors.background,
    onBackground = DarkRecuraColors.text,
    surface = DarkRecuraColors.surface,
    onSurface = DarkRecuraColors.text,
    surfaceVariant = DarkRecuraColors.surfaceLow,
    onSurfaceVariant = DarkRecuraColors.textSecondary,
    surfaceContainerLowest = DarkRecuraColors.background,
    surfaceContainerLow = DarkRecuraColors.surfaceLow,
    surfaceContainer = DarkRecuraColors.surface,
    surfaceContainerHigh = DarkRecuraColors.raised,
    surfaceContainerHighest = DarkRecuraColors.active,
    outline = DarkRecuraColors.borderStrong,
    outlineVariant = DarkRecuraColors.border,
    error = DarkRecuraColors.danger,
    onError = Color(0xFF2A0907),
)
