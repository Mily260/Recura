package io.github.mily260.recura.data.remote

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

val RecuraJson = Json {
    ignoreUnknownKeys = true
    explicitNulls = false
    coerceInputValues = true
}

@Serializable
data class HealthDto(
    val status: String,
    val service: String,
    val timestampUtc: String,
)

@Serializable
data class AuthConfigDto(
    val allowRegistration: Boolean,
    val passwordResetEnabled: Boolean = false,
)

@Serializable
data class PublicOidcProviderDto(
    val id: String,
    val slug: String,
    val displayName: String,
)

@Serializable
data class LoginRequestDto(
    val email: String,
    val password: String,
    val deviceName: String? = null,
)

@Serializable
data class RegisterRequestDto(
    val email: String,
    val password: String,
    val deviceName: String? = null,
)

@Serializable
data class RefreshRequestDto(
    val refreshToken: String,
    val deviceName: String? = null,
)

@Serializable
data class LogoutRequestDto(
    val refreshToken: String,
)

@Serializable
data class ForgotPasswordRequestDto(
    val email: String,
)

@Serializable
data class OidcExchangeRequestDto(
    val code: String,
    val deviceName: String? = null,
)

@Serializable
data class UserProfileDto(
    val id: String,
    val email: String,
    val baseCurrency: String,
    val timezone: String,
    val locale: String,
    val notifyTimeLocal: String,
    val createdAt: String,
    val updatedAt: String,
    val isAdmin: Boolean = false,
)

@Serializable
data class AuthResponseDto(
    val accessToken: String,
    val accessTokenExpiresAt: String,
    val refreshToken: String,
    val refreshTokenExpiresAt: String,
    val user: UserProfileDto,
)

@Serializable
data class ProblemDetailsDto(
    val title: String? = null,
    val detail: String? = null,
    val status: Int? = null,
    val errors: Map<String, List<String>>? = null,
) {
    fun firstMessage(): String? {
        val fieldError = errors?.values?.flatten()?.firstOrNull { it.isNotBlank() }
        if (!fieldError.isNullOrBlank()) return fieldError
        if (!detail.isNullOrBlank()) return detail
        if (!title.isNullOrBlank()) return title
        return null
    }
}
