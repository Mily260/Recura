package io.github.mily260.recura.ui.analytics

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.MonthlyWrappedResponseDto
import io.github.mily260.recura.data.remote.WrappedCancelledServiceItemDto
import io.github.mily260.recura.data.remote.WrappedCategoryItemDto
import io.github.mily260.recura.data.remote.WrappedMonthLoadItemDto
import io.github.mily260.recura.data.remote.WrappedPriceIncreaseItemDto
import io.github.mily260.recura.data.remote.YearlyWrappedResponseDto
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.ui.ledger.PriceChangeBadge
import io.github.mily260.recura.ui.ledger.formatShortDate
import io.github.mily260.recura.ui.ledger.parseHexColor
import io.github.mily260.recura.ui.theme.RecuraTheme
import java.math.BigDecimal
import java.math.RoundingMode
import java.time.YearMonth
import java.time.format.DateTimeFormatter
import java.time.format.TextStyle
import java.util.Locale

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AnalyticsScreen(
    state: AnalyticsUiState,
    privacyMode: Boolean,
    onModeChange: (AnalyticsPeriodMode) -> Unit,
    onPreviousPeriod: () -> Unit,
    onNextPeriod: () -> Unit,
    onRefresh: () -> Unit,
    onSendSummaryNow: () -> Unit,
    onOpenSubscription: (String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors

    LaunchedEffect(state.mode, state.selectedYear, state.selectedMonth) {
        val needsLoad = when (state.mode) {
            AnalyticsPeriodMode.Monthly -> {
                state.monthlyReport == null ||
                    state.monthlyReport.year != state.selectedYear ||
                    state.monthlyReport.month != state.selectedMonth
            }
            AnalyticsPeriodMode.Yearly -> {
                state.yearlyReport == null ||
                    state.yearlyReport.year != state.selectedYear
            }
        }
        if (needsLoad && !state.isLoading) {
            onRefresh()
        }
    }

    val periodTitle = remember(state.mode, state.selectedYear, state.selectedMonth) {
        if (state.mode == AnalyticsPeriodMode.Monthly) {
            val fmt = DateTimeFormatter.ofPattern("LLLL yyyy", Locale.getDefault())
            YearMonth.of(state.selectedYear, state.selectedMonth)
                .format(fmt)
                .replaceFirstChar { it.titlecase(Locale.getDefault()) }
        } else {
            state.selectedYear.toString()
        }
    }

    PullToRefreshBox(
        isRefreshing = state.isLoading,
        onRefresh = onRefresh,
        modifier = modifier.fillMaxSize(),
    ) {
        LazyColumn(
            modifier = Modifier.fillMaxSize(),
            contentPadding = PaddingValues(horizontal = 20.dp, vertical = 16.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            item(key = "analytics_mode_toggle") {
                val modes = listOf(
                    AnalyticsPeriodMode.Monthly to R.string.reports_mode_monthly,
                    AnalyticsPeriodMode.Yearly to R.string.reports_mode_yearly,
                )
                SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
                    modes.forEachIndexed { idx, (mode, labelRes) ->
                        SegmentedButton(
                            selected = state.mode == mode,
                            onClick = { onModeChange(mode) },
                            shape = SegmentedButtonDefaults.itemShape(idx, modes.size),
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
                                style = MaterialTheme.typography.labelMedium,
                                maxLines = 1,
                            )
                        }
                    }
                }
            }

            item(key = "analytics_period_selector") {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween,
                ) {
                    IconButton(onClick = onPreviousPeriod) {
                        Icon(
                            painter = painterResource(R.drawable.ic_back),
                            contentDescription = stringResource(R.string.reports_prev_period),
                            tint = colors.text,
                        )
                    }
                    Text(
                        text = periodTitle,
                        style = MaterialTheme.typography.titleMedium,
                        color = colors.text,
                    )
                    IconButton(onClick = onNextPeriod) {
                        Icon(
                            painter = painterResource(R.drawable.ic_chevron_right),
                            contentDescription = stringResource(R.string.reports_next_period),
                            tint = colors.text,
                        )
                    }
                }
            }

            if (state.isOffline) {
                item(key = "analytics_offline") {
                    Text(
                        text = stringResource(R.string.action_requires_network),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.warning,
                        modifier = Modifier
                            .fillMaxWidth()
                            .border(BorderStroke(1.dp, colors.warning.copy(alpha = 0.5f)), RoundedCornerShape(10.dp))
                            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
                            .padding(12.dp),
                    )
                }
            } else if (state.errorMessage != null) {
                item(key = "analytics_error") {
                    Text(
                        text = stringResource(R.string.sync_error_format, state.errorMessage),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.danger,
                    )
                }
            }

            val monthly = state.monthlyReport
            val yearly = state.yearlyReport

            when {
                state.mode == AnalyticsPeriodMode.Monthly && monthly != null -> {
                    item(key = "monthly_content") {
                        MonthlyWrappedContent(
                            report = monthly,
                            privacyMode = privacyMode,
                            onOpenSubscription = onOpenSubscription,
                        )
                    }
                }
                state.mode == AnalyticsPeriodMode.Yearly && yearly != null -> {
                    item(key = "yearly_content") {
                        YearlyWrappedContent(
                            report = yearly,
                            privacyMode = privacyMode,
                            onOpenSubscription = onOpenSubscription,
                        )
                    }
                }
                state.isLoading -> {
                    item(key = "analytics_loading") {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(vertical = 32.dp),
                            contentAlignment = Alignment.Center,
                        ) {
                            CircularProgressIndicator(color = colors.accent)
                        }
                    }
                }
                else -> {
                    item(key = "analytics_empty") {
                        Text(
                            text = stringResource(R.string.reports_empty_state),
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.textMuted,
                        )
                    }
                }
            }

            item(key = "analytics_send_section") {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Button(
                        onClick = onSendSummaryNow,
                        enabled = !state.isSending,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = colors.accent,
                            contentColor = MaterialTheme.colorScheme.onPrimary,
                        ),
                        shape = RoundedCornerShape(10.dp),
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(48.dp),
                    ) {
                        if (state.isSending) {
                            CircularProgressIndicator(
                                modifier = Modifier.size(18.dp),
                                strokeWidth = 2.dp,
                                color = MaterialTheme.colorScheme.onPrimary,
                            )
                        } else {
                            Text(
                                text = stringResource(R.string.reports_send_now_button),
                                style = MaterialTheme.typography.titleMedium,
                            )
                        }
                    }

                    state.sendFeedback?.let { feedback ->
                        val response = feedback.response
                        when {
                            feedback.isOffline -> Text(
                                text = stringResource(R.string.action_requires_network),
                                style = MaterialTheme.typography.labelMedium,
                                color = colors.warning,
                            )
                            feedback.errorMessage != null -> Text(
                                text = feedback.errorMessage,
                                style = MaterialTheme.typography.labelMedium,
                                color = colors.danger,
                            )
                            response != null && response.failedCount > 0 -> Text(
                                text = stringResource(
                                    R.string.reports_send_partial_format,
                                    response.sentCount,
                                    response.failedCount,
                                ),
                                style = MaterialTheme.typography.labelMedium,
                                color = colors.warning,
                            )
                            response != null -> Text(
                                text = pluralStringResource(
                                    R.plurals.reports_send_success,
                                    response.sentCount,
                                    response.sentCount,
                                ),
                                style = MaterialTheme.typography.labelMedium,
                                color = colors.accent,
                            )
                        }
                    }
                }
            }

            item(key = "analytics_bottom_spacer") {
                Spacer(modifier = Modifier.height(24.dp))
            }
        }
    }
}

