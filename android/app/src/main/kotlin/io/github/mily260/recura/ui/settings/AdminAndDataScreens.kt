package io.github.mily260.recura.ui.settings

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Checkbox
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.remote.AdminOidcProviderDto
import io.github.mily260.recura.data.remote.ApiTokenDto
import io.github.mily260.recura.data.remote.CreateApiTokenRequestDto
import io.github.mily260.recura.data.remote.UpsertOidcProviderRequestDto
import io.github.mily260.recura.domain.SettingsValidators
import io.github.mily260.recura.ui.ledger.copySensitiveText
import io.github.mily260.recura.ui.ledger.formatShortDate
import io.github.mily260.recura.ui.theme.RecuraMonoFont
import io.github.mily260.recura.ui.theme.RecuraTheme
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.InputStream
import java.time.LocalDate

private fun copyText(context: Context, label: String, text: String) {
    val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
    cm.setPrimaryClip(ClipData.newPlainText(label, text))
}

@Composable
fun ApiTokensSettingsScreen(
    state: SettingsUiState,
    onCreateToken: (CreateApiTokenRequestDto) -> Unit,
    onRevokeToken: (String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current
    var showCreateDialog by remember { mutableStateOf(false) }
    var revokingToken by remember { mutableStateOf<ApiTokenDto?>(null) }
    var copiedToken by remember(state.newlyCreatedTokenPlaintext) { mutableStateOf(false) }

    if (showCreateDialog) {
        CreateApiTokenDialog(
            onDismiss = { showCreateDialog = false },
            onCreate = { req ->
                showCreateDialog = false
                onCreateToken(req)
            },
        )
    }

    revokingToken?.let { target ->
        ConfirmDestructiveDialog(
            title = stringResource(R.string.confirm_revoke_token_title, target.name),
            body = stringResource(R.string.confirm_revoke_token_body),
            confirmLabel = stringResource(R.string.tokens_revoke),
            onDismiss = { revokingToken = null },
            onConfirm = {
                revokingToken = null
                onRevokeToken(target.id)
            },
        )
    }

    LazyColumn(
        modifier = modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        item(key = "tokens_banners") { SettingsStatusBanners(state) }

        if (state.newlyCreatedTokenPlaintext != null) {
            item(key = "token_created_box") {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .border(BorderStroke(1.dp, colors.accent), RoundedCornerShape(10.dp))
                        .background(colors.accentSoft, RoundedCornerShape(10.dp))
                        .padding(14.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    Text(
                        text = stringResource(R.string.tokens_one_time_warning),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.warning,
                    )
                    Text(
                        text = state.newlyCreatedTokenPlaintext,
                        fontFamily = RecuraMonoFont,
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.text,
                    )
                    OutlinedButton(
                        onClick = {
                            copySensitiveText(context, "Recura PAT", state.newlyCreatedTokenPlaintext)
                            copiedToken = true
                        },
                        border = BorderStroke(1.dp, colors.accent),
                        shape = RoundedCornerShape(8.dp),
                    ) {
                        Text(stringResource(R.string.action_copy), color = colors.accent)
                    }
                    if (copiedToken) {
                        Text(
                            text = stringResource(R.string.tokens_copied),
                            style = MaterialTheme.typography.labelSmall,
                            color = colors.accent,
                        )
                    }
                }
            }
        }

        item(key = "tokens_create_btn") {
            Button(
                onClick = { showCreateDialog = true },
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
                Text(stringResource(R.string.tokens_create_button))
            }
        }

        if (state.apiTokens.isEmpty()) {
            item(key = "tokens_empty") {
                Text(
                    text = stringResource(R.string.tokens_empty),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textMuted,
                )
            }
        } else {
            items(state.apiTokens, key = { it.id }) { token ->
                Column {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(token.name, style = MaterialTheme.typography.bodyLarge, color = colors.text)
                            val scopeLabel = stringResource(
                                if (token.scope.equals("ReadWrite", ignoreCase = true)) {
                                    R.string.tokens_scope_readwrite
                                } else {
                                    R.string.tokens_scope_readonly
                                },
                            )
                            Text(
                                text = "${token.tokenPrefix}… • $scopeLabel",
                                fontFamily = RecuraMonoFont,
                                style = MaterialTheme.typography.labelSmall,
                                color = colors.textMuted,
                            )
                            val metaParts = buildList {
                                token.expiresAt?.let(::formatIsoDateShort)?.let {
                                    add(stringResource(R.string.tokens_expires_on_format, it))
                                }
                                token.lastUsedAt?.let(::formatIsoDateShort)?.let {
                                    add(stringResource(R.string.tokens_last_used_format, it))
                                }
                            }
                            if (metaParts.isNotEmpty()) {
                                Text(
                                    text = metaParts.joinToString(" • "),
                                    style = MaterialTheme.typography.labelSmall,
                                    color = colors.textMuted,
                                )
                            }
                        }
                        TextButton(
                            onClick = { revokingToken = token },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.tokens_revoke), color = colors.danger)
                        }
                    }
                    HorizontalDivider(thickness = 1.dp, color = colors.border)
                }
            }
        }
    }
}

