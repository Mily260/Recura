package io.github.mily260.recura.ui.settings

import android.content.Intent
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.ScrollState
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.core.net.toUri
import io.github.mily260.recura.R
import io.github.mily260.recura.ui.theme.RecuraMonoFont
import io.github.mily260.recura.ui.theme.RecuraTheme
import io.github.mily260.recura.ui.theme.ThemeMode

@Composable
fun SettingsHubScreen(
    userEmail: String,
    isAdmin: Boolean,
    serverUrl: String,
    categoriesCount: Int,
    paymentMethodsCount: Int,
    themeMode: ThemeMode,
    biometricAvailable: Boolean,
    biometricLockEnabled: Boolean,
    onOpenDestination: (SettingsDestination) -> Unit,
    onThemeModeChange: (ThemeMode) -> Unit,
    onBiometricLockChange: (Boolean) -> Unit,
    onSignOut: () -> Unit,
    onChangeServer: () -> Unit,
    modifier: Modifier = Modifier,
    scrollState: ScrollState = rememberScrollState(),
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current
    val themeOptions = listOf(
        ThemeMode.System to R.string.theme_system,
        ThemeMode.Light to R.string.theme_light,
        ThemeMode.Dark to R.string.theme_dark,
    )

    Column(
        modifier = modifier
            .fillMaxSize()
            .verticalScroll(scrollState)
            .padding(horizontal = 20.dp, vertical = 18.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        Text(
            text = stringResource(R.string.settings_empty_title),
            style = MaterialTheme.typography.headlineSmall,
            color = colors.text,
        )
        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Text(
            text = stringResource(R.string.settings_account_section),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Text(
                text = stringResource(R.string.settings_signed_in_as),
                style = MaterialTheme.typography.labelMedium,
                color = colors.textMuted,
            )
            Text(
                text = userEmail,
                style = MaterialTheme.typography.bodyLarge,
                color = colors.text,
            )
            Spacer(modifier = Modifier.height(2.dp))
            Text(
                text = stringResource(R.string.settings_server_url_label),
                style = MaterialTheme.typography.labelMedium,
                color = colors.textMuted,
            )
            Text(
                text = serverUrl,
                fontFamily = RecuraMonoFont,
                style = MaterialTheme.typography.bodyMedium,
                color = colors.textSecondary,
            )
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Text(
            text = stringResource(R.string.settings_manage_section),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )

        Column {
            SettingsNavRow(
                title = stringResource(R.string.settings_item_profile),
                subtitle = stringResource(R.string.settings_item_profile_sub),
                onClick = { onOpenDestination(SettingsDestination.Profile) },
            )
            SettingsNavRow(
                title = "${stringResource(R.string.settings_item_categories)} ($categoriesCount)",
                subtitle = null,
                onClick = { onOpenDestination(SettingsDestination.Categories) },
            )
            SettingsNavRow(
                title = "${stringResource(R.string.settings_item_payment_methods)} ($paymentMethodsCount)",
                subtitle = null,
                onClick = { onOpenDestination(SettingsDestination.PaymentMethods) },
            )
            SettingsNavRow(
                title = stringResource(R.string.settings_item_notifications),
                subtitle = stringResource(R.string.settings_item_notifications_sub),
                onClick = { onOpenDestination(SettingsDestination.Notifications) },
            )
            SettingsNavRow(
                title = stringResource(R.string.settings_item_api_tokens),
                subtitle = stringResource(R.string.settings_item_api_tokens_sub),
                onClick = { onOpenDestination(SettingsDestination.ApiTokens) },
            )
            if (isAdmin) {
                SettingsNavRow(
                    title = stringResource(R.string.settings_item_oidc_admin),
                    subtitle = stringResource(R.string.settings_item_oidc_admin_sub),
                    onClick = { onOpenDestination(SettingsDestination.OidcAdmin) },
                )
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(vertical = 10.dp)
                        .background(colors.surface, RoundedCornerShape(10.dp))
                        .border(1.dp, colors.border, RoundedCornerShape(10.dp))
                        .padding(12.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    Text(
                        text = stringResource(R.string.settings_admin_web_only_title),
                        style = MaterialTheme.typography.labelLarge,
                        color = colors.text,
                    )
                    Text(
                        text = stringResource(R.string.settings_admin_web_only_body),
                        style = MaterialTheme.typography.bodySmall,
                        color = colors.textSecondary,
                    )
                    OutlinedButton(
                        onClick = {
                            val adminUrl = "${serverUrl.trimEnd('/')}/settings"
                            runCatching {
                                context.startActivity(Intent(Intent.ACTION_VIEW, adminUrl.toUri()))
                            }
                        },
                        border = BorderStroke(1.dp, colors.borderStrong),
                        shape = RoundedCornerShape(8.dp),
                    ) {
                        Text(
                            text = stringResource(R.string.settings_admin_open_web),
                            color = colors.text,
                            maxLines = 1,
                        )
                    }
                }
            }
            SettingsNavRow(
                title = stringResource(R.string.settings_item_data),
                subtitle = stringResource(R.string.settings_item_data_sub),
                onClick = { onOpenDestination(SettingsDestination.DataPortability) },
            )
        }

        Text(
            text = stringResource(R.string.settings_theme_label),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
            themeOptions.forEachIndexed { index, (mode, labelRes) ->
                SegmentedButton(
                    selected = themeMode == mode,
                    onClick = { onThemeModeChange(mode) },
                    shape = SegmentedButtonDefaults.itemShape(index = index, count = themeOptions.size),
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
                    )
                }
            }
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Text(
            text = stringResource(R.string.settings_security_section),
            style = MaterialTheme.typography.titleMedium,
            color = colors.text,
        )
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Column(modifier = Modifier.weight(1f).padding(end = 12.dp)) {
                Text(
                    text = stringResource(R.string.settings_biometric_lock_title),
                    style = MaterialTheme.typography.bodyLarge,
                    color = colors.text,
                )
                Text(
                    text = stringResource(
                        if (biometricAvailable) {
                            R.string.settings_biometric_lock_subtitle
                        } else {
                            R.string.settings_biometric_unavailable
                        },
                    ),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.textSecondary,
                )
            }
            Switch(
                checked = biometricLockEnabled && biometricAvailable,
                onCheckedChange = onBiometricLockChange,
                enabled = biometricAvailable,
                colors = SwitchDefaults.colors(checkedTrackColor = colors.accent),
            )
        }

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            OutlinedButton(
                onClick = onSignOut,
                border = BorderStroke(1.dp, colors.danger),
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier
                    .weight(1f)
                    .height(48.dp),
            ) {
                Text(
                    text = stringResource(R.string.action_sign_out),
                    color = colors.danger,
                    maxLines = 1,
                    softWrap = false,
                )
            }
            OutlinedButton(
                onClick = onChangeServer,
                border = BorderStroke(1.dp, colors.borderStrong),
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier
                    .weight(1f)
                    .height(48.dp),
            ) {
                Text(
                    text = stringResource(R.string.action_change_server),
                    color = colors.text,
                    maxLines = 1,
                    softWrap = false,
                )
            }
        }

        Spacer(modifier = Modifier.height(16.dp))
    }
}

@Composable
private fun SettingsNavRow(
    title: String,
    subtitle: String?,
    onClick: () -> Unit,
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current
    Column {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .clickable(onClick = onClick)
                .padding(vertical = 12.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = title,
                    style = MaterialTheme.typography.bodyLarge,
                    color = colors.text,
                )
                if (!subtitle.isNullOrBlank()) {
                    Text(
                        text = subtitle,
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.textMuted,
                    )
                }
            }
            Icon(
                painter = painterResource(R.drawable.ic_chevron_right),
                contentDescription = null,
                tint = colors.textMuted,
                modifier = Modifier.size(18.dp),
            )
        }
        HorizontalDivider(thickness = 1.dp, color = colors.border)
    }
}