@Composable
private fun MonthlyWrappedContent(
    report: MonthlyWrappedResponseDto,
    privacyMode: Boolean,
    onOpenSubscription: (String) -> Unit,
) {
    val colors = RecuraTheme.colors
    Column(verticalArrangement = Arrangement.spacedBy(16.dp)) {
        WrappedHeroCard(
            currency = report.baseCurrency,
            totalSpent = report.totalSpent,
            deltaPercent = report.deltaPercent,
            paymentCount = report.paymentCount,
            activeCount = report.activeSubscriptionCount,
            missingCurrencies = report.missingCurrencies,
            privacyMode = privacyMode,
        )

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            KpiSmallCard(
                label = stringResource(R.string.reports_projected_remaining_label),
                value = MoneyFormat.format(report.projectedRemaining, report.baseCurrency, privacyMode),
                modifier = Modifier.weight(1f),
            )
            KpiSmallCard(
                label = stringResource(R.string.reports_cancelled_in_period_label),
                value = MoneyFormat.format(report.cancelledSavingsThisMonth, report.baseCurrency, privacyMode),
                modifier = Modifier.weight(1f),
            )
        }

        if (report.underReviewCount > 0) {
            UnderReviewSummaryCard(
                count = report.underReviewCount,
                potentialAmount = report.underReviewMonthlyPotential,
                currency = report.baseCurrency,
                privacyMode = privacyMode,
                isYearly = false,
            )
        }

        WrappedCategorySection(
            categories = report.categoryBreakdown,
            currency = report.baseCurrency,
            privacyMode = privacyMode,
        )

        WrappedPriceIncreasesSection(
            increases = report.priceIncreases,
            privacyMode = privacyMode,
            onOpenSubscription = onOpenSubscription,
        )

        WrappedCancelledSection(
            cancelled = report.cancelledServices,
            currency = report.baseCurrency,
            privacyMode = privacyMode,
        )
    }
}

