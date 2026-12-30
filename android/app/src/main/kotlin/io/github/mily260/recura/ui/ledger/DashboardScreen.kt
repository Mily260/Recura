package io.github.mily260.recura.ui.ledger

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.CategoryBreakdownItemDto
import io.github.mily260.recura.data.remote.DashboardDto
import io.github.mily260.recura.data.remote.PriceChangeSummaryDto
import io.github.mily260.recura.data.remote.UpcomingPaymentItemDto
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.ui.theme.RecuraTheme
import java.math.BigDecimal
import java.math.RoundingMode

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun DashboardScreen(
    state: LedgerUiState,
    baseCurrencyFallback: String,
    serverUrl: String,
    privacyMode: Boolean,
    onRefresh: () -> Unit,
    onOpenSubscription: (String) -> Unit,
    onOpenUnderReviewSubscriptions: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    var horizonIndex by rememberSaveable { mutableIntStateOf(0) } // 0 = 7d, 1 = 30d
    val bundle = state.dashboardBundle
    val dashboard = bundle?.dashboard
    val currency = dashboard?.baseCurrency ?: baseCurrencyFallback
    val upcoming = if (horizonIndex == 0) {
        dashboard?.upcoming7Days.orEmpty()
    } else {
        dashboard?.upcoming30Days.orEmpty()
    }
    val priceChanges = bundle?.priceChanges.orEmpty()

    PullToRefreshBox(
        isRefreshing = state.isRefreshing,
        onRefresh = onRefresh,
        modifier = modifier.fillMaxSize(),
    ) {
        LazyColumn(
            modifier = Modifier.fillMaxSize(),
            contentPadding = PaddingValues(horizontal = 20.dp, vertical = 18.dp),
            verticalArrangement = Arrangement.spacedBy(18.dp),
        ) {
            if (state.isOffline) {
                item(key = "offline_banner") {
                    OfflineCacheBanner(syncedAtEpochMs = bundle?.syncedAtEpochMs)
                }
            }

            if (state.syncError != null) {
                item(key = "sync_error") {
                    Text(
                        text = stringResource(R.string.sync_error_format, state.syncError),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.danger,
                    )
                }
            }

            item(key = "hero_spend") {
                HeroSpendSection(
                    dashboard = dashboard,
                    currency = currency,
                    privacyMode = privacyMode,
                )
            }

            val flaggedCount = dashboard?.underReviewCount ?: 0
            if (flaggedCount > 0) {
                item(key = "under_review_card") {
                    UnderReviewDashboardCard(
                        count = flaggedCount,
                        monthlyPotential = dashboard?.underReviewMonthlyTotal ?: BigDecimal.ZERO,
                        currency = currency,
                        privacyMode = privacyMode,
                        onClick = onOpenUnderReviewSubscriptions,
                    )
                }
            }

            item(key = "divider_categories") {
                HorizontalDivider(thickness = 1.dp, color = colors.border)
            }

            item(key = "categories") {
                CategoryBreakdownSection(
                    items = dashboard?.categoryBreakdown.orEmpty(),
                    currency = currency,
                    privacyMode = privacyMode,
                )
            }

            item(key = "divider_upcoming") {
                HorizontalDivider(thickness = 1.dp, color = colors.border)
            }

            item(key = "upcoming_header") {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween,
                ) {
                    Text(
                        text = stringResource(R.string.dashboard_upcoming_title),
                        style = MaterialTheme.typography.titleMedium,
                        color = colors.text,
                    )
                    val horizonLabels = listOf(
                        R.string.dashboard_horizon_7d,
                        R.string.dashboard_horizon_30d,
                    )
                    SingleChoiceSegmentedButtonRow {
                        horizonLabels.forEachIndexed { index, labelRes ->
                            SegmentedButton(
                                selected = horizonIndex == index,
                                onClick = { horizonIndex = index },
                                shape = SegmentedButtonDefaults.itemShape(index, horizonLabels.size),
                                border = BorderStroke(1.dp, colors.borderStrong),
                                colors = SegmentedButtonDefaults.colors(
                                    activeContainerColor = colors.accentSoft,
                                    activeContentColor = colors.accent,
                                    inactiveContainerColor = colors.surface,
                                    inactiveContentColor = colors.textSecondary,
                                ),
                            ) {
                                Text(
                                    text = stringResource(labelRes),
                                    style = MaterialTheme.typography.labelSmall,
                                )
                            }
                        }
                    }
                }
            }

            if (upcoming.isEmpty()) {
                item(key = "upcoming_empty") {
                    Text(
                        text = stringResource(R.string.dashboard_upcoming_empty),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.textMuted,
                    )
                }
            } else {
                items(
                    items = upcoming,
                    key = { "${it.subscriptionId}_${it.dueDate}" },
                ) { item ->
                    UpcomingPaymentRow(
                        item = item,
                        serverUrl = serverUrl,
                        privacyMode = privacyMode,
                        onClick = { onOpenSubscription(item.subscriptionId) },
                    )
                }
            }

            if (priceChanges.isNotEmpty()) {
                item(key = "divider_price_changes") {
                    HorizontalDivider(thickness = 1.dp, color = colors.border)
                }
                item(key = "price_changes_header") {
                    Text(
                        text = stringResource(R.string.dashboard_price_changes_title),
                        style = MaterialTheme.typography.titleMedium,
                        color = colors.text,
                    )
                }
                items(
                    items = priceChanges.take(5),
                    key = { "change_${it.subscriptionId}" },
                ) { change ->
                    PriceChangeAlertRow(
                        change = change,
                        privacyMode = privacyMode,
                        onClick = { onOpenSubscription(change.subscriptionId) },
                    )
                }
            }

            item(key = "bottom_fab_spacer") {
                Spacer(modifier = Modifier.height(64.dp))
            }
        }
    }
}

