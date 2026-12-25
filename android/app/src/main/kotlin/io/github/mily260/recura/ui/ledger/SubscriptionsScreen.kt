package io.github.mily260.recura.ui.ledger

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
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
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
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
    onSortChange: (SubscriptionSort) -> Unit,
    onOpenSubscription: (String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val today = remember { LocalDate.now() }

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

            item(key = "search_bar") {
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
                    modifier = Modifier.fillMaxWidth(),
                )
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
                    statuses.forEach { (statusValue, labelRes) ->
                        val selected = state.filter.status == statusValue
                        FilterChip(
                            selected = selected,
                            onClick = { onStatusFilterChange(statusValue) },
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
                    // Category dropdown chip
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

                    // Payment method dropdown chip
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

                    // Currency dropdown chip
                    if (state.availableCurrencies.size > 1) {
                        DropdownFilterChip(
                            label = state.filter.currency ?: stringResource(R.string.filter_currency),
                            selected = state.filter.currency != null,
                            items = listOf(null to stringResource(R.string.subscriptions_filter_all)) +
                                state.availableCurrencies.map { it to it },
                            onSelect = onCurrencyFilterChange,
                        )
                    }

                    // Sort dropdown chip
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
                    SubscriptionListRow(
                        subscription = sub,
                        priceChange = state.priceChangeBySubscriptionId[sub.id],
                        today = today,
                        serverUrl = serverUrl,
                        privacyMode = privacyMode,
                        onClick = { onOpenSubscription(sub.id) },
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

@Composable
private fun SubscriptionListRow(
    subscription: SubscriptionDto,
    priceChange: PriceChangeSummaryDto?,
    today: LocalDate,
    serverUrl: String,
    privacyMode: Boolean,
    onClick: () -> Unit,
) {
    val colors = RecuraTheme.colors
    val promoActive = SubscriptionFilter.isPromoActive(subscription, today)
    val effectiveAmount = SubscriptionFilter.effectiveAmount(subscription, today)
    val cycleLabel = formatCycleLabel(subscription.intervalUnit, subscription.intervalCount)

    Column {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .clickable(onClick = onClick)
                .padding(vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            ServiceAvatar(
                name = subscription.name,
                icon = subscription.icon,
                serverUrl = serverUrl,
            )
            Spacer(modifier = Modifier.width(12.dp))
            Column(modifier = Modifier.weight(1f)) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                ) {
                    Text(
                        text = subscription.name,
                        style = MaterialTheme.typography.bodyLarge,
                        color = colors.text,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f, fill = false),
                    )
                    if (priceChange != null) {
                        PriceChangeBadge(percentChange = priceChange.percentChange)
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
                    color = colors.text,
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
            }
        }
        HorizontalDivider(thickness = 1.dp, color = colors.border)
    }
}
