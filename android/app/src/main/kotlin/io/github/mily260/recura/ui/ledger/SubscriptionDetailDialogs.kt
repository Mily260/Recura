package io.github.mily260.recura.ui.ledger

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.CreateManualPaymentRecordRequestDto
import io.github.mily260.recura.data.remote.PaymentRecordDto
import io.github.mily260.recura.data.remote.ShareSplitType
import io.github.mily260.recura.data.remote.SubscriptionShareDto
import io.github.mily260.recura.data.remote.SubscriptionShareInputDto
import io.github.mily260.recura.data.remote.UpdatePaymentRecordRequestDto
import io.github.mily260.recura.domain.FinanceHelpers
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.domain.ShareValidationError
import io.github.mily260.recura.domain.SubscriptionFormValidator
import io.github.mily260.recura.ui.theme.RecuraTheme
import java.math.BigDecimal
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneOffset
import java.util.Locale

private class EditableShareDraft(
    name: String = "",
    email: String = "",
    splitType: ShareSplitType = ShareSplitType.Equal,
    splitValue: String = "",
    isActive: Boolean = true,
) {
    var name by mutableStateOf(name)
    var email by mutableStateOf(email)
    var splitType by mutableStateOf(splitType)
    var splitValue by mutableStateOf(splitValue)
    var isActive by mutableStateOf(isActive)
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun SharesEditorDialog(
    fullAmount: BigDecimal,
    currency: String,
    initialShares: List<SubscriptionShareDto>,
    privacyMode: Boolean,
    onDismiss: () -> Unit,
    onSave: (List<SubscriptionShareInputDto>) -> Unit,
) {
    val colors = RecuraTheme.colors
    val drafts = remember(initialShares) {
        mutableStateListOf<EditableShareDraft>().apply {
            initialShares.forEach { s ->
                add(
                    EditableShareDraft(
                        name = s.participantName,
                        email = s.participantEmail.orEmpty(),
                        splitType = s.splitType,
                        splitValue = if (s.splitType == ShareSplitType.Equal) "" else s.splitValue.toPlainString(),
                        isActive = s.isActive,
                    ),
                )
            }
        }
    }
    var errorRes by remember { mutableStateOf<Int?>(null) }

    val previewInputs = drafts.map { d ->
        val parsedVal = if (d.splitType == ShareSplitType.Equal) {
            BigDecimal.ZERO
        } else {
            SubscriptionFormValidator.parseMoney(d.splitValue) ?: BigDecimal.ZERO
        }
        SubscriptionShareInputDto(
            participantName = d.name,
            participantEmail = d.email.trim().ifEmpty { null },
            splitType = d.splitType,
            splitValue = parsedVal,
            isActive = d.isActive,
        )
    }
    val ownerPreview = FinanceHelpers.computeOwnerSharePreview(fullAmount, previewInputs)

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = {
            Text(
                text = stringResource(R.string.shares_dialog_title),
                color = colors.text,
            )
        },
        text = {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .heightIn(max = 420.dp)
                    .verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(12.dp),
            ) {
                Text(
                    text = stringResource(
                        R.string.shares_preview_owner_format,
                        MoneyFormat.format(ownerPreview, currency, privacyMode = privacyMode),
                    ),
                    style = MaterialTheme.typography.labelLarge,
                    color = colors.text,
                )

                drafts.forEachIndexed { index, draft ->
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
                            .padding(10.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        OutlinedTextField(
                            value = draft.name,
                            onValueChange = {
                                draft.name = it
                                errorRes = null
                            },
                            label = { Text(stringResource(R.string.shares_participant_name_label)) },
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth(),
                        )
                        OutlinedTextField(
                            value = draft.email,
                            onValueChange = {
                                draft.email = it
                                errorRes = null
                            },
                            label = { Text(stringResource(R.string.shares_participant_email_label)) },
                            singleLine = true,
                            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Email),
                            modifier = Modifier.fillMaxWidth(),
                        )
                        FlowRow(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                            verticalArrangement = Arrangement.spacedBy(4.dp),
                        ) {
                            listOf(
                                ShareSplitType.Equal to R.string.shares_split_equal,
                                ShareSplitType.FixedAmount to R.string.shares_split_fixed,
                                ShareSplitType.Percentage to R.string.shares_split_percent,
                            ).forEach { (type, labelRes) ->
                                val selected = draft.splitType == type
                                FilterChip(
                                    selected = selected,
                                    onClick = {
                                        draft.splitType = type
                                        errorRes = null
                                    },
                                    label = {
                                        Text(
                                            text = stringResource(labelRes),
                                            style = MaterialTheme.typography.labelSmall,
                                        )
                                    },
                                    border = BorderStroke(1.dp, if (selected) colors.accent else colors.borderStrong),
                                    colors = FilterChipDefaults.filterChipColors(
                                        selectedContainerColor = colors.accentSoft,
                                        selectedLabelColor = colors.accent,
                                    ),
                                )
                            }
                        }
                        if (draft.splitType != ShareSplitType.Equal) {
                            val valueLabelRes = if (draft.splitType == ShareSplitType.Percentage) {
                                R.string.shares_split_value_percent_label
                            } else {
                                R.string.shares_split_value_fixed_label
                            }
                            OutlinedTextField(
                                value = draft.splitValue,
                                onValueChange = {
                                    draft.splitValue = it
                                    errorRes = null
                                },
                                label = { Text(stringResource(valueLabelRes)) },
                                singleLine = true,
                                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                                modifier = Modifier.fillMaxWidth(),
                            )
                        }
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.SpaceBetween,
                        ) {
                            Text(
                                text = stringResource(R.string.shares_active_label),
                                style = MaterialTheme.typography.bodySmall,
                                color = colors.textSecondary,
                                modifier = Modifier.weight(1f),
                            )
                            Switch(
                                checked = draft.isActive,
                                onCheckedChange = {
                                    draft.isActive = it
                                    errorRes = null
                                },
                                colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
                            )
                        }
                        TextButton(
                            onClick = {
                                drafts.removeAt(index)
                                errorRes = null
                            },
                        ) {
                            Text(
                                text = stringResource(R.string.shares_remove_participant),
                                color = colors.danger,
                            )
                        }
                    }
                }

                OutlinedButton(
                    onClick = {
                        drafts.add(EditableShareDraft())
                        errorRes = null
                    },
                    border = BorderStroke(1.dp, colors.borderStrong),
                    shape = RoundedCornerShape(8.dp),
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Text(
                        text = stringResource(R.string.shares_add_participant),
                        color = colors.text,
                    )
                }

                if (errorRes != null) {
                    Text(
                        text = stringResource(errorRes!!),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    val inputs = mutableListOf<SubscriptionShareInputDto>()
                    for (d in drafts) {
                        val parsedVal = if (d.splitType == ShareSplitType.Equal) {
                            BigDecimal.ZERO
                        } else {
                            val v = SubscriptionFormValidator.parseMoney(d.splitValue)
                            if (v == null) {
                                errorRes = if (d.splitType == ShareSplitType.Percentage) {
                                    R.string.shares_error_percent
                                } else {
                                    R.string.shares_error_fixed
                                }
                                return@TextButton
                            }
                            v
                        }
                        inputs += SubscriptionShareInputDto(
                            participantName = d.name.trim(),
                            participantEmail = d.email.trim().ifEmpty { null },
                            splitType = d.splitType,
                            splitValue = parsedVal,
                            isActive = d.isActive,
                        )
                    }
                    when (FinanceHelpers.validateShareInputs(fullAmount, inputs)) {
                        ShareValidationError.NameRequired -> errorRes = R.string.shares_error_name
                        ShareValidationError.InvalidEmail -> errorRes = R.string.shares_error_email
                        ShareValidationError.InvalidPercentage -> errorRes = R.string.shares_error_percent
                        ShareValidationError.InvalidFixedAmount -> errorRes = R.string.shares_error_fixed
                        ShareValidationError.TotalPercentageExceeded -> errorRes = R.string.shares_error_total_percent
                        ShareValidationError.CombinedSharesExceeded -> errorRes = R.string.shares_error_combined
                        null -> onSave(inputs)
                    }
                },
            ) {
                Text(stringResource(R.string.action_save), color = colors.accent)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text(stringResource(R.string.action_cancel), color = colors.textSecondary)
            }
        },
    )
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun ManualPaymentDialog(
    subscriptionId: String,
    defaultAmount: BigDecimal,
    defaultCurrency: String,
    onDismiss: () -> Unit,
    onCreate: (CreateManualPaymentRecordRequestDto) -> Unit,
) {
    val colors = RecuraTheme.colors
    var billingDate by remember { mutableStateOf(LocalDate.now()) }
    var showDatePicker by remember { mutableStateOf(false) }
    var amountInput by remember { mutableStateOf(defaultAmount.toPlainString()) }
    var currencyInput by remember { mutableStateOf(defaultCurrency) }
    var fxRateInput by remember { mutableStateOf("") }
    var amountBaseInput by remember { mutableStateOf("") }
    var notesInput by remember { mutableStateOf("") }
    var errorRes by remember { mutableStateOf<Int?>(null) }

    if (showDatePicker) {
        val pickerState = rememberDatePickerState(
            initialSelectedDateMillis = billingDate.atStartOfDay(ZoneOffset.UTC).toInstant().toEpochMilli(),
        )
        DatePickerDialog(
            onDismissRequest = { showDatePicker = false },
            confirmButton = {
                TextButton(
                    onClick = {
                        pickerState.selectedDateMillis?.let { millis ->
                            billingDate = Instant.ofEpochMilli(millis).atZone(ZoneOffset.UTC).toLocalDate()
                        }
                        showDatePicker = false
                    },
                ) {
                    Text(stringResource(R.string.action_ok), color = colors.accent)
                }
            },
            dismissButton = {
                TextButton(onClick = { showDatePicker = false }) {
                    Text(stringResource(R.string.action_cancel), color = colors.textSecondary)
                }
            },
        ) {
            DatePicker(state = pickerState)
        }
    }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = {
            Text(stringResource(R.string.payment_manual_title), color = colors.text)
        },
        text = {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .heightIn(max = 420.dp)
                    .verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween,
                ) {
                    Text(
                        text = stringResource(R.string.payment_billing_date_label),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.textSecondary,
                        modifier = Modifier.weight(1f),
                    )
                    OutlinedButton(
                        onClick = { showDatePicker = true },
                        border = BorderStroke(1.dp, colors.borderStrong),
                        shape = RoundedCornerShape(8.dp),
                    ) {
                        Text(formatMediumDate(billingDate), color = colors.text)
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(
                        value = amountInput,
                        onValueChange = {
                            amountInput = it
                            errorRes = null
                        },
                        label = { Text(stringResource(R.string.form_amount_label), maxLines = 1) },
                        singleLine = true,
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                        modifier = Modifier.weight(1.4f),
                    )
                    OutlinedTextField(
                        value = currencyInput,
                        onValueChange = {
                            if (it.length <= 3) {
                                currencyInput = it.uppercase(Locale.ROOT)
                                errorRes = null
                            }
                        },
                        label = { Text(stringResource(R.string.form_currency_label), maxLines = 1) },
                        singleLine = true,
                        keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Characters),
                        modifier = Modifier.weight(1f),
                    )
                }
                OutlinedTextField(
                    value = fxRateInput,
                    onValueChange = {
                        fxRateInput = it
                        errorRes = null
                    },
                    label = { Text(stringResource(R.string.payment_fx_rate_label)) },
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = amountBaseInput,
                    onValueChange = {
                        amountBaseInput = it
                        errorRes = null
                    },
                    label = { Text(stringResource(R.string.payment_base_amount_label)) },
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = notesInput,
                    onValueChange = { notesInput = it.take(500) },
                    label = { Text(stringResource(R.string.payment_notes_label)) },
                    maxLines = 3,
                    modifier = Modifier.fillMaxWidth(),
                )
                if (errorRes != null) {
                    Text(
                        text = stringResource(errorRes!!),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    val amount = SubscriptionFormValidator.parseMoney(amountInput)
                    if (amount == null) {
                        errorRes = R.string.payment_error_invalid_amount
                        return@TextButton
                    }
                    val curr = currencyInput.trim().uppercase(Locale.ROOT)
                    if (curr.length != 3 || !curr.all { it in 'A'..'Z' }) {
                        errorRes = R.string.payment_error_invalid_currency
                        return@TextButton
                    }
                    val (fxOk, fxRate) = FinanceHelpers.parseOptionalPositiveFxRate(fxRateInput)
                    if (!fxOk) {
                        errorRes = R.string.payment_error_invalid_fx
                        return@TextButton
                    }
                    val baseRaw = amountBaseInput.trim()
                    val baseAmount = if (baseRaw.isEmpty()) {
                        null
                    } else {
                        SubscriptionFormValidator.parseMoney(baseRaw) ?: run {
                            errorRes = R.string.payment_error_invalid_amount
                            return@TextButton
                        }
                    }
                    onCreate(
                        CreateManualPaymentRecordRequestDto(
                            subscriptionId = subscriptionId,
                            billingDate = billingDate,
                            amountOriginal = amount,
                            currencyOriginal = curr,
                            exchangeRateUsed = fxRate,
                            amountBase = baseAmount,
                            notes = notesInput.trim().ifEmpty { null },
                        ),
                    )
                },
            ) {
                Text(stringResource(R.string.action_add), color = colors.accent)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text(stringResource(R.string.action_cancel), color = colors.textSecondary)
            }
        },
    )
}