@Composable
private fun YearlyWrappedContent(
    report: YearlyWrappedResponseDto,
    privacyMode: Boolean,
    onOpenSubscription: (String) -> Unit,
) {
    val colors = RecuraTheme.colors
    Column(verticalArrangement = Arrangement.spacedBy(16.dp)) {
        WrappedHeroCard(
            currency = report.baseCurrency,
            totalSpent = report.totalSpent,
            deltaPercent = report.deltaPercent,
            paymentCount = report.paymentCount,
            activeCount = report.activeSubscriptionCount,
            missingCurrencies = report.missingCurrencies,
            privacyMode = privacyMode,
        )

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            KpiSmallCard(
                label = stringResource(R.string.reports_avg_monthly_label),
                value = MoneyFormat.format(report.averageMonthlySpend, report.baseCurrency, privacyMode),
                modifier = Modifier.weight(1f),
            )
            KpiSmallCard(
                label = stringResource(R.string.reports_heaviest_month_label),
                value = report.heaviestPastMonth?.let(::formatMonthShortLabel) ?: "—",
                supportingText = if (report.heaviestPastMonth != null) {
                    MoneyFormat.format(report.heaviestPastMonthAmount, report.baseCurrency, privacyMode)
                } else {
                    null
                },
                modifier = Modifier.weight(1f),
            )
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            KpiSmallCard(
                label = stringResource(R.string.reports_cancelled_in_period_label),
                value = MoneyFormat.format(report.cancelledSavingsInYear, report.baseCurrency, privacyMode),
                modifier = Modifier.weight(1f),
            )
            KpiSmallCard(
                label = stringResource(R.string.reports_cancelled_annualized_label),
                value = MoneyFormat.format(report.cancelledAnnualizedSavings, report.baseCurrency, privacyMode),
                modifier = Modifier.weight(1f),
            )
        }

        if (report.underReviewCount > 0) {
            UnderReviewSummaryCard(
                count = report.underReviewCount,
                potentialAmount = report.underReviewYearlyPotential,
                currency = report.baseCurrency,
                privacyMode = privacyMode,
                isYearly = true,
            )
        }

        if (report.monthlySpendSeries.isNotEmpty()) {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(
                    text = stringResource(R.string.reports_monthly_series_title),
                    style = MaterialTheme.typography.titleMedium,
                    color = colors.text,
                )
                MonthLoadBarChart(
                    items = report.monthlySpendSeries,
                    highlightColor = colors.warning,
                    normalColor = colors.accent,
                )
            }
        }

        WrappedCategorySection(
            categories = report.categoryBreakdown,
            currency = report.baseCurrency,
            privacyMode = privacyMode,
        )

        WrappedPriceIncreasesSection(
            increases = report.topPriceIncreases,
            privacyMode = privacyMode,
            onOpenSubscription = onOpenSubscription,
        )

        WrappedCancelledSection(
            cancelled = report.cancelledServices,
            currency = report.baseCurrency,
            privacyMode = privacyMode,
        )

        if (report.upcomingYearHeatmap.isNotEmpty()) {
            UpcomingLoadHeatmapSection(
                upcomingYear = report.upcomingYear,
                heaviestMonth = report.heaviestUpcomingMonth,
                heaviestAmount = report.heaviestUpcomingMonthAmount,
                items = report.upcomingYearHeatmap,
                currency = report.baseCurrency,
                privacyMode = privacyMode,
            )
        }
    }
}

