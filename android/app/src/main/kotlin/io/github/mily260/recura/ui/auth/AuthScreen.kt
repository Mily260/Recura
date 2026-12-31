package io.github.mily260.recura.ui.auth

import androidx.browser.customtabs.CustomTabsIntent
import androidx.core.net.toUri
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.dp
import io.github.mily260.recura.R
import io.github.mily260.recura.data.auth.AuthError
import io.github.mily260.recura.data.local.ServerConfig
import io.github.mily260.recura.data.remote.PublicOidcProviderDto
import io.github.mily260.recura.domain.ServerUrlValidator
import io.github.mily260.recura.ui.theme.RecuraMonoFont
import io.github.mily260.recura.ui.theme.RecuraTheme
import io.github.mily260.recura.ui.theme.ThemeMode

private enum class AuthMode {
    SignIn,
    Register,
    ForgotPassword,
}

@Composable
fun AuthScreen(
    state: SessionRoute.Auth,
    onLogin: (email: String, password: String) -> Unit,
    onRegister: (email: String, password: String) -> Unit,
    onForgotPassword: (email: String) -> Unit,
    onClearPasswordResetSent: () -> Unit,
    onOidcLoginStarted: () -> Unit,
    onChangeServer: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = RecuraTheme.colors
    val context = LocalContext.current

    var mode by rememberSaveable { mutableStateOf(AuthMode.SignIn) }
    var email by rememberSaveable { mutableStateOf("") }
    // Never persist raw password in savedInstanceState Bundle.
    var password by remember { mutableStateOf("") }
    var passwordVisible by remember { mutableStateOf(false) }
    var validationError by rememberSaveable { mutableStateOf<Int?>(null) }

    if (mode == AuthMode.Register && !state.allowRegistration) {
        mode = AuthMode.SignIn
    }

    val serverErrorText = resolveAuthErrorText(state.error, state.oidcErrorCode)

    fun submit() {
        val trimmedEmail = email.trim()
        if (!trimmedEmail.contains('@') || !trimmedEmail.contains('.')) {
            validationError = R.string.auth_validation_email
            return
        }
        when (mode) {
            AuthMode.ForgotPassword -> {
                validationError = null
                onForgotPassword(trimmedEmail)
            }
            AuthMode.SignIn -> {
                if (password.isEmpty()) {
                    validationError = R.string.auth_validation_password_required
                    return
                }
                validationError = null
                onLogin(trimmedEmail, password)
            }
            AuthMode.Register -> {
                if (password.length < 8) {
                    validationError = R.string.auth_validation_password_min
                    return
                }
                validationError = null
                onRegister(trimmedEmail, password)
            }
        }
    }

    Column(
        modifier = modifier
            .fillMaxSize()
            .background(colors.background)
            .statusBarsPadding()
            .imePadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 24.dp, vertical = 28.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        BrandMarkHeader()

        // Connected self-hosted instance bar
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .border(BorderStroke(1.dp, colors.border), RoundedCornerShape(10.dp))
                .background(colors.surfaceLow, RoundedCornerShape(10.dp))
                .padding(horizontal = 12.dp, vertical = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Box(
                modifier = Modifier
                    .size(8.dp)
                    .background(colors.accent, CircleShape),
            )
            Spacer(modifier = Modifier.width(8.dp))
            Text(
                text = state.serverConfig.baseUrl,
                fontFamily = RecuraMonoFont,
                style = MaterialTheme.typography.labelMedium,
                color = colors.text,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
                modifier = Modifier.weight(1f),
            )
            TextButton(
                onClick = onChangeServer,
                enabled = !state.isBusy,
            ) {
                Text(
                    text = stringResource(R.string.action_change_server),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.accent,
                )
            }
        }

        if (mode == AuthMode.ForgotPassword) {
            Text(
                text = stringResource(R.string.auth_reset_title),
                style = MaterialTheme.typography.headlineSmall,
                color = colors.text,
            )
            Text(
                text = stringResource(R.string.auth_reset_subtitle),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.textSecondary,
            )
        } else if (state.allowRegistration) {
            val authTabs = listOf(
                AuthMode.SignIn to R.string.auth_sign_in,
                AuthMode.Register to R.string.auth_register,
            )
            SingleChoiceSegmentedButtonRow(modifier = Modifier.fillMaxWidth()) {
                authTabs.forEachIndexed { index, (tabMode, labelRes) ->
                    SegmentedButton(
                        selected = mode == tabMode,
                        onClick = {
                            mode = tabMode
                            validationError = null
                        },
                        enabled = !state.isBusy,
                        shape = SegmentedButtonDefaults.itemShape(index = index, count = authTabs.size),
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
        } else {
            Text(
                text = stringResource(R.string.auth_sign_in),
                style = MaterialTheme.typography.headlineSmall,
                color = colors.text,
            )
        }

        val fieldColors = OutlinedTextFieldDefaults.colors(
            focusedBorderColor = colors.accent,
            unfocusedBorderColor = colors.borderStrong,
            focusedContainerColor = colors.surface,
            unfocusedContainerColor = colors.surface,
            cursorColor = colors.accent,
        )

        OutlinedTextField(
            value = email,
            onValueChange = {
                email = it
                validationError = null
            },
            label = { Text(stringResource(R.string.auth_email_label)) },
            singleLine = true,
            enabled = !state.isBusy,
            keyboardOptions = KeyboardOptions(
                keyboardType = KeyboardType.Email,
                imeAction = if (mode == AuthMode.ForgotPassword) ImeAction.Done else ImeAction.Next,
                autoCorrectEnabled = false,
            ),
            keyboardActions = KeyboardActions(
                onDone = { if (mode == AuthMode.ForgotPassword) submit() },
            ),
            colors = fieldColors,
            shape = RoundedCornerShape(10.dp),
            modifier = Modifier.fillMaxWidth(),
        )

        if (mode != AuthMode.ForgotPassword) {
            OutlinedTextField(
                value = password,
                onValueChange = {
                    password = it
                    validationError = null
                },
                label = { Text(stringResource(R.string.auth_password_label)) },
                singleLine = true,
                enabled = !state.isBusy,
                visualTransformation = if (passwordVisible) {
                    VisualTransformation.None
                } else {
                    PasswordVisualTransformation()
                },
                trailingIcon = {
                    IconButton(onClick = { passwordVisible = !passwordVisible }) {
                        Icon(
                            painter = painterResource(
                                if (passwordVisible) R.drawable.ic_eye_off else R.drawable.ic_eye,
                            ),
                            contentDescription = stringResource(
                                if (passwordVisible) R.string.auth_hide_password else R.string.auth_show_password,
                            ),
                            tint = colors.textSecondary,
                        )
                    }
                },
                keyboardOptions = KeyboardOptions(
                    keyboardType = KeyboardType.Password,
                    imeAction = ImeAction.Done,
                    autoCorrectEnabled = false,
                ),
                keyboardActions = KeyboardActions(onDone = { submit() }),
                colors = fieldColors,
                shape = RoundedCornerShape(10.dp),
                modifier = Modifier.fillMaxWidth(),
            )
        }

        if (mode == AuthMode.SignIn && state.passwordResetEnabled) {
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.End) {
                TextButton(
                    onClick = {
                        validationError = null
                        onClearPasswordResetSent()
                        mode = AuthMode.ForgotPassword
                    },
                    enabled = !state.isBusy,
                ) {
                    Text(
                        text = stringResource(R.string.auth_forgot_password),
                        style = MaterialTheme.typography.labelMedium,
                        color = colors.accent,
                    )
                }
            }
        }

        if (validationError != null) {
            Text(
                text = stringResource(validationError!!),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.danger,
            )
        } else if (serverErrorText != null) {
            Text(
                text = serverErrorText,
                style = MaterialTheme.typography.bodyMedium,
                color = colors.danger,
            )
        }

        if (mode == AuthMode.ForgotPassword && state.passwordResetSent) {
            Text(
                text = stringResource(R.string.auth_reset_sent),
                style = MaterialTheme.typography.bodyMedium,
                color = colors.accent,
                modifier = Modifier
                    .fillMaxWidth()
                    .background(colors.accentSoft, RoundedCornerShape(10.dp))
                    .padding(12.dp),
            )
        }

        Button(
            onClick = ::submit,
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
                Text(
                    text = stringResource(
                        when (mode) {
                            AuthMode.SignIn -> R.string.auth_sign_in
                            AuthMode.Register -> R.string.auth_register
                            AuthMode.ForgotPassword -> R.string.auth_reset_submit
                        },
                    ),
                    style = MaterialTheme.typography.titleMedium,
                )
            }
        }

        if (mode == AuthMode.ForgotPassword) {
            TextButton(
                onClick = {
                    validationError = null
                    onClearPasswordResetSent()
                    mode = AuthMode.SignIn
                },
                enabled = !state.isBusy,
                modifier = Modifier.align(Alignment.CenterHorizontally),
            ) {
                Text(
                    text = stringResource(R.string.auth_back_to_sign_in),
                    color = colors.textSecondary,
                )
            }
        } else if (state.oidcProviders.isNotEmpty()) {
            Spacer(modifier = Modifier.height(4.dp))
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.fillMaxWidth(),
            ) {
                HorizontalDivider(modifier = Modifier.weight(1f), thickness = 1.dp, color = colors.border)
                Text(
                    text = stringResource(R.string.auth_or_divider),
                    style = MaterialTheme.typography.labelMedium,
                    color = colors.textMuted,
                    modifier = Modifier.padding(horizontal = 12.dp),
                )
                HorizontalDivider(modifier = Modifier.weight(1f), thickness = 1.dp, color = colors.border)
            }

            state.oidcProviders.forEach { provider ->
                OutlinedButton(
                    onClick = {
                        val loginUrl = ServerUrlValidator.buildOidcLoginUrl(
                            state.serverConfig.baseUrl,
                            provider.slug,
                        )
                        onOidcLoginStarted()
                        val launched = runCatching {
                            CustomTabsIntent.Builder()
                                .setShowTitle(true)
                                .build()
                                .launchUrl(context, loginUrl.toUri())
                        }.isSuccess
                        if (!launched) {
                            validationError = R.string.error_no_browser
                        }
                    },
                    enabled = !state.isBusy,
                    border = BorderStroke(1.dp, colors.borderStrong),
                    shape = RoundedCornerShape(10.dp),
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(48.dp),
                ) {
                    Text(
                        text = stringResource(R.string.auth_oidc_button_format, provider.displayName),
                        style = MaterialTheme.typography.titleMedium,
                        color = colors.text,
                    )
                }
            }
        }
    }
}

