package io.github.mily260.recura.ui.ledger

import android.content.ClipData
import android.content.ClipDescription
import android.content.ClipboardManager
import android.content.Context
import android.os.Build
import android.os.PersistableBundle
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import coil3.compose.SubcomposeAsyncImage
import io.github.mily260.recura.R
import io.github.mily260.recura.ui.theme.RecuraTheme
import java.math.BigDecimal
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.time.format.FormatStyle
import java.util.Locale

@Composable
fun OfflineCacheBanner(
    syncedAtEpochMs: Long?,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val text = if (syncedAtEpochMs != null) {
        val formattedTime = DateTimeFormatter.ofLocalizedDateTime(FormatStyle.SHORT)
            .withZone(ZoneId.systemDefault())
            .format(Instant.ofEpochMilli(syncedAtEpochMs))
        stringResource(R.string.offline_banner_with_time, formattedTime)
    } else {
        stringResource(R.string.offline_banner_no_cache)
    }

    Box(
        modifier = modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.warning.copy(alpha = 0.6f)), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(horizontal = 12.dp, vertical = 10.dp),
    ) {
        Text(
            text = text,
            style = MaterialTheme.typography.labelMedium,
            color = colors.warning,
        )
    }
}

@Composable
fun ServiceAvatar(
    name: String,
    icon: String?,
    serverUrl: String,
    modifier: Modifier = Modifier,
    size: Dp = 40.dp,
) {
    val colors = RecuraTheme.colors
    val shape = RoundedCornerShape(10.dp)
    val iconUrl = resolveIconUrl(icon, serverUrl)

    Box(
        modifier = modifier
            .size(size)
            .border(1.dp, colors.border, shape)
            .background(colors.surfaceLow, shape)
            .clip(shape),
        contentAlignment = Alignment.Center,
    ) {
        if (iconUrl != null) {
            SubcomposeAsyncImage(
                model = iconUrl,
                contentDescription = name,
                contentScale = ContentScale.Fit,
                modifier = Modifier
                    .size(size - 14.dp),
                error = { AvatarInitial(name) },
                loading = { AvatarInitial(name) },
            )
        } else {
            AvatarInitial(name)
        }
    }
}

@Composable
private fun AvatarInitial(name: String) {
    val letter = name.trim().firstOrNull()?.uppercaseChar()?.toString() ?: "?"
    Text(
        text = letter,
        style = MaterialTheme.typography.titleMedium,
        fontWeight = FontWeight.SemiBold,
        color = RecuraTheme.colors.textSecondary,
    )
}

@Composable
fun PriceChangeBadge(
    percentChange: BigDecimal,
    modifier: Modifier = Modifier,
    privacyMode: Boolean = false,
) {
    val colors = RecuraTheme.colors
    val isIncrease = percentChange > BigDecimal.ZERO
    val tint = if (isIncrease) colors.danger else colors.accent
    val label = if (privacyMode) {
        "••%"
    } else {
        val sign = if (isIncrease) "+" else ""
        "$sign${percentChange.stripTrailingZeros().toPlainString()}%"
    }

    Text(
        text = label,
        style = MaterialTheme.typography.labelSmall,
        color = tint,
        modifier = modifier
            .border(1.dp, tint.copy(alpha = 0.5f), RoundedCornerShape(6.dp))
            .padding(horizontal = 6.dp, vertical = 2.dp),
    )
}

fun copySensitiveText(context: Context, label: String, text: String) {
    val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
    val clip = ClipData.newPlainText(label, text)
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
        clip.description.extras = PersistableBundle().apply {
            putBoolean(ClipDescription.EXTRA_IS_SENSITIVE, true)
        }
    }
    cm.setPrimaryClip(clip)
}

@Composable
fun formatCycleLabel(intervalUnit: String, intervalCount: Int): String {
    return when (intervalUnit.lowercase(Locale.ROOT)) {
        "day" -> if (intervalCount == 1) {
            stringResource(R.string.cycle_daily)
        } else {
            pluralStringResource(R.plurals.cycle_every_n_days, intervalCount, intervalCount)
        }
        "week" -> if (intervalCount == 1) {
            stringResource(R.string.cycle_weekly)
        } else {
            pluralStringResource(R.plurals.cycle_every_n_weeks, intervalCount, intervalCount)
        }
        "month" -> if (intervalCount == 1) {
            stringResource(R.string.cycle_monthly)
        } else {
            pluralStringResource(R.plurals.cycle_every_n_months, intervalCount, intervalCount)
        }
        "year" -> if (intervalCount == 1) {
            stringResource(R.string.cycle_yearly)
        } else {
            pluralStringResource(R.plurals.cycle_every_n_years, intervalCount, intervalCount)
        }
        else -> "$intervalCount $intervalUnit"
    }
}

@Composable
fun formatStatusLabel(status: String): String {
    return when (status.lowercase(Locale.ROOT)) {
        "active" -> stringResource(R.string.status_active)
        "trial" -> stringResource(R.string.status_trial)
        "paused" -> stringResource(R.string.status_paused)
        "cancelled" -> stringResource(R.string.status_cancelled)
        else -> status
    }
}

fun formatShortDate(date: LocalDate, locale: Locale = Locale.getDefault()): String {
    val formatter = DateTimeFormatter.ofPattern("d MMM", locale)
    return date.format(formatter)
}

fun formatMediumDate(date: LocalDate, locale: Locale = Locale.getDefault()): String {
    val formatter = DateTimeFormatter.ofLocalizedDate(FormatStyle.MEDIUM).withLocale(locale)
    return date.format(formatter)
}

fun parseHexColor(hex: String?, fallback: Color): Color {
    if (hex.isNullOrBlank()) return fallback
    val clean = hex.trim().removePrefix("#")
    if (clean.length != 6) return fallback
    val rgb = clean.toLongOrNull(16) ?: return fallback
    return Color(0xFF000000L or rgb)
}

private fun resolveIconUrl(icon: String?, serverUrl: String): String? {
    val clean = icon?.trim().orEmpty()
    if (clean.isEmpty()) return null
    if (clean.startsWith("https://", ignoreCase = true) || clean.startsWith("http://", ignoreCase = true)) {
        return clean
    }
    if (clean.startsWith("/")) {
        return "${serverUrl.trimEnd('/')}$clean"
    }
    return "${serverUrl.trimEnd('/')}/catalog/icons/$clean"
}