@Composable
private fun WrappedHeroCard(
    currency: String,
    totalSpent: BigDecimal,
    deltaPercent: BigDecimal?,
    paymentCount: Int,
    activeCount: Int,
    missingCurrencies: List<String>,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(12.dp))
            .background(colors.surface, RoundedCornerShape(12.dp))
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(6.dp),
    ) {
        Text(
            text = stringResource(R.string.reports_total_spent_label),
            style = MaterialTheme.typography.bodyMedium,
            color = colors.textSecondary,
        )
        Text(
            text = MoneyFormat.format(totalSpent, currency, privacyMode = privacyMode),
            style = MaterialTheme.typography.displaySmall,
            color = colors.text,
        )
        if (deltaPercent != null) {
            val deltaLabel = if (privacyMode) {
                "••%"
            } else {
                val sign = if (deltaPercent > BigDecimal.ZERO) "+" else ""
                "$sign${deltaPercent.stripTrailingZeros().toPlainString()}%"
            }
            val deltaColor = if (deltaPercent > BigDecimal.ZERO) colors.warning else colors.accent
            Text(
                text = stringResource(R.string.reports_delta_vs_prev_format, deltaLabel),
                style = MaterialTheme.typography.labelMedium,
                color = deltaColor,
            )
        }
        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            Text(
                text = pluralStringResource(R.plurals.reports_payments_count, paymentCount, paymentCount),
                style = MaterialTheme.typography.labelMedium,
                color = colors.textMuted,
            )
            Text(text = "•", style = MaterialTheme.typography.labelMedium, color = colors.textMuted)
            Text(
                text = pluralStringResource(R.plurals.reports_active_count, activeCount, activeCount),
                style = MaterialTheme.typography.labelMedium,
                color = colors.textMuted,
            )
        }
        if (missingCurrencies.isNotEmpty()) {
            Text(
                text = stringResource(R.string.dashboard_missing_rates_format, missingCurrencies.joinToString(", ")),
                style = MaterialTheme.typography.labelMedium,
                color = colors.warning,
            )
        }
    }
}

@Composable
private fun KpiSmallCard(
    label: String,
    value: String,
    modifier: Modifier = Modifier,
    supportingText: String? = null,
) {
    val colors = RecuraTheme.colors
    Column(
        modifier = modifier
            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(12.dp),
        verticalArrangement = Arrangement.spacedBy(4.dp),
    ) {
        Text(
            text = label,
            style = MaterialTheme.typography.labelSmall,
            color = colors.textMuted,
            maxLines = 2,
            overflow = TextOverflow.Ellipsis,
        )
        Text(
            text = value,
            style = MaterialTheme.typography.titleMedium,
            fontWeight = FontWeight.SemiBold,
            color = colors.text,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
        )
        if (supportingText != null) {
            Text(
                text = supportingText,
                style = MaterialTheme.typography.labelSmall,
                color = colors.textSecondary,
                maxLines = 1,
            )
        }
    }
}

