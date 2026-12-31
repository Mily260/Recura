package io.github.mily260.recura.ui.settings

import android.app.LocaleManager
import android.os.Build
import android.os.LocaleList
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
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TimePicker
import androidx.compose.material3.rememberTimePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.BudgetSummaryDto
import io.github.mily260.recura.data.remote.CategoryBudgetLimitInputDto
import io.github.mily260.recura.data.remote.CategoryDto
import io.github.mily260.recura.data.remote.CategoryRequestDto
import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.PaymentMethodRequestDto
import io.github.mily260.recura.data.remote.UpdateBudgetsRequestDto
import io.github.mily260.recura.data.remote.UpdateProfileRequestDto
import io.github.mily260.recura.data.remote.UserProfileDto
import io.github.mily260.recura.domain.FinanceHelpers
import io.github.mily260.recura.domain.MoneyFormat
import io.github.mily260.recura.domain.SettingsValidators
import io.github.mily260.recura.ui.ledger.parseHexColor
import io.github.mily260.recura.ui.theme.RecuraMonoFont
import io.github.mily260.recura.ui.theme.RecuraTheme
import java.time.LocalTime
import java.time.ZoneId
import java.util.Locale

@Composable
internal fun ConfirmDestructiveDialog(
    title: String,
    body: String,
    confirmLabel: String,
    onDismiss: () -> Unit,
    onConfirm: () -> Unit,
) {
    val colors = RecuraTheme.colors
    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = { Text(title, color = colors.text) },
        text = { Text(body, style = MaterialTheme.typography.bodyMedium, color = colors.textSecondary) },
        confirmButton = {
            TextButton(onClick = onConfirm) {
                Text(confirmLabel, color = colors.danger)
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
internal fun SettingsStatusBanners(state: SettingsUiState) {
    val colors = RecuraTheme.colors
    if (state.isOffline) {
        Text(
            text = stringResource(R.string.action_requires_network),
            style = MaterialTheme.typography.bodyMedium,
            color = colors.warning,
        )
    }
    if (state.errorMessage != null) {
        Text(
            text = state.errorMessage,
            style = MaterialTheme.typography.bodyMedium,
            color = colors.danger,
        )
    }
    if (state.successMessage != null) {
        Text(
            text = state.successMessage,
            style = MaterialTheme.typography.bodyMedium,
            color = colors.accent,
            modifier = Modifier
                .fillMaxWidth()
                .background(colors.accentSoft, RoundedCornerShape(10.dp))
                .padding(12.dp),
        )
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ProfileSettingsScreen(
    user: UserProfileDto,
    state: SettingsUiState,
    onSave: (UpdateProfileRequestDto, String, (UserProfileDto) -> Unit) -> Unit,
    onUserUpdated: (UserProfileDto) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current
    val deviceTimezone = remember { ZoneId.systemDefault().id }
    var currency by rememberSaveable(user.id, user.updatedAt) { mutableStateOf(user.baseCurrency) }
    var timezone by rememberSaveable(user.id, user.updatedAt) { mutableStateOf(user.timezone) }
    var notifyTime by rememberSaveable(user.id, user.updatedAt) {
        mutableStateOf(SettingsValidators.formatTimeShort(user.notifyTimeLocal))
    }
    var locale by rememberSaveable(user.id, user.updatedAt) { mutableStateOf(user.locale) }
    var validationFailed by rememberSaveable { mutableStateOf(false) }
    var showTimePicker by remember { mutableStateOf(false) }

    if (showTimePicker) {
        val initialTime = runCatching { LocalTime.parse(notifyTime.trim()) }.getOrElse { LocalTime.of(9, 0) }
        val pickerState = rememberTimePickerState(
            initialHour = initialTime.hour,
            initialMinute = initialTime.minute,
            is24Hour = true,
        )
        AlertDialog(
            onDismissRequest = { showTimePicker = false },
            containerColor = colors.surface,
            title = { Text(stringResource(R.string.profile_notify_time_label), color = colors.text) },
            text = { TimePicker(state = pickerState) },
            confirmButton = {
                TextButton(
                    onClick = {
                        notifyTime = String.format(Locale.ROOT, "%02d:%02d", pickerState.hour, pickerState.minute)
                        validationFailed = false
                        showTimePicker = false
                    },
                ) {
                    Text(stringResource(R.string.action_save), color = colors.accent)
                }
            },
            dismissButton = {
                TextButton(onClick = { showTimePicker = false }) {
                    Text(stringResource(R.string.action_cancel), color = colors.textSecondary)
                }
            },
        )
    }

    val savedText = stringResource(R.string.profile_saved)
    val fieldColors = OutlinedTextFieldDefaults.colors(
        focusedBorderColor = colors.accent,
        unfocusedBorderColor = colors.borderStrong,
        focusedContainerColor = colors.surface,
        unfocusedContainerColor = colors.surface,
        cursorColor = colors.accent,
    )

    Column(
        modifier = modifier
            .fillMaxSize()
            .imePadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        SettingsStatusBanners(state)

        OutlinedTextField(
            value = currency,
            onValueChange = {
                if (it.length <= 3) {
                    currency = it.uppercase()
                    validationFailed = false
                }
            },
            label = { Text(stringResource(R.string.profile_currency_label)) },
            singleLine = true,
            enabled = !state.isBusy,
            keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Characters),
            colors = fieldColors,
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier.fillMaxWidth(),
        )

        OutlinedTextField(
            value = timezone,
            onValueChange = {
                timezone = it
                validationFailed = false
            },
            label = { Text(stringResource(R.string.profile_timezone_label)) },
            singleLine = true,
            enabled = !state.isBusy,
            colors = fieldColors,
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier.fillMaxWidth(),
        )
        if (!timezone.trim().equals(deviceTimezone, ignoreCase = true)) {
            TextButton(
                onClick = {
                    timezone = deviceTimezone
                    validationFailed = false
                },
                enabled = !state.isBusy,
                contentPadding = PaddingValues(horizontal = 4.dp, vertical = 0.dp),
            ) {
                Text(
                    text = stringResource(R.string.profile_use_device_timezone, deviceTimezone),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.accent,
                )
            }
        }

        OutlinedTextField(
            value = notifyTime,
            onValueChange = {
                notifyTime = it.take(5)
                validationFailed = false
            },
            label = { Text(stringResource(R.string.profile_notify_time_label)) },
            trailingIcon = {
                TextButton(
                    onClick = { showTimePicker = true },
                    enabled = !state.isBusy,
                ) {
                    Text(stringResource(R.string.profile_pick_time_action), color = colors.accent)
                }
            },
            singleLine = true,
            enabled = !state.isBusy,
            colors = fieldColors,
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier.fillMaxWidth(),
        )

        Text(
            text = stringResource(R.string.profile_locale_label),
            style = MaterialTheme.typography.labelMedium,
            color = colors.textMuted,
        )
        val locales = listOf("pl" to "Polski", "en" to "English")
        SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
            locales.forEachIndexed { idx, (code, label) ->
                SegmentedButton(
                    selected = locale.equals(code, ignoreCase = true),
                    onClick = { locale = code },
                    enabled = !state.isBusy,
                    shape = SegmentedButtonDefaults.itemShape(idx, locales.size),
                    border = BorderStroke(1.dp, colors.borderStrong),
                    colors = SegmentedButtonDefaults.colors(
                        activeContainerColor = colors.accentSoft,
                        activeContentColor = colors.accent,
                        inactiveContainerColor = colors.surface,
                        inactiveContentColor = colors.textSecondary,
                    ),
                ) {
                    Text(label, style = MaterialTheme.typography.labelMedium)
                }
            }
        }

        if (validationFailed) {
            Text(
                text = stringResource(R.string.profile_validation_error),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.danger,
            )
        }

        Button(
            onClick = {
                val request = SettingsValidators.buildProfileRequest(currency, timezone, locale, notifyTime)
                if (request == null) {
                    validationFailed = true
                    return@Button
                }
                validationFailed = false
                onSave(request, savedText) { updated ->
                    onUserUpdated(updated)
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                        context.getSystemService(LocaleManager::class.java)?.applicationLocales =
                            LocaleList.forLanguageTags(updated.locale)
                    }
                }
            },
            enabled = !state.isBusy,
            colors = ButtonDefaults.buttonColors(
                containerColor = colors.accent,
                contentColor = MaterialTheme.colorScheme.onPrimary,
            ),
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier
                .fillMaxWidth()
                .height(48.dp),
        ) {
            if (state.isBusy) {
                CircularProgressIndicator(
                    modifier = Modifier.size(18.dp),
                    strokeWidth = 2.dp,
                    color = MaterialTheme.colorScheme.onPrimary,
                )
            } else {
                Text(stringResource(R.string.action_save), style = MaterialTheme.typography.titleMedium)
            }
        }
    }
}

@Composable
fun CategoriesSettingsScreen(
    categories: List<CategoryDto>,
    defaultCurrency: String,
    state: SettingsUiState,
    onSave: (editingId: String?, CategoryRequestDto) -> Unit,
    onDelete: (String) -> Unit,
    onSaveBudgets: (UpdateBudgetsRequestDto, String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    var showDialog by remember { mutableStateOf(false) }
    var editing by remember { mutableStateOf<CategoryDto?>(null) }
    var deleting by remember { mutableStateOf<CategoryDto?>(null) }

    val budgetSummary = state.budgetSummary
    val currency = budgetSummary?.baseCurrency ?: defaultCurrency
    val savedBudgetsMsg = stringResource(R.string.budgets_saved)
    var overallBudgetInput by remember(budgetSummary?.overallMonthlyLimit) {
        mutableStateOf(budgetSummary?.overallMonthlyLimit?.toPlainString().orEmpty())
    }
    val categoryBudgetInputs = remember(categories, budgetSummary) {
        mutableStateMapOf<String, String>().apply {
            categories.forEach { cat ->
                val fromSummary = budgetSummary?.categories?.firstOrNull { it.categoryId == cat.id }?.monthlyLimit
                val initial = fromSummary ?: cat.monthlyBudgetLimit
                put(cat.id, initial?.toPlainString().orEmpty())
            }
        }
    }
    var budgetValidationError by remember { mutableStateOf(false) }

    if (showDialog) {
        CategoryEditorDialog(
            initial = editing,
            onDismiss = { showDialog = false },
            onSave = { req ->
                showDialog = false
                onSave(editing?.id, req)
            },
        )
    }

    deleting?.let { target ->
        ConfirmDestructiveDialog(
            title = stringResource(R.string.confirm_delete_title, target.name),
            body = stringResource(R.string.confirm_delete_body),
            confirmLabel = stringResource(R.string.detail_action_delete),
            onDismiss = { deleting = null },
            onConfirm = {
                deleting = null
                onDelete(target.id)
            },
        )
    }

    LazyColumn(
        modifier = modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        item(key = "cat_banners") { SettingsStatusBanners(state) }

        item(key = "budgets_editor") {
            MonthlyBudgetsSettingsCard(
                currency = currency,
                categories = categories,
                budgetSummary = budgetSummary,
                overallInput = overallBudgetInput,
                onOverallChange = {
                    overallBudgetInput = it
                    budgetValidationError = false
                },
                categoryInputs = categoryBudgetInputs,
                onCategoryInputChange = { catId, value ->
                    categoryBudgetInputs[catId] = value
                    budgetValidationError = false
                },
                validationError = budgetValidationError,
                isBusy = state.isBusy,
                onSave = {
                    val (overallOk, overallLimit) = FinanceHelpers.parseOptionalPositiveMoney(overallBudgetInput)
                    if (!overallOk) {
                        budgetValidationError = true
                        return@MonthlyBudgetsSettingsCard
                    }
                    val catLimits = mutableListOf<CategoryBudgetLimitInputDto>()
                    for (cat in categories) {
                        val (ok, limit) = FinanceHelpers.parseOptionalPositiveMoney(
                            categoryBudgetInputs[cat.id].orEmpty(),
                        )
                        if (!ok) {
                            budgetValidationError = true
                            return@MonthlyBudgetsSettingsCard
                        }
                        catLimits += CategoryBudgetLimitInputDto(
                            categoryId = cat.id,
                            monthlyBudgetLimit = limit,
                        )
                    }
                    budgetValidationError = false
                    onSaveBudgets(
                        UpdateBudgetsRequestDto(
                            overallMonthlyLimit = overallLimit,
                            categoryLimits = catLimits,
                        ),
                        savedBudgetsMsg,
                    )
                },
            )
        }

        item(key = "cat_divider") {
            HorizontalDivider(thickness = 1.dp, color = colors.border)
        }

        item(key = "cat_add") {
            Button(
                onClick = {
                    editing = null
                    showDialog = true
                },
                enabled = !state.isBusy,
                colors = ButtonDefaults.buttonColors(
                    containerColor = colors.accent,
                    contentColor = MaterialTheme.colorScheme.onPrimary,
                ),
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier
                    .fillMaxWidth()
                    .height(48.dp),
            ) {
                Text(stringResource(R.string.category_add_title))
            }
        }

        if (categories.isEmpty()) {
            item(key = "cat_empty") {
                Text(
                    text = stringResource(R.string.categories_empty),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textMuted,
                )
            }
        } else {
            items(categories, key = { it.id }) { cat ->
                Column {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Box(
                            modifier = Modifier
                                .size(14.dp)
                                .background(parseHexColor(cat.colorHex, colors.accent), CircleShape),
                        )
                        Spacer(modifier = Modifier.width(12.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(cat.name, style = MaterialTheme.typography.bodyLarge, color = colors.text)
                            val limitText = cat.monthlyBudgetLimit?.let { lim ->
                                " • ${stringResource(R.string.category_limit_badge_format, MoneyFormat.format(lim, currency))}"
                            }.orEmpty()
                            Text(
                                text = "${cat.colorHex}$limitText",
                                fontFamily = RecuraMonoFont,
                                style = MaterialTheme.typography.labelSmall,
                                color = colors.textMuted,
                            )
                        }
                        TextButton(
                            onClick = {
                                editing = cat
                                showDialog = true
                            },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.detail_action_edit), color = colors.accent)
                        }
                        TextButton(
                            onClick = { deleting = cat },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.detail_action_delete), color = colors.danger)
                        }
                    }
                    HorizontalDivider(thickness = 1.dp, color = colors.border)
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun CategoryEditorDialog(
    initial: CategoryDto?,
    onDismiss: () -> Unit,
    onSave: (CategoryRequestDto) -> Unit,
) {
    val colors = RecuraTheme.colors
    var name by remember { mutableStateOf(initial?.name.orEmpty()) }
    var colorHex by remember { mutableStateOf(initial?.colorHex ?: SettingsValidators.PRESET_CATEGORY_COLORS.first()) }
    var invalid by remember { mutableStateOf(false) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = {
            Text(
                text = stringResource(if (initial == null) R.string.category_add_title else R.string.category_edit_title),
                color = colors.text,
            )
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                OutlinedTextField(
                    value = name,
                    onValueChange = {
                        name = it
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.form_name_label)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                Text(
                    text = stringResource(R.string.category_color_label),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.textMuted,
                )
                FlowRow(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    SettingsValidators.PRESET_CATEGORY_COLORS.forEach { preset ->
                        val selected = colorHex.equals(preset, ignoreCase = true)
                        Box(
                            modifier = Modifier
                                .size(30.dp)
                                .background(parseHexColor(preset, colors.accent), CircleShape)
                                .border(
                                    width = if (selected) 2.5.dp else 1.dp,
                                    color = if (selected) colors.text else colors.border,
                                    shape = CircleShape,
                                )
                                .clickable {
                                    colorHex = preset
                                    invalid = false
                                },
                        )
                    }
                }
                OutlinedTextField(
                    value = colorHex,
                    onValueChange = {
                        colorHex = it.take(7)
                        invalid = false
                    },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                if (invalid) {
                    Text(
                        text = stringResource(R.string.category_validation_error),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    val req = SettingsValidators.buildCategoryRequest(name, colorHex)
                        ?.copy(icon = initial?.icon, monthlyBudgetLimit = initial?.monthlyBudgetLimit)
                    if (req == null) invalid = true else onSave(req)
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

@Composable
fun PaymentMethodsSettingsScreen(
    paymentMethods: List<PaymentMethodDto>,
    state: SettingsUiState,
    onSave: (editingId: String?, PaymentMethodRequestDto) -> Unit,
    onDelete: (String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    var showDialog by remember { mutableStateOf(false) }
    var editing by remember { mutableStateOf<PaymentMethodDto?>(null) }
    var deleting by remember { mutableStateOf<PaymentMethodDto?>(null) }

    if (showDialog) {
        PaymentMethodEditorDialog(
            initial = editing,
            onDismiss = { showDialog = false },
            onSave = { req ->
                showDialog = false
                onSave(editing?.id, req)
            },
        )
    }

    deleting?.let { target ->
        ConfirmDestructiveDialog(
            title = stringResource(R.string.confirm_delete_title, target.name),
            body = stringResource(R.string.confirm_delete_body),
            confirmLabel = stringResource(R.string.detail_action_delete),
            onDismiss = { deleting = null },
            onConfirm = {
                deleting = null
                onDelete(target.id)
            },
        )
    }

    LazyColumn(
        modifier = modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        item(key = "pm_banners") { SettingsStatusBanners(state) }

        item(key = "pm_add") {
            Button(
                onClick = {
                    editing = null
                    showDialog = true
                },
                enabled = !state.isBusy,
                colors = ButtonDefaults.buttonColors(
                    containerColor = colors.accent,
                    contentColor = MaterialTheme.colorScheme.onPrimary,
                ),
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier
                    .fillMaxWidth()
                    .height(48.dp),
            ) {
                Text(stringResource(R.string.pm_add_title))
            }
        }

        if (paymentMethods.isEmpty()) {
            item(key = "pm_empty") {
                Text(
                    text = stringResource(R.string.payment_methods_empty),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textMuted,
                )
            }
        } else {
            items(paymentMethods, key = { it.id }) { pm ->
                Column {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(pm.name, style = MaterialTheme.typography.bodyLarge, color = colors.text)
                            val typeText = paymentMethodTypeLabel(pm.type)
                            val expiryText = if (pm.expiryMonth != null && pm.expiryYear != null) {
                                " • ${stringResource(R.string.pm_expiry_format, pm.expiryMonth, pm.expiryYear)}"
                            } else {
                                ""
                            }
                            Text(
                                text = "$typeText$expiryText",
                                style = MaterialTheme.typography.labelMedium,
                                color = colors.textMuted,
                            )
                        }
                        TextButton(
                            onClick = {
                                editing = pm
                                showDialog = true
                            },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.detail_action_edit), color = colors.accent)
                        }
                        TextButton(
                            onClick = { deleting = pm },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.detail_action_delete), color = colors.danger)
                        }
                    }
                    HorizontalDivider(thickness = 1.dp, color = colors.border)
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun PaymentMethodEditorDialog(
    initial: PaymentMethodDto?,
    onDismiss: () -> Unit,
    onSave: (PaymentMethodRequestDto) -> Unit,
) {
    val colors = RecuraTheme.colors
    var name by remember { mutableStateOf(initial?.name.orEmpty()) }
    var type by remember { mutableStateOf(initial?.type ?: "Card") }
    var expiryMonth by remember { mutableStateOf(initial?.expiryMonth?.toString().orEmpty()) }
    var expiryYear by remember { mutableStateOf(initial?.expiryYear?.toString().orEmpty()) }
    var invalid by remember { mutableStateOf(false) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = {
            Text(
                text = stringResource(if (initial == null) R.string.pm_add_title else R.string.pm_edit_title),
                color = colors.text,
            )
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                OutlinedTextField(
                    value = name,
                    onValueChange = {
                        name = it
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.form_name_label)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                Text(
                    text = stringResource(R.string.pm_type_label),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.textMuted,
                )
                FlowRow(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalArrangement = Arrangement.spacedBy(4.dp),
                ) {
                    SettingsValidators.PAYMENT_METHOD_TYPES.forEach { option ->
                        val selected = type == option
                        FilterChip(
                            selected = selected,
                            onClick = {
                                type = option
                                invalid = false
                            },
                            label = { Text(paymentMethodTypeLabel(option), style = MaterialTheme.typography.labelSmall) },
                            border = BorderStroke(1.dp, if (selected) colors.accent else colors.borderStrong),
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = colors.accentSoft,
                                selectedLabelColor = colors.accent,
                            ),
                        )
                    }
                }
                if (type == "Card") {
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        OutlinedTextField(
                            value = expiryMonth,
                            onValueChange = {
                                expiryMonth = it.filter(Char::isDigit).take(2)
                                invalid = false
                            },
                            label = { Text(stringResource(R.string.pm_expiry_month_label)) },
                            singleLine = true,
                            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                            modifier = Modifier.weight(1f),
                        )
                        OutlinedTextField(
                            value = expiryYear,
                            onValueChange = {
                                expiryYear = it.filter(Char::isDigit).take(4)
                                invalid = false
                            },
                            label = { Text(stringResource(R.string.pm_expiry_year_label)) },
                            singleLine = true,
                            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                            modifier = Modifier.weight(1f),
                        )
                    }
                }
                if (invalid) {
                    Text(
                        text = stringResource(R.string.pm_validation_error),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    val monthVal = if (type == "Card") expiryMonth else ""
                    val yearVal = if (type == "Card") expiryYear else ""
                    val req = SettingsValidators.buildPaymentMethodRequest(name, type, monthVal, yearVal)
                    if (req == null) invalid = true else onSave(req)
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

@Composable
private fun MonthlyBudgetsSettingsCard(
    currency: String,
    categories: List<CategoryDto>,
    budgetSummary: BudgetSummaryDto?,
    overallInput: String,
    onOverallChange: (String) -> Unit,
    categoryInputs: Map<String, String>,
    onCategoryInputChange: (String, String) -> Unit,
    validationError: Boolean,
    isBusy: Boolean,
    onSave: () -> Unit,
) {
    val colors = RecuraTheme.colors
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
            .background(colors.surfaceLow, RoundedCornerShape(10.dp))
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Text(
            text = stringResource(R.string.budgets_section_title),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        Text(
            text = stringResource(R.string.budgets_section_subtitle),
            style = MaterialTheme.typography.bodySmall,
            color = colors.textMuted,
        )
        OutlinedTextField(
            value = overallInput,
            onValueChange = onOverallChange,
            label = { Text(stringResource(R.string.budgets_overall_label_format, currency)) },
            supportingText = budgetSummary?.let { summary ->
                {
                    Text(
                        stringResource(
                            R.string.budgets_current_spend_format,
                            MoneyFormat.format(summary.overallMonthlySpend, currency),
                        ),
                    )
                }
            },
            singleLine = true,
            enabled = !isBusy,
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier.fillMaxWidth(),
        )
        categories.forEach { cat ->
            val currentSpend = budgetSummary?.categories?.firstOrNull { it.categoryId == cat.id }?.currentMonthlySpend
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                Box(
                    modifier = Modifier
                        .size(10.dp)
                        .background(parseHexColor(cat.colorHex, colors.accent), CircleShape),
                )
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = cat.name,
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.text,
                    )
                    if (currentSpend != null) {
                        Text(
                            text = stringResource(
                                R.string.budgets_current_spend_format,
                                MoneyFormat.format(currentSpend, currency),
                            ),
                            style = MaterialTheme.typography.labelSmall,
                            color = colors.textMuted,
                        )
                    }
                }
                OutlinedTextField(
                    value = categoryInputs[cat.id].orEmpty(),
                    onValueChange = { onCategoryInputChange(cat.id, it) },
                    placeholder = { Text(currency) },
                    singleLine = true,
                    enabled = !isBusy,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Decimal),
                    shape = RoundedCornerShape(8.dp),
                    modifier = Modifier.width(120.dp),
                )
            }
        }
        if (validationError) {
            Text(
                text = stringResource(R.string.budgets_validation_error),
                style = MaterialTheme.typography.labelMedium,
                color = colors.danger,
            )
        }
        Button(
            onClick = onSave,
            enabled = !isBusy,
            colors = ButtonDefaults.buttonColors(
                containerColor = colors.accent,
                contentColor = MaterialTheme.colorScheme.onPrimary,
            ),
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier
                .fillMaxWidth()
                .height(44.dp),
        ) {
            Text(stringResource(R.string.budgets_save_button))
        }
    }
}

@Composable
private fun paymentMethodTypeLabel(type: String): String = when (type) {
    "Card" -> stringResource(R.string.pm_type_card)
    "BankAccount" -> stringResource(R.string.pm_type_bank)
    "PayPal" -> stringResource(R.string.pm_type_paypal)
    else -> stringResource(R.string.pm_type_other)
}