@Composable
private fun HeroSpendSection(
    dashboard: DashboardDto?,
    currency: String,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    val monthly = dashboard?.normalizedMonthlyTotal ?: BigDecimal.ZERO
    val yearly = dashboard?.normalizedYearlyTotal ?: BigDecimal.ZERO
    val spent = dashboard?.currentMonthSpent ?: BigDecimal.ZERO
    val remaining = dashboard?.currentMonthRemaining ?: BigDecimal.ZERO
    val monthTotal = spent + remaining
    val progress = if (monthTotal > BigDecimal.ZERO) {
        spent.divide(monthTotal, 4, RoundingMode.HALF_UP)
            .toPlainString()
            .toFloat()
            .coerceIn(0f, 1f)
    } else {
        0f
    }

    Column(modifier = Modifier.fillMaxWidth()) {
        Text(
            text = stringResource(R.string.dashboard_monthly_label),
            style = MaterialTheme.typography.bodyMedium,
            color = colors.textSecondary,
        )
        Spacer(modifier = Modifier.height(4.dp))
        Row(verticalAlignment = Alignment.Bottom) {
            Text(
                text = MoneyFormat.format(monthly, currency, privacyMode = privacyMode),
                style = MaterialTheme.typography.displaySmall,
                color = colors.text,
            )
            Spacer(modifier = Modifier.width(6.dp))
            Text(
                text = stringResource(R.string.dashboard_per_month),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.textSecondary,
                modifier = Modifier.padding(bottom = 6.dp),
            )
        }
        Spacer(modifier = Modifier.height(4.dp))
        Text(
            text = stringResource(
                R.string.dashboard_per_year_format,
                MoneyFormat.format(yearly, currency, privacyMode = privacyMode),
            ),
            style = MaterialTheme.typography.bodyMedium,
            color = colors.textMuted,
        )

        Spacer(modifier = Modifier.height(14.dp))

        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(6.dp)
                .clip(RoundedCornerShape(3.dp))
                .background(colors.raised),
        ) {
            Box(
                modifier = Modifier
                    .fillMaxWidth(progress)
                    .fillMaxHeight()
                    .background(colors.accent),
            )
        }

        Spacer(modifier = Modifier.height(8.dp))
        Text(
            text = stringResource(
                R.string.dashboard_month_progress_format,
                MoneyFormat.format(spent, currency, privacyMode = privacyMode),
                MoneyFormat.format(remaining, currency, privacyMode = privacyMode),
            ),
            style = MaterialTheme.typography.labelMedium,
            color = colors.textSecondary,
        )

        val missing = dashboard?.missingCurrencies.orEmpty()
        if (missing.isNotEmpty()) {
            Spacer(modifier = Modifier.height(10.dp))
            Text(
                text = stringResource(R.string.dashboard_missing_rates_format, missing.joinToString(", ")),
                style = MaterialTheme.typography.labelMedium,
                color = colors.warning,
            )
        }
    }
}