@Composable
private fun UnderReviewSummaryCard(
    count: Int,
    potentialAmount: BigDecimal,
    currency: String,
    privacyMode: Boolean,
    isYearly: Boolean,
) {
    val colors = RecuraTheme.colors
    val formatted = MoneyFormat.format(potentialAmount, currency, privacyMode = privacyMode)
    val valueText = if (isYearly) {
        stringResource(R.string.dashboard_per_year_format, formatted)
    } else {
        "$formatted ${stringResource(R.string.dashboard_per_month)}"
    }
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.warning.copy(alpha = 0.5f)), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(12.dp),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(modifier = Modifier.weight(1f)) {
            Text(
                text = stringResource(R.string.reports_under_review_summary_label),
                style = MaterialTheme.typography.labelSmall,
                color = colors.warning,
            )
            Text(
                text = pluralStringResource(R.plurals.dashboard_under_review_title, count, count),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.text,
            )
        }
        Text(
            text = valueText,
            style = MaterialTheme.typography.bodyMedium,
            fontWeight = FontWeight.SemiBold,
            color = colors.text,
        )
    }
}

@Composable
private fun WrappedCategorySection(
    categories: List<WrappedCategoryItemDto>,
    currency: String,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Text(
            text = stringResource(R.string.reports_categories_title),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        if (categories.isEmpty()) {
            Text(
                text = stringResource(R.string.reports_categories_empty),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.textMuted,
            )
            return@Column
        }
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                .background(colors.surface, RoundedCornerShape(10.dp))
                .padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            categories.forEach { cat ->
                val barColor = parseHexColor(cat.colorHex, colors.accent)
                val ratio = cat.percentage
                    .divide(BigDecimal(100), 4, RoundingMode.HALF_UP)
                    .toPlainString()
                    .toFloatOrNull()
                    ?.coerceIn(0.02f, 1f) ?: 0.02f
                Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Box(
                            modifier = Modifier
                                .size(8.dp)
                                .background(barColor, CircleShape),
                        )
                        Spacer(modifier = Modifier.width(8.dp))
                        Text(
                            text = cat.categoryName,
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.text,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                            modifier = Modifier.weight(1f),
                        )
                        Text(
                            text = if (privacyMode) {
                                "••%"
                            } else {
                                "${cat.percentage.stripTrailingZeros().toPlainString()}%"
                            },
                            style = MaterialTheme.typography.labelSmall,
                            color = colors.textMuted,
                        )
                        Spacer(modifier = Modifier.width(8.dp))
                        Text(
                            text = MoneyFormat.format(cat.amount, currency, privacyMode = privacyMode),
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.text,
                        )
                    }
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(6.dp)
                            .clip(RoundedCornerShape(3.dp))
                            .background(colors.raised),
                    ) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth(ratio)
                                .fillMaxHeight()
                                .background(barColor),
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun WrappedPriceIncreasesSection(
    increases: List<WrappedPriceIncreaseItemDto>,
    privacyMode: Boolean,
    onOpenSubscription: (String) -> Unit,
) {
    val colors = RecuraTheme.colors
    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Text(
            text = stringResource(R.string.reports_price_increases_title),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        if (increases.isEmpty()) {
            Text(
                text = stringResource(R.string.reports_price_increases_empty),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.textMuted,
            )
            return@Column
        }
        increases.forEach { item ->
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                    .background(colors.surfaceLow, RoundedCornerShape(10.dp))
                    .clickable { onOpenSubscription(item.subscriptionId) }
                    .padding(horizontal = 14.dp, vertical = 12.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = item.subscriptionName,
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.text,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                    Text(
                        text = "${
                            stringResource(
                                R.string.dashboard_price_change_from_to_format,
                                MoneyFormat.format(item.previousAmount, item.currency, privacyMode),
                                MoneyFormat.format(item.currentAmount, item.currency, privacyMode),
                            )
                        } • ${formatShortDate(item.changedOn)}",
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.textMuted,
                    )
                }
                Spacer(modifier = Modifier.width(8.dp))
                PriceChangeBadge(percentChange = item.percentChange, privacyMode = privacyMode)
            }
        }
    }
}

