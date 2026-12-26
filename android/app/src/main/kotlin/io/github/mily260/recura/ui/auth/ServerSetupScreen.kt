package io.github.mily260.recura.ui.auth

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CheckboxDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.mily260.recura.R
import io.github.mily260.recura.ui.theme.RecuraMonoFont
import io.github.mily260.recura.ui.theme.RecuraTheme
import io.github.mily260.recura.ui.theme.ThemeMode

@Composable
fun ServerSetupScreen(
    state: SessionRoute.ServerSetup,
    onConnect: (rawUrl: String, allowLanHttp: Boolean) -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    var urlInput by rememberSaveable(state.initialUrl) { mutableStateOf(state.initialUrl) }
    var lanHttpConsent by rememberSaveable(state.needsLanHttpConsent) {
        mutableStateOf(false)
    }

    val errorMessage = when (state.error) {
        ServerSetupError.InvalidUrl -> stringResource(R.string.server_error_invalid_url)
        ServerSetupError.PublicHttpNotAllowed -> stringResource(R.string.server_error_public_http)
        ServerSetupError.ServerUnreachable -> stringResource(R.string.server_error_unreachable)
        ServerSetupError.NotRecuraServer -> stringResource(R.string.server_error_not_recura)
        null -> null
    }

    Column(
        modifier = modifier
            .fillMaxSize()
            .background(colors.background)
            .statusBarsPadding()
            .imePadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 24.dp, vertical = 32.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        BrandMarkHeader()

        Text(
            text = stringResource(R.string.server_setup_title),
            style = MaterialTheme.typography.headlineSmall,
            color = colors.text,
        )
        Text(
            text = stringResource(R.string.server_setup_subtitle),
            style = MaterialTheme.typography.bodyMedium,
            color = colors.textSecondary,
        )

        HorizontalDivider(thickness = 1.dp, color = colors.border)

        OutlinedTextField(
            value = urlInput,
            onValueChange = { urlInput = it },
            label = { Text(stringResource(R.string.server_url_label)) },
            placeholder = {
                Text(
                    text = stringResource(R.string.server_url_placeholder),
                    fontFamily = RecuraMonoFont,
                )
            },
            singleLine = true,
            enabled = !state.isBusy,
            textStyle = TextStyle(
                fontFamily = RecuraMonoFont,
                fontSize = 14.sp,
                color = colors.text,
            ),
            keyboardOptions = KeyboardOptions(
                keyboardType = KeyboardType.Uri,
                imeAction = ImeAction.Done,
                autoCorrectEnabled = false,
            ),
            keyboardActions = KeyboardActions(
                onDone = {
                    if (!state.isBusy && urlInput.isNotBlank()) {
                        onConnect(urlInput, lanHttpConsent)
                    }
                },
            ),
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

        if (state.needsLanHttpConsent) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .border(BorderStroke(1.dp, colors.warning), RoundedCornerShape(10.dp))
                    .background(colors.surfaceLow, RoundedCornerShape(10.dp))
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                Text(
                    text = stringResource(R.string.server_lan_http_warning),
                    style = MaterialTheme.typography.bodyMedium,
                    color = colors.warning,
                )
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier
                        .fillMaxWidth()
                        .clickable(enabled = !state.isBusy) { lanHttpConsent = !lanHttpConsent },
                ) {
                    Checkbox(
                        checked = lanHttpConsent,
                        onCheckedChange = { lanHttpConsent = it },
                        enabled = !state.isBusy,
                        colors = CheckboxDefaults.colors(checkedColor = colors.accent),
                    )
                    Spacer(modifier = Modifier.width(6.dp))
                    Text(
                        text = stringResource(R.string.server_lan_http_consent),
                        style = MaterialTheme.typography.bodyMedium,
                        color = colors.text,
                    )
                }
            }
        }

        if (errorMessage != null) {
            Text(
                text = errorMessage,
                style = MaterialTheme.typography.bodyMedium,
                color = colors.danger,
            )
        }

        Spacer(modifier = Modifier.height(4.dp))

        Button(
            onClick = { onConnect(urlInput, lanHttpConsent) },
            enabled = !state.isBusy && urlInput.isNotBlank() && (!state.needsLanHttpConsent || lanHttpConsent),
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
                Text(
                    text = stringResource(R.string.server_connect_button),
                    style = MaterialTheme.typography.titleMedium,
                )
            }
        }
    }
}

@Composable
internal fun BrandMarkHeader(modifier: Modifier = Modifier) {
    val colors = RecuraTheme.colors
    Row(
        modifier = modifier,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(
            modifier = Modifier
                .size(34.dp)
                .border(
                    width = 1.dp,
                    color = colors.accent.copy(alpha = 0.55f),
                    shape = RoundedCornerShape(9.dp),
                )
                .background(colors.accentSoft, RoundedCornerShape(9.dp)),
            contentAlignment = Alignment.Center,
        ) {
            Icon(
                painter = painterResource(R.drawable.ic_recura_monogram),
                contentDescription = stringResource(R.string.cd_brand_logo),
                tint = colors.accent,
                modifier = Modifier.size(20.dp),
            )
        }
        Spacer(modifier = Modifier.width(10.dp))
        Text(
            text = stringResource(R.string.app_name),
            style = MaterialTheme.typography.headlineSmall,
            color = colors.text,
        )
    }
}

@Preview(showBackground = true, widthDp = 390, heightDp = 844)
@Composable
private fun ServerSetupPreview() {
    RecuraTheme(themeMode = ThemeMode.Light) {
        ServerSetupScreen(
            state = SessionRoute.ServerSetup(
                initialUrl = "http://192.168.1.50:8080",
                needsLanHttpConsent = true,
            ),
            onConnect = { _, _ -> },
        )
    }
}
