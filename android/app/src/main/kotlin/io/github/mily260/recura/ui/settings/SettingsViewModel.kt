package io.github.mily260.recura.ui.settings

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import io.github.mily260.recura.data.remote.AdminOidcProviderDto
import io.github.mily260.recura.data.remote.ApiTokenDto
import io.github.mily260.recura.data.remote.BudgetSummaryDto
import io.github.mily260.recura.data.remote.CategoryRequestDto
import io.github.mily260.recura.data.remote.CreateApiTokenRequestDto
import io.github.mily260.recura.data.remote.ImportDataResponseDto
import io.github.mily260.recura.data.remote.NotificationChannelDto
import io.github.mily260.recura.data.remote.NotificationConfigDto
import io.github.mily260.recura.data.remote.NotificationSummaryPreferencesDto
import io.github.mily260.recura.data.remote.PaymentMethodRequestDto
import io.github.mily260.recura.data.remote.UpdateBudgetsRequestDto
import io.github.mily260.recura.data.remote.UpdateNotificationChannelRequestDto
import io.github.mily260.recura.data.remote.UpdateProfileRequestDto
import io.github.mily260.recura.data.remote.UpsertNotificationChannelRequestDto
import io.github.mily260.recura.data.remote.UpsertOidcProviderRequestDto
import io.github.mily260.recura.data.remote.UserProfileDto
import io.github.mily260.recura.data.settings.SettingsRepository
import io.github.mily260.recura.data.settings.SettingsResult
import io.github.mily260.recura.di.AppContainer
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import java.io.InputStream

enum class SettingsDestination {
    Hub,
    Profile,
    Categories,
    PaymentMethods,
    Notifications,
    ApiTokens,
    OidcAdmin,
    DataPortability,
}

data class SettingsUiState(
    val destination: SettingsDestination = SettingsDestination.Hub,
    val isBusy: Boolean = false,
    val isOffline: Boolean = false,
    val errorMessage: String? = null,
    val successMessage: String? = null,
    val notificationConfig: NotificationConfigDto? = null,
    val notificationChannels: List<NotificationChannelDto> = emptyList(),
    val summaryPreferences: NotificationSummaryPreferencesDto? = null,
    val summaryPreferencesLoadFailed: Boolean = false,
    val testResultSuccess: Boolean? = null,
    val testResultMessage: String? = null,
    val apiTokens: List<ApiTokenDto> = emptyList(),
    val newlyCreatedTokenPlaintext: String? = null,
    val oidcProviders: List<AdminOidcProviderDto> = emptyList(),
    val lastImportSummary: ImportDataResponseDto? = null,
    val budgetSummary: BudgetSummaryDto? = null,
)

