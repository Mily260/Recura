package io.github.mily260.recura.data.settings

import io.github.mily260.recura.data.ledger.LedgerRepository
import io.github.mily260.recura.data.ledger.LedgerResult
import io.github.mily260.recura.data.remote.AdminOidcProviderDto
import io.github.mily260.recura.data.remote.ApiTokenDto
import io.github.mily260.recura.data.remote.BudgetSummaryDto
import io.github.mily260.recura.data.remote.CategoryDto
import io.github.mily260.recura.data.remote.CategoryRequestDto
import io.github.mily260.recura.data.remote.CreateApiTokenRequestDto
import io.github.mily260.recura.data.remote.CreateApiTokenResponseDto
import io.github.mily260.recura.data.remote.ImportDataResponseDto
import io.github.mily260.recura.data.remote.LedgerApi
import io.github.mily260.recura.data.remote.NotificationChannelDto
import io.github.mily260.recura.data.remote.NotificationConfigDto
import io.github.mily260.recura.data.remote.NotificationSummaryPreferencesDto
import io.github.mily260.recura.data.remote.NotificationTestDto
import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.PaymentMethodRequestDto
import io.github.mily260.recura.data.remote.ProblemDetailsDto
import io.github.mily260.recura.data.remote.RecuraJson
import io.github.mily260.recura.data.remote.SettingsApi
import io.github.mily260.recura.data.remote.UpdateBudgetsRequestDto
import io.github.mily260.recura.data.remote.UpdateNotificationChannelRequestDto
import io.github.mily260.recura.data.remote.UpdateProfileRequestDto
import io.github.mily260.recura.data.remote.UpsertNotificationChannelRequestDto
import io.github.mily260.recura.data.remote.UpsertOidcProviderRequestDto
import io.github.mily260.recura.data.remote.UserProfileDto
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.withContext
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.RequestBody.Companion.toRequestBody
import retrofit2.HttpException
import java.io.IOException
import java.io.InputStream

sealed interface SettingsResult<out T> {
    data class Success<T>(val data: T) : SettingsResult<T>
    data object Offline : SettingsResult<Nothing>
    data class Failed(val message: String) : SettingsResult<Nothing>
}

data class NotificationsBundle(
    val config: NotificationConfigDto,
    val channels: List<NotificationChannelDto>,
    val summaryPreferences: NotificationSummaryPreferencesDto?,
)

