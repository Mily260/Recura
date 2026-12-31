package io.github.mily260.recura

import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.view.WindowManager
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.foundation.background
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.fragment.app.FragmentActivity
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import io.github.mily260.recura.domain.OidcCallbackParser
import io.github.mily260.recura.notifications.EXTRA_SUBSCRIPTION_ID
import io.github.mily260.recura.ui.analytics.AnalyticsViewModel
import io.github.mily260.recura.ui.auth.AuthScreen
import io.github.mily260.recura.ui.auth.BiometricHelper
import io.github.mily260.recura.ui.auth.BiometricLockScreen
import io.github.mily260.recura.ui.auth.ServerSetupScreen
import io.github.mily260.recura.ui.auth.SessionRoute
import io.github.mily260.recura.ui.auth.SessionViewModel
import io.github.mily260.recura.ui.calendar.CalendarViewModel
import io.github.mily260.recura.ui.ledger.LedgerViewModel
import io.github.mily260.recura.ui.settings.SettingsViewModel
import io.github.mily260.recura.ui.shell.RecuraApp
import io.github.mily260.recura.ui.theme.RecuraTheme
import io.github.mily260.recura.ui.theme.ThemeMode

class MainActivity : FragmentActivity() {
    private val sessionViewModel: SessionViewModel by viewModels {
        SessionViewModel.factory((application as RecuraApplication).container)
    }

    private val ledgerViewModel: LedgerViewModel by viewModels {
        LedgerViewModel.factory((application as RecuraApplication).container)
    }

    private val calendarViewModel: CalendarViewModel by viewModels {
        CalendarViewModel.factory((application as RecuraApplication).container)
    }

    private val analyticsViewModel: AnalyticsViewModel by viewModels {
        AnalyticsViewModel.factory((application as RecuraApplication).container)
    }