@Composable
private fun CreateApiTokenDialog(
    onDismiss: () -> Unit,
    onCreate: (CreateApiTokenRequestDto) -> Unit,
) {
    val colors = RecuraTheme.colors
    var name by remember { mutableStateOf("") }
    var scope by remember { mutableStateOf("ReadOnly") }
    var expiresDays by remember { mutableStateOf("") }
    var invalid by remember { mutableStateOf(false) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = { Text(stringResource(R.string.tokens_create_title), color = colors.text) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                OutlinedTextField(
                    value = name,
                    onValueChange = {
                        name = it
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.tokens_name_label)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                Text(
                    text = stringResource(R.string.tokens_scope_label),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.textMuted,
                )
                val scopes = listOf(
                    "ReadOnly" to R.string.tokens_scope_readonly,
                    "ReadWrite" to R.string.tokens_scope_readwrite,
                )
                SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
                    scopes.forEachIndexed { idx, (value, labelRes) ->
                        SegmentedButton(
                            selected = scope == value,
                            onClick = { scope = value },
                            shape = SegmentedButtonDefaults.itemShape(idx, scopes.size),
                            border = BorderStroke(1.dp, colors.borderStrong),
                            colors = SegmentedButtonDefaults.colors(
                                activeContainerColor = colors.accentSoft,
                                activeContentColor = colors.accent,
                                inactiveContainerColor = colors.surface,
                                inactiveContentColor = colors.textSecondary,
                            ),
                        ) {
                            Text(stringResource(labelRes), style = MaterialTheme.typography.labelSmall)
                        }
                    }
                }
                OutlinedTextField(
                    value = expiresDays,
                    onValueChange = {
                        expiresDays = it.filter(Char::isDigit).take(4)
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.tokens_expires_days_label)) },
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                    modifier = Modifier.fillMaxWidth(),
                )
                if (invalid) {
                    Text(
                        text = stringResource(R.string.tokens_validation_error),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    val cleanName = name.trim()
                    val days = expiresDays.trim().takeIf { it.isNotEmpty() }?.toIntOrNull()
                    val daysBad = expiresDays.isNotBlank() && (days == null || days !in 1..3650)
                    if (cleanName.isEmpty() || cleanName.length > 100 || daysBad) {
                        invalid = true
                    } else {
                        onCreate(CreateApiTokenRequestDto(cleanName, scope, days))
                    }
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
fun OidcAdminSettingsScreen(
    serverUrl: String,
    state: SettingsUiState,
    onSaveProvider: (editingId: String?, UpsertOidcProviderRequestDto) -> Unit,
    onDeleteProvider: (String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current
    var showDialog by remember { mutableStateOf(false) }
    var editing by remember { mutableStateOf<AdminOidcProviderDto?>(null) }
    var deleting by remember { mutableStateOf<AdminOidcProviderDto?>(null) }
    var copiedSlug by remember { mutableStateOf<String?>(null) }

    if (showDialog) {
        OidcProviderEditorDialog(
            initial = editing,
            onDismiss = { showDialog = false },
            onSave = { req ->
                val id = editing?.id
                showDialog = false
                onSaveProvider(id, req)
            },
        )
    }

    deleting?.let { target ->
        ConfirmDestructiveDialog(
            title = stringResource(R.string.confirm_delete_title, target.displayName),
            body = stringResource(R.string.confirm_delete_body),
            confirmLabel = stringResource(R.string.detail_action_delete),
            onDismiss = { deleting = null },
            onConfirm = {
                deleting = null
                onDeleteProvider(target.id)
            },
        )
    }

    LazyColumn(
        modifier = modifier.fillMaxSize(),
        contentPadding = PaddingValues(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        item(key = "oidc_banners") { SettingsStatusBanners(state) }

        item(key = "oidc_add_btn") {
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
                Text(stringResource(R.string.oidc_add_provider))
            }
        }

        if (state.oidcProviders.isEmpty()) {
            item(key = "oidc_empty") {
                Text(
                    text = stringResource(R.string.oidc_admin_empty),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textMuted,
                )
            }
        } else {
            items(state.oidcProviders, key = { it.id }) { provider ->
                val callbackUrl = SettingsValidators.buildOidcCallbackUrl(serverUrl, provider.slug)
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                        .background(colors.surface, RoundedCornerShape(10.dp))
                        .padding(14.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp),
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween,
                    ) {
                        Text(
                            text = provider.displayName,
                            style = MaterialTheme.typography.titleMedium,
                            color = colors.text,
                            modifier = Modifier.weight(1f),
                        )
                        Text(
                            text = stringResource(
                                if (provider.isEnabled) R.string.oidc_status_enabled else R.string.oidc_status_disabled,
                            ),
                            style = MaterialTheme.typography.labelSmall,
                            color = if (provider.isEnabled) colors.accent else colors.textMuted,
                        )
                    }
                    Text(
                        text = provider.issuer,
                        fontFamily = RecuraMonoFont,
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.textSecondary,
                    )
                    Text(
                        text = "${stringResource(R.string.oidc_callback_label)}: $callbackUrl",
                        fontFamily = RecuraMonoFont,
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.textMuted,
                    )
                    if (copiedSlug == provider.slug) {
                        Text(
                            text = stringResource(R.string.oidc_callback_copied),
                            style = MaterialTheme.typography.labelSmall,
                            color = colors.accent,
                        )
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.End,
                    ) {
                        TextButton(
                            onClick = {
                                copyText(context, "OIDC Callback", callbackUrl)
                                copiedSlug = provider.slug
                            },
                        ) {
                            Text(stringResource(R.string.action_copy), color = colors.accent)
                        }
                        TextButton(
                            onClick = {
                                editing = provider
                                showDialog = true
                            },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.detail_action_edit), color = colors.text)
                        }
                        TextButton(
                            onClick = { deleting = provider },
                            enabled = !state.isBusy,
                        ) {
                            Text(stringResource(R.string.detail_action_delete), color = colors.danger)
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun OidcProviderEditorDialog(
    initial: AdminOidcProviderDto?,
    onDismiss: () -> Unit,
    onSave: (UpsertOidcProviderRequestDto) -> Unit,
) {
    val colors = RecuraTheme.colors
    var slug by remember { mutableStateOf(initial?.slug.orEmpty()) }
    var displayName by remember { mutableStateOf(initial?.displayName.orEmpty()) }
    var issuer by remember { mutableStateOf(initial?.issuer.orEmpty()) }
    var clientId by remember { mutableStateOf(initial?.clientId.orEmpty()) }
    var clientSecret by remember { mutableStateOf("") }
    var clearSecret by remember { mutableStateOf(false) }
    var scopes by remember { mutableStateOf(initial?.scopes ?: "openid profile email") }
    var isEnabled by remember { mutableStateOf(initial?.isEnabled ?: true) }
    var autoRegister by remember { mutableStateOf(initial?.autoRegister ?: true) }
    var invalid by remember { mutableStateOf(false) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = colors.surface,
        title = {
            Text(
                text = stringResource(if (initial == null) R.string.oidc_add_provider else R.string.oidc_edit_provider),
                color = colors.text,
            )
        },
        text = {
            Column(
                modifier = Modifier.verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                OutlinedTextField(
                    value = slug,
                    onValueChange = {
                        slug = it.lowercase()
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.oidc_slug_label)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = displayName,
                    onValueChange = {
                        displayName = it
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.oidc_display_name_label)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = issuer,
                    onValueChange = {
                        issuer = it
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.oidc_issuer_label)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = clientId,
                    onValueChange = {
                        clientId = it
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.oidc_client_id_label)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = clientSecret,
                    onValueChange = { clientSecret = it },
                    label = { Text(stringResource(R.string.oidc_client_secret_label)) },
                    singleLine = true,
                    visualTransformation = PasswordVisualTransformation(),
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password),
                    modifier = Modifier.fillMaxWidth(),
                )
                if (initial?.hasClientSecret == true) {
                    Text(
                        text = stringResource(R.string.oidc_secret_saved_hint),
                        style = MaterialTheme.typography.labelSmall,
                        color = colors.textMuted,
                    )
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Checkbox(checked = clearSecret, onCheckedChange = { clearSecret = it })
                        Text(
                            text = stringResource(R.string.oidc_clear_secret),
                            style = MaterialTheme.typography.labelMedium,
                            color = colors.textSecondary,
                        )
                    }
                }
                OutlinedTextField(
                    value = scopes,
                    onValueChange = {
                        scopes = it
                        invalid = false
                    },
                    label = { Text(stringResource(R.string.oidc_scopes_label)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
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
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween,
                ) {
                    Text(
                        text = stringResource(R.string.oidc_auto_register),
                        color = colors.text,
                        modifier = Modifier
                            .weight(1f)
                            .padding(end = 12.dp),
                    )
                    Switch(
                        checked = autoRegister,
                        onCheckedChange = { autoRegister = it },
                        colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
                    )
                }
                if (invalid) {
                    Text(
                        text = stringResource(R.string.oidc_validation_error),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.danger,
                    )
                }
            }
        },
        confirmButton = {
            TextButton(
                onClick = {
                    val req = SettingsValidators.buildOidcProviderRequest(
                        slug = slug,
                        displayName = displayName,
                        issuer = issuer,
                        clientId = clientId,
                        clientSecret = clientSecret,
                        clearClientSecret = clearSecret,
                        scopes = scopes,
                        isEnabled = isEnabled,
                        autoRegister = autoRegister,
                    )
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
fun DataPortabilitySettingsScreen(
    state: SettingsUiState,
    onExportJsonToUri: (write: (InputStream) -> Boolean, okMsg: String, failMsg: String) -> Unit,
    onExportCsvToUri: (dataset: String, write: (InputStream) -> Boolean, okMsg: String, failMsg: String) -> Unit,
    onImportJson: (wrappedPayload: String) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var importMode by rememberSaveable { mutableStateOf("Merge") }
    var invalidFileError by remember { mutableStateOf(false) }
    var fileTooLargeError by remember { mutableStateOf(false) }
    var pendingReplacePayload by remember { mutableStateOf<String?>(null) }

    pendingReplacePayload?.let { payload ->
        ConfirmDestructiveDialog(
            title = stringResource(R.string.data_import_replace_confirm_title),
            body = stringResource(R.string.data_import_replace_confirm_body),
            confirmLabel = stringResource(R.string.data_import_replace_confirm_action),
            onDismiss = { pendingReplacePayload = null },
            onConfirm = {
                pendingReplacePayload = null
                onImportJson(payload)
            },
        )
    }

    val exportedMsg = stringResource(R.string.data_export_saved)
    val writeFailedMsg = stringResource(R.string.data_export_write_failed)

    val createJsonLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.CreateDocument("application/json"),
    ) { uri ->
        if (uri != null) {
            onExportJsonToUri(
                { input ->
                    runCatching {
                        context.contentResolver.openOutputStream(uri)?.use { out ->
                            input.copyTo(out)
                            true
                        } ?: false
                    }.getOrDefault(false)
                },
                exportedMsg,
                writeFailedMsg,
            )
        }
    }

    var pendingCsvDataset by remember { mutableStateOf("subscriptions") }
    val createCsvLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.CreateDocument("text/csv"),
    ) { uri ->
        if (uri != null) {
            val dataset = pendingCsvDataset
            onExportCsvToUri(
                dataset,
                { input ->
                    runCatching {
                        context.contentResolver.openOutputStream(uri)?.use { out ->
                            input.copyTo(out)
                            true
                        } ?: false
                    }.getOrDefault(false)
                },
                exportedMsg,
                writeFailedMsg,
            )
        }
    }

    val openJsonLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.OpenDocument(),
    ) { uri ->
        if (uri != null) {
            val selectedMode = importMode
            scope.launch {
                val readResult = withContext(Dispatchers.IO) {
                    runCatching {
                        context.contentResolver.openInputStream(uri)?.use { stream ->
                            SettingsValidators.readUtf8WithLimit(stream)
                        }
                    }
                }
                val raw = readResult.getOrNull()
                if (readResult.isSuccess && raw == null) {
                    fileTooLargeError = true
                    invalidFileError = false
                    return@launch
                }
                fileTooLargeError = false
                val wrapped = raw?.let { SettingsValidators.wrapImportBackupJson(it, selectedMode) }
                if (wrapped == null) {
                    invalidFileError = true
                } else {
                    invalidFileError = false
                    if (selectedMode == "Replace") {
                        pendingReplacePayload = wrapped
                    } else {
                        onImportJson(wrapped)
                    }
                }
            }
        }
    }

    Column(
        modifier = modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        SettingsStatusBanners(state)

        if (fileTooLargeError) {
            Text(
                text = stringResource(R.string.data_import_too_large),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.danger,
            )
        } else if (invalidFileError) {
            Text(
                text = stringResource(R.string.data_import_invalid_json),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.danger,
            )
        }

        if (state.lastImportSummary != null) {
            val s = state.lastImportSummary
            Text(
                text = stringResource(
                    R.string.data_import_summary_format,
                    s.categoriesImported,
                    s.paymentMethodsImported,
                    s.subscriptionsImported,
                    s.paymentRecordsImported,
                ),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.accent,
                modifier = Modifier
                    .fillMaxWidth()
                    .background(colors.accentSoft, RoundedCornerShape(10.dp))
                    .padding(12.dp),
            )
        }

        Text(
            text = stringResource(R.string.data_export_section),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )

        OutlinedButton(
            onClick = { createJsonLauncher.launch("recura-backup.json") },
            enabled = !state.isBusy,
            border = BorderStroke(1.dp, colors.accent),
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier
                .fillMaxWidth()
                .height(48.dp),
        ) {
            Text(stringResource(R.string.data_export_json), color = colors.accent)
        }

        OutlinedButton(
            onClick = {
                pendingCsvDataset = "subscriptions"
                createCsvLauncher.launch("recura-subscriptions.csv")
            },
            enabled = !state.isBusy,
            border = BorderStroke(1.dp, colors.borderStrong),
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier
                .fillMaxWidth()
                .height(48.dp),
        ) {
            Text(stringResource(R.string.data_export_csv_subs), color = colors.text)
        }

        OutlinedButton(
            onClick = {
                pendingCsvDataset = "payments"
                createCsvLauncher.launch("recura-payments.csv")
            },
            enabled = !state.isBusy,
            border = BorderStroke(1.dp, colors.borderStrong),
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier
                .fillMaxWidth()
                .height(48.dp),
        ) {
            Text(stringResource(R.string.data_export_csv_payments), color = colors.text)
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Text(
            text = stringResource(R.string.data_import_section),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )

        val modes = listOf(
            "Merge" to R.string.data_import_mode_merge,
            "Replace" to R.string.data_import_mode_replace,
        )
        SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
            modes.forEachIndexed { idx, (value, labelRes) ->
                SegmentedButton(
                    selected = importMode == value,
                    onClick = { importMode = value },
                    enabled = !state.isBusy,
                    shape = SegmentedButtonDefaults.itemShape(idx, modes.size),
                    border = BorderStroke(1.dp, colors.borderStrong),
                    colors = SegmentedButtonDefaults.colors(
                        activeContainerColor = colors.accentSoft,
                        activeContentColor = colors.accent,
                    ),
                ) {
                    Text(stringResource(labelRes), style = MaterialTheme.typography.labelMedium)
                }
            }
        }

        Button(
            onClick = {
                invalidFileError = false
                fileTooLargeError = false
                openJsonLauncher.launch(arrayOf("application/json", "text/plain", "*/*"))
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
            Text(stringResource(R.string.data_import_pick_file))
        }

        Spacer(modifier = Modifier.height(16.dp))
    }
}

private fun formatIsoDateShort(iso: String): String? =
    runCatching { formatShortDate(LocalDate.parse(iso.take(10))) }.getOrNull()