@Composable
private fun CategoryBreakdownSection(
    items: List<CategoryBreakdownItemDto>,
    currency: String,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    Column(
        modifier = Modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text(
                text = stringResource(R.string.dashboard_categories_title),
                style = MaterialTheme.typography.titleMedium,
                color = colors.text,
            )
            if (items.isNotEmpty()) {
                Text(
                    text = pluralStringResource(R.plurals.dashboard_categories_count, items.size, items.size),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.textMuted,
                )
            }
        }

        if (items.isEmpty()) {
            Text(
                text = stringResource(R.string.dashboard_categories_empty),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.textMuted,
            )
            return
        }

        // Thin segmented horizontal bar
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .height(8.dp)
                .clip(RoundedCornerShape(4.dp))
                .background(colors.raised),
            horizontalArrangement = Arrangement.spacedBy(2.dp),
        ) {
            items.forEach { cat ->
                val weight = cat.percentage.toPlainString().toFloatOrNull()?.coerceAtLeast(1f) ?: 1f
                Box(
                    modifier = Modifier
                        .weight(weight)
                        .fillMaxHeight()
                        .background(parseHexColor(cat.colorHex, colors.accent)),
                )
            }
        }

        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            items.forEach { cat ->
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Box(
                        modifier = Modifier
                            .size(8.dp)
                            .background(parseHexColor(cat.colorHex, colors.accent), CircleShape),
                    )
                    Spacer(modifier = Modifier.width(8.dp))
                    Text(
                        text = cat.categoryName,
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.textSecondary,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f),
                    )
                    Text(
                        text = MoneyFormat.format(cat.monthlyAmount, currency, privacyMode = privacyMode),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.text,
                    )
                }
            }
        }
    }
}

@Composable
private fun UpcomingPaymentRow(
    item: UpcomingPaymentItemDto,
    serverUrl: String,
    privacyMode: Boolean,
    onClick: () -> Unit,
) {
    val colors = RecuraTheme.colors
    val dueText = when {
        item.isTrialEnding -> stringResource(R.string.dashboard_trial_ending)
        item.daysUntilDue <= 0 -> stringResource(R.string.dashboard_due_today)
        else -> stringResource(R.string.dashboard_due_in_days_format, item.daysUntilDue)
    }
    val dueColor = if (item.daysUntilDue <= 0 || item.isTrialEnding) {
        colors.warning
    } else {
        colors.textMuted
    }

    Column {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .clickable(onClick = onClick)
                .padding(vertical = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            ServiceAvatar(
                name = item.name,
                icon = item.icon,
                serverUrl = serverUrl,
            )
            Spacer(modifier = Modifier.width(12.dp))
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = item.name,
                    style = MaterialTheme.typography.bodyLarge,
                    color = colors.text,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
                Text(
                    text = "$dueText • ${formatShortDate(item.dueDate)}",
                    style = MaterialTheme.typography.labelMedium,
                    color = dueColor,
                )
            }
            Spacer(modifier = Modifier.width(8.dp))
            Text(
                text = MoneyFormat.format(item.amountOriginal, item.currencyOriginal, privacyMode = privacyMode),
                style = MaterialTheme.typography.bodyLarge,
                color = colors.text,
            )
        }
        HorizontalDivider(thickness = 1.dp, color = colors.border)
    }
}

@Composable
private fun PriceChangeAlertRow(
    change: PriceChangeSummaryDto,
    privacyMode: Boolean,
    onClick: () -> Unit,
) {
    val colors = RecuraTheme.colors
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 14.dp, vertical = 12.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(modifier = Modifier.weight(1f)) {
            Text(
                text = change.subscriptionName,
                style = MaterialTheme.typography.bodyMedium,
                color = colors.text,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            Text(
                text = stringResource(
                    R.string.dashboard_price_change_from_to_format,
                    MoneyFormat.format(change.previousAmount, change.currency, privacyMode = privacyMode),
                    MoneyFormat.format(change.currentAmount, change.currency, privacyMode = privacyMode),
                ),
                style = MaterialTheme.typography.labelMedium,
                color = colors.textMuted,
            )
        }
        Spacer(modifier = Modifier.width(8.dp))
        PriceChangeBadge(percentChange = change.percentChange)
    }
}

@Composable
private fun UnderReviewDashboardCard(
    count: Int,
    monthlyPotential: BigDecimal,
    currency: String,
    privacyMode: Boolean,
    onClick: () -> Unit,
) {
    val colors = RecuraTheme.colors
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.warning.copy(alpha = 0.55f)), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 14.dp, vertical = 12.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(
            modifier = Modifier.weight(1f),
            verticalArrangement = Arrangement.spacedBy(2.dp),
        ) {
            Text(
                text = pluralStringResource(R.plurals.dashboard_under_review_title, count, count),
                style = MaterialTheme.typography.titleMedium,
                color = colors.text,
            )
            Text(
                text = stringResource(
                    R.string.dashboard_under_review_body_format,
                    MoneyFormat.format(monthlyPotential, currency, privacyMode = privacyMode),
                ),
                style = MaterialTheme.typography.labelMedium,
                color = colors.warning,
            )
        }
        Spacer(modifier = Modifier.width(8.dp))
        Icon(
            painter = painterResource(R.drawable.ic_chevron_right),
            contentDescription = null,
            tint = colors.warning,
            modifier = Modifier.size(20.dp),
        )
    }
}
