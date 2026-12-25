package io.github.mily260.recura

import android.content.Intent
import android.os.Bundle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.fragment.app.FragmentActivity
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import io.github.mily260.recura.domain.OidcCallbackParser
import io.github.mily260.recura.ui.auth.AuthScreen
import io.github.mily260.recura.ui.auth.BiometricHelper
import io.github.mily260.recura.ui.auth.BiometricLockScreen
import io.github.mily260.recura.ui.auth.ServerSetupScreen
import io.github.mily260.recura.ui.auth.SessionRoute
import io.github.mily260.recura.ui.auth.SessionViewModel
import io.github.mily260.recura.ui.ledger.LedgerViewModel
import io.github.mily260.recura.ui.shell.RecuraApp
import io.github.mily260.recura.ui.theme.RecuraTheme

class MainActivity : FragmentActivity() {
    private val sessionViewModel: SessionViewModel by viewModels {
        SessionViewModel.factory((application as RecuraApplication).container)
    }

    private val ledgerViewModel: LedgerViewModel by viewModels {
        LedgerViewModel.factory((application as RecuraApplication).container)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        handleDeepLink(intent)

        val biometricAvailable = BiometricHelper.isAvailable(this)

        setContent {
            val uiState by sessionViewModel.uiState.collectAsStateWithLifecycle()
            val ledgerState by ledgerViewModel.uiState.collectAsStateWithLifecycle()

            RecuraTheme(themeMode = uiState.themeMode) {
                when (val route = uiState.route) {
                    SessionRoute.Loading -> {
                        Box(
                            modifier = Modifier
                                .fillMaxSize()
                                .background(RecuraTheme.colors.background),
                            contentAlignment = Alignment.Center,
                        ) {
                            CircularProgressIndicator(color = RecuraTheme.colors.accent)
                        }
                    }

                    is SessionRoute.ServerSetup -> {
                        ServerSetupScreen(
                            state = route,
                            onConnect = sessionViewModel::verifyAndConnectServer,
                        )
                    }

                    is SessionRoute.Auth -> {
                        AuthScreen(
                            state = route,
                            onLogin = sessionViewModel::login,
                            onRegister = sessionViewModel::register,
                            onForgotPassword = sessionViewModel::requestPasswordReset,
                            onClearPasswordResetSent = sessionViewModel::clearPasswordResetSent,
                            onChangeServer = sessionViewModel::changeServer,
                        )
                    }

                    is SessionRoute.Authenticated -> {
                        if (route.isBiometricLocked && biometricAvailable) {
                            BiometricLockScreen(
                                onRequestUnlock = { onError ->
                                    BiometricHelper.authenticate(
                                        activity = this@MainActivity,
                                        title = getString(R.string.biometric_prompt_title),
                                        subtitle = getString(R.string.biometric_prompt_subtitle),
                                        negativeButtonText = getString(R.string.biometric_prompt_cancel),
                                        onSuccess = sessionViewModel::unlockBiometric,
                                        onError = onError,
                                    )
                                },
                                onSignOut = sessionViewModel::logout,
                            )
                        } else {
                            LaunchedEffect(route.user.id) {
                                ledgerViewModel.refresh()
                            }

                            RecuraApp(
                                userEmail = route.user.email,
                                baseCurrency = route.user.baseCurrency,
                                serverUrl = route.serverConfig.baseUrl,
                                themeMode = uiState.themeMode,
                                privacyMode = uiState.privacyMode,
                                biometricAvailable = biometricAvailable,
                                biometricLockEnabled = uiState.biometricLockEnabled,
                                ledgerState = ledgerState,
                                onRefreshLedger = ledgerViewModel::refresh,
                                onSearchQueryChange = ledgerViewModel::setSearchQuery,
                                onStatusFilterChange = ledgerViewModel::setStatusFilter,
                                onCategoryFilterChange = ledgerViewModel::setCategoryFilter,
                                onPaymentMethodFilterChange = ledgerViewModel::setPaymentMethodFilter,
                                onCurrencyFilterChange = ledgerViewModel::setCurrencyFilter,
                                onSortChange = ledgerViewModel::setSort,
                                onOpenSubscription = ledgerViewModel::openSubscription,
                                onCloseSubscription = ledgerViewModel::closeSubscription,
                                onTogglePauseResume = {
                                    ledgerState.selectedSubscription?.let(ledgerViewModel::togglePauseResume)
                                },
                                onDeleteSubscription = ledgerViewModel::deleteSubscription,
                                onThemeModeChange = sessionViewModel::setThemeMode,
                                onPrivacyModeChange = sessionViewModel::setPrivacyMode,
                                onBiometricLockChange = sessionViewModel::setBiometricLockEnabled,
                                onSignOut = {
                                    ledgerViewModel.closeSubscription()
                                    sessionViewModel.logout()
                                },
                                onChangeServer = {
                                    ledgerViewModel.closeSubscription()
                                    sessionViewModel.changeServer()
                                },
                            )
                        }
                    }
                }
            }
        }
    }

    override fun onStop() {
        super.onStop()
        if (!isChangingConfigurations) {
            sessionViewModel.lockIfBiometricEnabled()
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        handleDeepLink(intent)
    }

    private fun handleDeepLink(intent: Intent?) {
        val result = OidcCallbackParser.parse(intent?.dataString) ?: return
        (application as? RecuraApplication)?.container?.onOidcCallbackReceived(result)
    }
}