class SettingsViewModel(
    private val repository: SettingsRepository,
) : ViewModel() {

    private val _uiState = MutableStateFlow(SettingsUiState())
    val uiState: StateFlow<SettingsUiState> = _uiState.asStateFlow()

    fun open(destination: SettingsDestination) {
        _uiState.update {
            it.copy(
                destination = destination,
                isOffline = false,
                errorMessage = null,
                successMessage = null,
                testResultSuccess = null,
                testResultMessage = null,
                newlyCreatedTokenPlaintext = null,
                lastImportSummary = null,
            )
        }
        when (destination) {
            SettingsDestination.Categories -> refreshBudgets()
            SettingsDestination.Notifications -> refreshNotifications()
            SettingsDestination.ApiTokens -> refreshApiTokens()
            SettingsDestination.OidcAdmin -> refreshOidcProviders()
            else -> Unit
        }
    }

    fun goBackToHub() {
        _uiState.update {
            it.copy(
                destination = SettingsDestination.Hub,
                isOffline = false,
                errorMessage = null,
                successMessage = null,
                newlyCreatedTokenPlaintext = null,
                lastImportSummary = null,
            )
        }
    }

    fun resetSessionState() {
        _uiState.value = SettingsUiState()
    }

    fun saveProfile(
        request: UpdateProfileRequestDto,
        savedMessage: String,
        onUpdated: (UserProfileDto) -> Unit,
    ) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.updateProfile(request)) {
                is SettingsResult.Success -> {
                    onUpdated(res.data)
                    _uiState.update { it.copy(isBusy = false, successMessage = savedMessage) }
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun refreshBudgets() {
        viewModelScope.launch {
            when (val res = repository.loadBudgets()) {
                is SettingsResult.Success -> _uiState.update { it.copy(budgetSummary = res.data) }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun saveBudgets(request: UpdateBudgetsRequestDto, savedMessage: String) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.updateBudgets(request)) {
                is SettingsResult.Success -> _uiState.update {
                    it.copy(isBusy = false, budgetSummary = res.data, successMessage = savedMessage)
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun saveCategory(editingId: String?, request: CategoryRequestDto) {
        viewModelScope.launch {
            startBusy()
            val res = if (editingId == null) {
                repository.createCategory(request)
            } else {
                repository.updateCategory(editingId, request)
            }
            when (res) {
                is SettingsResult.Success -> _uiState.update { it.copy(isBusy = false) }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun deleteCategory(id: String) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.deleteCategory(id)) {
                is SettingsResult.Success -> _uiState.update { it.copy(isBusy = false) }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun savePaymentMethod(editingId: String?, request: PaymentMethodRequestDto) {
        viewModelScope.launch {
            startBusy()
            val res = if (editingId == null) {
                repository.createPaymentMethod(request)
            } else {
                repository.updatePaymentMethod(editingId, request)
            }
            when (res) {
                is SettingsResult.Success -> _uiState.update { it.copy(isBusy = false) }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun deletePaymentMethod(id: String) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.deletePaymentMethod(id)) {
                is SettingsResult.Success -> _uiState.update { it.copy(isBusy = false) }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun refreshNotifications() {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.loadNotifications()) {
                is SettingsResult.Success -> _uiState.update {
                    it.copy(
                        isBusy = false,
                        notificationConfig = res.data.config,
                        notificationChannels = res.data.channels,
                        summaryPreferences = res.data.summaryPreferences,
                        summaryPreferencesLoadFailed = res.data.summaryPreferences == null,
                    )
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun updateSummaryPreferences(preferences: NotificationSummaryPreferencesDto) {
        val previous = _uiState.value.summaryPreferences
        _uiState.update { it.copy(summaryPreferences = preferences, errorMessage = null, isOffline = false) }
        viewModelScope.launch {
            when (val res = repository.updateSummaryPreferences(preferences)) {
                is SettingsResult.Success -> _uiState.update {
                    it.copy(summaryPreferences = res.data)
                }
                SettingsResult.Offline -> _uiState.update {
                    it.copy(summaryPreferences = previous, isOffline = true)
                }
                is SettingsResult.Failed -> _uiState.update {
                    it.copy(summaryPreferences = previous, errorMessage = res.message)
                }
            }
        }
    }

    fun upsertNotificationChannel(request: UpsertNotificationChannelRequestDto) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.upsertNotificationChannel(request)) {
                is SettingsResult.Success -> refreshNotifications()
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun updateNotificationChannel(id: String, request: UpdateNotificationChannelRequestDto) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.updateNotificationChannel(id, request)) {
                is SettingsResult.Success -> refreshNotifications()
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun deleteNotificationChannel(id: String) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.deleteNotificationChannel(id)) {
                is SettingsResult.Success -> refreshNotifications()
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun testNotificationChannel(id: String) {
        viewModelScope.launch {
            _uiState.update {
                it.copy(
                    isBusy = true,
                    isOffline = false,
                    errorMessage = null,
                    testResultSuccess = null,
                    testResultMessage = null,
                )
            }
            when (val res = repository.testNotificationChannel(id)) {
                is SettingsResult.Success -> _uiState.update {
                    it.copy(
                        isBusy = false,
                        testResultSuccess = res.data.success,
                        testResultMessage = res.data.errorMessage,
                    )
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun refreshApiTokens() {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.loadApiTokens()) {
                is SettingsResult.Success -> _uiState.update {
                    it.copy(isBusy = false, apiTokens = res.data)
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun createApiToken(request: CreateApiTokenRequestDto) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.createApiToken(request)) {
                is SettingsResult.Success -> {
                    _uiState.update {
                        it.copy(
                            isBusy = false,
                            apiTokens = listOf(res.data.token) + it.apiTokens,
                            newlyCreatedTokenPlaintext = res.data.plaintextToken,
                        )
                    }
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun revokeApiToken(id: String) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.revokeApiToken(id)) {
                is SettingsResult.Success -> _uiState.update {
                    it.copy(
                        isBusy = false,
                        apiTokens = it.apiTokens.filterNot { t -> t.id == id },
                    )
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun refreshOidcProviders() {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.loadAdminOidcProviders()) {
                is SettingsResult.Success -> _uiState.update {
                    it.copy(isBusy = false, oidcProviders = res.data)
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun saveOidcProvider(editingId: String?, request: UpsertOidcProviderRequestDto) {
        viewModelScope.launch {
            startBusy()
            val res = if (editingId == null) {
                repository.createAdminOidcProvider(request)
            } else {
                repository.updateAdminOidcProvider(editingId, request)
            }
            when (res) {
                is SettingsResult.Success -> refreshOidcProviders()
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun deleteOidcProvider(id: String) {
        viewModelScope.launch {
            startBusy()
            when (val res = repository.deleteAdminOidcProvider(id)) {
                is SettingsResult.Success -> refreshOidcProviders()
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    fun exportStream(
        stream: suspend ((InputStream) -> Boolean) -> SettingsResult<Boolean>,
        writeToUri: (InputStream) -> Boolean,
        successMessage: String,
        writeErrorMessage: String,
    ) {
        viewModelScope.launch {
            startBusy()
            when (val res = stream(writeToUri)) {
                is SettingsResult.Success -> {
                    if (res.data) {
                        _uiState.update { it.copy(isBusy = false, successMessage = successMessage) }
                    } else {
                        setError(writeErrorMessage)
                    }
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    suspend fun streamJsonBackup(writeToUri: (InputStream) -> Boolean): SettingsResult<Boolean> =
        repository.streamJsonBackup(writeToUri)

    suspend fun streamCsvExport(dataset: String, writeToUri: (InputStream) -> Boolean): SettingsResult<Boolean> =
        repository.streamCsv(dataset, writeToUri)

    fun importJsonBackup(wrappedPayload: String) {
        viewModelScope.launch {
            _uiState.update {
                it.copy(
                    isBusy = true,
                    isOffline = false,
                    errorMessage = null,
                    successMessage = null,
                    lastImportSummary = null,
                )
            }
            when (val res = repository.importJsonBackup(wrappedPayload)) {
                is SettingsResult.Success -> _uiState.update {
                    it.copy(isBusy = false, lastImportSummary = res.data)
                }
                SettingsResult.Offline -> setOffline()
                is SettingsResult.Failed -> setError(res.message)
            }
        }
    }

    private fun startBusy() {
        _uiState.update {
            it.copy(isBusy = true, isOffline = false, errorMessage = null, successMessage = null)
        }
    }

    private fun setOffline() {
        _uiState.update { it.copy(isBusy = false, isOffline = true) }
    }

    private fun setError(message: String) {
        _uiState.update { it.copy(isBusy = false, errorMessage = message) }
    }

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory =
            object : ViewModelProvider.Factory {
                @Suppress("UNCHECKED_CAST")
                override fun <T : ViewModel> create(modelClass: Class<T>): T {
                    return SettingsViewModel(container.settingsRepository) as T
                }
            }
    }
}
