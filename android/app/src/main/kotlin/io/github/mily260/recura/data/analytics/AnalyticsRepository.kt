package io.github.mily260.recura.data.analytics

import io.github.mily260.recura.data.remote.AnalyticsApi
import io.github.mily260.recura.data.remote.MonthlyWrappedResponseDto
import io.github.mily260.recura.data.remote.ProblemDetailsDto
import io.github.mily260.recura.data.remote.RecuraJson
import io.github.mily260.recura.data.remote.SendWrappedRequestDto
import io.github.mily260.recura.data.remote.SendWrappedResponseDto
import io.github.mily260.recura.data.remote.WhatIfRequestDto
import io.github.mily260.recura.data.remote.WhatIfResponseDto
import io.github.mily260.recura.data.remote.YearlyWrappedResponseDto
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import retrofit2.HttpException
import java.io.IOException

sealed interface AnalyticsResult<out T> {
    data class Success<T>(val data: T) : AnalyticsResult<T>
    data object Offline : AnalyticsResult<Nothing>
    data class Failed(val message: String) : AnalyticsResult<Nothing>
}

class AnalyticsRepository(
    private val api: AnalyticsApi,
) {
    suspend fun computeWhatIf(subscriptionIds: List<String>): AnalyticsResult<WhatIfResponseDto> =
        runCall {
            api.computeWhatIf(WhatIfRequestDto(subscriptionIds = subscriptionIds))
        }

    suspend fun loadMonthlyWrapped(year: Int, month: Int): AnalyticsResult<MonthlyWrappedResponseDto> =
        runCall {
            api.getMonthlyWrapped(year = year, month = month)
        }

    suspend fun loadYearlyWrapped(year: Int): AnalyticsResult<YearlyWrappedResponseDto> =
        runCall {
            api.getYearlyWrapped(year = year)
        }

    suspend fun sendWrapped(
        kind: String,
        year: Int,
        month: Int?,
    ): AnalyticsResult<SendWrappedResponseDto> = runCall {
        api.sendWrapped(SendWrappedRequestDto(kind = kind, year = year, month = month))
    }

    private suspend fun <T> runCall(block: suspend () -> T): AnalyticsResult<T> =
        withContext(Dispatchers.IO) {
            try {
                AnalyticsResult.Success(block())
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                AnalyticsResult.Offline
            } catch (ex: HttpException) {
                val body = ex.response()?.errorBody()?.string()
                val detail = body?.let {
                    runCatching { RecuraJson.decodeFromString<ProblemDetailsDto>(it) }.getOrNull()?.firstMessage()
                }
                AnalyticsResult.Failed(detail ?: "HTTP ${ex.code()}")
            }
        }
}
