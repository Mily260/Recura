package io.github.mily260.recura.data.remote

import kotlinx.serialization.Serializable
import java.math.BigDecimal

@Serializable
data class UpdateProfileRequestDto(
    val baseCurrency: String,
    val timezone: String,
    val locale: String,
    val notifyTimeLocal: String,
)

@Serializable
data class CategoryRequestDto(
    val name: String,
    val colorHex: String,
    val icon: String? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val monthlyBudgetLimit: BigDecimal? = null,
)

@Serializable
data class PaymentMethodRequestDto(
    val name: String,
    val type: String,
    val expiryMonth: Int? = null,
    val expiryYear: Int? = null,
)

@Serializable
data class NotificationConfigDto(
    val smtpConfigured: Boolean,
    val webPushConfigured: Boolean,
    val webPushPublicKey: String? = null,
    val allowLanHttpWebhooks: Boolean = false,
)

@Serializable
data class NotificationChannelDto(
    val id: String,
    val type: String,
    val isEnabled: Boolean,
    val configJson: String,
    val createdAt: String,
    val updatedAt: String,
)

@Serializable
data class UpsertNotificationChannelRequestDto(
    val type: String,
    val isEnabled: Boolean,
    val configJson: String? = null,
)

@Serializable
data class UpdateNotificationChannelRequestDto(
    val isEnabled: Boolean,
    val configJson: String? = null,
)

@Serializable
data class NotificationTestDto(
    val success: Boolean,
    val errorMessage: String? = null,
)

@Serializable
data class NotificationSummaryPreferencesDto(
    val monthlySummaryEnabled: Boolean = false,
    val yearlySummaryEnabled: Boolean = false,
)

@Serializable
data class EmailChannelConfigDto(
    val email: String? = null,
)

@Serializable
data class WebhookChannelConfigDto(
    val url: String = "",
    val preset: String = "Generic",
    val chatId: String? = null,
    val token: String? = null,
    val hasToken: Boolean = false,
)

@Serializable
data class ApiTokenDto(
    val id: String,
    val name: String,
    val tokenPrefix: String,
    val scope: String,
    val expiresAt: String? = null,
    val lastUsedAt: String? = null,
    val createdAt: String,
)

@Serializable
data class CreateApiTokenRequestDto(
    val name: String,
    val scope: String = "ReadOnly",
    val expiresInDays: Int? = null,
)

@Serializable
data class CreateApiTokenResponseDto(
    val token: ApiTokenDto,
    val plaintextToken: String,
)

@Serializable
data class AdminOidcProviderDto(
    val id: String,
    val slug: String,
    val displayName: String,
    val issuer: String,
    val clientId: String,
    val hasClientSecret: Boolean = false,
    val scopes: String = "openid profile email",
    val isEnabled: Boolean = true,
    val autoRegister: Boolean = true,
    val createdAt: String = "",
    val updatedAt: String = "",
)

@Serializable
data class UpsertOidcProviderRequestDto(
    val slug: String,
    val displayName: String,
    val issuer: String,
    val clientId: String,
    val clientSecret: String? = null,
    val clearClientSecret: Boolean = false,
    val scopes: String = "openid profile email",
    val isEnabled: Boolean = true,
    val autoRegister: Boolean = true,
)

@Serializable
data class ImportDataResponseDto(
    val mode: String,
    val categoriesImported: Int,
    val paymentMethodsImported: Int,
    val subscriptionsImported: Int,
    val paymentRecordsImported: Int,
    val paymentRecordsSkipped: Int,
)