class SettingsRepository(
    private val api: SettingsApi,
    private val ledgerApi: LedgerApi,
    private val ledgerRepository: LedgerRepository,
) {
    suspend fun loadBudgets(): SettingsResult<BudgetSummaryDto> =
        when (val res = ledgerRepository.getBudgets()) {
            is LedgerResult.Success -> SettingsResult.Success(res.data)
            LedgerResult.Offline -> SettingsResult.Offline
            is LedgerResult.Failed -> SettingsResult.Failed(res.message ?: "Error")
        }

    suspend fun updateBudgets(request: UpdateBudgetsRequestDto): SettingsResult<BudgetSummaryDto> =
        runCall {
            val updated = ledgerApi.updateBudgets(request)
            ledgerRepository.refreshAll()
            updated
        }
    suspend fun updateProfile(request: UpdateProfileRequestDto): SettingsResult<UserProfileDto> =
        runCall {
            val updated = api.updateProfile(request)
            ledgerRepository.refreshAll()
            updated
        }

    suspend fun createCategory(request: CategoryRequestDto): SettingsResult<CategoryDto> =
        runCall {
            val created = api.createCategory(request)
            ledgerRepository.refreshAll()
            created
        }

    suspend fun updateCategory(id: String, request: CategoryRequestDto): SettingsResult<CategoryDto> =
        runCall {
            val updated = api.updateCategory(id, request)
            ledgerRepository.refreshAll()
            updated
        }

    suspend fun deleteCategory(id: String): SettingsResult<Unit> = runCall {
        val resp = api.deleteCategory(id)
        if (!resp.isSuccessful) throw HttpException(resp)
        ledgerRepository.refreshAll()
    }

    suspend fun createPaymentMethod(request: PaymentMethodRequestDto): SettingsResult<PaymentMethodDto> =
        runCall {
            val created = api.createPaymentMethod(request)
            ledgerRepository.refreshAll()
            created
        }

    suspend fun updatePaymentMethod(
        id: String,
        request: PaymentMethodRequestDto,
    ): SettingsResult<PaymentMethodDto> = runCall {
        val updated = api.updatePaymentMethod(id, request)
        ledgerRepository.refreshAll()
        updated
    }

    suspend fun deletePaymentMethod(id: String): SettingsResult<Unit> = runCall {
        val resp = api.deletePaymentMethod(id)
        if (!resp.isSuccessful) throw HttpException(resp)
        ledgerRepository.refreshAll()
    }

    suspend fun loadNotifications(): SettingsResult<NotificationsBundle> = runCall {
        coroutineScope {
            val configDeferred = async { api.getNotificationConfig() }
            val channelsDeferred = async { api.getNotificationChannels() }
            val summaryPrefsDeferred = async {
                try {
                    api.getNotificationSummaryPreferences()
                } catch (ex: CancellationException) {
                    throw ex
                } catch (_: Exception) {
                    null
                }
            }
            NotificationsBundle(
                config = configDeferred.await(),
                channels = channelsDeferred.await(),
                summaryPreferences = summaryPrefsDeferred.await(),
            )
        }
    }

    suspend fun updateSummaryPreferences(
        preferences: NotificationSummaryPreferencesDto,
    ): SettingsResult<NotificationSummaryPreferencesDto> = runCall {
        api.updateNotificationSummaryPreferences(preferences)
    }

    suspend fun upsertNotificationChannel(
        request: UpsertNotificationChannelRequestDto,
    ): SettingsResult<NotificationChannelDto> = runCall {
        api.upsertNotificationChannel(request)
    }

    suspend fun updateNotificationChannel(
        id: String,
        request: UpdateNotificationChannelRequestDto,
    ): SettingsResult<NotificationChannelDto> = runCall {
        api.updateNotificationChannel(id, request)
    }

    suspend fun deleteNotificationChannel(id: String): SettingsResult<Unit> = runCall {
        val resp = api.deleteNotificationChannel(id)
        if (!resp.isSuccessful) throw HttpException(resp)
    }

    suspend fun testNotificationChannel(id: String): SettingsResult<NotificationTestDto> = runCall {
        api.testNotificationChannel(id)
    }

    suspend fun loadApiTokens(): SettingsResult<List<ApiTokenDto>> = runCall {
        api.getApiTokens()
    }

    suspend fun createApiToken(request: CreateApiTokenRequestDto): SettingsResult<CreateApiTokenResponseDto> =
        runCall { api.createApiToken(request) }

    suspend fun revokeApiToken(id: String): SettingsResult<Unit> = runCall {
        val resp = api.revokeApiToken(id)
        if (!resp.isSuccessful) throw HttpException(resp)
    }

    suspend fun loadAdminOidcProviders(): SettingsResult<List<AdminOidcProviderDto>> = runCall {
        api.getAdminOidcProviders()
    }

    suspend fun createAdminOidcProvider(
        request: UpsertOidcProviderRequestDto,
    ): SettingsResult<AdminOidcProviderDto> = runCall { api.createAdminOidcProvider(request) }

    suspend fun updateAdminOidcProvider(
        id: String,
        request: UpsertOidcProviderRequestDto,
    ): SettingsResult<AdminOidcProviderDto> = runCall { api.updateAdminOidcProvider(id, request) }

    suspend fun deleteAdminOidcProvider(id: String): SettingsResult<Unit> = runCall {
        val resp = api.deleteAdminOidcProvider(id)
        if (!resp.isSuccessful) throw HttpException(resp)
    }

    suspend fun streamJsonBackup(writeStream: (InputStream) -> Boolean): SettingsResult<Boolean> = runCall {
        api.exportJson().use { body -> body.byteStream().use(writeStream) }
    }

    suspend fun streamCsv(dataset: String, writeStream: (InputStream) -> Boolean): SettingsResult<Boolean> = runCall {
        api.exportCsv(dataset).use { body -> body.byteStream().use(writeStream) }
    }

    suspend fun importJsonBackup(wrappedJsonPayload: String): SettingsResult<ImportDataResponseDto> = runCall {
        val body = wrappedJsonPayload.toRequestBody("application/json; charset=utf-8".toMediaType())
        val result = api.importJson(body)
        ledgerRepository.refreshAll()
        result
    }

    private suspend fun <T> runCall(block: suspend () -> T): SettingsResult<T> =
        withContext(Dispatchers.IO) {
            try {
                SettingsResult.Success(block())
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                SettingsResult.Offline
            } catch (ex: HttpException) {
                val body = ex.response()?.errorBody()?.string()
                val detail = body?.let {
                    runCatching { RecuraJson.decodeFromString<ProblemDetailsDto>(it) }.getOrNull()?.firstMessage()
                }
                SettingsResult.Failed(detail ?: "HTTP ${ex.code()}")
            }
        }
}
