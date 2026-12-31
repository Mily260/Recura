package io.github.mily260.recura.data.auth

import android.os.Build
import io.github.mily260.recura.data.local.AppPreferences
import io.github.mily260.recura.data.local.ServerConfig
import io.github.mily260.recura.data.local.SessionTokens
import io.github.mily260.recura.data.remote.AuthApi
import io.github.mily260.recura.data.remote.AuthConfigDto
import io.github.mily260.recura.data.remote.AuthResponseDto
import io.github.mily260.recura.data.remote.ForgotPasswordRequestDto
import io.github.mily260.recura.data.remote.LoginRequestDto
import io.github.mily260.recura.data.remote.LogoutRequestDto
import io.github.mily260.recura.data.remote.OidcExchangeRequestDto
import io.github.mily260.recura.data.remote.ProblemDetailsDto
import io.github.mily260.recura.data.remote.PublicOidcProviderDto
import io.github.mily260.recura.data.remote.RecuraJson
import io.github.mily260.recura.data.remote.RegisterRequestDto
import io.github.mily260.recura.data.remote.UserProfileDto
import io.github.mily260.recura.domain.ServerUrlValidationResult
import io.github.mily260.recura.domain.ServerUrlValidator
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import retrofit2.HttpException
import java.io.IOException

sealed interface AuthError {
    data object InvalidCredentials : AuthError
    data object EmailAlreadyRegistered : AuthError
    data object RegistrationDisabled : AuthError
    data object RateLimited : AuthError
    data object ServerUnreachable : AuthError
    data object NotRecuraServer : AuthError
    data object SessionExpired : AuthError
    data class ServerMessage(val message: String) : AuthError
}

sealed interface ApiResult<out T> {
    data class Success<T>(val data: T) : ApiResult<T>
    data class Failure(val error: AuthError) : ApiResult<Nothing>
}

data class ServerAuthMetadata(
    val config: AuthConfigDto,
    val oidcProviders: List<PublicOidcProviderDto>,
)

object DeviceNameProvider {
    fun current(): String {
        val manufacturer = Build.MANUFACTURER.orEmpty().trim()
        val model = Build.MODEL.orEmpty().trim()
        val raw = when {
            model.startsWith(manufacturer, ignoreCase = true) -> model
            manufacturer.isNotEmpty() && model.isNotEmpty() -> "$manufacturer $model"
            else -> model.ifEmpty { "Android" }
        }
        return raw.take(100)
    }
}

