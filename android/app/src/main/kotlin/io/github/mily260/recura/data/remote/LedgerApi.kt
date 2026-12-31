package io.github.mily260.recura.data.remote

import retrofit2.Response
import retrofit2.http.Body
import retrofit2.http.DELETE
import retrofit2.http.GET
import retrofit2.http.POST
import retrofit2.http.PUT
import retrofit2.http.Path
import retrofit2.http.Query

interface LedgerApi {
    @GET("api/v1/dashboard")
    suspend fun getDashboard(): DashboardDto

    @GET("api/v1/subscriptions")
    suspend fun getSubscriptions(
        @Query("underReview") underReview: Boolean? = null,
    ): List<SubscriptionDto>

    @GET("api/v1/subscriptions/{id}")
    suspend fun getSubscription(@Path("id") id: String): SubscriptionDto

    @POST("api/v1/subscriptions")
    suspend fun createSubscription(@Body request: SubscriptionRequestDto): SubscriptionDto

    @PUT("api/v1/subscriptions/{id}")
    suspend fun updateSubscription(
        @Path("id") id: String,
        @Body request: SubscriptionRequestDto,
    ): SubscriptionDto

    @DELETE("api/v1/subscriptions/{id}")
    suspend fun deleteSubscription(@Path("id") id: String): Response<Unit>

    @POST("api/v1/subscriptions/{id}/review")
    suspend fun setSubscriptionReview(
        @Path("id") id: String,
        @Body request: SetSubscriptionReviewRequestDto,
    ): SubscriptionDto

    @POST("api/v1/subscriptions/{id}/audit-confirm")
    suspend fun confirmSubscriptionAudit(@Path("id") id: String): SubscriptionDto

    @POST("api/v1/subscriptions/bulk-review")
    suspend fun bulkSetSubscriptionReview(
        @Body request: BulkSubscriptionReviewRequestDto,
    ): BulkSubscriptionActionResponseDto

    @POST("api/v1/subscriptions/bulk-cancel")
    suspend fun bulkCancelSubscriptions(
        @Body request: BulkSubscriptionCancelRequestDto,
    ): BulkSubscriptionActionResponseDto

    @GET("api/v1/subscriptions/{id}/price-history")
    suspend fun getSubscriptionPriceHistory(@Path("id") id: String): SubscriptionPriceHistoryDto

    @GET("api/v1/price-changes")
    suspend fun getPriceChanges(): List<PriceChangeSummaryDto>

    @GET("api/v1/payment-records")
    suspend fun getPaymentRecords(
        @Query("subscriptionId") subscriptionId: String? = null,
    ): List<PaymentRecordDto>

    @GET("api/v1/categories")
    suspend fun getCategories(): List<CategoryDto>

    @GET("api/v1/payment-methods")
    suspend fun getPaymentMethods(): List<PaymentMethodDto>

    @GET("api/v1/catalog")
    suspend fun searchCatalog(
        @Query("q") query: String? = null,
    ): List<CatalogServiceDto>

    @GET("api/v1/calendar")
    suspend fun getCalendar(
        @Query("month") month: String,
    ): CalendarDto

    @GET("api/v1/forecast")
    suspend fun getForecast(
        @Query("months") months: Int = 12,
    ): ForecastDto

    @GET("api/v1/calendar/feed")
    suspend fun getCalendarFeedStatus(): CalendarFeedStatusDto

    @POST("api/v1/calendar/feed")
    suspend fun createCalendarFeed(): CalendarFeedCreatedDto

    @DELETE("api/v1/calendar/feed")
    suspend fun deleteCalendarFeed(): Response<Unit>
}
