package io.github.mily260.recura.widget

import android.content.Context
import androidx.compose.runtime.Composable
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.action.ActionParameters
import androidx.glance.action.actionParametersOf
import androidx.glance.action.actionStartActivity
import androidx.glance.action.clickable
import androidx.glance.appwidget.GlanceAppWidget
import androidx.glance.appwidget.GlanceAppWidgetReceiver
import androidx.glance.appwidget.cornerRadius
import androidx.glance.appwidget.provideContent
import androidx.glance.appwidget.updateAll
import androidx.glance.background
import androidx.glance.color.ColorProvider as DayNightColorProvider
import androidx.glance.layout.Alignment
import androidx.glance.layout.Box
import androidx.glance.layout.Column
import androidx.glance.layout.Row
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.fillMaxWidth
import androidx.glance.layout.height
import androidx.glance.layout.padding
import androidx.glance.layout.width
import androidx.glance.text.FontWeight
import androidx.glance.text.Text
import androidx.glance.text.TextStyle
import androidx.glance.unit.ColorProvider
import io.github.mily260.recura.MainActivity
import io.github.mily260.recura.R
import io.github.mily260.recura.RecuraApplication
import io.github.mily260.recura.data.remote.DashboardDto
import io.github.mily260.recura.data.remote.RecuraJson
import io.github.mily260.recura.data.remote.UpcomingPaymentItemDto
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.notifications.EXTRA_SUBSCRIPTION_ID
import io.github.mily260.recura.ui.ledger.formatShortDate
import io.github.mily260.recura.ui.theme.DarkRecuraColors
import io.github.mily260.recura.ui.theme.LightRecuraColors
import kotlinx.coroutines.CancellationException

private val SubscriptionIdParamKey = ActionParameters.Key<String>(EXTRA_SUBSCRIPTION_ID)

private data class WidgetSnapshot(
    val dashboard: DashboardDto?,
    val privacyMode: Boolean,
)

class RecuraWidget : GlanceAppWidget() {

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val snapshot = loadSnapshot(context)
        provideContent {
            RecuraWidgetContent(context = context, snapshot = snapshot)
        }
    }

    private suspend fun loadSnapshot(context: Context): WidgetSnapshot {
        val app = context.applicationContext as? RecuraApplication
            ?: return WidgetSnapshot(null, privacyMode = false)
        val settings = try {
            app.container.preferences.hydrate()
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: Exception) {
            null
        }
        val maskAmounts = (settings?.privacyMode ?: false) || (settings?.biometricLockEnabled ?: false)
        val signedIn = settings?.serverConfig != null && app.container.preferences.getTokens() != null
        if (!signedIn) {
            return WidgetSnapshot(null, maskAmounts)
        }
        val cached = try {
            app.container.database.cacheDao().getDashboardOnce()
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: Exception) {
            null
        }
        val dashboard = cached?.let {
            runCatching { RecuraJson.decodeFromString<DashboardDto>(it.payloadJson) }.getOrNull()
        }
        return WidgetSnapshot(dashboard, maskAmounts)
    }

    companion object {
        suspend fun updateAllWidgets(context: Context) {
            try {
                RecuraWidget().updateAll(context.applicationContext)
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: Exception) {
                // Widget refresh is best-effort when no widget is pinned.
            }
        }
    }
}

class RecuraWidgetReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = RecuraWidget()
}

