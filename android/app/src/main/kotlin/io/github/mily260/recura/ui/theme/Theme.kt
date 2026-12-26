package io.github.mily260.recura.ui.theme

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.runtime.staticCompositionLocalOf

enum class ThemeMode {
    System,
    Light,
    Dark,
}

val LocalRecuraColors = staticCompositionLocalOf { LightRecuraColors }

object RecuraTheme {
    val colors: RecuraColors
        @Composable
        @ReadOnlyComposable
        get() = LocalRecuraColors.current
}

@Composable
fun RecuraTheme(
    themeMode: ThemeMode = ThemeMode.System,
    content: @Composable () -> Unit,
) {
    val useDark = when (themeMode) {
        ThemeMode.System -> isSystemInDarkTheme()
        ThemeMode.Light -> false
        ThemeMode.Dark -> true
    }

    val recuraColors = if (useDark) DarkRecuraColors else LightRecuraColors
    val materialScheme = if (useDark) DarkMaterialColorScheme else LightMaterialColorScheme

    CompositionLocalProvider(LocalRecuraColors provides recuraColors) {
        MaterialTheme(
            colorScheme = materialScheme,
            typography = RecuraTypography,
            content = content,
        )
    }
}
