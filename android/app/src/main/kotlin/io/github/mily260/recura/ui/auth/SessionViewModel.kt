package io.github.mily260.recura.ui.auth

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import io.github.mily260.recura.data.auth.ApiResult
import io.github.mily260.recura.data.auth.AuthError
import io.github.mily260.recura.data.auth.AuthRepository
import io.github.mily260.recura.data.local.AppPreferences
import io.github.mily260.recura.data.local.ServerConfig
import io.github.mily260.recura.data.remote.PublicOidcProviderDto
import io.github.mily260.recura.data.remote.UserProfileDto
import io.github.mily260.recura.di.AppContainer
import io.github.mily260.recura.domain.OidcCallbackResult
import io.github.mily260.recura.domain.ServerUrlValidationResult
import io.github.mily260.recura.domain.ServerUrlValidator
import io.github.mily260.recura.ui.theme.ThemeMode
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

sealed interface SessionRoute {
    data object Loading : SessionRoute
    data class ServerSetup(
        val initialUrl: String = "",
        val needsLanHttpConsent: Boolean = false,
        val error: ServerSetupError? = null,
        val isBusy: Boolean = false,
    ) : SessionRoute

    data class Auth(
        val serverConfig: ServerConfig,
        val allowRegistration: Boolean = true,
        val passwordResetEnabled: Boolean = false,
        val oidcProviders: List<PublicOidcProviderDto> = emptyList(),
        val isBusy: Boolean = false,
        val error: AuthError? = null,
        val oidcErrorCode: String? = null,
        val passwordResetSent: Boolean = false,
    ) : SessionRoute

    data class Authenticated(
        val serverConfig: ServerConfig,
        val user: UserProfileDto,
        val isBiometricLocked: Boolean,
    ) : SessionRoute
}

enum class ServerSetupError {
    InvalidUrl,
    PublicHttpNotAllowed,
    ServerUnreachable,
    NotRecuraServer,
}

data class SessionUiState(
    val route: SessionRoute = SessionRoute.Loading,
    val themeMode: ThemeMode = ThemeMode.System,
    val privacyMode: Boolean = false,
    val biometricLockEnabled: Boolean = false,
    val localRemindersEnabled: Boolean = false,
)

