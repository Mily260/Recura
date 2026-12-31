package io.github.mily260.recura.ui.ledger

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CheckboxDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.PriceChangeSummaryDto
import io.github.mily260.recura.data.remote.SubscriptionDto
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.domain.SubscriptionFilter
import io.github.mily260.recura.domain.SubscriptionSort
import io.github.mily260.recura.ui.theme.RecuraTheme
import java.time.LocalDate

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SubscriptionsScreen(
    state: LedgerUiState,
    serverUrl: String,
    privacyMode: Boolean,
    onRefresh: () -> Unit,
    onSearchQueryChange: (String) -> Unit,
    onStatusFilterChange: (String?) -> Unit,
    onCategoryFilterChange: (String?) -> Unit,
    onPaymentMethodFilterChange: (String?) -> Unit,
    onCurrencyFilterChange: (String?) -> Unit,
    onUnderReviewOnlyChange: (Boolean) -> Unit,
    onSortChange: (SubscriptionSort) -> Unit,
    onToggleWhatIfMode: () -> Unit,
    onToggleWhatIfSelection: (String) -> Unit,
    onBulkFlagSelected: () -> Unit,
    onBulkCancelSelected: () -> Unit,
    onConfirmUsageCheck: (String) -> Unit,
    onToggleFlagged: (String, Boolean) -> Unit,
    onOpenSubscription: (String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val today = remember { LocalDate.now() }
    var showBulkCancelConfirm by remember { mutableStateOf(false) }

    if (showBulkCancelConfirm && state.whatIf.selectedIds.isNotEmpty()) {
        val selectedCount = state.whatIf.selectedIds.size
        AlertDialog(
            onDismissRequest = { showBulkCancelConfirm = false },
            containerColor = colors.surface,
            title = {
                Text(
                    text = stringResource(R.string.whatif_bulk_cancel_confirm_title),
                    color = colors.text,
                )
            },
            text = {
                Text(
                    text = pluralStringResource(
                        R.plurals.whatif_bulk_cancel_confirm_body,
                        selectedCount,
                        selectedCount,
                    ),
                    color = colors.textSecondary,
                )
            },
            confirmButton = {
                TextButton(
                    onClick = {
                        showBulkCancelConfirm = false
                        onBulkCancelSelected()
                    },
                ) {
                    Text(
                        text = stringResource(R.string.whatif_bulk_cancel_confirm_action),
                        color = colors.danger,
                    )
                }
            },
            dismissButton = {
                TextButton(onClick = { showBulkCancelConfirm = false }) {
                    Text(
                        text = stringResource(R.string.action_cancel),
                        color = colors.textSecondary,
                    )
                }
            },
        )
    }

    PullToRefreshBox(
        isRefreshing = state.isRefreshing,
        onRefresh = onRefresh,
        modifier = modifier.fillMaxSize(),
    ) {
        LazyColumn(
            modifier = Modifier.fillMaxSize(),
            contentPadding = PaddingValues(horizontal = 20.dp, vertical = 16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            if (state.isOffline) {
                item(key = "offline_banner") {
                    OfflineCacheBanner(syncedAtEpochMs = state.dashboardBundle?.syncedAtEpochMs)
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

            item(key = "search_bar") {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    OutlinedTextField(
                        value = state.filter.query,
                        onValueChange = onSearchQueryChange,
                        placeholder = { Text(stringResource(R.string.subscriptions_search_placeholder)) },
                        leadingIcon = {
                            Icon(
                                painter = painterResource(R.drawable.ic_search),
                                contentDescription = null,
                                tint = colors.textMuted,
                                modifier = Modifier.size(18.dp),
                            )
                        },
                        singleLine = true,
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedBorderColor = colors.accent,
                            unfocusedBorderColor = colors.borderStrong,
                            focusedContainerColor = colors.surface,
                            unfocusedContainerColor = colors.surface,
                            cursorColor = colors.accent,
                        ),
                        shape = RoundedCornerShape(10.dp),
                        modifier = Modifier.weight(1f),
                    )
                    FilterChip(
                        selected = state.whatIf.isActive,
                        onClick = onToggleWhatIfMode,
                        label = {
                            Text(
                                text = stringResource(
                                    if (state.whatIf.isActive) R.string.whatif_exit_button else R.string.whatif_toggle_button,
                                ),
                                style = MaterialTheme.typography.labelMedium,
                                maxLines = 1,
                                softWrap = false,
                            )
                        },
                        border = BorderStroke(
                            1.dp,
                            if (state.whatIf.isActive) colors.accent else colors.borderStrong,
                        ),
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = colors.accentSoft,
                            selectedLabelColor = colors.accent,
                            containerColor = colors.surface,
                            labelColor = colors.textSecondary,
                        ),
                    )
                }
            }

            if (state.whatIf.isActive) {
                item(key = "what_if_summary_card") {
                    WhatIfSummaryCard(
                        state = state.whatIf,
                        privacyMode = privacyMode,
                        onFlagSelected = onBulkFlagSelected,
                        onCancelSelected = { showBulkCancelConfirm = true },
                    )
                }
            }

            item(key = "status_chips") {
                val statuses = listOf(
                    null to R.string.subscriptions_filter_all,
                    "Active" to R.string.status_active,
                    "Trial" to R.string.status_trial,
                    "Paused" to R.string.status_paused,
                    "Cancelled" to R.string.status_cancelled,
                )
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    val underReviewLabel = if (state.underReviewCount > 0) {
                        stringResource(R.string.filter_under_review_count_format, state.underReviewCount)
                    } else {
                        stringResource(R.string.filter_under_review)
                    }
                    FilterChip(
                        selected = state.filter.underReviewOnly,
                        onClick = { onUnderReviewOnlyChange(!state.filter.underReviewOnly) },
                        label = {
                            Text(
                                text = underReviewLabel,
                                style = MaterialTheme.typography.labelMedium,
                            )
                        },
                        border = BorderStroke(
                            1.dp,
                            if (state.filter.underReviewOnly) colors.warning else colors.borderStrong,
                        ),
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = colors.surfaceLow,
                            selectedLabelColor = colors.warning,
                            containerColor = colors.surface,
                            labelColor = colors.textSecondary,
                        ),
                    )

                    statuses.forEach { (statusValue, labelRes) ->
                        val selected = state.filter.status == statusValue && !state.filter.underReviewOnly
                        FilterChip(
                            selected = selected,
                            onClick = {
                                if (state.filter.underReviewOnly) {
                                    onUnderReviewOnlyChange(false)
                                }
                                onStatusFilterChange(statusValue)
                            },
                            label = {
                                Text(
                                    text = stringResource(labelRes),
                                    style = MaterialTheme.typography.labelMedium,
                                )
                            },
                            border = BorderStroke(
                                1.dp,
                                if (selected) colors.accent else colors.borderStrong,
                            ),
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = colors.accentSoft,
                                selectedLabelColor = colors.accent,
                                containerColor = colors.surface,
                                labelColor = colors.textSecondary,
                            ),
                        )
                    }
                }
            }

            item(key = "secondary_filters") {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    if (state.categories.isNotEmpty()) {
                        val selectedCat = state.categories.firstOrNull { it.id == state.filter.categoryId }
                        DropdownFilterChip(
                            label = selectedCat?.name ?: stringResource(R.string.filter_category),
                            selected = selectedCat != null,
                            items = listOf(null to stringResource(R.string.subscriptions_filter_all)) +
                                state.categories.map { it.id to it.name },
                            onSelect = onCategoryFilterChange,
                        )
                    }

                    if (state.paymentMethods.isNotEmpty()) {
                        val selectedPm = state.paymentMethods.firstOrNull { it.id == state.filter.paymentMethodId }
                        DropdownFilterChip(
                            label = selectedPm?.name ?: stringResource(R.string.filter_payment_method),
                            selected = selectedPm != null,
                            items = listOf(null to stringResource(R.string.subscriptions_filter_all)) +
                                state.paymentMethods.map { it.id to it.name },
                            onSelect = onPaymentMethodFilterChange,
                        )
                    }

                    if (state.availableCurrencies.size > 1) {
                        DropdownFilterChip(
                            label = state.filter.currency ?: stringResource(R.string.filter_currency),
                            selected = state.filter.currency != null,
                            items = listOf(null to stringResource(R.string.subscriptions_filter_all)) +
                                state.availableCurrencies.map { it to it },
                            onSelect = onCurrencyFilterChange,
                        )
                    }

                    val sortLabel = when (state.filter.sort) {
                        SubscriptionSort.NextBilling -> stringResource(R.string.sort_next_billing)
                        SubscriptionSort.AmountDesc -> stringResource(R.string.sort_amount_desc)
                        SubscriptionSort.AmountAsc -> stringResource(R.string.sort_amount_asc)
                        SubscriptionSort.NameAsc -> stringResource(R.string.sort_name_asc)
                    }
                    DropdownFilterChip(
                        label = "${stringResource(R.string.filter_sort)}: $sortLabel",
                        selected = state.filter.sort != SubscriptionSort.NextBilling,
                        items = listOf(
                            SubscriptionSort.NextBilling to stringResource(R.string.sort_next_billing),
                            SubscriptionSort.AmountDesc to stringResource(R.string.sort_amount_desc),
                            SubscriptionSort.AmountAsc to stringResource(R.string.sort_amount_asc),
                            SubscriptionSort.NameAsc to stringResource(R.string.sort_name_asc),
                        ),
                        onSelect = { it?.let(onSortChange) },
                    )
                }
            }

            if (state.filteredSubscriptions.isEmpty()) {
                item(key = "empty_list") {
                    Text(
                        text = if (state.allSubscriptions.isEmpty()) {
                            stringResource(R.string.subscriptions_empty_body)
                        } else {
                            stringResource(R.string.subscriptions_no_matches)
                        },
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.textMuted,
                        modifier = Modifier.padding(top = 12.dp),
                    )
                }
            } else {
                items(
                    items = state.filteredSubscriptions,
                    key = { it.id },
                ) { sub ->
                    val isActiveSub = sub.status.equals("Active", ignoreCase = true)
                    SubscriptionListRow(
                        subscription = sub,
                        priceChange = state.priceChangeBySubscriptionId[sub.id],
                        today = today,
                        serverUrl = serverUrl,
                        privacyMode = privacyMode,
                        whatIfMode = state.whatIf.isActive,
                        isSelectedForWhatIf = sub.id in state.whatIf.selectedIds,
                        isSelectableForWhatIf = isActiveSub,
                        isQuickActionBusy = sub.id in state.quickActionBusyIds,
                        onToggleWhatIf = { onToggleWhatIfSelection(sub.id) },
                        onConfirmUsageCheck = { onConfirmUsageCheck(sub.id) },
                        onToggleFlagged = { onToggleFlagged(sub.id, !sub.isUnderReview) },
                        onClick = {
                            if (state.whatIf.isActive) {
                                if (isActiveSub) onToggleWhatIfSelection(sub.id)
                            } else {
                                onOpenSubscription(sub.id)
                            }
                        },
                    )
                }
            }

            item(key = "bottom_fab_spacer") {
                Spacer(modifier = Modifier.height(64.dp))
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun WhatIfSummaryCard(
    state: WhatIfUiState,
    privacyMode: Boolean,
    onFlagSelected: () -> Unit,
    onCancelSelected: () -> Unit,
) {
    val colors = RecuraTheme.colors
    val result = state.result
    val selectedCount = state.selectedIds.size

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.accent.copy(alpha = 0.6f)), RoundedCornerShape(12.dp))
            .background(colors.surfaceLow, RoundedCornerShape(12.dp))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text(
                text = stringResource(R.string.whatif_banner_title),
                style = MaterialTheme.typography.titleMedium,
                color = colors.text,
            )
            if (state.isCalculating || state.isMutating) {
                CircularProgressIndicator(
                    modifier = Modifier.size(16.dp),
                    strokeWidth = 2.dp,
                    color = colors.accent,
                )
            } else if (selectedCount > 0) {
                Text(
                    text = pluralStringResource(R.plurals.whatif_selected_count, selectedCount, selectedCount),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.accent,
                )
            }
        }

        if (selectedCount == 0 || result == null) {
            Text(
                text = stringResource(R.string.whatif_banner_hint),
                style = MaterialTheme.typography.bodySmall,
                color = colors.textSecondary,
            )
        } else {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = stringResource(R.string.whatif_savings_monthly_label),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.textMuted,
                    )
                    Text(
                        text = MoneyFormat.format(result.savingsMonthly, result.baseCurrency, privacyMode),
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.SemiBold,
                        color = colors.accent,
                    )
                }
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = stringResource(R.string.whatif_savings_yearly_label),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.textMuted,
                    )
                    Text(
                        text = MoneyFormat.format(result.savingsYearly, result.baseCurrency, privacyMode),
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.SemiBold,
                        color = colors.accent,
                    )
                }
            }
            Text(
                text = stringResource(
                    R.string.whatif_projected_format,
                    MoneyFormat.format(result.projectedMonthlyTotal, result.baseCurrency, privacyMode),
                    if (privacyMode) "••" else result.savingsPercent.stripTrailingZeros().toPlainString(),
                ),
                style = MaterialTheme.typography.labelMedium,
                color = colors.textSecondary,
            )
            if (result.missingCurrencies.isNotEmpty()) {
                Text(
                    text = stringResource(
                        R.string.dashboard_missing_rates_format,
                        result.missingCurrencies.joinToString(", "),
                    ),
                    style = MaterialTheme.typography.labelSmall,
                    color = colors.warning,
                )
            }
        }

        if (state.isOffline) {
            Text(
                text = stringResource(R.string.action_requires_network),
                style = MaterialTheme.typography.labelMedium,
                color = colors.warning,
            )
        } else if (state.errorMessage != null) {
            Text(
                text = state.errorMessage,
                style = MaterialTheme.typography.labelMedium,
                color = colors.danger,
            )
        }

        when (state.successMessage) {
            BulkActionMessage.Flagged -> Text(
                text = stringResource(R.string.whatif_bulk_flagged_success),
                style = MaterialTheme.typography.labelMedium,
                color = colors.accent,
            )
            BulkActionMessage.Cancelled -> Text(
                text = stringResource(R.string.whatif_bulk_cancelled_success),
                style = MaterialTheme.typography.labelMedium,
                color = colors.accent,
            )
            null -> Unit
        }

        if (selectedCount > 0) {
            FlowRow(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                OutlinedButton(
                    onClick = onFlagSelected,
                    enabled = !state.isMutating,
                    border = BorderStroke(1.dp, colors.warning),
                    shape = RoundedCornerShape(8.dp),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp),
                ) {
                    Text(
                        text = stringResource(R.string.whatif_action_flag_selected),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.warning,
                        maxLines = 1,
                    )
                }
                OutlinedButton(
                    onClick = onCancelSelected,
                    enabled = !state.isMutating,
                    border = BorderStroke(1.dp, colors.danger),
                    shape = RoundedCornerShape(8.dp),
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp),
                ) {
                    Text(
                        text = stringResource(R.string.whatif_action_cancel_selected),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                        maxLines = 1,
                    )
                }
            }
        }
    }
}