@Composable
private fun RecuraWidgetContent(
    context: Context,
    snapshot: WidgetSnapshot,
) {
    val bgColor = DayNightColorProvider(day = LightRecuraColors.background, night = DarkRecuraColors.background)
    val textColor = DayNightColorProvider(day = LightRecuraColors.text, night = DarkRecuraColors.text)
    val secondaryColor = DayNightColorProvider(day = LightRecuraColors.textSecondary, night = DarkRecuraColors.textSecondary)
    val mutedColor = DayNightColorProvider(day = LightRecuraColors.textMuted, night = DarkRecuraColors.textMuted)
    val accentColor = DayNightColorProvider(day = LightRecuraColors.accent, night = DarkRecuraColors.accent)
    val warningColor = DayNightColorProvider(day = LightRecuraColors.warning, night = DarkRecuraColors.warning)
    val borderColor = DayNightColorProvider(day = LightRecuraColors.border, night = DarkRecuraColors.border)

    Column(
        modifier = GlanceModifier
            .fillMaxSize()
            .cornerRadius(16.dp)
            .background(bgColor)
            .clickable(actionStartActivity<MainActivity>())
            .padding(14.dp),
    ) {
        val dashboard = snapshot.dashboard
        if (dashboard == null) {
            Text(
                text = context.getString(R.string.app_name),
                style = TextStyle(color = accentColor, fontSize = 14.sp, fontWeight = FontWeight.Bold),
            )
            Spacer(modifier = GlanceModifier.height(8.dp))
            Text(
                text = context.getString(R.string.widget_empty_state),
                style = TextStyle(color = secondaryColor, fontSize = 13.sp),
            )
            return@Column
        }

        // Header: Brand + normalized monthly spend (always neutral ink/ivory)
        Row(
            modifier = GlanceModifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text(
                text = context.getString(R.string.app_name),
                style = TextStyle(color = accentColor, fontSize = 13.sp, fontWeight = FontWeight.Bold),
                modifier = GlanceModifier.defaultWeight(),
            )
            Text(
                text = "${
                    MoneyFormat.format(
                        dashboard.normalizedMonthlyTotal,
                        dashboard.baseCurrency,
                        privacyMode = snapshot.privacyMode,
                    )
                } ${context.getString(R.string.dashboard_per_month)}",
                style = TextStyle(color = textColor, fontSize = 15.sp, fontWeight = FontWeight.Bold),
                maxLines = 1,
            )
        }

        Spacer(modifier = GlanceModifier.height(8.dp))
        Box(
            modifier = GlanceModifier
                .fillMaxWidth()
                .height(1.dp)
                .background(borderColor),
        ) {}
        Spacer(modifier = GlanceModifier.height(8.dp))

        val upcoming = dashboard.upcoming30Days.take(3)
        if (upcoming.isEmpty()) {
            Text(
                text = context.getString(R.string.widget_no_upcoming),
                style = TextStyle(color = mutedColor, fontSize = 12.sp),
            )
        } else {
            upcoming.forEachIndexed { index, item ->
                WidgetUpcomingRow(
                    context = context,
                    item = item,
                    privacyMode = snapshot.privacyMode,
                    textColor = textColor,
                    mutedColor = mutedColor,
                    warningColor = warningColor,
                )
                if (index < upcoming.lastIndex) {
                    Spacer(modifier = GlanceModifier.height(6.dp))
                }
            }
        }
    }
}

@Composable
private fun WidgetUpcomingRow(
    context: Context,
    item: UpcomingPaymentItemDto,
    privacyMode: Boolean,
    textColor: ColorProvider,
    mutedColor: ColorProvider,
    warningColor: ColorProvider,
) {
    val dueLabel = when {
        item.isTrialEnding -> context.getString(R.string.dashboard_trial_ending)
        item.daysUntilDue <= 0 -> context.getString(R.string.dashboard_due_today)
        else -> formatShortDate(item.dueDate)
    }
    val dueColor = if (item.daysUntilDue <= 0 || item.isTrialEnding) warningColor else mutedColor

    Row(
        modifier = GlanceModifier
            .fillMaxWidth()
            .clickable(
                actionStartActivity<MainActivity>(
                    actionParametersOf(SubscriptionIdParamKey to item.subscriptionId),
                ),
            ),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(modifier = GlanceModifier.defaultWeight()) {
            Text(
                text = item.name,
                style = TextStyle(color = textColor, fontSize = 13.sp, fontWeight = FontWeight.Medium),
                maxLines = 1,
            )
            Text(
                text = dueLabel,
                style = TextStyle(color = dueColor, fontSize = 11.sp),
                maxLines = 1,
            )
        }
        Spacer(modifier = GlanceModifier.width(8.dp))
        Text(
            text = MoneyFormat.format(
                item.amountOriginal,
                item.currencyOriginal,
                privacyMode = privacyMode,
            ),
            style = TextStyle(color = textColor, fontSize = 13.sp, fontWeight = FontWeight.Medium),
            maxLines = 1,
        )
    }
}
