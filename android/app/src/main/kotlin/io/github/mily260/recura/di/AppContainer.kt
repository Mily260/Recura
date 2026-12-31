package io.github.mily260.recura.di

import android.content.Context
import io.github.mily260.recura.data.analytics.AnalyticsRepository
import io.github.mily260.recura.data.auth.AuthRepository
import io.github.mily260.recura.data.auth.DeviceNameProvider
import io.github.mily260.recura.data.ledger.LedgerRepository
import io.github.mily260.recura.data.local.AppPreferences
import io.github.mily260.recura.data.local.db.RecuraDatabase
import io.github.mily260.recura.data.remote.RecuraNetworkFactory
import io.github.mily260.recura.data.security.AndroidKeystoreCipher
import io.github.mily260.recura.data.settings.SettingsRepository
import io.github.mily260.recura.domain.OidcCallbackResult
import io.github.mily260.recura.notifications.LocalReminderScheduler
import io.github.mily260.recura.widget.RecuraWidget
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.withContext

/**
 * Lightweight manual dependency container.
 */
class AppContainer(context: Context) {
    private val appContext = context.applicationContext

    private val _pendingOidcCallback = MutableStateFlow<OidcCallbackResult?>(null)
    val pendingOidcCallback: StateFlow<OidcCallbackResult?> = _pendingOidcCallback.asStateFlow()

    private val _pendingSubscriptionId = MutableStateFlow<String?>(null)
    val pendingSubscriptionId: StateFlow<String?> = _pendingSubscriptionId.asStateFlow()

    private val _sessionExpiredEvents = MutableSharedFlow<Unit>(extraBufferCapacity = 1)
    val sessionExpiredEvents: SharedFlow<Unit> = _sessionExpiredEvents.asSharedFlow()

    val preferences: AppPreferences = AppPreferences(
        context = appContext,
        cipher = AndroidKeystoreCipher(),
    )

    val database: RecuraDatabase = RecuraDatabase.create(appContext)

    private val apis = RecuraNetworkFactory.createApis(
        serverConfigProvider = preferences,
        tokenStore = preferences,
        deviceNameProvider = DeviceNameProvider::current,
        onSessionExpired = { _sessionExpiredEvents.tryEmit(Unit) },
    )

    val authApi = apis.auth
    val ledgerApi = apis.ledger
    val settingsApi = apis.settings
    val analyticsApi = apis.analytics
    val okHttpClient = apis.okHttpClient
    val imageOkHttpClient = apis.imageOkHttpClient

    val ledgerRepository = LedgerRepository(
        api = ledgerApi,
        cacheDao = database.cacheDao(),
        onCacheUpdated = { RecuraWidget.updateAllWidgets(appContext) },
    )

    val analyticsRepository = AnalyticsRepository(api = analyticsApi)

    val settingsRepository = SettingsRepository(
        api = settingsApi,
        ledgerApi = ledgerApi,
        ledgerRepository = ledgerRepository,
    )

    val authRepository = AuthRepository(
        authApi = authApi,
        preferences = preferences,
        deviceNameProvider = DeviceNameProvider::current,
        onClearUserCache = {
            ledgerRepository.clearSessionMemory()
            withContext(Dispatchers.IO) {
                database.clearAllTables()
            }
            RecuraWidget.updateAllWidgets(appContext)
        },
    )

    fun onOidcCallbackReceived(result: OidcCallbackResult) {
        _pendingOidcCallback.value = result
    }

    fun consumeOidcCallback() {
        _pendingOidcCallback.value = null
    }

    fun onSubscriptionDeepLinkReceived(subscriptionId: String) {
        _pendingSubscriptionId.value = subscriptionId
    }

    fun consumeSubscriptionDeepLink() {
        _pendingSubscriptionId.value = null
    }

    suspend fun onPrivacyModeUpdated() {
        RecuraWidget.updateAllWidgets(appContext)
    }

    fun onLocalRemindersChanged(enabled: Boolean) {
        if (enabled) {
            LocalReminderScheduler.schedulePeriodic(appContext)
            LocalReminderScheduler.runOnceNow(appContext)
        }
    }

    fun onSessionActive() {
        LocalReminderScheduler.schedulePeriodic(appContext)
    }

    fun onSessionEnded() {
        LocalReminderScheduler.cancelPeriodic(appContext)
    }
}
