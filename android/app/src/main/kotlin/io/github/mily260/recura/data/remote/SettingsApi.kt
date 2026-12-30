package io.github.mily260.recura.data.remote

import okhttp3.RequestBody
import okhttp3.ResponseBody
import retrofit2.Response
import retrofit2.http.Body
import retrofit2.http.DELETE
import retrofit2.http.GET
import retrofit2.http.POST
import retrofit2.http.PUT
import retrofit2.http.Path
import retrofit2.http.Query

interface SettingsApi {
    @PUT("api/v1/auth/me")
    suspend fun updateProfile(@Body request: UpdateProfileRequestDto): UserProfileDto

    @POST("api/v1/categories")
    suspend fun createCategory(@Body request: CategoryRequestDto): CategoryDto

    @PUT("api/v1/categories/{id}")
    suspend fun updateCategory(@Path("id") id: String, @Body request: CategoryRequestDto): CategoryDto

    @DELETE("api/v1/categories/{id}")
    suspend fun deleteCategory(@Path("id") id: String): Response<Unit>

    @POST("api/v1/payment-methods")
    suspend fun createPaymentMethod(@Body request: PaymentMethodRequestDto): PaymentMethodDto

    @PUT("api/v1/payment-methods/{id}")
    suspend fun updatePaymentMethod(
        @Path("id") id: String,
        @Body request: PaymentMethodRequestDto,
    ): PaymentMethodDto

    @DELETE("api/v1/payment-methods/{id}")
    suspend fun deletePaymentMethod(@Path("id") id: String): Response<Unit>

    @GET("api/v1/notifications/config")
    suspend fun getNotificationConfig(): NotificationConfigDto

    @GET("api/v1/notifications/channels")
    suspend fun getNotificationChannels(): List<NotificationChannelDto>

    @POST("api/v1/notifications/channels")
    suspend fun upsertNotificationChannel(
        @Body request: UpsertNotificationChannelRequestDto,
    ): NotificationChannelDto

    @PUT("api/v1/notifications/channels/{id}")
    suspend fun updateNotificationChannel(
        @Path("id") id: String,
        @Body request: UpdateNotificationChannelRequestDto,
    ): NotificationChannelDto

    @DELETE("api/v1/notifications/channels/{id}")
    suspend fun deleteNotificationChannel(@Path("id") id: String): Response<Unit>

    @POST("api/v1/notifications/channels/{id}/test")
    suspend fun testNotificationChannel(@Path("id") id: String): NotificationTestDto

    @GET("api/v1/notifications/summary-preferences")
    suspend fun getNotificationSummaryPreferences(): NotificationSummaryPreferencesDto

    @PUT("api/v1/notifications/summary-preferences")
    suspend fun updateNotificationSummaryPreferences(
        @Body request: NotificationSummaryPreferencesDto,
    ): NotificationSummaryPreferencesDto

    @GET("api/v1/auth/tokens")
    suspend fun getApiTokens(): List<ApiTokenDto>

    @POST("api/v1/auth/tokens")
    suspend fun createApiToken(@Body request: CreateApiTokenRequestDto): CreateApiTokenResponseDto

    @DELETE("api/v1/auth/tokens/{id}")
    suspend fun revokeApiToken(@Path("id") id: String): Response<Unit>

    @GET("api/v1/admin/oidc/providers")
    suspend fun getAdminOidcProviders(): List<AdminOidcProviderDto>

    @POST("api/v1/admin/oidc/providers")
    suspend fun createAdminOidcProvider(@Body request: UpsertOidcProviderRequestDto): AdminOidcProviderDto

    @PUT("api/v1/admin/oidc/providers/{id}")
    suspend fun updateAdminOidcProvider(
        @Path("id") id: String,
        @Body request: UpsertOidcProviderRequestDto,
    ): AdminOidcProviderDto

    @DELETE("api/v1/admin/oidc/providers/{id}")
    suspend fun deleteAdminOidcProvider(@Path("id") id: String): Response<Unit>

    @GET("api/v1/data/export/json")
    suspend fun exportJson(): ResponseBody

    @GET("api/v1/data/export/csv")
    suspend fun exportCsv(@Query("dataset") dataset: String): ResponseBody

    @POST("api/v1/data/import")
    suspend fun importJson(@Body body: RequestBody): ImportDataResponseDto
}