    private val settingsViewModel: SettingsViewModel by viewModels {
        SettingsViewModel.factory((application as RecuraApplication).container)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        handleDeepLink(intent)

        val appContainer = (application as RecuraApplication).container

        setContent {
            val uiState by sessionViewModel.uiState.collectAsStateWithLifecycle()
            val ledgerState by ledgerViewModel.uiState.collectAsStateWithLifecycle()
            val calendarState by calendarViewModel.uiState.collectAsStateWithLifecycle()
            val analyticsState by analyticsViewModel.uiState.collectAsStateWithLifecycle()
            val settingsState by settingsViewModel.uiState.collectAsStateWithLifecycle()
            val pendingSubscriptionId by appContainer.pendingSubscriptionId.collectAsStateWithLifecycle()
            var biometricAvailable by remember { mutableStateOf(BiometricHelper.isAvailable(this)) }
            val lifecycleOwner = LocalLifecycleOwner.current
            DisposableEffect(lifecycleOwner) {
                val observer = LifecycleEventObserver { _, event ->
                    if (event == Lifecycle.Event.ON_RESUME) {
                        biometricAvailable = BiometricHelper.isAvailable(this@MainActivity)
                    }
                }
                lifecycleOwner.lifecycle.addObserver(observer)
                onDispose { lifecycleOwner.lifecycle.removeObserver(observer) }
            }

            // Reset all in-memory ViewModel state on logout, session expiry, or user switch.
            val authenticatedUserId = (uiState.route as? SessionRoute.Authenticated)?.user?.id
            var lastUserId by remember { mutableStateOf<String?>(null) }
            LaunchedEffect(authenticatedUserId) {
                if (lastUserId != null && lastUserId != authenticatedUserId) {
                    ledgerViewModel.closeEditor()
                    ledgerViewModel.closeSubscription()
                    ledgerViewModel.resetWhatIfState()
                    calendarViewModel.resetSessionState()
                    analyticsViewModel.resetSessionState()
                    settingsViewModel.resetSessionState()
                }
                lastUserId = authenticatedUserId
            }

            val systemDark = isSystemInDarkTheme()
            val useDarkBars = when (uiState.themeMode) {
                ThemeMode.System -> systemDark
                ThemeMode.Light -> false
                ThemeMode.Dark -> true
            }
            val protectScreen = uiState.privacyMode || uiState.biometricLockEnabled
            SideEffect {
                val barStyle = if (useDarkBars) {
                    SystemBarStyle.dark(Color.TRANSPARENT)
                } else {
                    SystemBarStyle.light(Color.TRANSPARENT, Color.TRANSPARENT)
                }
                enableEdgeToEdge(statusBarStyle = barStyle, navigationBarStyle = barStyle)
                if (protectScreen) {
                    window.addFlags(WindowManager.LayoutParams.FLAG_SECURE)
                } else {
                    window.clearFlags(WindowManager.LayoutParams.FLAG_SECURE)
                }
            }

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
                            onOidcLoginStarted = sessionViewModel::markOidcLoginStarted,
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
                                calendarViewModel.refreshAll()
                            }

                            LaunchedEffect(pendingSubscriptionId) {
                                val targetId = pendingSubscriptionId ?: return@LaunchedEffect
                                appContainer.consumeSubscriptionDeepLink()
                                ledgerViewModel.closeEditor()
                                ledgerViewModel.openSubscription(targetId)
                            }

                            RecuraApp(
                                user = route.user,
                                serverUrl = route.serverConfig.baseUrl,
                                themeMode = uiState.themeMode,
                                privacyMode = uiState.privacyMode,
                                biometricAvailable = biometricAvailable,
                                biometricLockEnabled = uiState.biometricLockEnabled,
                                localRemindersEnabled = uiState.localRemindersEnabled,
                                ledgerState = ledgerState,
                                calendarState = calendarState,
                                analyticsState = analyticsState,
                                settingsState = settingsState,
                                onRefreshLedger = ledgerViewModel::refresh,
                                onSearchQueryChange = ledgerViewModel::setSearchQuery,
                                onStatusFilterChange = ledgerViewModel::setStatusFilter,
                                onCategoryFilterChange = ledgerViewModel::setCategoryFilter,
                                onPaymentMethodFilterChange = ledgerViewModel::setPaymentMethodFilter,
                                onCurrencyFilterChange = ledgerViewModel::setCurrencyFilter,
                                onUnderReviewOnlyChange = ledgerViewModel::setUnderReviewOnly,
                                onOpenUnderReviewFilter = ledgerViewModel::openUnderReviewFilter,
                                onSortChange = ledgerViewModel::setSort,
                                onToggleWhatIfMode = ledgerViewModel::toggleWhatIfMode,
                                onToggleWhatIfSelection = ledgerViewModel::toggleWhatIfSelection,
                                onBulkFlagSelected = ledgerViewModel::bulkFlagSelectedForReview,
                                onBulkCancelSelected = ledgerViewModel::bulkCancelSelected,
                                onConfirmUsageCheck = ledgerViewModel::confirmUsageCheck,
                                onToggleFlagged = ledgerViewModel::setSubscriptionFlagged,
                                onMarkSettlementPaid = ledgerViewModel::markSettlementPaid,
                                onSaveSubscriptionShares = ledgerViewModel::saveSubscriptionShares,
                                onCreateManualPaymentRecord = ledgerViewModel::createManualPaymentRecord,
                                onUpdatePaymentRecord = ledgerViewModel::updatePaymentRecord,
                                onDeleteManualPaymentRecord = ledgerViewModel::deleteManualPaymentRecord,
                                onOpenSubscription = ledgerViewModel::openSubscription,
                                onCloseSubscription = ledgerViewModel::closeSubscription,
                                onOpenCreateSubscription = ledgerViewModel::openCreateSubscription,
                                onOpenEditSubscription = {
                                    ledgerState.selectedSubscription?.let(ledgerViewModel::openEditSubscription)
                                },
                                onCloseEditor = ledgerViewModel::closeEditor,
                                onSaveSubscription = ledgerViewModel::saveSubscription,
                                onTogglePauseResume = {
                                    ledgerState.selectedSubscription?.let(ledgerViewModel::togglePauseResume)
                                },
                                onDeleteSubscription = ledgerViewModel::deleteSubscription,
                                onRefreshCalendar = calendarViewModel::refreshAll,
                                onPreviousMonth = calendarViewModel::previousMonth,
                                onNextMonth = calendarViewModel::nextMonth,
                                onSelectCalendarDate = calendarViewModel::selectDate,
                                onOpenFeedDialog = calendarViewModel::openFeedDialog,
                                onCloseFeedDialog = calendarViewModel::closeFeedDialog,
                                onCreateOrRotateFeed = calendarViewModel::createOrRotateFeed,
                                onDisableFeed = calendarViewModel::disableFeed,
                                onAnalyticsModeChange = analyticsViewModel::setMode,
                                onAnalyticsPreviousPeriod = analyticsViewModel::previousPeriod,
                                onAnalyticsNextPeriod = analyticsViewModel::nextPeriod,
                                onRefreshAnalytics = analyticsViewModel::refresh,
                                onSendWrappedNow = analyticsViewModel::sendCurrentSummary,
                                onOpenSettingsDestination = settingsViewModel::open,
                                onBackToSettingsHub = settingsViewModel::goBackToHub,
                                onSaveProfile = settingsViewModel::saveProfile,
                                onUserUpdated = sessionViewModel::updateCurrentUser,
                                onSaveCategory = settingsViewModel::saveCategory,
                                onDeleteCategory = settingsViewModel::deleteCategory,
                                onSaveBudgets = settingsViewModel::saveBudgets,
                                onSavePaymentMethod = settingsViewModel::savePaymentMethod,
                                onDeletePaymentMethod = settingsViewModel::deletePaymentMethod,
                                onUpdateSummaryPreferences = settingsViewModel::updateSummaryPreferences,
                                onUpsertNotificationChannel = settingsViewModel::upsertNotificationChannel,
                                onUpdateNotificationChannel = settingsViewModel::updateNotificationChannel,
                                onDeleteNotificationChannel = settingsViewModel::deleteNotificationChannel,
                                onTestNotificationChannel = settingsViewModel::testNotificationChannel,
                                onCreateApiToken = settingsViewModel::createApiToken,
                                onRevokeApiToken = settingsViewModel::revokeApiToken,
                                onSaveOidcProvider = settingsViewModel::saveOidcProvider,
                                onDeleteOidcProvider = settingsViewModel::deleteOidcProvider,
                                onExportJsonToUri = { write, okMsg, failMsg ->
                                    settingsViewModel.exportStream(
                                        stream = settingsViewModel::streamJsonBackup,
                                        writeToUri = write,
                                        successMessage = okMsg,
                                        writeErrorMessage = failMsg,
                                    )
                                },
                                onExportCsvToUri = { dataset, write, okMsg, failMsg ->
                                    settingsViewModel.exportStream(
                                        stream = { writer -> settingsViewModel.streamCsvExport(dataset, writer) },
                                        writeToUri = write,
                                        successMessage = okMsg,
                                        writeErrorMessage = failMsg,
                                    )
                                },
                                onImportJson = settingsViewModel::importJsonBackup,
                                onThemeModeChange = sessionViewModel::setThemeMode,
                                onPrivacyModeChange = sessionViewModel::setPrivacyMode,
                                onBiometricLockChange = sessionViewModel::setBiometricLockEnabled,
                                onLocalRemindersChange = sessionViewModel::setLocalRemindersEnabled,
                                onSignOut = sessionViewModel::logout,
                                onChangeServer = sessionViewModel::changeServer,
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
        val container = (application as? RecuraApplication)?.container ?: return
        OidcCallbackParser.parse(intent?.dataString)?.let(container::onOidcCallbackReceived)
        val subId = intent?.getStringExtra(EXTRA_SUBSCRIPTION_ID)?.takeIf { it.isNotBlank() }
        if (subId != null) {
            container.onSubscriptionDeepLinkReceived(subId)
            intent.removeExtra(EXTRA_SUBSCRIPTION_ID)
        }
    }
}
