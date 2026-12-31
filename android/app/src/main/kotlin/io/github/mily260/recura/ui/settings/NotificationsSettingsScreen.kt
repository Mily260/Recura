package io.github.mily260.recura.ui.settings

import android.Manifest
import android.content.pm.PackageManager
import android.os.Build
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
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
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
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
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.NotificationChannelDto
import io.github.mily260.recura.data.remote.NotificationSummaryPreferencesDto
import io.github.mily260.recura.data.remote.UpdateNotificationChannelRequestDto
import io.github.mily260.recura.data.remote.UpsertNotificationChannelRequestDto
import io.github.mily260.recura.domain.SettingsValidators
import io.github.mily260.recura.ui.theme.RecuraMonoFont
import io.github.mily260.recura.ui.theme.RecuraTheme

@Composable
fun NotificationsSettingsScreen(
    state: SettingsUiState,
    localRemindersEnabled: Boolean,
    onLocalRemindersChange: (Boolean) -> Unit,
    onUpdateSummaryPreferences: (NotificationSummaryPreferencesDto) -> Unit,
    onUpsertChannel: (UpsertNotificationChannelRequestDto) -> Unit,
    onUpdateChannel: (String, UpdateNotificationChannelRequestDto) -> Unit,
    onDeleteChannel: (String) -> Unit,
    onTestChannel: (String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current
    var permissionDenied by remember { mutableStateOf(false) }
    val notificationPermissionLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission(),
    ) { granted ->
        if (granted) {
            permissionDenied = false
            onLocalRemindersChange(true)
        } else {
            permissionDenied = true
            onLocalRemindersChange(false)
        }
    }

    val emailChannel = state.notificationChannels.firstOrNull { it.type.equals("Email", ignoreCase = true) }
    val webhookChannels = state.notificationChannels.filter { it.type.equals("Webhook", ignoreCase = true) }
    val smtpConfigured = state.notificationConfig?.smtpConfigured == true

    var emailEnabled by remember(emailChannel?.id, emailChannel?.isEnabled) {
        mutableStateOf(emailChannel?.isEnabled ?: false)
    }

    var showWebhookDialog by remember { mutableStateOf(false) }
    var editingWebhook by remember { mutableStateOf<NotificationChannelDto?>(null) }
    var deletingWebhook by remember { mutableStateOf<NotificationChannelDto?>(null) }

    deletingWebhook?.let { target ->
        val cfg = SettingsValidators.parseWebhookConfig(target.configJson)
        ConfirmDestructiveDialog(
            title = stringResource(R.string.confirm_delete_title, cfg.preset),
            body = stringResource(R.string.confirm_delete_body),
            confirmLabel = stringResource(R.string.detail_action_delete),
            onDismiss = { deletingWebhook = null },
            onConfirm = {
                deletingWebhook = null
                onDeleteChannel(target.id)
            },
        )
    }

    if (showWebhookDialog) {
        WebhookChannelDialog(
            initial = editingWebhook,
            onDismiss = { showWebhookDialog = false },
            onSave = { isEnabled, configJson ->
                val target = editingWebhook
                showWebhookDialog = false
                if (target == null) {
                    onUpsertChannel(
                        UpsertNotificationChannelRequestDto(
                            type = "Webhook",
                            isEnabled = isEnabled,
                            configJson = configJson,
                        ),
                    )
                } else {
                    onUpdateChannel(
                        target.id,
                        UpdateNotificationChannelRequestDto(
                            isEnabled = isEnabled,
                            configJson = configJson,
                        ),
                    )
                }
            },
        )
    }

    LazyColumn(
        modifier = modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        item(key = "notif_banners") { SettingsStatusBanners(state) }

        // On-device local WorkManager reminders
        item(key = "local_reminders_section") {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                    .background(colors.surface, RoundedCornerShape(10.dp))
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp),
            ) {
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
                            text = stringResource(R.string.notif_local_section_title),
                            style = MaterialTheme.typography.titleMedium,
                            color = colors.text,
                        )
                        Text(
                            text = stringResource(R.string.notif_local_section_subtitle),
                            style = MaterialTheme.typography.bodySmall,
                            color = colors.textSecondary,
                        )
                    }
                    Switch(
                        checked = localRemindersEnabled,
                        onCheckedChange = { wantEnable ->
                            if (!wantEnable) {
                                permissionDenied = false
                                onLocalRemindersChange(false)
                            } else if (
                                Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
                                ContextCompat.checkSelfPermission(
                                    context,
                                    Manifest.permission.POST_NOTIFICATIONS,
                                ) != PackageManager.PERMISSION_GRANTED
                            ) {
                                notificationPermissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                            } else {
                                permissionDenied = false
                                onLocalRemindersChange(true)
                            }
                        },
                        colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
                    )
                }

                if (permissionDenied) {
                    Text(
                        text = stringResource(R.string.notif_local_permission_denied),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        }

        // Automatic Recura Wrapped summaries
        item(key = "wrapped_summaries_section") {
            val prefs = state.summaryPreferences
            val controlsEnabled = !state.isBusy && prefs != null
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                    .background(colors.surface, RoundedCornerShape(10.dp))
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp),
            ) {
                Text(
                    text = stringResource(R.string.notif_wrapped_section_title),
                    style = MaterialTheme.typography.titleMedium,
                    color = colors.text,
                )
                if (state.summaryPreferencesLoadFailed) {
                    Text(
                        text = stringResource(R.string.notif_wrapped_load_error),
                        style = MaterialTheme.typography.bodySmall,
                        color = colors.danger,
                    )
                }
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
                            text = stringResource(R.string.notif_wrapped_monthly_title),
                            style = MaterialTheme.typography.bodyLarge,
                            color = colors.text,
                        )
                        Text(
                            text = stringResource(R.string.notif_wrapped_monthly_subtitle),
                            style = MaterialTheme.typography.bodySmall,
                            color = colors.textSecondary,
                        )
                    }
                    Switch(
                        checked = prefs?.monthlySummaryEnabled ?: false,
                        onCheckedChange = { enabled ->
                            prefs?.let { onUpdateSummaryPreferences(it.copy(monthlySummaryEnabled = enabled)) }
                        },
                        enabled = controlsEnabled,
                        colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
                    )
                }
                HorizontalDivider(thickness = 1.dp, color = colors.border)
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
                            text = stringResource(R.string.notif_wrapped_yearly_title),
                            style = MaterialTheme.typography.bodyLarge,
                            color = colors.text,
                        )
                        Text(
                            text = stringResource(R.string.notif_wrapped_yearly_subtitle),
                            style = MaterialTheme.typography.bodySmall,
                            color = colors.textSecondary,
                        )
                    }
                    Switch(
                        checked = prefs?.yearlySummaryEnabled ?: false,
                        onCheckedChange = { enabled ->
                            prefs?.let { onUpdateSummaryPreferences(it.copy(yearlySummaryEnabled = enabled)) }
                        },
                        enabled = controlsEnabled,
                        colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
                    )
                }
            }
        }

        if (state.testResultSuccess != null) {
            item(key = "notif_test_result") {
                val ok = state.testResultSuccess
                Text(
                    text = if (ok) {
                        stringResource(R.string.notif_test_success)
                    } else {
                        stringResource(
                            R.string.notif_test_failed_format,
                            state.testResultMessage ?: "Error",
                        )
                    },
                    style = MaterialTheme.typography.bodyMedium,
                    color = if (ok) colors.accent else colors.danger,
                    modifier = Modifier
                        .fillMaxWidth()
                        .background(if (ok) colors.accentSoft else colors.surfaceLow, RoundedCornerShape(10.dp))
                        .padding(12.dp),
                )
            }
        }

        // Email section
        item(key = "email_section") {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                    .background(colors.surface, RoundedCornerShape(10.dp))
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween,
                ) {
                    Text(
                        text = stringResource(R.string.notif_email_title),
                        style = MaterialTheme.typography.titleMedium,
                        color = colors.text,
                    )
                    Switch(
                        checked = emailEnabled,
                        onCheckedChange = { emailEnabled = it },
                        enabled = smtpConfigured && !state.isBusy,
                        colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
                    )
                }

                if (!smtpConfigured) {
                    Text(
                        text = stringResource(R.string.notif_smtp_not_configured),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.textMuted,
                    )
                } else {
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Button(
                            onClick = {
                                onUpsertChannel(
                                    UpsertNotificationChannelRequestDto(
                                        type = "Email",
                                        isEnabled = emailEnabled,
                                        configJson = SettingsValidators.buildEmailConfigJson(null),
                                    ),
                                )
                            },
                            enabled = !state.isBusy,
                            colors = ButtonDefaults.buttonColors(
                                containerColor = colors.accent,
                                contentColor = MaterialTheme.colorScheme.onPrimary,
                            ),
                            shape = RoundedCornerShape(8.dp),
                            modifier = Modifier.weight(1f),
                        ) {
                            Text(stringResource(R.string.action_save))
                        }
                        if (emailChannel != null) {
                            OutlinedButton(
                                onClick = { onTestChannel(emailChannel.id) },
                                enabled = !state.isBusy,
                                border = BorderStroke(1.dp, colors.borderStrong),
                                shape = RoundedCornerShape(8.dp),
                                modifier = Modifier.weight(1f),
                            ) {
                                Text(stringResource(R.string.notif_test_button), color = colors.text)
                            }
                        }
                    }
                }
            }
        }

        // Webhooks header
        item(key = "webhooks_header") {
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween,
            ) {
                Text(
                    text = stringResource(R.string.notif_webhooks_title),
                    style = MaterialTheme.typography.titleMedium,
                    color = colors.text,
                )
                TextButton(
                    onClick = {
                        editingWebhook = null
                        showWebhookDialog = true
                    },
                    enabled = !state.isBusy,
                ) {
                    Text(stringResource(R.string.notif_add_webhook), color = colors.accent)
                }
            }
        }

        if (webhookChannels.isEmpty()) {
            item(key = "webhooks_empty") {
                Text(
                    text = stringResource(R.string.notif_webhooks_empty),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textMuted,
                )
            }
        } else {
            items(webhookChannels, key = { it.id }) { channel ->
                val cfg = SettingsValidators.parseWebhookConfig(channel.configJson)
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                        .background(colors.surface, RoundedCornerShape(10.dp))
                        .padding(14.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween,
                    ) {
                        Text(
                            text = cfg.preset,
                            style = MaterialTheme.typography.titleMedium,
                            color = colors.text,
                        )
                        Switch(
                            checked = channel.isEnabled,
                            onCheckedChange = { enabled ->
                                onUpdateChannel(
                                    channel.id,
                                    UpdateNotificationChannelRequestDto(isEnabled = enabled, configJson = null),
                                )
                            },
                            enabled = !state.isBusy,
                            colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
                        )
                    }
                    Text(
                        text = SettingsValidators.maskWebhookUrlForDisplay(cfg.url),
                        fontFamily = RecuraMonoFont,
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.textSecondary,
                        maxLines = 2,
                        overflow = TextOverflow.Ellipsis,
                    )
                    HorizontalDivider(thickness = 1.dp, color = colors.border)
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.End,
                    ) {
                        TextButton(
                            onClick = { onTestChannel(channel.id) },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.notif_test_button), color = colors.accent)
                        }
                        Spacer(modifier = Modifier.width(4.dp))
                        TextButton(
                            onClick = {
                                editingWebhook = channel
                                showWebhookDialog = true
                            },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.detail_action_edit), color = colors.text)
                        }
                        TextButton(
                            onClick = { deletingWebhook = channel },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.detail_action_delete), color = colors.danger)
                        }
                    }
                }
            }
        }

        item(key = "notif_bottom_spacer") { Spacer(modifier = Modifier.height(16.dp)) }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun WebhookChannelDialog(
    initial: NotificationChannelDto?,
    onDismiss: () -> Unit,
    onSave: (isEnabled: Boolean, configJson: String) -> Unit,
) {
    val colors = RecuraTheme.colors
    val parsed = remember(initial) {
        initial?.configJson?.let(SettingsValidators::parseWebhookConfig)
    }
    var preset by remember { mutableStateOf(parsed?.preset ?: "Generic") }
    var url by remember { mutableStateOf(parsed?.url.orEmpty()) }
    var chatId by remember { mutableStateOf(parsed?.chatId.orEmpty()) }
    var token by remember { mutableStateOf("") }
    var isEnabled by remember { mutableStateOf(initial?.isEnabled ?: true) }
    var invalid by remember { mutableStateOf(false) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = {
            Text(
                text = stringResource(if (initial == null) R.string.notif_add_webhook else R.string.notif_edit_webhook),
                color = colors.text,
            )
        },
        text = {
            Column(
                modifier = Modifier.verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                Text(
                    text = stringResource(R.string.notif_preset_label),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.textMuted,
                )
                FlowRow(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalArrangement = Arrangement.spacedBy(4.dp),
                ) {
                    SettingsValidators.WEBHOOK_PRESETS.forEach { option ->
                        val selected = preset == option
                        FilterChip(
                            selected = selected,
                            onClick = {
                                preset = option
                                invalid = false
                            },
                            label = { Text(option, style = MaterialTheme.typography.labelSmall) },
                            border = BorderStroke(1.dp, if (selected) colors.accent else colors.borderStrong),
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = colors.accentSoft,
                                selectedLabelColor = colors.accent,
                            ),
                        )
                    }
                }
                OutlinedTextField(
                    value = url,
                    onValueChange = {
                        url = it
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.notif_url_label)) },
                    placeholder = if (preset == "Telegram") {
                        { Text("https://api.telegram.org/bot<TOKEN>/sendMessage", style = MaterialTheme.typography.labelSmall) }
                    } else {
                        null
                    },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                if (preset == "Telegram") {
                    OutlinedTextField(
                        value = chatId,
                        onValueChange = {
                            chatId = it
                            invalid = false
                        },
                        label = { Text(stringResource(R.string.notif_chat_id_label)) },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth(),
                    )
                }
                if (preset == "Ntfy" || preset == "Gotify" || preset == "HomeAssistant" || preset == "Generic") {
                    OutlinedTextField(
                        value = token,
                        onValueChange = { token = it },
                        label = { Text(stringResource(R.string.notif_token_label)) },
                        singleLine = true,
                        visualTransformation = PasswordVisualTransformation(),
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password),
                        modifier = Modifier.fillMaxWidth(),
                    )
                    if (parsed?.hasToken == true) {
                        Text(
                            text = stringResource(R.string.notif_token_saved_hint),
                            style = MaterialTheme.typography.labelSmall,
                            color = colors.textMuted,
                        )
                    }
                }
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween,
                ) {
                    Text(
                        text = stringResource(R.string.notif_enabled_label),
                        color = colors.text,
                        modifier = Modifier
                            .weight(1f)
                            .padding(end = 12.dp),
                    )
                    Switch(
                        checked = isEnabled,
                        onCheckedChange = { isEnabled = it },
                        colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
                    )
                }
                if (invalid) {
                    Text(
                        text = stringResource(R.string.notif_webhook_validation_error),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    val json = SettingsValidators.buildWebhookConfigJson(url, preset, chatId, token)
                    if (json == null) invalid = true else onSave(isEnabled, json)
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