@Composable
private fun <T> DropdownFilterChip(
    label: String,
    selected: Boolean,
    items: List<Pair<T?, String>>,
    onSelect: (T?) -> Unit,
) {
    val colors = RecuraTheme.colors
    var expanded by remember { mutableStateOf(false) }

    Box {
        FilterChip(
            selected = selected,
            onClick = { expanded = true },
            label = {
                Text(
                    text = label,
                    style = MaterialTheme.typography.labelMedium,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
            },
            border = BorderStroke(1.dp, if (selected) colors.accent else colors.borderStrong),
            colors = FilterChipDefaults.filterChipColors(
                selectedContainerColor = colors.accentSoft,
                selectedLabelColor = colors.accent,
                containerColor = colors.surface,
                labelColor = colors.textSecondary,
            ),
        )
        DropdownMenu(
            expanded = expanded,
            onDismissRequest = { expanded = false },
            containerColor = colors.surface,
        ) {
            items.forEach { (value, text) ->
                DropdownMenuItem(
                    text = { Text(text = text, color = colors.text) },
                    onClick = {
                        expanded = false
                        onSelect(value)
                    },
                )
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SubscriptionListRow(
    subscription: SubscriptionDto,
    priceChange: PriceChangeSummaryDto?,
    today: LocalDate,
    serverUrl: String,
    privacyMode: Boolean,
    whatIfMode: Boolean,
    isSelectedForWhatIf: Boolean,
    isSelectableForWhatIf: Boolean,
    isQuickActionBusy: Boolean,
    onToggleWhatIf: () -> Unit,
    onConfirmUsageCheck: () -> Unit,
    onToggleFlagged: () -> Unit,
    onClick: () -> Unit,
) {
    val colors = RecuraTheme.colors
    val promoActive = SubscriptionFilter.isPromoActive(subscription, today)
    val effectiveAmount = SubscriptionFilter.effectiveAmount(subscription, today)
    val cycleLabel = formatCycleLabel(subscription.intervalUnit, subscription.intervalCount)
    val isAuditDue = subscription.status.equals("Active", ignoreCase = true) &&
        subscription.nextAuditDate != null &&
        !subscription.nextAuditDate.isAfter(today)
    val showQuickActions = !whatIfMode &&
        !subscription.status.equals("Cancelled", ignoreCase = true) &&
        (subscription.isUnderReview || isAuditDue)

    Column {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .clickable(enabled = !whatIfMode || isSelectableForWhatIf, onClick = onClick)
                .padding(vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            if (whatIfMode) {
                Checkbox(
                    checked = isSelectedForWhatIf,
                    onCheckedChange = { if (isSelectableForWhatIf) onToggleWhatIf() },
                    enabled = isSelectableForWhatIf,
                    colors = CheckboxDefaults.colors(
                        checkedColor = colors.accent,
                        uncheckedColor = colors.borderStrong,
                    ),
                )
                Spacer(modifier = Modifier.width(4.dp))
            }
            ServiceAvatar(
                name = subscription.name,
                icon = subscription.icon,
                serverUrl = serverUrl,
            )
            Spacer(modifier = Modifier.width(12.dp))
            Column(modifier = Modifier.weight(1f)) {
                FlowRow(
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalArrangement = Arrangement.spacedBy(2.dp),
                ) {
                    Text(
                        text = subscription.name,
                        style = MaterialTheme.typography.bodyLarge,
                        color = if (whatIfMode && !isSelectableForWhatIf) colors.textMuted else colors.text,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                    if (priceChange != null) {
                        PriceChangeBadge(percentChange = priceChange.percentChange, privacyMode = privacyMode)
                    }
                    if (subscription.isUnderReview) {
                        StatusTag(text = stringResource(R.string.badge_under_review), color = colors.warning)
                    } else if (isAuditDue) {
                        StatusTag(text = stringResource(R.string.badge_audit_due), color = colors.accent)
                    }
                    if (subscription.cancellationDeadline != null) {
                        val daysToCancel = subscription.cancellationDeadline.toEpochDay() - today.toEpochDay()
                        val tagColor = if (daysToCancel <= 30) colors.warning else colors.textSecondary
                        StatusTag(
                            text = stringResource(
                                R.string.sub_cancel_by_format,
                                formatShortDate(subscription.cancellationDeadline),
                            ),
                            color = tagColor,
                        )
                    }
                }
                if (promoActive && subscription.promoEndsOn != null) {
                    Text(
                        text = stringResource(
                            R.string.promo_until_format,
                            formatShortDate(subscription.promoEndsOn),
                        ),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.warning,
                    )
                } else {
                    Text(
                        text = "$cycleLabel • ${formatShortDate(subscription.nextBillingDate)}",
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.textMuted,
                    )
                }
            }
            Spacer(modifier = Modifier.width(8.dp))
            Column(horizontalAlignment = Alignment.End) {
                Text(
                    text = MoneyFormat.format(effectiveAmount, subscription.currency, privacyMode = privacyMode),
                    style = MaterialTheme.typography.bodyLarge,
                    color = if (whatIfMode && !isSelectableForWhatIf) colors.textMuted else colors.text,
                )
                if (promoActive) {
                    Text(
                        text = MoneyFormat.format(subscription.amount, subscription.currency, privacyMode = privacyMode),
                        style = MaterialTheme.typography.labelSmall.copy(
                            textDecoration = TextDecoration.LineThrough,
                        ),
                        color = colors.textMuted,
                    )
                }
                if (subscription.activeSharesCount > 0 && subscription.ownerAmountOriginal != null) {
                    Text(
                        text = stringResource(
                            R.string.sub_share_owner_format,
                            MoneyFormat.format(
                                subscription.ownerAmountOriginal,
                                subscription.currency,
                                privacyMode = privacyMode,
                            ),
                        ),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.textSecondary,
                    )
                }
            }
        }

        if (showQuickActions) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(bottom = 8.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp, Alignment.End),
            ) {
                OutlinedButton(
                    onClick = onConfirmUsageCheck,
                    enabled = !isQuickActionBusy,
                    border = BorderStroke(1.dp, colors.accent),
                    shape = RoundedCornerShape(8.dp),
                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp),
                ) {
                    Text(
                        text = stringResource(R.string.action_still_using),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.accent,
                        maxLines = 1,
                    )
                }
                OutlinedButton(
                    onClick = onToggleFlagged,
                    enabled = !isQuickActionBusy,
                    border = BorderStroke(1.dp, colors.borderStrong),
                    shape = RoundedCornerShape(8.dp),
                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp),
                ) {
                    Text(
                        text = stringResource(
                            if (subscription.isUnderReview) R.string.action_unflag_review else R.string.action_flag_review,
                        ),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.textSecondary,
                        maxLines = 1,
                    )
                }
            }
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)
    }
}

@Composable
private fun StatusTag(text: String, color: androidx.compose.ui.graphics.Color) {
    Text(
        text = text,
        style = MaterialTheme.typography.labelSmall,
        color = color,
        modifier = Modifier
            .border(1.dp, color.copy(alpha = 0.5f), RoundedCornerShape(6.dp))
            .padding(horizontal = 6.dp, vertical = 2.dp),
    )
}