class SessionViewModel(
    private val preferences: AppPreferences,
    private val authRepository: AuthRepository,
    private val container: AppContainer,
) : ViewModel() {

    private val _uiState = MutableStateFlow(SessionUiState())
    val uiState: StateFlow<SessionUiState> = _uiState.asStateFlow()

    init {
        observePreferences()
        observeSessionExpiry()
        observeOidcCallbacks()
        bootstrap()
    }

    private fun observePreferences() {
        viewModelScope.launch {
            preferences.settingsFlow.collectLatest { snapshot ->
                _uiState.update { state ->
                    state.copy(
                        themeMode = snapshot.themeMode,
                        privacyMode = snapshot.privacyMode,
                        biometricLockEnabled = snapshot.biometricLockEnabled,
                        localRemindersEnabled = snapshot.localRemindersEnabled,
                    )
                }
            }
        }
    }

    private fun observeSessionExpiry() {
        viewModelScope.launch {
            container.sessionExpiredEvents.collect {
                authRepository.clearLocalSession()
                val server = preferences.currentServerConfig()
                if (server != null) {
                    enterAuth(server, initialError = AuthError.SessionExpired)
                } else {
                    _uiState.update { it.copy(route = SessionRoute.ServerSetup()) }
                }
            }
        }
    }

    private fun observeOidcCallbacks() {
        viewModelScope.launch {
            container.pendingOidcCallback.collect { callback ->
                if (callback == null) return@collect
                container.consumeOidcCallback()
                handleOidcCallback(callback)
            }
        }
    }

    private fun bootstrap() {
        viewModelScope.launch {
            val snapshot = preferences.hydrate()
            _uiState.update {
                it.copy(
                    themeMode = snapshot.themeMode,
                    privacyMode = snapshot.privacyMode,
                    biometricLockEnabled = snapshot.biometricLockEnabled,
                    localRemindersEnabled = snapshot.localRemindersEnabled,
                )
            }

            val server = snapshot.serverConfig
            if (server == null) {
                _uiState.update { it.copy(route = SessionRoute.ServerSetup()) }
                return@launch
            }

            when (val restored = authRepository.restoreSession()) {
                is ApiResult.Success -> {
                    val user = restored.data
                    if (user != null) {
                        preferences.setNotifyTimeLocal(user.notifyTimeLocal)
                        _uiState.update {
                            it.copy(
                                route = SessionRoute.Authenticated(
                                    serverConfig = server,
                                    user = user,
                                    isBiometricLocked = snapshot.biometricLockEnabled,
                                ),
                            )
                        }
                    } else {
                        enterAuth(server)
                    }
                }
                is ApiResult.Failure -> {
                    if (restored.error is AuthError.InvalidCredentials || restored.error is AuthError.SessionExpired) {
                        authRepository.clearLocalSession()
                    }
                    enterAuth(server, initialError = restored.error)
                }
            }
        }
    }

    fun verifyAndConnectServer(rawUrl: String, allowLanHttp: Boolean) {
        when (val validation = ServerUrlValidator.validate(rawUrl, allowLanHttp)) {
            ServerUrlValidationResult.InvalidUrl -> {
                _uiState.update {
                    it.copy(
                        route = SessionRoute.ServerSetup(
                            initialUrl = rawUrl,
                            needsLanHttpConsent = false,
                            error = ServerSetupError.InvalidUrl,
                        ),
                    )
                }
                return
            }
            ServerUrlValidationResult.PublicHttpNotAllowed -> {
                _uiState.update {
                    it.copy(
                        route = SessionRoute.ServerSetup(
                            initialUrl = rawUrl,
                            needsLanHttpConsent = false,
                            error = ServerSetupError.PublicHttpNotAllowed,
                        ),
                    )
                }
                return
            }
            is ServerUrlValidationResult.NeedsLanHttpConsent -> {
                _uiState.update {
                    it.copy(
                        route = SessionRoute.ServerSetup(
                            initialUrl = validation.normalizedUrl,
                            needsLanHttpConsent = true,
                            error = null,
                        ),
                    )
                }
                return
            }
            is ServerUrlValidationResult.Valid -> Unit
        }

        viewModelScope.launch {
            _uiState.update {
                it.copy(
                    route = SessionRoute.ServerSetup(
                        initialUrl = rawUrl,
                        needsLanHttpConsent = allowLanHttp,
                        isBusy = true,
                    ),
                )
            }
            when (val result = authRepository.verifyAndSaveServer(rawUrl, allowLanHttp)) {
                is ApiResult.Success -> enterAuth(result.data)
                is ApiResult.Failure -> {
                    val setupError = when (result.error) {
                        AuthError.NotRecuraServer -> ServerSetupError.NotRecuraServer
                        else -> ServerSetupError.ServerUnreachable
                    }
                    _uiState.update {
                        it.copy(
                            route = SessionRoute.ServerSetup(
                                initialUrl = rawUrl,
                                needsLanHttpConsent = allowLanHttp,
                                error = setupError,
                                isBusy = false,
                            ),
                        )
                    }
                }
            }
        }
    }

    private suspend fun enterAuth(serverConfig: ServerConfig, initialError: AuthError? = null) {
        _uiState.update {
            it.copy(
                route = SessionRoute.Auth(
                    serverConfig = serverConfig,
                    isBusy = true,
                    error = initialError,
                ),
            )
        }
        when (val meta = authRepository.loadServerAuthMetadata()) {
            is ApiResult.Success -> {
                _uiState.update {
                    it.copy(
                        route = SessionRoute.Auth(
                            serverConfig = serverConfig,
                            allowRegistration = meta.data.config.allowRegistration,
                            passwordResetEnabled = meta.data.config.passwordResetEnabled,
                            oidcProviders = meta.data.oidcProviders,
                            isBusy = false,
                            error = initialError,
                        ),
                    )
                }
            }
            is ApiResult.Failure -> {
                _uiState.update {
                    it.copy(
                        route = SessionRoute.Auth(
                            serverConfig = serverConfig,
                            isBusy = false,
                            error = initialError ?: meta.error,
                        ),
                    )
                }
            }
        }
    }

    fun login(email: String, password: String) {
        val current = _uiState.value.route as? SessionRoute.Auth ?: return
        viewModelScope.launch {
            _uiState.update {
                it.copy(route = current.copy(isBusy = true, error = null, oidcErrorCode = null))
            }
            when (val result = authRepository.login(email, password)) {
                is ApiResult.Success -> {
                    preferences.setNotifyTimeLocal(result.data.notifyTimeLocal)
                    _uiState.update {
                        it.copy(
                            route = SessionRoute.Authenticated(
                                serverConfig = current.serverConfig,
                                user = result.data,
                                isBiometricLocked = false,
                            ),
                        )
                    }
                }
                is ApiResult.Failure -> {
                    _uiState.update {
                        it.copy(route = current.copy(isBusy = false, error = result.error))
                    }
                }
            }
        }
    }

    fun register(email: String, password: String) {
        val current = _uiState.value.route as? SessionRoute.Auth ?: return
        viewModelScope.launch {
            _uiState.update {
                it.copy(route = current.copy(isBusy = true, error = null, oidcErrorCode = null))
            }
            when (val result = authRepository.register(email, password)) {
                is ApiResult.Success -> {
                    preferences.setNotifyTimeLocal(result.data.notifyTimeLocal)
                    _uiState.update {
                        it.copy(
                            route = SessionRoute.Authenticated(
                                serverConfig = current.serverConfig,
                                user = result.data,
                                isBiometricLocked = false,
                            ),
                        )
                    }
                }
                is ApiResult.Failure -> {
                    _uiState.update {
                        it.copy(route = current.copy(isBusy = false, error = result.error))
                    }
                }
            }
        }
    }

    fun requestPasswordReset(email: String) {
        val current = _uiState.value.route as? SessionRoute.Auth ?: return
        viewModelScope.launch {
            _uiState.update {
                it.copy(route = current.copy(isBusy = true, error = null, passwordResetSent = false))
            }
            when (val result = authRepository.forgotPassword(email)) {
                is ApiResult.Success -> {
                    _uiState.update {
                        it.copy(route = current.copy(isBusy = false, passwordResetSent = true))
                    }
                }
                is ApiResult.Failure -> {
                    _uiState.update {
                        it.copy(route = current.copy(isBusy = false, error = result.error))
                    }
                }
            }
        }
    }

    fun clearPasswordResetSent() {
        val current = _uiState.value.route as? SessionRoute.Auth ?: return
        _uiState.update { it.copy(route = current.copy(passwordResetSent = false, error = null)) }
    }

    private fun handleOidcCallback(result: OidcCallbackResult) {
        val server = preferences.currentServerConfig() ?: return
        val currentAuth = _uiState.value.route as? SessionRoute.Auth
        when (result) {
            is OidcCallbackResult.Failure -> {
                val target = (currentAuth ?: SessionRoute.Auth(server)).copy(
                    isBusy = false,
                    error = null,
                    oidcErrorCode = result.error,
                )
                _uiState.update { it.copy(route = target) }
            }
            is OidcCallbackResult.Success -> {
                viewModelScope.launch {
                    val base = (currentAuth ?: SessionRoute.Auth(server)).copy(
                        isBusy = true,
                        error = null,
                        oidcErrorCode = null,
                    )
                    _uiState.update { it.copy(route = base) }
                    when (val exchanged = authRepository.exchangeOidcCode(result.code)) {
                        is ApiResult.Success -> {
                            preferences.setNotifyTimeLocal(exchanged.data.notifyTimeLocal)
                            _uiState.update {
                                it.copy(
                                    route = SessionRoute.Authenticated(
                                        serverConfig = server,
                                        user = exchanged.data,
                                        isBiometricLocked = false,
                                    ),
                                )
                            }
                        }
                        is ApiResult.Failure -> {
                            _uiState.update {
                                it.copy(route = base.copy(isBusy = false, error = exchanged.error))
                            }
                        }
                    }
                }
            }
        }
    }

    fun logout() {
        viewModelScope.launch {
            val server = preferences.currentServerConfig()
            authRepository.logout()
            if (server != null) {
                enterAuth(server)
            } else {
                _uiState.update { it.copy(route = SessionRoute.ServerSetup()) }
            }
        }
    }

    fun changeServer() {
        viewModelScope.launch {
            val previousUrl = preferences.currentServerConfig()?.baseUrl.orEmpty()
            val previousAllowLan = preferences.currentServerConfig()?.allowLanHttp ?: false
            authRepository.changeServer()
            _uiState.update {
                it.copy(
                    route = SessionRoute.ServerSetup(
                        initialUrl = previousUrl,
                        needsLanHttpConsent = previousAllowLan,
                    ),
                )
            }
        }
    }

    fun updateCurrentUser(user: UserProfileDto) {
        val current = _uiState.value.route as? SessionRoute.Authenticated ?: return
        _uiState.update { it.copy(route = current.copy(user = user)) }
        viewModelScope.launch { preferences.setNotifyTimeLocal(user.notifyTimeLocal) }
    }

    fun unlockBiometric() {
        val current = _uiState.value.route as? SessionRoute.Authenticated ?: return
        _uiState.update { it.copy(route = current.copy(isBiometricLocked = false)) }
    }

    fun lockIfBiometricEnabled() {
        if (!_uiState.value.biometricLockEnabled) return
        val current = _uiState.value.route as? SessionRoute.Authenticated ?: return
        if (!current.isBiometricLocked) {
            _uiState.update { it.copy(route = current.copy(isBiometricLocked = true)) }
        }
    }

    fun setThemeMode(mode: ThemeMode) {
        viewModelScope.launch { preferences.setThemeMode(mode) }
    }

    fun setPrivacyMode(enabled: Boolean) {
        viewModelScope.launch {
            preferences.setPrivacyMode(enabled)
            container.onPrivacyModeUpdated()
        }
    }

    fun setBiometricLockEnabled(enabled: Boolean) {
        viewModelScope.launch { preferences.setBiometricLockEnabled(enabled) }
    }

    fun setLocalRemindersEnabled(enabled: Boolean) {
        viewModelScope.launch {
            preferences.setLocalRemindersEnabled(enabled)
            container.onLocalRemindersChanged(enabled)
        }
    }

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory =
            object : ViewModelProvider.Factory {
                @Suppress("UNCHECKED_CAST")
                override fun <T : ViewModel> create(modelClass: Class<T>): T {
                    return SessionViewModel(
                        preferences = container.preferences,
                        authRepository = container.authRepository,
                        container = container,
                    ) as T
                }
            }
    }
}