@Composable
private fun resolveAuthErrorText(error: AuthError?, oidcErrorCode: String?): String? {
    if (!oidcErrorCode.isNullOrBlank()) {
        return when (oidcErrorCode) {
            "denied" -> stringResource(R.string.auth_error_oidc_denied)
            "email_unverified" -> stringResource(R.string.auth_error_oidc_email_unverified)
            "registration_disabled" -> stringResource(R.string.auth_error_oidc_registration_disabled)
            else -> stringResource(R.string.auth_error_oidc_generic)
        }
    }
    return when (error) {
        AuthError.InvalidCredentials -> stringResource(R.string.auth_error_invalid_credentials)
        AuthError.EmailAlreadyRegistered -> stringResource(R.string.auth_error_email_exists)
        AuthError.RegistrationDisabled -> stringResource(R.string.auth_error_registration_disabled)
        AuthError.RateLimited -> stringResource(R.string.auth_error_rate_limited)
        AuthError.SessionExpired -> stringResource(R.string.auth_error_session_expired)
        AuthError.ServerUnreachable, AuthError.NotRecuraServer -> stringResource(R.string.auth_error_server_unreachable)
        is AuthError.ServerMessage -> error.message
        null -> null
    }
}

@Preview(showBackground = true, widthDp = 390, heightDp = 844)
@Composable
private fun AuthScreenPreview() {
    RecuraTheme(themeMode = ThemeMode.Light) {
        AuthScreen(
            state = SessionRoute.Auth(
                serverConfig = ServerConfig("https://recura.mojdom.pl", allowLanHttp = false),
                allowRegistration = true,
                passwordResetEnabled = true,
                oidcProviders = listOf(
                    PublicOidcProviderDto("1", "authentik", "Authentik"),
                    PublicOidcProviderDto("2", "pocket-id", "Pocket ID"),
                ),
            ),
            onLogin = { _, _ -> },
            onRegister = { _, _ -> },
            onForgotPassword = {},
            onClearPasswordResetSent = {},
            onOidcLoginStarted = {},
            onChangeServer = {},
        )
    }
}
