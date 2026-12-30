package io.github.mily260.recura.data.remote

import retrofit2.http.Body
import retrofit2.http.GET
import retrofit2.http.POST
import retrofit2.http.Query

interface AnalyticsApi {
    @POST("api/v1/analytics/what-if")
    suspend fun computeWhatIf(@Body request: WhatIfRequestDto): WhatIfResponseDto

    @GET("api/v1/analytics/wrapped/monthly")
    suspend fun getMonthlyWrapped(
        @Query("year") year: Int,
        @Query("month") month: Int,
    ): MonthlyWrappedResponseDto

    @GET("api/v1/analytics/wrapped/yearly")
    suspend fun getYearlyWrapped(
        @Query("year") year: Int,
    ): YearlyWrappedResponseDto

    @POST("api/v1/analytics/wrapped/send")
    suspend fun sendWrapped(@Body request: SendWrappedRequestDto): SendWrappedResponseDto
}