@Composable
internal fun EditPaymentRecordDialog(
    record: PaymentRecordDto,
    onDismiss: () -> Unit,
    onSave: (UpdatePaymentRecordRequestDto) -> Unit,
) {
    val colors = RecuraTheme.colors
    var amountInput by remember(record.id) { mutableStateOf(record.amountOriginal.toPlainString()) }
    var fxRateInput by remember(record.id) { mutableStateOf(record.exchangeRateUsed.toPlainString()) }
    var amountBaseInput by remember(record.id) { mutableStateOf(record.amountBase.toPlainString()) }
    var isRefunded by remember(record.id) { mutableStateOf(record.isRefunded) }
    var refundedAmountInput by remember(record.id) {
        mutableStateOf(record.refundedAmountBase?.toPlainString().orEmpty())
    }
    var notesInput by remember(record.id) { mutableStateOf(record.notes.orEmpty()) }
    var errorRes by remember { mutableStateOf<Int?>(null) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = {
            Text(stringResource(R.string.payment_edit_title), color = colors.text)
        },
        text = {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .heightIn(max = 420.dp)
                    .verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                Text(
                    text = formatMediumDate(record.billingDate),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.textMuted,
                )
                OutlinedTextField(
                    value = amountInput,
                    onValueChange = {
                        amountInput = it
                        errorRes = null
                    },
                    label = { Text("${stringResource(R.string.form_amount_label)} (${record.currencyOriginal})") },
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                    modifier = Modifier.fillMaxWidth(),
                )
                if (!record.currencyOriginal.equals(record.currencyBase, ignoreCase = true)) {
                    OutlinedTextField(
                        value = fxRateInput,
                        onValueChange = {
                            fxRateInput = it
                            errorRes = null
                        },
                        label = { Text(stringResource(R.string.payment_fx_rate_label)) },
                        singleLine = true,
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                        modifier = Modifier.fillMaxWidth(),
                    )
                    OutlinedTextField(
                        value = amountBaseInput,
                        onValueChange = {
                            amountBaseInput = it
                            errorRes = null
                        },
                        label = { Text("${stringResource(R.string.payment_base_amount_label)} (${record.currencyBase})") },
                        singleLine = true,
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                        modifier = Modifier.fillMaxWidth(),
                    )
                }

                HorizontalDivider(thickness = 1.dp, color = colors.border)

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween,
                ) {
                    Text(
                        text = stringResource(R.string.payment_refunded_toggle),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.text,
                        modifier = Modifier.weight(1f),
                    )
                    Switch(
                        checked = isRefunded,
                        onCheckedChange = {
                            isRefunded = it
                            if (!it) refundedAmountInput = ""
                            errorRes = null
                        },
                        colors = SwitchDefaults.colors(checkedTrackColor = colors.warning),
                    )
                }
                if (isRefunded) {
                    OutlinedTextField(
                        value = refundedAmountInput,
                        onValueChange = {
                            refundedAmountInput = it
                            errorRes = null
                        },
                        label = { Text("${stringResource(R.string.payment_refunded_amount_label)} (${record.currencyBase})") },
                        singleLine = true,
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                        modifier = Modifier.fillMaxWidth(),
                    )
                }
                OutlinedTextField(
                    value = notesInput,
                    onValueChange = { notesInput = it.take(500) },
                    label = { Text(stringResource(R.string.payment_notes_label)) },
                    maxLines = 3,
                    modifier = Modifier.fillMaxWidth(),
                )
                if (errorRes != null) {
                    Text(
                        text = stringResource(errorRes!!),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    val amountOrig = SubscriptionFormValidator.parseMoney(amountInput)
                    if (amountOrig == null) {
                        errorRes = R.string.payment_error_invalid_amount
                        return@TextButton
                    }
                    val (fxOk, fxRate) = if (record.currencyOriginal.equals(record.currencyBase, ignoreCase = true)) {
                        true to null
                    } else {
                        FinanceHelpers.parseOptionalPositiveFxRate(fxRateInput)
                    }
                    if (!fxOk) {
                        errorRes = R.string.payment_error_invalid_fx
                        return@TextButton
                    }
                    val baseAmount = if (record.currencyOriginal.equals(record.currencyBase, ignoreCase = true)) {
                        null
                    } else {
                        val raw = amountBaseInput.trim()
                        if (raw.isEmpty()) {
                            null
                        } else {
                            SubscriptionFormValidator.parseMoney(raw) ?: run {
                                errorRes = R.string.payment_error_invalid_amount
                                return@TextButton
                            }
                        }
                    }
                    val effectiveBase = baseAmount ?: if (fxRate != null) {
                        amountOrig.multiply(fxRate)
                    } else {
                        record.amountBase
                    }
                    val (refundOk, refundAmount) = if (isRefunded) {
                        FinanceHelpers.parseOptionalPositiveMoney(refundedAmountInput)
                    } else {
                        true to null
                    }
                    if (!refundOk || (refundAmount != null && refundAmount > effectiveBase)) {
                        errorRes = R.string.payment_error_invalid_refund
                        return@TextButton
                    }
                    onSave(
                        UpdatePaymentRecordRequestDto(
                            amountOriginal = amountOrig,
                            exchangeRateUsed = fxRate,
                            amountBase = baseAmount,
                            isRefunded = isRefunded,
                            refundedAmountBase = refundAmount,
                            notes = notesInput.trim().ifEmpty { null },
                        ),
                    )
                },
            ) {
                Text(stringResource(R.string.action_save), color = colors.accent)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) {
                Text(stringResource(R.string.action_cancel), color = colors.textSecondary)
            }
        },
    )
}
