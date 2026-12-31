package io.github.mily260.recura.ui.ledger

import androidx.browser.customtabs.CustomTabsIntent
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.unit.dp
import androidx.core.net.toUri
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.CreateManualPaymentRecordRequestDto
import io.github.mily260.recura.data.remote.PaymentRecordDto
import io.github.mily260.recura.data.remote.PricePointDto
import io.github.mily260.recura.data.remote.ShareSplitType
import io.github.mily260.recura.data.remote.SubscriptionDto
import io.github.mily260.recura.data.remote.SubscriptionShareInputDto
import io.github.mily260.recura.data.remote.SubscriptionSharesResponseDto
import io.github.mily260.recura.data.remote.UpdatePaymentRecordRequestDto
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.domain.SubscriptionFilter
import io.github.mily260.recura.ui.theme.RecuraTheme
import java.math.BigDecimal
import java.math.RoundingMode
import java.time.LocalDate

@Composable
fun SubscriptionDetailScreen(
    subscription: SubscriptionDto,
    detailState: DetailUiState,
    serverUrl: String,
    privacyMode: Boolean,
    onEdit: () -> Unit,
    onTogglePauseResume: () -> Unit,
    onConfirmUsageCheck: () -> Unit,
    onToggleFlagged: () -> Unit,
    onMarkSettlementPaid: (String, Boolean) -> Unit,
    onSaveShares: (List<SubscriptionShareInputDto>) -> Unit,
    onCreateManualPayment: (CreateManualPaymentRecordRequestDto) -> Unit,
    onUpdatePaymentRecord: (String, UpdatePaymentRecordRequestDto) -> Unit,
    onDeletePaymentRecord: (String) -> Unit,
    onDeleteConfirmed: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current
    val today = remember { LocalDate.now() }
    val promoActive = SubscriptionFilter.isPromoActive(subscription, today)
    val effectiveAmount = SubscriptionFilter.effectiveAmount(subscription, today)
    val isPaused = subscription.status.equals("Paused", ignoreCase = true)
    var showDeleteConfirm by remember { mutableStateOf(false) }
    var showSharesDialog by remember { mutableStateOf(false) }
    var showAddPaymentDialog by remember { mutableStateOf(false) }
    var editingPaymentRecord by remember { mutableStateOf<PaymentRecordDto?>(null) }
    var deletingPaymentRecord by remember { mutableStateOf<PaymentRecordDto?>(null) }
    var noBrowserError by remember { mutableStateOf(false) }

    if (showSharesDialog) {
        SharesEditorDialog(
            fullAmount = effectiveAmount,
            currency = subscription.currency,
            initialShares = detailState.bundle?.shares?.shares.orEmpty(),
            privacyMode = privacyMode,
            onDismiss = { showSharesDialog = false },
            onSave = { inputs ->
                showSharesDialog = false
                onSaveShares(inputs)
            },
        )
    }

    if (showAddPaymentDialog) {
        ManualPaymentDialog(
            subscriptionId = subscription.id,
            defaultAmount = effectiveAmount,
            defaultCurrency = subscription.currency,
            onDismiss = { showAddPaymentDialog = false },
            onCreate = { req ->
                showAddPaymentDialog = false
                onCreateManualPayment(req)
            },
        )
    }

    editingPaymentRecord?.let { target ->
        EditPaymentRecordDialog(
            record = target,
            onDismiss = { editingPaymentRecord = null },
            onSave = { req ->
                editingPaymentRecord = null
                onUpdatePaymentRecord(target.id, req)
            },
        )
    }

    deletingPaymentRecord?.let { target ->
        AlertDialog(
            onDismissRequest = { deletingPaymentRecord = null },
            containerColor = colors.surface,
            title = {
                Text(stringResource(R.string.payment_delete_confirm_title), color = colors.text)
            },
            text = {
                Text(
                    text = stringResource(
                        R.string.payment_delete_confirm_body,
                        formatMediumDate(target.billingDate),
                    ),
                    color = colors.textSecondary,
                )
            },
            confirmButton = {
                TextButton(
                    onClick = {
                        deletingPaymentRecord = null
                        onDeletePaymentRecord(target.id)
                    },
                ) {
                    Text(stringResource(R.string.action_confirm_delete), color = colors.danger)
                }
            },
            dismissButton = {
                TextButton(onClick = { deletingPaymentRecord = null }) {
                    Text(stringResource(R.string.action_cancel), color = colors.textSecondary)
                }
            },
        )
    }

    if (showDeleteConfirm) {
        AlertDialog(
            onDismissRequest = { showDeleteConfirm = false },
            containerColor = colors.surface,
            title = {
                Text(
                    text = stringResource(R.string.detail_delete_confirm_title),
                    color = colors.text,
                )
            },
            text = {
                Text(
                    text = stringResource(R.string.detail_delete_confirm_body, subscription.name),
                    color = colors.textSecondary,
                )
            },
            confirmButton = {
                TextButton(
                    onClick = {
                        showDeleteConfirm = false
                        onDeleteConfirmed()
                    },
                ) {
                    Text(
                        text = stringResource(R.string.action_confirm_delete),
                        color = colors.danger,
                    )
                }
            },
            dismissButton = {
                TextButton(onClick = { showDeleteConfirm = false }) {
                    Text(
                        text = stringResource(R.string.action_cancel),
                        color = colors.textSecondary,
                    )
                }
            },
        )
    }

    LazyColumn(
        modifier = modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        item(key = "header") {
            Row(verticalAlignment = Alignment.CenterVertically) {
                ServiceAvatar(
                    name = subscription.name,
                    icon = subscription.icon,
                    serverUrl = serverUrl,
                    size = 48.dp,
                )
                Spacer(modifier = Modifier.width(14.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = subscription.name,
                        style = MaterialTheme.typography.headlineSmall,
                        color = colors.text,
                    )
                    Spacer(modifier = Modifier.height(2.dp))
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        Text(
                            text = formatStatusLabel(subscription.status),
                            style = MaterialTheme.typography.labelMedium,
                            color = if (isPaused) colors.warning else colors.accent,
                        )
                        if (subscription.isUnderReview) {
                            Text(
                                text = stringResource(R.string.badge_under_review),
                                style = MaterialTheme.typography.labelSmall,
                                color = colors.warning,
                                modifier = Modifier
                                    .border(1.dp, colors.warning.copy(alpha = 0.5f), RoundedCornerShape(6.dp))
                                    .padding(horizontal = 6.dp, vertical = 2.dp),
                            )
                        }
                        if (subscription.categoryName != null) {
                            Box(
                                modifier = Modifier
                                    .size(7.dp)
                                    .background(
                                        parseHexColor(subscription.categoryColorHex, colors.accent),
                                        CircleShape,
                                    ),
                            )
                            Text(
                                text = subscription.categoryName,
                                style = MaterialTheme.typography.labelMedium,
                                color = colors.textSecondary,
                            )
                        }
                    }
                }
            }
        }

        item(key = "price_hero") {
            Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Row(verticalAlignment = Alignment.Bottom) {
                    Text(
                        text = MoneyFormat.format(effectiveAmount, subscription.currency, privacyMode = privacyMode),
                        style = MaterialTheme.typography.displaySmall,
                        color = colors.text,
                    )
                    Spacer(modifier = Modifier.width(8.dp))
                    Text(
                        text = formatCycleLabel(subscription.intervalUnit, subscription.intervalCount),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.textSecondary,
                        modifier = Modifier.padding(bottom = 6.dp),
                    )
                }
                if (promoActive && subscription.promoEndsOn != null) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        Text(
                            text = stringResource(
                                R.string.detail_promo_active_format,
                                formatMediumDate(subscription.promoEndsOn),
                                MoneyFormat.format(subscription.amount, subscription.currency, privacyMode = privacyMode),
                            ),
                            style = MaterialTheme.typography.labelMedium,
                            color = colors.warning,
                        )
                    }
                }
            }
        }

        item(key = "metadata_divider") {
            HorizontalDivider(thickness = 1.dp, color = colors.border)
        }

        item(key = "metadata") {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                MetadataRow(
                    label = stringResource(R.string.detail_next_billing_label),
                    value = formatMediumDate(subscription.nextBillingDate),
                )
                if (subscription.trialEndDate != null) {
                    MetadataRow(
                        label = stringResource(R.string.detail_trial_ends_label),
                        value = formatMediumDate(subscription.trialEndDate),
                    )
                }
                if (subscription.paymentMethodName != null) {
                    MetadataRow(
                        label = stringResource(R.string.detail_payment_method_label),
                        value = subscription.paymentMethodName,
                    )
                }
                MetadataRow(
                    label = stringResource(R.string.detail_reminder_label),
                    value = pluralStringResource(
                        R.plurals.detail_reminder_days,
                        subscription.notifyDaysBefore,
                        subscription.notifyDaysBefore,
                    ),
                )
                if (subscription.auditIntervalMonths != null) {
                    MetadataRow(
                        label = stringResource(R.string.detail_audit_cycle_label),
                        value = pluralStringResource(
                            R.plurals.form_audit_cycle_months,
                            subscription.auditIntervalMonths,
                            subscription.auditIntervalMonths,
                        ),
                    )
                }
                if (subscription.nextAuditDate != null) {
                    MetadataRow(
                        label = stringResource(R.string.detail_next_audit_label),
                        value = formatMediumDate(subscription.nextAuditDate),
                    )
                }
                if (subscription.contractEndDate != null) {
                    MetadataRow(
                        label = stringResource(R.string.detail_contract_end_label),
                        value = formatMediumDate(subscription.contractEndDate),
                    )
                }
                if (subscription.noticePeriodDays != null) {
                    MetadataRow(
                        label = stringResource(R.string.detail_notice_period_label),
                        value = pluralStringResource(
                            R.plurals.detail_notice_days,
                            subscription.noticePeriodDays,
                            subscription.noticePeriodDays,
                        ),
                    )
                }
                if (subscription.autoRenewMonths != null) {
                    MetadataRow(
                        label = stringResource(R.string.detail_auto_renew_label),
                        value = pluralStringResource(
                            R.plurals.form_audit_cycle_months,
                            subscription.autoRenewMonths,
                            subscription.autoRenewMonths,
                        ),
                    )
                }
                if (subscription.cancellationDeadline != null) {
                    MetadataRow(
                        label = stringResource(R.string.detail_cancellation_deadline_label),
                        value = formatMediumDate(subscription.cancellationDeadline),
                    )
                }
                if (!subscription.notes.isNullOrBlank()) {
                    Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        Text(
                            text = stringResource(R.string.detail_notes_label),
                            style = MaterialTheme.typography.labelMedium,
                            color = colors.textMuted,
                        )
                        Text(
                            text = subscription.notes,
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.textSecondary,
                        )
                    }
                }
            }
        }

        if (detailState.actionErrorOffline) {
            item(key = "action_offline_err") {
                Text(
                    text = stringResource(R.string.action_requires_network),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.warning,
                )
            }
        } else if (detailState.actionErrorMessage != null) {
            item(key = "action_err") {
                Text(
                    text = detailState.actionErrorMessage,
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.danger,
                )
            }
        }

        if (noBrowserError) {
            item(key = "no_browser_err") {
                Text(
                    text = stringResource(R.string.error_no_browser),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.danger,
                )
            }
        }

        item(key = "actions") {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                val cancelUrl = subscription.cancelUrl?.trim()
                if (!cancelUrl.isNullOrEmpty() &&
                    (cancelUrl.startsWith("https://", ignoreCase = true) || cancelUrl.startsWith("http://", ignoreCase = true))
                ) {
                    OutlinedButton(
                        onClick = {
                            val launched = runCatching {
                                CustomTabsIntent.Builder()
                                    .setShowTitle(true)
                                    .build()
                                    .launchUrl(context, cancelUrl.toUri())
                            }.isSuccess
                            noBrowserError = !launched
                        },
                        border = BorderStroke(1.dp, colors.borderStrong),
                        shape = RoundedCornerShape(10.dp),
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(48.dp),
                    ) {
                        Text(
                            text = stringResource(R.string.detail_open_cancel_url),
                            color = colors.text,
                        )
                    }
                }

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    OutlinedButton(
                        onClick = onEdit,
                        enabled = !detailState.isMutating,
                        border = BorderStroke(1.dp, colors.accent),
                        shape = RoundedCornerShape(10.dp),
                        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                        modifier = Modifier
                            .weight(1f)
                            .height(48.dp),
                    ) {
                        Text(
                            text = stringResource(R.string.detail_action_edit),
                            color = colors.accent,
                            maxLines = 1,
                            softWrap = false,
                        )
                    }
                    OutlinedButton(
                        onClick = onTogglePauseResume,
                        enabled = !detailState.isMutating,
                        border = BorderStroke(1.dp, colors.borderStrong),
                        shape = RoundedCornerShape(10.dp),
                        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                        modifier = Modifier
                            .weight(1f)
                            .height(48.dp),
                    ) {
                        Text(
                            text = stringResource(
                                if (isPaused) R.string.detail_action_resume else R.string.detail_action_pause,
                            ),
                            color = colors.text,
                            maxLines = 1,
                            softWrap = false,
                        )
                    }
                }

                if (!subscription.status.equals("Cancelled", ignoreCase = true)) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(10.dp),
                    ) {
                        OutlinedButton(
                            onClick = onConfirmUsageCheck,
                            enabled = !detailState.isMutating,
                            border = BorderStroke(1.dp, colors.accent),
                            shape = RoundedCornerShape(10.dp),
                            contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                            modifier = Modifier
                                .weight(1f)
                                .height(48.dp),
                        ) {
                            Text(
                                text = stringResource(R.string.action_still_using),
                                color = colors.accent,
                                maxLines = 1,
                                softWrap = false,
                            )
                        }
                        OutlinedButton(
                            onClick = onToggleFlagged,
                            enabled = !detailState.isMutating,
                            border = BorderStroke(
                                1.dp,
                                if (subscription.isUnderReview) colors.warning else colors.borderStrong,
                            ),
                            shape = RoundedCornerShape(10.dp),
                            contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
                            modifier = Modifier
                                .weight(1f)
                                .height(48.dp),
                        ) {
                            Text(
                                text = stringResource(
                                    if (subscription.isUnderReview) {
                                        R.string.action_unflag_review
                                    } else {
                                        R.string.action_flag_review
                                    },
                                ),
                                color = if (subscription.isUnderReview) colors.warning else colors.text,
                                maxLines = 1,
                                softWrap = false,
                            )
                        }
                    }
                }

                OutlinedButton(
                    onClick = { showDeleteConfirm = true },
                    enabled = !detailState.isMutating,
                    border = BorderStroke(1.dp, colors.danger),
                    shape = RoundedCornerShape(10.dp),
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(48.dp),
                ) {
                    Text(
                        text = stringResource(R.string.detail_action_delete),
                        color = colors.danger,
                        maxLines = 1,
                        softWrap = false,
                    )
                }
            }
        }

        item(key = "shares_divider") {
            HorizontalDivider(thickness = 1.dp, color = colors.border)
        }

        item(key = "shares_section") {
            CostSplittingCard(
                sharesResponse = detailState.bundle?.shares,
                isLoading = detailState.isLoading,
                isMutating = detailState.isMutating,
                privacyMode = privacyMode,
                onManageClick = { showSharesDialog = true },
            )
        }

        item(key = "history_divider") {
            HorizontalDivider(thickness = 1.dp, color = colors.border)
        }

        item(key = "price_history_section") {
            val bundle = detailState.bundle
            val history = bundle?.priceHistory
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Text(
                    text = stringResource(R.string.detail_price_history_title),
                    style = MaterialTheme.typography.titleMedium,
                    color = colors.text,
                )

                when {
                    detailState.isLoading -> {
                        CircularProgressIndicator(
                            modifier = Modifier.size(22.dp),
                            strokeWidth = 2.dp,
                            color = colors.accent,
                        )
                    }
                    bundle?.isOffline == true -> {
                        Text(
                            text = stringResource(R.string.detail_price_history_offline),
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.textMuted,
                        )
                    }
                    history == null || history.paymentCount == 0 -> {
                        Text(
                            text = stringResource(R.string.detail_price_history_empty),
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.textMuted,
                        )
                    }
                    else -> {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.Bottom,
                        ) {
                            Column {
                                Text(
                                    text = stringResource(R.string.detail_lifetime_spend_label),
                                    style = MaterialTheme.typography.labelMedium,
                                    color = colors.textMuted,
                                )
                                Text(
                                    text = MoneyFormat.format(
                                        history.lifetimeSpendBase,
                                        history.baseCurrency,
                                        privacyMode = privacyMode,
                                    ),
                                    style = MaterialTheme.typography.headlineSmall,
                                    color = colors.text,
                                )
                            }
                            Column(horizontalAlignment = Alignment.End) {
                                if (history.latestChange != null) {
                                    PriceChangeBadge(
                                        percentChange = history.latestChange.percentChange,
                                        privacyMode = privacyMode,
                                    )
                                    Spacer(modifier = Modifier.height(4.dp))
                                }
                                Text(
                                    text = pluralStringResource(
                                        R.plurals.detail_payments_count,
                                        history.paymentCount,
                                        history.paymentCount,
                                    ),
                                    style = MaterialTheme.typography.labelMedium,
                                    color = colors.textMuted,
                                )
                            }
                        }

                        if (history.points.size >= 2) {
                            PriceHistoryChart(
                                points = history.points,
                                privacyMode = privacyMode,
                            )
                        }
                    }
                }
            }
        }

        val records = detailState.bundle?.paymentRecords.orEmpty()
        item(key = "records_header") {
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween,
            ) {
                Text(
                    text = stringResource(R.string.detail_payment_records_title),
                    style = MaterialTheme.typography.titleMedium,
                    color = colors.text,
                    modifier = Modifier.weight(1f),
                )
                OutlinedButton(
                    onClick = { showAddPaymentDialog = true },
                    enabled = !detailState.isMutating,
                    border = BorderStroke(1.dp, colors.accent),
                    shape = RoundedCornerShape(8.dp),
                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp),
                ) {
                    Text(
                        text = stringResource(R.string.payment_add_button),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.accent,
                        maxLines = 1,
                    )
                }
            }
        }
        if (records.isNotEmpty()) {
            items(
                items = records,
                key = { it.id },
            ) { record ->
                PaymentRecordRow(
                    record = record,
                    privacyMode = privacyMode,
                    isMutating = detailState.isMutating,
                    onToggleSettlementPaid = onMarkSettlementPaid,
                    onEdit = { editingPaymentRecord = record },
                    onDelete = { deletingPaymentRecord = record },
                )
            }
        }

        item(key = "detail_bottom_spacer") {
            Spacer(modifier = Modifier.height(24.dp))
        }
    }
}