@Composable
private fun WrappedCancelledSection(
    cancelled: List<WrappedCancelledServiceItemDto>,
    currency: String,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Text(
            text = stringResource(R.string.reports_cancelled_savings_title),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        if (cancelled.isEmpty()) {
            Text(
                text = stringResource(R.string.reports_cancelled_empty),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.textMuted,
            )
            return@Column
        }
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                .background(colors.surface, RoundedCornerShape(10.dp))
                .padding(horizontal = 14.dp, vertical = 6.dp),
        ) {
            cancelled.forEachIndexed { idx, item ->
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(vertical = 10.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = item.name,
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.text,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                        Text(
                            text = stringResource(
                                R.string.reports_cancelled_on_format,
                                formatShortDate(item.cancelledOn),
                            ),
                            style = MaterialTheme.typography.labelSmall,
                            color = colors.textMuted,
                        )
                    }
                    Column(horizontalAlignment = Alignment.End) {
                        Text(
                            text = MoneyFormat.format(item.savedAmountInPeriod, currency, privacyMode),
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.text,
                        )
                        Text(
                            text = stringResource(
                                R.string.reports_cancelled_annualized_item_format,
                                MoneyFormat.format(item.annualizedSavings, currency, privacyMode),
                            ),
                            style = MaterialTheme.typography.labelSmall,
                            color = colors.accent,
                        )
                    }
                }
                if (idx < cancelled.lastIndex) {
                    HorizontalDivider(thickness = 1.dp, color = colors.border)
                }
            }
        }
    }
}

@Composable
private fun MonthLoadBarChart(
    items: List<WrappedMonthLoadItemDto>,
    highlightColor: androidx.compose.ui.graphics.Color,
    normalColor: androidx.compose.ui.graphics.Color,
) {
    val colors = RecuraTheme.colors
    val maxVal = items.maxOfOrNull { it.amount } ?: BigDecimal.ZERO
    val trackColor = colors.raised

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        Canvas(
            modifier = Modifier
                .fillMaxWidth()
                .height(110.dp),
        ) {
            val count = items.size.coerceAtLeast(1)
            val gap = 5.dp.toPx()
            val barWidth = ((size.width - gap * (count - 1)) / count).coerceAtLeast(4f)
            val radius = CornerRadius(3.dp.toPx(), 3.dp.toPx())

            items.forEachIndexed { idx, m ->
                val left = idx * (barWidth + gap)
                drawRoundRect(
                    color = trackColor,
                    topLeft = Offset(left, 0f),
                    size = Size(barWidth, size.height),
                    cornerRadius = radius,
                )
                val ratio = if (maxVal > BigDecimal.ZERO) {
                    m.amount.divide(maxVal, 4, RoundingMode.HALF_UP)
                        .toPlainString()
                        .toFloatOrNull()
                        ?.coerceIn(0f, 1f) ?: 0f
                } else {
                    0f
                }
                val barHeight = (size.height * ratio).coerceAtLeast(if (ratio > 0f) 4.dp.toPx() else 0f)
                if (barHeight > 0f) {
                    drawRoundRect(
                        color = if (m.isHeaviest) highlightColor else normalColor,
                        topLeft = Offset(left, size.height - barHeight),
                        size = Size(barWidth, barHeight),
                        cornerRadius = radius,
                    )
                }
            }
        }
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Text(
                text = formatMonthShortLabel(items.first().month),
                style = MaterialTheme.typography.labelSmall,
                color = colors.textMuted,
            )
            Text(
                text = formatMonthShortLabel(items.last().month),
                style = MaterialTheme.typography.labelSmall,
                color = colors.textMuted,
            )
        }
    }
}