class AuthRepository(
    private val authApi: AuthApi,
    private val preferences: AppPreferences,
    private val deviceNameProvider: () -> String = DeviceNameProvider::current,
    private val onClearUserCache: suspend () -> Unit = {},
) {
    suspend fun verifyAndSaveServer(rawUrl: String, allowLanHttp: Boolean): ApiResult<ServerConfig> {
        val validation = ServerUrlValidator.validate(rawUrl, allowLanHttp)
        val valid = validation as? ServerUrlValidationResult.Valid
            ?: return ApiResult.Failure(AuthError.ServerUnreachable)

        return withContext(Dispatchers.IO) {
            try {
                val health = authApi.getHealth("${valid.normalizedUrl}/api/v1/health")
                if (!health.status.equals("healthy", ignoreCase = true) ||
                    !health.service.equals("recura-api", ignoreCase = true)
                ) {
                    return@withContext ApiResult.Failure(AuthError.NotRecuraServer)
                }
                val config = ServerConfig(valid.normalizedUrl, allowLanHttp = valid.isLanHttp)
                preferences.saveServerConfig(config)
                ApiResult.Success(config)
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: HttpException) {
                ApiResult.Failure(AuthError.NotRecuraServer)
            } catch (_: IOException) {
                ApiResult.Failure(AuthError.ServerUnreachable)
            } catch (_: IllegalArgumentException) {
                ApiResult.Failure(AuthError.NotRecuraServer)
            }
        }
    }

    suspend fun loadServerAuthMetadata(): ApiResult<ServerAuthMetadata> = runAuthCall {
        val config = authApi.getAuthConfig()
        val providers = try {
            authApi.getPublicOidcProviders()
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: Exception) {
            emptyList()
        }
        ServerAuthMetadata(config, providers)
    }

    suspend fun restoreSession(): ApiResult<UserProfileDto?> {
        val tokens = preferences.getTokens() ?: return ApiResult.Success(null)
        if (tokens.accessToken.isBlank() || tokens.refreshToken.isBlank()) {
            return ApiResult.Success(null)
        }
        return runAuthCall {
            val profile = authApi.getMe()
            preferences.saveCachedUserProfile(profile)
            profile
        }
    }

    suspend fun loadCachedUserProfile(): UserProfileDto? = withContext(Dispatchers.IO) {
        val tokens = preferences.getTokens() ?: return@withContext null
        if (tokens.accessToken.isBlank() || tokens.refreshToken.isBlank()) {
            return@withContext null
        }
        preferences.loadCachedUserProfile()
    }

    suspend fun saveCachedUserProfile(profile: UserProfileDto) = withContext(Dispatchers.IO) {
        preferences.saveCachedUserProfile(profile)
    }

    suspend fun login(email: String, password: String): ApiResult<UserProfileDto> = runAuthCall {
        val response = authApi.login(
            LoginRequestDto(
                email = email.trim(),
                password = password,
                deviceName = deviceNameProvider(),
            ),
        )
        persistAuth(response)
    }

    suspend fun register(email: String, password: String): ApiResult<UserProfileDto> = runAuthCall {
        val response = authApi.register(
            RegisterRequestDto(
                email = email.trim(),
                password = password,
                deviceName = deviceNameProvider(),
            ),
        )
        persistAuth(response)
    }

    suspend fun forgotPassword(email: String): ApiResult<Unit> = runAuthCall {
        val response = authApi.forgotPassword(ForgotPasswordRequestDto(email = email.trim()))
        if (!response.isSuccessful) {
            throw HttpException(response)
        }
    }

    suspend fun exchangeOidcCode(code: String): ApiResult<UserProfileDto> = runAuthCall {
        val response = authApi.exchangeOidcCode(
            OidcExchangeRequestDto(
                code = code,
                deviceName = deviceNameProvider(),
            ),
        )
        persistAuth(response)
    }

    suspend fun logout() {
        val refreshToken = preferences.getTokens()?.refreshToken
        withContext(Dispatchers.IO) {
            if (!refreshToken.isNullOrBlank()) {
                try {
                    authApi.logout(LogoutRequestDto(refreshToken))
                } catch (ex: CancellationException) {
                    throw ex
                } catch (_: Exception) {
                    // Best-effort remote revoke; local credentials are always cleared below.
                }
            }
            preferences.clearTokens()
            onClearUserCache()
        }
    }

    suspend fun clearLocalSession() {
        withContext(Dispatchers.IO) {
            preferences.clearTokens()
            onClearUserCache()
        }
    }

    suspend fun changeServer() {
        logout()
        preferences.clearServerConfig()
    }

    private suspend fun persistAuth(response: AuthResponseDto): UserProfileDto {
        onClearUserCache()
        preferences.saveTokens(SessionTokens(response.accessToken, response.refreshToken))
        preferences.saveCachedUserProfile(response.user)
        return response.user
    }

    private suspend fun <T> runAuthCall(block: suspend () -> T): ApiResult<T> =
        withContext(Dispatchers.IO) {
            try {
                ApiResult.Success(block())
            } catch (ex: CancellationException) {
                throw ex
            } catch (ex: HttpException) {
                ApiResult.Failure(mapHttpError(ex))
            } catch (_: IOException) {
                ApiResult.Failure(AuthError.ServerUnreachable)
            } catch (ex: IllegalArgumentException) {
                ApiResult.Failure(AuthError.ServerMessage(ex.message ?: "Unexpected server response"))
            }
        }

    private fun mapHttpError(ex: HttpException): AuthError {
        val code = ex.code()
        val detail = ex.response()?.errorBody()?.string()?.let { body ->
            runCatching { RecuraJson.decodeFromString<ProblemDetailsDto>(body) }.getOrNull()?.detail
        }
        return when (code) {
            401 -> if (detail?.contains("refresh", ignoreCase = true) == true) {
                AuthError.SessionExpired
            } else {
                AuthError.InvalidCredentials
            }
            403 -> AuthError.RegistrationDisabled
            409 -> AuthError.EmailAlreadyRegistered
            429 -> AuthError.RateLimited
            else -> if (!detail.isNullOrBlank()) {
                AuthError.ServerMessage(detail)
            } else {
                AuthError.ServerMessage("HTTP $code")
            }
        }
    }
}