@Composable
private fun MetadataRow(label: String, value: String) {
    val colors = RecuraTheme.colors
    Row(
        modifier = Modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.SpaceBetween,
    ) {
        Text(
            text = label,
            style = MaterialTheme.typography.bodyMedium,
            color = colors.textMuted,
        )
        Text(
            text = value,
            style = MaterialTheme.typography.bodyMedium,
            color = colors.text,
        )
    }
}

@Composable
private fun PriceHistoryChart(
    points: List<PricePointDto>,
    privacyMode: Boolean,
) {
    val colors = RecuraTheme.colors
    val minVal = points.minOf { it.amountOriginal }
    val maxVal = points.maxOf { it.amountOriginal }
    val currency = points.last().currencyOriginal

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Text(
                text = MoneyFormat.format(minVal, currency, privacyMode = privacyMode),
                style = MaterialTheme.typography.labelSmall,
                color = colors.textMuted,
            )
            Text(
                text = MoneyFormat.format(maxVal, currency, privacyMode = privacyMode),
                style = MaterialTheme.typography.labelSmall,
                color = colors.textMuted,
            )
        }

        val lineColor = colors.accent
        val gridColor = colors.border
        Canvas(
            modifier = Modifier
                .fillMaxWidth()
                .height(96.dp),
        ) {
            val w = size.width
            val h = size.height
            val padY = 10.dp.toPx()
            val usableH = (h - padY * 2f).coerceAtLeast(1f)
            val span = (maxVal - minVal)

            drawLine(gridColor, Offset(0f, padY), Offset(w, padY), strokeWidth = 1.dp.toPx())
            drawLine(gridColor, Offset(0f, h - padY), Offset(w, h - padY), strokeWidth = 1.dp.toPx())

            val coords = points.mapIndexed { idx, p ->
                val x = if (points.size == 1) w / 2f else w * idx.toFloat() / (points.size - 1).toFloat()
                val normalized = if (span == BigDecimal.ZERO) {
                    0.5f
                } else {
                    (p.amountOriginal - minVal)
                        .divide(span, 4, RoundingMode.HALF_UP)
                        .toPlainString()
                        .toFloat()
                        .coerceIn(0f, 1f)
                }
                val y = (h - padY) - normalized * usableH
                Offset(x, y)
            }

            val path = Path().apply {
                coords.forEachIndexed { idx, pt ->
                    if (idx == 0) moveTo(pt.x, pt.y) else lineTo(pt.x, pt.y)
                }
            }
            drawPath(
                path = path,
                color = lineColor,
                style = Stroke(width = 2.dp.toPx(), cap = StrokeCap.Round, join = StrokeJoin.Round),
            )
            coords.forEach { pt ->
                drawCircle(color = lineColor, radius = 3.5.dp.toPx(), center = pt)
            }
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Text(
                text = formatShortDate(points.first().billingDate),
                style = MaterialTheme.typography.labelSmall,
                color = colors.textMuted,
            )
            Text(
                text = formatShortDate(points.last().billingDate),
                style = MaterialTheme.typography.labelSmall,
                color = colors.textMuted,
            )
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun CostSplittingCard(
    sharesResponse: SubscriptionSharesResponseDto?,
    isLoading: Boolean,
    isMutating: Boolean,
    privacyMode: Boolean,
    onManageClick: () -> Unit,
) {
    val colors = RecuraTheme.colors
    Column(
        modifier = Modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Text(
                text = stringResource(R.string.shares_title),
                style = MaterialTheme.typography.titleMedium,
                color = colors.text,
                modifier = Modifier.weight(1f),
            )
            OutlinedButton(
                onClick = onManageClick,
                enabled = !isLoading && !isMutating,
                border = BorderStroke(1.dp, colors.borderStrong),
                shape = RoundedCornerShape(8.dp),
                contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp),
            ) {
                Text(
                    text = stringResource(R.string.shares_manage_button),
                    style = MaterialTheme.typography.labelSmall,
                    color = colors.text,
                    maxLines = 1,
                )
            }
        }

        if (sharesResponse == null || sharesResponse.shares.isEmpty()) {
            Text(
                text = stringResource(R.string.shares_empty),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.textMuted,
            )
        } else {
            Text(
                text = stringResource(
                    R.string.shares_owner_row_format,
                    MoneyFormat.format(sharesResponse.ownerAmountOriginal, sharesResponse.currency, privacyMode),
                    MoneyFormat.format(sharesResponse.fullAmountOriginal, sharesResponse.currency, privacyMode),
                ),
                style = MaterialTheme.typography.labelLarge,
                color = colors.text,
            )
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                sharesResponse.shares.forEach { share ->
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(8.dp))
                            .background(colors.surfaceLow, RoundedCornerShape(8.dp))
                            .padding(horizontal = 12.dp, vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween,
                    ) {
                        Column(
                            modifier = Modifier.weight(1f),
                            verticalArrangement = Arrangement.spacedBy(2.dp),
                        ) {
                            FlowRow(
                                horizontalArrangement = Arrangement.spacedBy(6.dp),
                                verticalArrangement = Arrangement.spacedBy(2.dp),
                            ) {
                                Text(
                                    text = share.participantName,
                                    style = MaterialTheme.typography.bodyMedium,
                                    color = if (share.isActive) colors.text else colors.textMuted,
                                )
                                if (!share.isActive) {
                                    SmallTag(stringResource(R.string.shares_inactive_badge), colors.textMuted)
                                }
                            }
                            val ruleText = when (share.splitType) {
                                ShareSplitType.Equal -> stringResource(R.string.shares_split_equal)
                                ShareSplitType.FixedAmount -> MoneyFormat.format(
                                    share.splitValue,
                                    sharesResponse.currency,
                                    privacyMode = privacyMode,
                                )
                                ShareSplitType.Percentage -> if (privacyMode) {
                                    "••%"
                                } else {
                                    "${share.splitValue.stripTrailingZeros().toPlainString()}%"
                                }
                            }
                            val detailText = if (!share.participantEmail.isNullOrBlank()) {
                                "$ruleText • ${share.participantEmail}"
                            } else {
                                ruleText
                            }
                            Text(
                                text = detailText,
                                style = MaterialTheme.typography.labelSmall,
                                color = colors.textMuted,
                            )
                        }
                        Spacer(modifier = Modifier.width(8.dp))
                        Text(
                            text = MoneyFormat.format(
                                share.calculatedAmountOriginal,
                                sharesResponse.currency,
                                privacyMode = privacyMode,
                            ),
                            style = MaterialTheme.typography.bodyMedium,
                            color = colors.textSecondary,
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun SmallTag(text: String, color: androidx.compose.ui.graphics.Color) {
    Text(
        text = text,
        style = MaterialTheme.typography.labelSmall,
        color = color,
        modifier = Modifier
            .border(1.dp, color.copy(alpha = 0.5f), RoundedCornerShape(6.dp))
            .padding(horizontal = 6.dp, vertical = 1.dp),
    )
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun PaymentRecordRow(
    record: PaymentRecordDto,
    privacyMode: Boolean,
    isMutating: Boolean,
    onToggleSettlementPaid: (String, Boolean) -> Unit,
    onEdit: () -> Unit,
    onDelete: () -> Unit,
) {
    val colors = RecuraTheme.colors
    val sameCurrency = record.currencyOriginal.equals(record.currencyBase, ignoreCase = true)

    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(top = 8.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.Top,
        ) {
            Column(
                modifier = Modifier.weight(1f),
                verticalArrangement = Arrangement.spacedBy(4.dp),
            ) {
                Text(
                    text = formatMediumDate(record.billingDate),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textSecondary,
                )
                if (record.isManualEntry || record.isManualOverride || record.isRefunded) {
                    FlowRow(
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        verticalArrangement = Arrangement.spacedBy(4.dp),
                    ) {
                        if (record.isManualEntry) {
                            SmallTag(stringResource(R.string.payment_badge_manual), colors.accent)
                        }
                        if (record.isManualOverride) {
                            SmallTag(stringResource(R.string.payment_badge_overridden), colors.warning)
                        }
                        if (record.isRefunded) {
                            SmallTag(stringResource(R.string.payment_badge_refunded), colors.danger)
                        }
                    }
                }
            }
            Column(horizontalAlignment = Alignment.End) {
                Text(
                    text = MoneyFormat.format(record.amountOriginal, record.currencyOriginal, privacyMode = privacyMode),
                    style = MaterialTheme.typography.bodyMedium.copy(
                        textDecoration = if (record.isRefunded && record.refundedAmountBase == null) {
                            TextDecoration.LineThrough
                        } else {
                            TextDecoration.None
                        },
                    ),
                    color = colors.text,
                )
                if (!sameCurrency) {
                    Text(
                        text = MoneyFormat.format(record.amountBase, record.currencyBase, privacyMode = privacyMode),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.textMuted,
                    )
                }
                if (record.isRefunded) {
                    Text(
                        text = stringResource(
                            R.string.payment_net_format,
                            MoneyFormat.format(record.netAmountBase, record.currencyBase, privacyMode = privacyMode),
                        ),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.danger,
                    )
                }
            }
        }

        if (!record.notes.isNullOrBlank()) {
            Text(
                text = record.notes,
                style = MaterialTheme.typography.labelSmall,
                color = colors.textMuted,
            )
        }

        if (record.settlements.isNotEmpty()) {
            FlowRow(
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalArrangement = Arrangement.spacedBy(4.dp),
            ) {
                record.settlements.forEach { s ->
                    val stateText = stringResource(
                        if (s.isPaid) R.string.payment_settlement_paid_state else R.string.payment_settlement_unpaid_state,
                    )
                    FilterChip(
                        selected = s.isPaid,
                        onClick = { onToggleSettlementPaid(s.id, !s.isPaid) },
                        enabled = !isMutating,
                        label = {
                            Text(
                                text = "${s.participantName} • ${
                                    MoneyFormat.format(s.amountOriginal, s.currencyOriginal, privacyMode = privacyMode)
                                } ($stateText)",
                                style = MaterialTheme.typography.labelSmall,
                            )
                        },
                        border = BorderStroke(
                            1.dp,
                            if (s.isPaid) colors.accent else colors.warning.copy(alpha = 0.7f),
                        ),
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = colors.accentSoft,
                            selectedLabelColor = colors.accent,
                            containerColor = colors.surface,
                            labelColor = colors.warning,
                        ),
                    )
                }
            }
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(8.dp, Alignment.End),
        ) {
            TextButton(
                onClick = onEdit,
                enabled = !isMutating,
                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp),
            ) {
                Text(
                    text = stringResource(R.string.detail_action_edit),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.accent,
                )
            }
            if (record.isManualEntry) {
                TextButton(
                    onClick = onDelete,
                    enabled = !isMutating,
                    contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp),
                ) {
                    Text(
                        text = stringResource(R.string.detail_action_delete),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)
    }
}