@Composable
private fun UpcomingLoadHeatmapSection(
    upcomingYear: Int,
    heaviestMonth: String?,
    heaviestAmount: BigDecimal,
    items: List<WrappedMonthLoadItemDto>,
    currency: String,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    val maxVal = items.maxOfOrNull { it.amount } ?: BigDecimal.ZERO

    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text(
                text = stringResource(R.string.reports_upcoming_load_title_format, upcomingYear),
                style = MaterialTheme.typography.titleMedium,
                color = colors.text,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
                modifier = Modifier.weight(1f),
            )
            if (heaviestMonth != null) {
                Text(
                    text = stringResource(
                        R.string.reports_upcoming_heaviest_format,
                        formatMonthShortLabel(heaviestMonth),
                        MoneyFormat.format(heaviestAmount, currency, privacyMode = privacyMode),
                    ),
                    style = MaterialTheme.typography.labelSmall,
                    color = colors.warning,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
            }
        }

        Column(
            modifier = Modifier
                .fillMaxWidth()
                .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                .background(colors.surface, RoundedCornerShape(10.dp))
                .padding(12.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            items.chunked(3).forEach { rowItems ->
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    rowItems.forEach { monthItem ->
                        val ratio = if (maxVal > BigDecimal.ZERO) {
                            monthItem.amount.divide(maxVal, 4, RoundingMode.HALF_UP)
                                .toPlainString()
                                .toFloatOrNull()
                                ?.coerceIn(0f, 1f) ?: 0f
                        } else {
                            0f
                        }
                        val tint = if (monthItem.isHeaviest) colors.warning else colors.accent
                        val bgAlpha = if (monthItem.amount > BigDecimal.ZERO) {
                            0.08f + ratio * 0.24f
                        } else {
                            0f
                        }
                        val borderColor = if (monthItem.isHeaviest) colors.warning else colors.border
                        Column(
                            modifier = Modifier
                                .weight(1f)
                                .border(BorderStroke(1.dp, borderColor), RoundedCornerShape(8.dp))
                                .background(
                                    if (bgAlpha > 0f) tint.copy(alpha = bgAlpha) else colors.surfaceLow,
                                    RoundedCornerShape(8.dp),
                                )
                                .padding(8.dp),
                            verticalArrangement = Arrangement.spacedBy(2.dp),
                        ) {
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.SpaceBetween,
                                verticalAlignment = Alignment.CenterVertically,
                            ) {
                                Text(
                                    text = formatMonthShortLabel(monthItem.month),
                                    style = MaterialTheme.typography.labelMedium,
                                    fontWeight = if (monthItem.isHeaviest) FontWeight.SemiBold else FontWeight.Normal,
                                    color = if (monthItem.isHeaviest) colors.warning else colors.text,
                                )
                                if (monthItem.isHeaviest) {
                                    Text(
                                        text = stringResource(R.string.reports_badge_peak),
                                        style = MaterialTheme.typography.labelSmall,
                                        color = colors.warning,
                                    )
                                }
                            }
                            Text(
                                text = MoneyFormat.format(monthItem.amount, currency, privacyMode = privacyMode),
                                style = MaterialTheme.typography.labelSmall,
                                color = colors.text,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                            )
                            Text(
                                text = pluralStringResource(
                                    R.plurals.reports_charge_count,
                                    monthItem.chargeCount,
                                    monthItem.chargeCount,
                                ),
                                style = MaterialTheme.typography.labelSmall,
                                color = colors.textMuted,
                            )
                        }
                    }
                    repeat(3 - rowItems.size) {
                        Spacer(modifier = Modifier.weight(1f))
                    }
                }
            }
        }
    }
}

private fun formatMonthShortLabel(yearMonthText: String): String {
    val parsed = runCatching { YearMonth.parse(yearMonthText) }.getOrNull() ?: return yearMonthText
    return parsed.month.getDisplayName(TextStyle.SHORT, Locale.getDefault())
        .replaceFirstChar { it.titlecase(Locale.getDefault()) }
}
