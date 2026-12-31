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
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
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
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.BudgetSummaryDto
import io.github.mily260.recura.data.remote.CatalogServiceDto
import io.github.mily260.recura.data.remote.CategoryDto
import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.SubscriptionRequestDto
import io.github.mily260.recura.domain.FinanceHelpers
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.domain.SubscriptionFormDraft
import io.github.mily260.recura.domain.SubscriptionFormError
import io.github.mily260.recura.domain.SubscriptionFormValidationResult
import io.github.mily260.recura.domain.SubscriptionFormValidator
import io.github.mily260.recura.ui.theme.RecuraMonoFont
import io.github.mily260.recura.ui.theme.RecuraTheme
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneOffset

private enum class ActiveDateField {
    BillingAnchor,
    TrialEnd,
    PromoEnd,
    ContractEnd,
}

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun SubscriptionFormScreen(
    editorState: SubscriptionEditorState,
    defaultCurrency: String,
    categories: List<CategoryDto>,
    paymentMethods: List<PaymentMethodDto>,
    budgetSummary: BudgetSummaryDto?,
    serverUrl: String,
    onSave: (SubscriptionRequestDto) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val editing = editorState.editingSubscription
    val formKey = editing?.id ?: "new"

    var catalogQuery by rememberSaveable(formKey) { mutableStateOf("") }
    var selectedCatalogSlug by rememberSaveable(formKey) { mutableStateOf(editing?.catalogSlug) }
    var icon by rememberSaveable(formKey) { mutableStateOf(editing?.icon) }
    var name by rememberSaveable(formKey) { mutableStateOf(editing?.name.orEmpty()) }
    var amountInput by rememberSaveable(formKey) {
        mutableStateOf(editing?.amount?.toPlainString().orEmpty())
    }
    var currency by rememberSaveable(formKey) {
        mutableStateOf(editing?.currency ?: defaultCurrency)
    }
    var status by rememberSaveable(formKey) { mutableStateOf(editing?.status ?: "Active") }
    var intervalUnit by rememberSaveable(formKey) { mutableStateOf(editing?.intervalUnit ?: "Month") }
    var intervalCountInput by rememberSaveable(formKey) {
        mutableStateOf((editing?.intervalCount ?: 1).toString())
    }
    var billingAnchorDateIso by rememberSaveable(formKey) {
        mutableStateOf((editing?.billingAnchorDate ?: LocalDate.now()).toString())
    }
    var trialEndDateIso by rememberSaveable(formKey) {
        mutableStateOf(editing?.trialEndDate?.toString().orEmpty())
    }
    var promoEnabled by rememberSaveable(formKey) {
        mutableStateOf(editing?.promoAmount != null && editing.promoEndsOn != null)
    }
    var promoAmountInput by rememberSaveable(formKey) {
        mutableStateOf(editing?.promoAmount?.toPlainString().orEmpty())
    }
    var promoEndsOnIso by rememberSaveable(formKey) {
        mutableStateOf(editing?.promoEndsOn?.toString().orEmpty())
    }
    var categoryId by rememberSaveable(formKey) { mutableStateOf(editing?.categoryId) }
    var paymentMethodId by rememberSaveable(formKey) { mutableStateOf(editing?.paymentMethodId) }
    var notifyDaysInput by rememberSaveable(formKey) {
        mutableStateOf((editing?.notifyDaysBefore ?: 3).toString())
    }
    var cancelUrl by rememberSaveable(formKey) { mutableStateOf(editing?.cancelUrl.orEmpty()) }
    var notes by rememberSaveable(formKey) { mutableStateOf(editing?.notes.orEmpty()) }
    var isUnderReview by rememberSaveable(formKey) { mutableStateOf(editing?.isUnderReview ?: false) }
    var auditIntervalMonths by rememberSaveable(formKey) { mutableStateOf(editing?.auditIntervalMonths) }
    var contractEndDateIso by rememberSaveable(formKey) {
        mutableStateOf(editing?.contractEndDate?.toString().orEmpty())
    }
    var noticePeriodDaysInput by rememberSaveable(formKey) {
        mutableStateOf(editing?.noticePeriodDays?.toString().orEmpty())
    }
    var autoRenewMonthsInput by rememberSaveable(formKey) {
        mutableStateOf(editing?.autoRenewMonths?.toString().orEmpty())
    }
    var validationError by rememberSaveable(formKey) { mutableStateOf<SubscriptionFormError?>(null) }

    var activeDatePicker by remember { mutableStateOf<ActiveDateField?>(null) }

    val selectedCatalogService = remember(editorState.catalog, selectedCatalogSlug) {
        editorState.catalog.firstOrNull { it.slug == selectedCatalogSlug }
    }
    val filteredCatalog = remember(editorState.catalog, catalogQuery) {
        SubscriptionFormValidator.filterCatalog(editorState.catalog, catalogQuery).take(16)
    }

    val billingAnchorDate = runCatching { LocalDate.parse(billingAnchorDateIso) }.getOrElse { LocalDate.now() }
    val trialEndDate = trialEndDateIso.takeIf { it.isNotBlank() }?.let { runCatching { LocalDate.parse(it) }.getOrNull() }
    val promoEndsOn = promoEndsOnIso.takeIf { it.isNotBlank() }?.let { runCatching { LocalDate.parse(it) }.getOrNull() }
    val contractEndDate = contractEndDateIso.takeIf { it.isNotBlank() }?.let { runCatching { LocalDate.parse(it) }.getOrNull() }
    val cancellationDeadlinePreview = SubscriptionFormValidator.computeCancellationDeadline(
        contractEndDate = contractEndDate,
        noticePeriodDays = noticePeriodDaysInput.trim().toIntOrNull(),
    )
    val budgetWarning = remember(
        status,
        currency,
        amountInput,
        intervalUnit,
        intervalCountInput,
        categoryId,
        editing,
        budgetSummary,
    ) {
        FinanceHelpers.evaluateBudgetOverflow(
            draftStatus = status,
            draftCurrency = currency,
            draftAmount = SubscriptionFormValidator.parseMoney(amountInput),
            draftIntervalUnit = intervalUnit,
            draftIntervalCount = intervalCountInput.trim().toIntOrNull(),
            selectedCategoryId = categoryId,
            editingSubscription = editing,
            budgetSummary = budgetSummary,
        )
    }

    if (activeDatePicker != null) {
        val initialDate = when (activeDatePicker!!) {
            ActiveDateField.BillingAnchor -> billingAnchorDate
            ActiveDateField.TrialEnd -> trialEndDate ?: LocalDate.now().plusDays(14)
            ActiveDateField.PromoEnd -> promoEndsOn ?: LocalDate.now().plusMonths(3)
            ActiveDateField.ContractEnd -> contractEndDate ?: LocalDate.now().plusMonths(12)
        }
        val pickerState = rememberDatePickerState(
            initialSelectedDateMillis = initialDate.atStartOfDay(ZoneOffset.UTC).toInstant().toEpochMilli(),
        )
        DatePickerDialog(
            onDismissRequest = { activeDatePicker = null },
            confirmButton = {
                TextButton(
                    onClick = {
                        val millis = pickerState.selectedDateMillis
                        if (millis != null) {
                            val chosen = Instant.ofEpochMilli(millis).atZone(ZoneOffset.UTC).toLocalDate()
                            when (activeDatePicker!!) {
                                ActiveDateField.BillingAnchor -> billingAnchorDateIso = chosen.toString()
                                ActiveDateField.TrialEnd -> trialEndDateIso = chosen.toString()
                                ActiveDateField.PromoEnd -> promoEndsOnIso = chosen.toString()
                                ActiveDateField.ContractEnd -> contractEndDateIso = chosen.toString()
                            }
                            validationError = null
                        }
                        activeDatePicker = null
                    },
                ) {
                    Text(stringResource(R.string.action_ok), color = colors.accent)
                }
            },
            dismissButton = {
                TextButton(onClick = { activeDatePicker = null }) {
                    Text(stringResource(R.string.action_cancel), color = colors.textSecondary)
                }
            },
        ) {
            DatePicker(state = pickerState)
        }
    }

    val fieldColors = OutlinedTextFieldDefaults.colors(
        focusedBorderColor = colors.accent,
        unfocusedBorderColor = colors.borderStrong,
        focusedContainerColor = colors.surface,
        unfocusedContainerColor = colors.surface,
        cursorColor = colors.accent,
    )

    fun applyCatalogService(service: CatalogServiceDto) {
        selectedCatalogSlug = service.slug
        name = service.name
        icon = service.icon
        cancelUrl = service.cancelUrl
        currency = service.defaultCurrency
        val matchedCategory = SubscriptionFormValidator.matchCategoryId(service.category, categories)
        if (matchedCategory != null) {
            categoryId = matchedCategory
        }
        val firstPlan = service.plans.firstOrNull()
        if (firstPlan != null) {
            amountInput = firstPlan.price.toPlainString()
            intervalUnit = firstPlan.intervalUnit
            intervalCountInput = firstPlan.intervalCount.toString()
        }
        validationError = null
    }

    Column(
        modifier = modifier
            .fillMaxSize()
            .background(colors.background)
            .imePadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        // Catalog picker (shown prominently when adding, available when catalog loaded)
        if (editing == null && (editorState.catalog.isNotEmpty() || editorState.isLoadingCatalog)) {
            Text(
                text = stringResource(R.string.form_catalog_title),
                style = MaterialTheme.typography.titleMedium,
                color = colors.text,
            )
            OutlinedTextField(
                value = catalogQuery,
                onValueChange = { catalogQuery = it },
                placeholder = { Text(stringResource(R.string.form_catalog_search_placeholder)) },
                leadingIcon = {
                    Icon(
                        painter = painterResource(R.drawable.ic_search),
                        contentDescription = null,
                        tint = colors.textMuted,
                        modifier = Modifier.size(18.dp),
                    )
                },
                singleLine = true,
                enabled = !editorState.isSaving,
                colors = fieldColors,
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.fillMaxWidth(),
            )

            if (editorState.isLoadingCatalog) {
                CircularProgressIndicator(
                    modifier = Modifier.size(20.dp),
                    strokeWidth = 2.dp,
                    color = colors.accent,
                )
            } else {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    filteredCatalog.forEach { service ->
                        val isSelected = service.slug == selectedCatalogSlug
                        Row(
                            modifier = Modifier
                                .border(
                                    BorderStroke(1.dp, if (isSelected) colors.accent else colors.border),
                                    RoundedCornerShape(10.dp),
                                )
                                .background(
                                    if (isSelected) colors.accentSoft else colors.surface,
                                    RoundedCornerShape(10.dp),
                                )
                                .clickable(enabled = !editorState.isSaving) {
                                    applyCatalogService(service)
                                }
                                .padding(horizontal = 10.dp, vertical = 8.dp),
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            ServiceAvatar(
                                name = service.name,
                                icon = service.icon,
                                serverUrl = serverUrl,
                                size = 26.dp,
                            )
                            Spacer(modifier = Modifier.width(8.dp))
                            Text(
                                text = service.name,
                                style = MaterialTheme.typography.labelMedium,
                                color = if (isSelected) colors.accent else colors.text,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                            )
                        }
                    }
                }
            }

            if (selectedCatalogService != null && selectedCatalogService.plans.isNotEmpty()) {
                Text(
                    text = stringResource(R.string.form_catalog_plans_label),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.textMuted,
                )
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    selectedCatalogService.plans.forEach { plan ->
                        val planPriceStr = plan.price.toPlainString()
                        val planSelected = amountInput == planPriceStr &&
                            intervalUnit.equals(plan.intervalUnit, ignoreCase = true) &&
                            intervalCountInput == plan.intervalCount.toString()
                        FilterChip(
                            selected = planSelected,
                            onClick = {
                                amountInput = planPriceStr
                                currency = selectedCatalogService.defaultCurrency
                                intervalUnit = plan.intervalUnit
                                intervalCountInput = plan.intervalCount.toString()
                                validationError = null
                            },
                            label = {
                                Text(
                                    text = "${plan.name} • ${MoneyFormat.format(plan.price, selectedCatalogService.defaultCurrency)}",
                                    style = MaterialTheme.typography.labelSmall,
                                )
                            },
                            border = BorderStroke(1.dp, if (planSelected) colors.accent else colors.borderStrong),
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

            HorizontalDivider(thickness = 1.dp, color = colors.border)
        }

        OutlinedTextField(
            value = name,
            onValueChange = {
                name = it
                validationError = null
            },
            label = { Text(stringResource(R.string.form_name_label)) },
            singleLine = true,
            enabled = !editorState.isSaving,
            colors = fieldColors,
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier.fillMaxWidth(),
        )

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            OutlinedTextField(
                value = amountInput,
                onValueChange = {
                    amountInput = it
                    validationError = null
                },
                label = { Text(stringResource(R.string.form_amount_label)) },
                singleLine = true,
                enabled = !editorState.isSaving,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                colors = fieldColors,
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.weight(1.4f),
            )
            OutlinedTextField(
                value = currency,
                onValueChange = {
                    if (it.length <= 3) {
                        currency = it.uppercase()
                        validationError = null
                    }
                },
                label = { Text(stringResource(R.string.form_currency_label)) },
                singleLine = true,
                enabled = !editorState.isSaving,
                keyboardOptions = KeyboardOptions(
                    capitalization = KeyboardCapitalization.Characters,
                    autoCorrectEnabled = false,
                ),
                colors = fieldColors,
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.weight(1f),
            )
        }

        // Status selector
        Text(
            text = stringResource(R.string.form_status_label),
            style = MaterialTheme.typography.labelMedium,
            color = colors.textMuted,
        )
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .horizontalScroll(rememberScrollState()),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            listOf(
                "Active" to R.string.status_active,
                "Trial" to R.string.status_trial,
                "Paused" to R.string.status_paused,
                "Cancelled" to R.string.status_cancelled,
            ).forEach { (value, labelRes) ->
                val selected = status.equals(value, ignoreCase = true)
                FilterChip(
                    selected = selected,
                    onClick = {
                        status = value
                        if (value == "Trial" && trialEndDateIso.isBlank()) {
                            trialEndDateIso = LocalDate.now().plusDays(14).toString()
                        }
                        validationError = null
                    },
                    enabled = !editorState.isSaving,
                    label = { Text(stringResource(labelRes), style = MaterialTheme.typography.labelMedium) },
                    border = BorderStroke(1.dp, if (selected) colors.accent else colors.borderStrong),
                    colors = FilterChipDefaults.filterChipColors(
                        selectedContainerColor = colors.accentSoft,
                        selectedLabelColor = colors.accent,
                        containerColor = colors.surface,
                        labelColor = colors.textSecondary,
                    ),
                )
            }
        }

        // Billing cycle
        Text(
            text = stringResource(R.string.form_cycle_label),
            style = MaterialTheme.typography.labelMedium,
            color = colors.textMuted,
        )
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            OutlinedTextField(
                value = intervalCountInput,
                onValueChange = {
                    intervalCountInput = it.filter(Char::isDigit).take(4)
                    validationError = null
                },
                label = { Text(stringResource(R.string.form_interval_count_label)) },
                singleLine = true,
                enabled = !editorState.isSaving,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                colors = fieldColors,
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.width(100.dp),
            )
            Row(
                modifier = Modifier
                    .weight(1f)
                    .horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                listOf(
                    "Day" to R.string.unit_day,
                    "Week" to R.string.unit_week,
                    "Month" to R.string.unit_month,
                    "Year" to R.string.unit_year,
                ).forEach { (unit, labelRes) ->
                    val selected = intervalUnit.equals(unit, ignoreCase = true)
                    FilterChip(
                        selected = selected,
                        onClick = {
                            intervalUnit = unit
                            validationError = null
                        },
                        enabled = !editorState.isSaving,
                        label = { Text(stringResource(labelRes), style = MaterialTheme.typography.labelSmall) },
                        border = BorderStroke(1.dp, if (selected) colors.accent else colors.borderStrong),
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

        DateFieldRow(
            label = stringResource(R.string.form_anchor_date_label),
            dateText = formatMediumDate(billingAnchorDate),
            enabled = !editorState.isSaving,
            onClick = { activeDatePicker = ActiveDateField.BillingAnchor },
        )

        if (status.equals("Trial", ignoreCase = true)) {
            DateFieldRow(
                label = stringResource(R.string.form_trial_end_date_label),
                dateText = trialEndDate?.let(::formatMediumDate) ?: stringResource(R.string.form_pick_date),
                enabled = !editorState.isSaving,
                onClick = { activeDatePicker = ActiveDateField.TrialEnd },
            )
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        // Promotional pricing section
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Text(
                text = stringResource(R.string.form_promo_toggle),
                style = MaterialTheme.typography.titleMedium,
                color = colors.text,
                modifier = Modifier
                    .weight(1f)
                    .padding(end = 12.dp),
            )
            Switch(
                checked = promoEnabled,
                onCheckedChange = {
                    promoEnabled = it
                    if (it && promoEndsOnIso.isBlank()) {
                        promoEndsOnIso = LocalDate.now().plusMonths(3).toString()
                    }
                    validationError = null
                },
                enabled = !editorState.isSaving,
                colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
            )
        }

        if (promoEnabled) {
            OutlinedTextField(
                value = promoAmountInput,
                onValueChange = {
                    promoAmountInput = it
                    validationError = null
                },
                label = { Text(stringResource(R.string.form_promo_amount_label)) },
                singleLine = true,
                enabled = !editorState.isSaving,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                colors = fieldColors,
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.fillMaxWidth(),
            )
            DateFieldRow(
                label = stringResource(R.string.form_promo_ends_on_label),
                dateText = promoEndsOn?.let(::formatMediumDate) ?: stringResource(R.string.form_pick_date),
                enabled = !editorState.isSaving,
                onClick = { activeDatePicker = ActiveDateField.PromoEnd },
            )
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        // Category & Payment method selectors
        FormDropdownField(
            label = stringResource(R.string.form_category_label),
            selectedText = categories.firstOrNull { it.id == categoryId }?.name
                ?: stringResource(R.string.form_none_option),
            options = listOf(null to stringResource(R.string.form_none_option)) +
                categories.map { it.id to it.name },
            enabled = !editorState.isSaving,
            onSelect = { categoryId = it },
        )

        FormDropdownField(
            label = stringResource(R.string.form_payment_method_label),
            selectedText = paymentMethods.firstOrNull { it.id == paymentMethodId }?.name
                ?: stringResource(R.string.form_none_option),
            options = listOf(null to stringResource(R.string.form_none_option)) +
                paymentMethods.map { it.id to it.name },
            enabled = !editorState.isSaving,
            onSelect = { paymentMethodId = it },
        )

        OutlinedTextField(
            value = notifyDaysInput,
            onValueChange = {
                notifyDaysInput = it.filter(Char::isDigit).take(3)
                validationError = null
            },
            label = { Text(stringResource(R.string.form_notify_days_label)) },
            singleLine = true,
            enabled = !editorState.isSaving,
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
            colors = fieldColors,
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier.fillMaxWidth(),
        )

        OutlinedTextField(
            value = cancelUrl,
            onValueChange = {
                cancelUrl = it
                validationError = null
            },
            label = { Text(stringResource(R.string.form_cancel_url_label)) },
            singleLine = true,
            enabled = !editorState.isSaving,
            textStyle = TextStyle(fontFamily = RecuraMonoFont, fontSize = 14.sp, color = colors.text),
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, autoCorrectEnabled = false),
            colors = fieldColors,
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier.fillMaxWidth(),
        )

        OutlinedTextField(
            value = notes,
            onValueChange = { notes = it },
            label = { Text(stringResource(R.string.form_notes_label)) },
            minLines = 2,
            maxLines = 4,
            enabled = !editorState.isSaving,
            colors = fieldColors,
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier.fillMaxWidth(),
        )

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        val isCancelledStatus = status.equals("Cancelled", ignoreCase = true)
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Column(
                modifier = Modifier
                    .weight(1f)
                    .padding(end = 12.dp),
                verticalArrangement = Arrangement.spacedBy(2.dp),
            ) {
                Text(
                    text = stringResource(R.string.form_under_review_toggle),
                    style = MaterialTheme.typography.titleMedium,
                    color = colors.text,
                )
                Text(
                    text = stringResource(R.string.form_under_review_subtitle),
                    style = MaterialTheme.typography.bodySmall,
                    color = colors.textSecondary,
                )
            }
            Switch(
                checked = !isCancelledStatus && isUnderReview,
                onCheckedChange = {
                    isUnderReview = it
                    validationError = null
                },
                enabled = !editorState.isSaving && !isCancelledStatus,
                colors = SwitchDefaults.colors(checkedTrackColor = colors.warning),
            )
        }

        Text(
            text = stringResource(R.string.form_audit_cycle_label),
            style = MaterialTheme.typography.labelMedium,
            color = colors.textMuted,
        )
        FlowRow(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp),
        ) {
            listOf<Int?>(null, 3, 6, 12).forEach { months ->
                val selected = auditIntervalMonths == months
                val label = if (months == null) {
                    stringResource(R.string.form_audit_cycle_none)
                } else {
                    pluralStringResource(R.plurals.form_audit_cycle_months, months, months)
                }
                FilterChip(
                    selected = selected,
                    onClick = {
                        auditIntervalMonths = months
                        validationError = null
                    },
                    enabled = !editorState.isSaving,
                    label = { Text(label, style = MaterialTheme.typography.labelMedium) },
                    border = BorderStroke(1.dp, if (selected) colors.accent else colors.borderStrong),
                    colors = FilterChipDefaults.filterChipColors(
                        selectedContainerColor = colors.accentSoft,
                        selectedLabelColor = colors.accent,
                        containerColor = colors.surface,
                        labelColor = colors.textSecondary,
                    ),
                )
            }
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Text(
            text = stringResource(R.string.form_contract_section_title),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        DateFieldRow(
            label = stringResource(R.string.form_contract_end_label),
            dateText = contractEndDate?.let(::formatMediumDate) ?: stringResource(R.string.form_pick_date),
            enabled = !editorState.isSaving,
            onClick = { activeDatePicker = ActiveDateField.ContractEnd },
        )
        if (contractEndDate != null) {
            TextButton(
                onClick = {
                    contractEndDateIso = ""
                    noticePeriodDaysInput = ""
                    autoRenewMonthsInput = ""
                    validationError = null
                },
                enabled = !editorState.isSaving,
            ) {
                Text(stringResource(R.string.form_contract_clear), color = colors.textSecondary)
            }
        }
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            OutlinedTextField(
                value = noticePeriodDaysInput,
                onValueChange = {
                    noticePeriodDaysInput = it.filter(Char::isDigit).take(3)
                    validationError = null
                },
                label = {
                    Text(
                        text = stringResource(R.string.form_notice_days_label),
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                },
                singleLine = true,
                enabled = !editorState.isSaving,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                colors = fieldColors,
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.weight(1f),
            )
            OutlinedTextField(
                value = autoRenewMonthsInput,
                onValueChange = {
                    autoRenewMonthsInput = it.filter(Char::isDigit).take(3)
                    validationError = null
                },
                label = {
                    Text(
                        text = stringResource(R.string.form_auto_renew_months_label),
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                },
                singleLine = true,
                enabled = !editorState.isSaving,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                colors = fieldColors,
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.weight(1f),
            )
        }
        if (cancellationDeadlinePreview != null) {
            Text(
                text = stringResource(
                    R.string.form_cancellation_deadline_preview_format,
                    formatMediumDate(cancellationDeadlinePreview),
                ),
                style = MaterialTheme.typography.labelMedium,
                color = colors.warning,
            )
        }

        if (budgetWarning != null) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .border(BorderStroke(1.dp, colors.warning.copy(alpha = 0.6f)), RoundedCornerShape(10.dp))
                    .background(colors.surfaceLow, RoundedCornerShape(10.dp))
                    .padding(12.dp),
                verticalArrangement = Arrangement.spacedBy(4.dp),
            ) {
                Text(
                    text = stringResource(R.string.form_budget_warning_title),
                    style = MaterialTheme.typography.labelLarge,
                    color = colors.warning,
                )
                if (budgetWarning.overallExceeded && budgetWarning.overallProjected != null && budgetWarning.overallLimit != null) {
                    Text(
                        text = stringResource(
                            R.string.form_budget_warning_overall_format,
                            MoneyFormat.format(budgetWarning.overallProjected, budgetWarning.baseCurrency),
                            MoneyFormat.format(budgetWarning.overallLimit, budgetWarning.baseCurrency),
                        ),
                        style = MaterialTheme.typography.bodySmall,
                        color = colors.textSecondary,
                    )
                }
                if (budgetWarning.categoryExceeded &&
                    budgetWarning.categoryName != null &&
                    budgetWarning.categoryProjected != null &&
                    budgetWarning.categoryLimit != null
                ) {
                    Text(
                        text = stringResource(
                            R.string.form_budget_warning_category_format,
                            budgetWarning.categoryName,
                            MoneyFormat.format(budgetWarning.categoryProjected, budgetWarning.baseCurrency),
                            MoneyFormat.format(budgetWarning.categoryLimit, budgetWarning.baseCurrency),
                        ),
                        style = MaterialTheme.typography.bodySmall,
                        color = colors.textSecondary,
                    )
                }
            }
        }

        val validationMessage = validationError?.let { resolveFormErrorMessage(it) }
        when {
            validationMessage != null -> Text(
                text = validationMessage,
                style = MaterialTheme.typography.bodyMedium,
                color = colors.danger,
            )
            editorState.saveErrorOffline -> Text(
                text = stringResource(R.string.action_requires_network),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.warning,
            )
            editorState.saveErrorMessage != null -> Text(
                text = editorState.saveErrorMessage,
                style = MaterialTheme.typography.bodyMedium,
                color = colors.danger,
            )
        }

        Button(
            onClick = {
                val draft = SubscriptionFormDraft(
                    name = name,
                    notes = notes,
                    icon = icon,
                    catalogSlug = selectedCatalogSlug,
                    categoryId = categoryId,
                    paymentMethodId = paymentMethodId,
                    status = status,
                    amountInput = amountInput,
                    currency = currency,
                    intervalUnit = intervalUnit,
                    intervalCountInput = intervalCountInput,
                    billingAnchorDate = billingAnchorDate,
                    trialEndDate = trialEndDate,
                    notifyDaysBeforeInput = notifyDaysInput,
                    cancelUrl = cancelUrl,
                    promoEnabled = promoEnabled,
                    promoAmountInput = promoAmountInput,
                    promoEndsOn = promoEndsOn,
                    isUnderReview = isUnderReview,
                    auditIntervalMonths = auditIntervalMonths,
                    contractEndDate = contractEndDate,
                    noticePeriodDaysInput = noticePeriodDaysInput,
                    autoRenewMonthsInput = autoRenewMonthsInput,
                )
                when (val result = SubscriptionFormValidator.validate(draft)) {
                    is SubscriptionFormValidationResult.Valid -> {
                        validationError = null
                        onSave(result.request)
                    }
                    is SubscriptionFormValidationResult.Invalid -> {
                        validationError = result.error
                    }
                }
            },
            enabled = !editorState.isSaving,
            colors = ButtonDefaults.buttonColors(
                containerColor = colors.accent,
                contentColor = MaterialTheme.colorScheme.onPrimary,
            ),
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier
                .fillMaxWidth()
                .height(48.dp),
        ) {
            if (editorState.isSaving) {
                CircularProgressIndicator(
                    modifier = Modifier.size(18.dp),
                    strokeWidth = 2.dp,
                    color = MaterialTheme.colorScheme.onPrimary,
                )
            } else {
                Text(
                    text = stringResource(R.string.form_save_button),
                    style = MaterialTheme.typography.titleMedium,
                )
            }
        }

        Spacer(modifier = Modifier.height(24.dp))
    }
}

@Composable
private fun DateFieldRow(
    label: String,
    dateText: String,
    enabled: Boolean,
    onClick: () -> Unit,
) {
    val colors = RecuraTheme.colors
    Row(
        modifier = Modifier.fillMaxWidth(),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.SpaceBetween,
    ) {
        Text(
            text = label,
            style = MaterialTheme.typography.bodyMedium,
            color = colors.textSecondary,
            modifier = Modifier.weight(1f),
        )
        OutlinedButton(
            onClick = onClick,
            enabled = enabled,
            border = BorderStroke(1.dp, colors.borderStrong),
            shape = RoundedCornerShape(10.dp),
        ) {
            Text(text = dateText, color = colors.text)
        }
    }
}

@Composable
private fun FormDropdownField(
    label: String,
    selectedText: String,
    options: List<Pair<String?, String>>,
    enabled: Boolean,
    onSelect: (String?) -> Unit,
) {
    val colors = RecuraTheme.colors
    var expanded by remember { mutableStateOf(false) }

    Row(
        modifier = Modifier.fillMaxWidth(),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.SpaceBetween,
    ) {
        Text(
            text = label,
            style = MaterialTheme.typography.bodyMedium,
            color = colors.textSecondary,
            modifier = Modifier.weight(1f),
        )
        Box {
            OutlinedButton(
                onClick = { expanded = true },
                enabled = enabled,
                border = BorderStroke(1.dp, colors.borderStrong),
                shape = RoundedCornerShape(10.dp),
            ) {
                Text(
                    text = selectedText,
                    color = colors.text,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
            }
            DropdownMenu(
                expanded = expanded,
                onDismissRequest = { expanded = false },
                containerColor = colors.surface,
            ) {
                options.forEach { (id, text) ->
                    DropdownMenuItem(
                        text = { Text(text = text, color = colors.text) },
                        onClick = {
                            expanded = false
                            onSelect(id)
                        },
                    )
                }
            }
        }
    }
}

@Composable
private fun resolveFormErrorMessage(error: SubscriptionFormError): String = when (error) {
    SubscriptionFormError.NameRequired -> stringResource(R.string.form_error_name)
    SubscriptionFormError.InvalidAmount -> stringResource(R.string.form_error_amount)
    SubscriptionFormError.InvalidCurrency -> stringResource(R.string.form_error_currency)
    SubscriptionFormError.InvalidIntervalCount -> stringResource(R.string.form_error_interval)
    SubscriptionFormError.InvalidBillingDate -> stringResource(R.string.form_error_billing_date)
    SubscriptionFormError.TrialEndDateRequired,
    SubscriptionFormError.InvalidTrialEndDate,
    -> stringResource(R.string.form_error_trial_end_required)
    SubscriptionFormError.InvalidNotifyDays -> stringResource(R.string.form_error_notify_days)
    SubscriptionFormError.InvalidCancelUrl -> stringResource(R.string.form_error_cancel_url)
    SubscriptionFormError.InvalidPromoAmount -> stringResource(R.string.form_error_promo_amount)
    SubscriptionFormError.PromoEndDateRequired,
    SubscriptionFormError.InvalidPromoEndDate,
    -> stringResource(R.string.form_error_promo_end)
    SubscriptionFormError.InvalidAuditInterval -> stringResource(R.string.form_error_audit_interval)
    SubscriptionFormError.ContractEndDateRequired -> stringResource(R.string.form_error_contract_end_required)
    SubscriptionFormError.InvalidContractEndDate -> stringResource(R.string.form_error_contract_end_date)
    SubscriptionFormError.InvalidNoticePeriodDays -> stringResource(R.string.form_error_notice_days)
    SubscriptionFormError.InvalidAutoRenewMonths -> stringResource(R.string.form_error_auto_renew_months)
}
