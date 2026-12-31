package io.github.mily260.recura.ui.ledger

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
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
import androidx.compose.material3.OutlinedButton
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
import io.github.mily260.recura.data.remote.BudgetSummaryDto
import io.github.mily260.recura.data.remote.CategoryBreakdownItemDto
import io.github.mily260.recura.data.remote.CategoryBudgetItemDto
import io.github.mily260.recura.data.remote.DashboardDto
import io.github.mily260.recura.data.remote.PriceChangeSummaryDto
import io.github.mily260.recura.data.remote.ShareSettlementDto
import io.github.mily260.recura.data.remote.UpcomingContractDeadlineDto
import io.github.mily260.recura.data.remote.UpcomingPaymentItemDto
import io.github.mily260.recura.domain.FinanceHelpers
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
    onMarkSettlementPaid: (String, Boolean) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    var horizonIndex by rememberSaveable { mutableIntStateOf(0) } // 0 = 7d, 1 = 30d
    var shareViewIndex by rememberSaveable { mutableIntStateOf(0) } // 0 = Your share, 1 = Full cost
    val bundle = state.dashboardBundle
    val dashboard = bundle?.dashboard
    val currency = dashboard?.baseCurrency ?: baseCurrencyFallback
    val upcoming = if (horizonIndex == 0) {
        dashboard?.upcoming7Days.orEmpty()
    } else {
        dashboard?.upcoming30Days.orEmpty()
    }
    val priceChanges = bundle?.priceChanges.orEmpty()
    val budgetSummary = dashboard?.budgetSummary
    val hasConfiguredBudgets = budgetSummary != null && (
        budgetSummary.overallMonthlyLimit != null ||
            budgetSummary.categories.any { it.monthlyLimit != null }
        )
    val contractDeadlines = dashboard?.upcomingContractDeadlines.orEmpty()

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
                    shareViewIndex = shareViewIndex,
                    onShareViewChange = { shareViewIndex = it },
                )
            }

            if (contractDeadlines.isNotEmpty()) {
                item(key = "contract_deadlines_card") {
                    ContractDeadlinesCard(
                        deadlines = contractDeadlines,
                        serverUrl = serverUrl,
                        onOpenSubscription = onOpenSubscription,
                    )
                }
            }

            if (hasConfiguredBudgets) {
                item(key = "budgets_card") {
                    MonthlyBudgetsDashboardCard(
                        summary = budgetSummary,
                        privacyMode = privacyMode,
                    )
                }
            }

            if ((dashboard?.pendingSettlementsCount ?: 0) > 0) {
                item(key = "pending_settlements_card") {
                    PendingReimbursementsCard(
                        totalBase = dashboard?.pendingSettlementsTotal ?: BigDecimal.ZERO,
                        pendingCount = dashboard?.pendingSettlementsCount ?: 0,
                        currency = currency,
                        items = state.pendingSettlements,
                        busyIds = state.quickActionBusyIds,
                        privacyMode = privacyMode,
                        onMarkPaid = { id -> onMarkSettlementPaid(id, true) },
                        onOpenSubscription = onOpenSubscription,
                    )
                }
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
    shareViewIndex: Int,
    onShareViewChange: (Int) -> Unit,
) {
    val colors = RecuraTheme.colors
    val hasShared = dashboard?.hasSharedSubscriptions == true
    val fullMonthly = dashboard?.normalizedMonthlyTotal ?: BigDecimal.ZERO
    val fullYearly = dashboard?.normalizedYearlyTotal ?: BigDecimal.ZERO
    val ownerMonthly = dashboard?.ownerNormalizedMonthlyTotal ?: fullMonthly
    val ownerYearly = dashboard?.ownerNormalizedYearlyTotal ?: fullYearly

    val showOwnerShare = hasShared && shareViewIndex == 0
    val monthly = if (showOwnerShare) ownerMonthly else fullMonthly
    val yearly = if (showOwnerShare) ownerYearly else fullYearly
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
        if (hasShared) {
            val viewLabels = listOf(
                R.string.dashboard_view_your_share,
                R.string.dashboard_view_full_cost,
            )
            SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
                viewLabels.forEachIndexed { index, labelRes ->
                    SegmentedButton(
                        selected = shareViewIndex == index,
                        onClick = { onShareViewChange(index) },
                        shape = SegmentedButtonDefaults.itemShape(index, viewLabels.size),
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
            Spacer(modifier = Modifier.height(12.dp))
        }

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
        if (hasShared) {
            Spacer(modifier = Modifier.height(2.dp))
            Text(
                text = if (showOwnerShare) {
                    stringResource(
                        R.string.dashboard_secondary_full_cost_format,
                        MoneyFormat.format(fullMonthly, currency, privacyMode = privacyMode),
                    )
                } else {
                    stringResource(
                        R.string.dashboard_secondary_your_share_format,
                        MoneyFormat.format(ownerMonthly, currency, privacyMode = privacyMode),
                    )
                },
                style = MaterialTheme.typography.labelMedium,
                color = colors.textSecondary,
            )
        }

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
        PriceChangeBadge(percentChange = change.percentChange, privacyMode = privacyMode)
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

@Composable
private fun ContractDeadlinesCard(
    deadlines: List<UpcomingContractDeadlineDto>,
    serverUrl: String,
    onOpenSubscription: (String) -> Unit,
) {
    val colors = RecuraTheme.colors
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.warning.copy(alpha = 0.55f)), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Text(
            text = stringResource(R.string.dashboard_contract_deadlines_title),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        deadlines.forEachIndexed { index, item ->
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clickable { onOpenSubscription(item.subscriptionId) }
                    .padding(vertical = 2.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                ServiceAvatar(
                    name = item.name,
                    icon = item.icon,
                    serverUrl = serverUrl,
                    size = 34.dp,
                )
                Spacer(modifier = Modifier.width(10.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = item.name,
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.text,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                    val deadlineText = if (item.daysUntilDeadline <= 0) {
                        stringResource(R.string.dashboard_contract_deadline_today)
                    } else {
                        pluralStringResource(
                            R.plurals.dashboard_contract_deadline_days,
                            item.daysUntilDeadline,
                            item.daysUntilDeadline,
                            formatShortDate(item.cancellationDeadline),
                        )
                    }
                    Text(
                        text = deadlineText,
                        style = MaterialTheme.typography.labelMedium,
                        color = if (item.daysUntilDeadline <= 14) colors.danger else colors.warning,
                    )
                    if (item.autoRenewMonths != null) {
                        Text(
                            text = pluralStringResource(
                                R.plurals.dashboard_contract_autorenew_months,
                                item.autoRenewMonths,
                                item.autoRenewMonths,
                            ),
                            style = MaterialTheme.typography.labelSmall,
                            color = colors.textMuted,
                        )
                    }
                }
                Icon(
                    painter = painterResource(R.drawable.ic_chevron_right),
                    contentDescription = null,
                    tint = colors.warning,
                    modifier = Modifier.size(18.dp),
                )
            }
            if (index < deadlines.lastIndex) {
                HorizontalDivider(thickness = 1.dp, color = colors.border)
            }
        }
    }
}

@Composable
private fun MonthlyBudgetsDashboardCard(
    summary: BudgetSummaryDto,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    val limitedCategories = summary.categories.filter { it.monthlyLimit != null }

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Text(
            text = stringResource(R.string.dashboard_budgets_title),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )

        if (summary.overallMonthlyLimit != null) {
            BudgetProgressRow(
                label = stringResource(R.string.dashboard_budgets_overall_label),
                dotColor = null,
                spend = summary.overallMonthlySpend,
                limit = summary.overallMonthlyLimit,
                utilizationPercent = summary.overallUtilizationPercent,
                isWarning = summary.isOverallWarning,
                isExceeded = summary.isOverallExceeded,
                currency = summary.baseCurrency,
                privacyMode = privacyMode,
            )
        }

        limitedCategories.forEach { cat: CategoryBudgetItemDto ->
            val catLimit = cat.monthlyLimit ?: return@forEach
            BudgetProgressRow(
                label = cat.categoryName,
                dotColor = parseHexColor(cat.colorHex, colors.accent),
                spend = cat.currentMonthlySpend,
                limit = catLimit,
                utilizationPercent = cat.utilizationPercent,
                isWarning = cat.isWarning,
                isExceeded = cat.isExceeded,
                currency = summary.baseCurrency,
                privacyMode = privacyMode,
            )
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun BudgetProgressRow(
    label: String,
    dotColor: androidx.compose.ui.graphics.Color?,
    spend: BigDecimal,
    limit: BigDecimal,
    utilizationPercent: BigDecimal?,
    isWarning: Boolean,
    isExceeded: Boolean,
    currency: String,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    val barColor = when {
        isExceeded -> colors.danger
        isWarning -> colors.warning
        else -> colors.accent
    }
    val fraction = FinanceHelpers.progressFraction(spend, limit)

    Column(verticalArrangement = Arrangement.spacedBy(5.dp)) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            if (dotColor != null) {
                Box(
                    modifier = Modifier
                        .size(8.dp)
                        .background(dotColor, CircleShape),
                )
            }
            Text(
                text = label,
                style = MaterialTheme.typography.bodyMedium,
                color = colors.text,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
                modifier = Modifier.weight(1f),
            )
            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                if (isExceeded) {
                    Text(
                        text = stringResource(R.string.dashboard_budget_exceeded),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.danger,
                    )
                }
                if (utilizationPercent != null && !privacyMode) {
                    Text(
                        text = stringResource(
                            R.string.dashboard_budget_percent_format,
                            utilizationPercent.stripTrailingZeros().toPlainString(),
                        ),
                        style = MaterialTheme.typography.labelMedium,
                        color = barColor,
                    )
                }
            }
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
                    .fillMaxWidth(fraction)
                    .fillMaxHeight()
                    .background(barColor),
            )
        }
        Text(
            text = stringResource(
                R.string.dashboard_budget_progress_format,
                MoneyFormat.format(spend, currency, privacyMode = privacyMode),
                MoneyFormat.format(limit, currency, privacyMode = privacyMode),
            ),
            style = MaterialTheme.typography.labelSmall,
            color = colors.textMuted,
        )
    }
}

@Composable
private fun PendingReimbursementsCard(
    totalBase: BigDecimal,
    pendingCount: Int,
    currency: String,
    items: List<ShareSettlementDto>,
    busyIds: Set<String>,
    privacyMode: Boolean,
    onMarkPaid: (String) -> Unit,
    onOpenSubscription: (String) -> Unit,
) {
    val colors = RecuraTheme.colors
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.borderStrong), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = stringResource(R.string.dashboard_settlements_title),
                    style = MaterialTheme.typography.titleMedium,
                    color = colors.text,
                )
                Text(
                    text = pluralStringResource(
                        R.plurals.dashboard_settlements_count,
                        pendingCount,
                        pendingCount,
                    ),
                    style = MaterialTheme.typography.labelSmall,
                    color = colors.textMuted,
                )
            }
            Text(
                text = MoneyFormat.format(totalBase, currency, privacyMode = privacyMode),
                style = MaterialTheme.typography.titleMedium,
                color = colors.text,
            )
        }

        items.take(5).forEachIndexed { index, item ->
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clickable { onOpenSubscription(item.subscriptionId) }
                    .padding(vertical = 2.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = item.participantName,
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.text,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                    Text(
                        text = "${item.subscriptionName} • ${formatShortDate(item.billingDate)}",
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.textMuted,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                }
                Text(
                    text = MoneyFormat.format(item.amountOriginal, item.currencyOriginal, privacyMode = privacyMode),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textSecondary,
                )
                OutlinedButton(
                    onClick = { onMarkPaid(item.id) },
                    enabled = item.id !in busyIds,
                    border = BorderStroke(1.dp, colors.accent),
                    shape = RoundedCornerShape(8.dp),
                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp),
                ) {
                    Text(
                        text = stringResource(R.string.dashboard_settlement_mark_paid),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.accent,
                        maxLines = 1,
                    )
                }
            }
            if (index < items.take(5).lastIndex) {
                HorizontalDivider(thickness = 1.dp, color = colors.border)
            }
        }
    }
}
