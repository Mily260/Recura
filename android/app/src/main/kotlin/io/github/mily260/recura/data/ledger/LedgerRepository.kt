package io.github.mily260.recura.data.ledger

import io.github.mily260.recura.data.local.db.CachedCalendarMonthEntity
import io.github.mily260.recura.data.local.db.CachedDashboardEntity
import io.github.mily260.recura.data.local.db.RecuraCacheDao
import io.github.mily260.recura.data.local.db.toDto
import io.github.mily260.recura.data.local.db.toEntity
import io.github.mily260.recura.data.remote.BulkSubscriptionCancelRequestDto
import io.github.mily260.recura.data.remote.BulkSubscriptionReviewRequestDto
import io.github.mily260.recura.data.remote.CalendarDto
import io.github.mily260.recura.data.remote.CatalogServiceDto
import io.github.mily260.recura.data.remote.CategoryDto
import io.github.mily260.recura.data.remote.DashboardDto
import io.github.mily260.recura.data.remote.ForecastDto
import io.github.mily260.recura.data.remote.LedgerApi
import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.PaymentRecordDto
import io.github.mily260.recura.data.remote.PriceChangeSummaryDto
import io.github.mily260.recura.data.remote.ProblemDetailsDto
import io.github.mily260.recura.data.remote.RecuraJson
import io.github.mily260.recura.data.remote.SetSubscriptionReviewRequestDto
import io.github.mily260.recura.data.remote.SubscriptionDto
import io.github.mily260.recura.data.remote.SubscriptionPriceHistoryDto
import io.github.mily260.recura.data.remote.SubscriptionRequestDto
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.withContext
import retrofit2.HttpException
import java.io.IOException
import java.time.YearMonth

data class CachedDashboardBundle(
    val dashboard: DashboardDto,
    val priceChanges: List<PriceChangeSummaryDto>,
    val syncedAtEpochMs: Long,
)

data class CachedCalendarBundle(
    val calendar: CalendarDto,
    val syncedAtEpochMs: Long,
)

data class SubscriptionDetailBundle(
    val priceHistory: SubscriptionPriceHistoryDto?,
    val paymentRecords: List<PaymentRecordDto>,
    val isOffline: Boolean,
)

sealed interface LedgerSyncOutcome {
    data class Synced(val syncedAtEpochMs: Long) : LedgerSyncOutcome
    data object Offline : LedgerSyncOutcome
    data class Failed(val message: String?) : LedgerSyncOutcome
}

sealed interface MutationOutcome {
    data object Success : MutationOutcome
    data object Offline : MutationOutcome
    data class Failed(val message: String?) : MutationOutcome
}

sealed interface ForecastOutcome {
    data class Loaded(val forecast: ForecastDto) : ForecastOutcome
    data object Offline : ForecastOutcome
    data class Failed(val message: String?) : ForecastOutcome
}

sealed interface CalendarFeedStatusOutcome {
    data class Loaded(val enabled: Boolean) : CalendarFeedStatusOutcome
    data object Offline : CalendarFeedStatusOutcome
    data class Failed(val message: String?) : CalendarFeedStatusOutcome
}

sealed interface CalendarFeedCreatedOutcome {
    data class Created(val rawUrl: String) : CalendarFeedCreatedOutcome
    data object Offline : CalendarFeedCreatedOutcome
    data class Failed(val message: String?) : CalendarFeedCreatedOutcome
}

class LedgerRepository(
    private val api: LedgerApi,
    private val cacheDao: RecuraCacheDao,
    private val clockEpochMs: () -> Long = System::currentTimeMillis,
    private val onCacheUpdated: suspend () -> Unit = {},
) {
    @Volatile
    private var cachedCatalog: List<CatalogServiceDto>? = null

    val dashboardFlow: Flow<CachedDashboardBundle?> = cacheDao.observeDashboard().map { entity ->
        if (entity == null) return@map null
        runCatching {
            val dashboard = RecuraJson.decodeFromString<DashboardDto>(entity.payloadJson)
            val changes = RecuraJson.decodeFromString<List<PriceChangeSummaryDto>>(entity.priceChangesJson)
            CachedDashboardBundle(dashboard, changes, entity.syncedAtEpochMs)
        }.getOrNull()
    }

    val subscriptionsFlow: Flow<List<SubscriptionDto>> =
        cacheDao.observeSubscriptions().map { list -> list.map { it.toDto() } }

    fun observeSubscription(id: String): Flow<SubscriptionDto?> =
        cacheDao.observeSubscription(id).map { it?.toDto() }

    val categoriesFlow: Flow<List<CategoryDto>> =
        cacheDao.observeCategories().map { list -> list.map { it.toDto() } }

    val paymentMethodsFlow: Flow<List<PaymentMethodDto>> =
        cacheDao.observePaymentMethods().map { list -> list.map { it.toDto() } }

    fun observeCalendarMonth(yearMonth: YearMonth): Flow<CachedCalendarBundle?> =
        cacheDao.observeCalendarMonth(yearMonth.toString()).map { entity ->
            if (entity == null) return@map null
            runCatching {
                val dto = RecuraJson.decodeFromString<CalendarDto>(entity.payloadJson)
                CachedCalendarBundle(dto, entity.syncedAtEpochMs)
            }.getOrNull()
        }

    fun clearSessionMemory() {
        cachedCatalog = null
    }

    suspend fun refreshAll(): LedgerSyncOutcome = withContext(Dispatchers.IO) {
        try {
            coroutineScope {
                val dashboardDeferred = async { api.getDashboard() }
                val priceChangesDeferred = async { runCatching { api.getPriceChanges() }.getOrDefault(emptyList()) }
                val subscriptionsDeferred = async { api.getSubscriptions() }
                val categoriesDeferred = async { api.getCategories() }
                val paymentMethodsDeferred = async { api.getPaymentMethods() }

                val dashboard = dashboardDeferred.await()
                val priceChanges = priceChangesDeferred.await()
                val subscriptions = subscriptionsDeferred.await()
                val categories = categoriesDeferred.await()
                val paymentMethods = paymentMethodsDeferred.await()

                val now = clockEpochMs()
                cacheDao.upsertDashboard(
                    CachedDashboardEntity(
                        id = CachedDashboardEntity.SINGLETON_ID,
                        payloadJson = RecuraJson.encodeToString(dashboard),
                        priceChangesJson = RecuraJson.encodeToString(priceChanges),
                        syncedAtEpochMs = now,
                    ),
                )
                cacheDao.replaceSubscriptions(subscriptions.map { it.toEntity() })
                cacheDao.replaceCategories(categories.map { it.toEntity() })
                cacheDao.replacePaymentMethods(paymentMethods.map { it.toEntity() })
                onCacheUpdated()

                LedgerSyncOutcome.Synced(now)
            }
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: IOException) {
            LedgerSyncOutcome.Offline
        } catch (ex: HttpException) {
            LedgerSyncOutcome.Failed(extractHttpMessage(ex))
        }
    }

    suspend fun loadCatalog(forceRefresh: Boolean = false): List<CatalogServiceDto> =
        withContext(Dispatchers.IO) {
            val existing = cachedCatalog
            if (!forceRefresh && existing != null) {
                return@withContext existing
            }
            try {
                val fresh = api.searchCatalog()
                cachedCatalog = fresh
                fresh
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: Exception) {
                existing.orEmpty()
            }
        }

    suspend fun createSubscription(request: SubscriptionRequestDto): MutationOutcome =
        withContext(Dispatchers.IO) {
            try {
                val created = api.createSubscription(request)
                cacheDao.upsertSubscription(created.toEntity())
                refreshAll()
                MutationOutcome.Success
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                MutationOutcome.Offline
            } catch (ex: HttpException) {
                MutationOutcome.Failed(extractHttpMessage(ex))
            }
        }

    suspend fun updateSubscription(id: String, request: SubscriptionRequestDto): MutationOutcome =
        withContext(Dispatchers.IO) {
            try {
                val updated = api.updateSubscription(id, request)
                cacheDao.upsertSubscription(updated.toEntity())
                refreshAll()
                MutationOutcome.Success
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                MutationOutcome.Offline
            } catch (ex: HttpException) {
                MutationOutcome.Failed(extractHttpMessage(ex))
            }
        }

    suspend fun loadSubscriptionDetail(subscriptionId: String): SubscriptionDetailBundle =
        withContext(Dispatchers.IO) {
            try {
                coroutineScope {
                    val historyDeferred = async { api.getSubscriptionPriceHistory(subscriptionId) }
                    val recordsDeferred = async { api.getPaymentRecords(subscriptionId = subscriptionId) }
                    SubscriptionDetailBundle(
                        priceHistory = historyDeferred.await(),
                        paymentRecords = recordsDeferred.await(),
                        isOffline = false,
                    )
                }
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                SubscriptionDetailBundle(priceHistory = null, paymentRecords = emptyList(), isOffline = true)
            } catch (_: HttpException) {
                SubscriptionDetailBundle(priceHistory = null, paymentRecords = emptyList(), isOffline = false)
            }
        }

    suspend fun updateSubscriptionStatus(sub: SubscriptionDto, newStatus: String): MutationOutcome {
        val request = SubscriptionRequestDto(
            name = sub.name,
            notes = sub.notes,
            icon = sub.icon,
            catalogSlug = sub.catalogSlug,
            categoryId = sub.categoryId,
            paymentMethodId = sub.paymentMethodId,
            status = newStatus,
            amount = sub.amount,
            currency = sub.currency,
            intervalUnit = sub.intervalUnit,
            intervalCount = sub.intervalCount,
            billingAnchorDate = sub.billingAnchorDate,
            trialEndDate = sub.trialEndDate,
            notifyDaysBefore = sub.notifyDaysBefore,
            cancelUrl = sub.cancelUrl,
            promoAmount = sub.promoAmount,
            promoEndsOn = sub.promoEndsOn,
            isUnderReview = sub.isUnderReview,
            auditIntervalMonths = sub.auditIntervalMonths,
        )
        return updateSubscription(sub.id, request)
    }

    suspend fun setSubscriptionFlagged(id: String, isUnderReview: Boolean): MutationOutcome =
        withContext(Dispatchers.IO) {
            try {
                val updated = api.setSubscriptionReview(
                    id = id,
                    request = SetSubscriptionReviewRequestDto(isUnderReview = isUnderReview),
                )
                cacheDao.upsertSubscription(updated.toEntity())
                refreshAll()
                MutationOutcome.Success
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                MutationOutcome.Offline
            } catch (ex: HttpException) {
                MutationOutcome.Failed(extractHttpMessage(ex))
            }
        }

    suspend fun confirmUsageCheck(id: String): MutationOutcome =
        withContext(Dispatchers.IO) {
            try {
                val updated = api.confirmSubscriptionAudit(id = id)
                cacheDao.upsertSubscription(updated.toEntity())
                refreshAll()
                MutationOutcome.Success
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                MutationOutcome.Offline
            } catch (ex: HttpException) {
                MutationOutcome.Failed(extractHttpMessage(ex))
            }
        }

    suspend fun bulkSetFlagged(ids: List<String>, isUnderReview: Boolean): MutationOutcome =
        withContext(Dispatchers.IO) {
            try {
                api.bulkSetSubscriptionReview(
                    BulkSubscriptionReviewRequestDto(
                        subscriptionIds = ids,
                        isUnderReview = isUnderReview,
                    ),
                )
                refreshAll()
                MutationOutcome.Success
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                MutationOutcome.Offline
            } catch (ex: HttpException) {
                MutationOutcome.Failed(extractHttpMessage(ex))
            }
        }

    suspend fun bulkCancelSubscriptions(ids: List<String>): MutationOutcome =
        withContext(Dispatchers.IO) {
            try {
                api.bulkCancelSubscriptions(
                    BulkSubscriptionCancelRequestDto(subscriptionIds = ids),
                )
                refreshAll()
                MutationOutcome.Success
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                MutationOutcome.Offline
            } catch (ex: HttpException) {
                MutationOutcome.Failed(extractHttpMessage(ex))
            }
        }

    suspend fun deleteSubscription(id: String): MutationOutcome = withContext(Dispatchers.IO) {
        try {
            val response = api.deleteSubscription(id)
            if (!response.isSuccessful) {
                return@withContext MutationOutcome.Failed("HTTP ${response.code()}")
            }
            cacheDao.deleteSubscriptionById(id)
            if (refreshAll() !is LedgerSyncOutcome.Synced) {
                onCacheUpdated()
            }
            MutationOutcome.Success
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: IOException) {
            MutationOutcome.Offline
        } catch (ex: HttpException) {
            MutationOutcome.Failed(extractHttpMessage(ex))
        }
    }

    suspend fun refreshCalendarMonth(yearMonth: YearMonth): LedgerSyncOutcome = withContext(Dispatchers.IO) {
        try {
            val key = yearMonth.toString()
            val response = api.getCalendar(month = key)
            val now = clockEpochMs()
            cacheDao.upsertCalendarMonth(
                CachedCalendarMonthEntity(
                    yearMonth = key,
                    payloadJson = RecuraJson.encodeToString(response),
                    syncedAtEpochMs = now,
                ),
            )
            LedgerSyncOutcome.Synced(now)
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: IOException) {
            LedgerSyncOutcome.Offline
        } catch (ex: HttpException) {
            LedgerSyncOutcome.Failed(extractHttpMessage(ex))
        }
    }

    suspend fun loadForecast(months: Int = 12): ForecastOutcome = withContext(Dispatchers.IO) {
        try {
            ForecastOutcome.Loaded(api.getForecast(months = months))
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: IOException) {
            ForecastOutcome.Offline
        } catch (ex: HttpException) {
            ForecastOutcome.Failed(extractHttpMessage(ex))
        }
    }

    suspend fun getCalendarFeedStatus(): CalendarFeedStatusOutcome = withContext(Dispatchers.IO) {
        try {
            CalendarFeedStatusOutcome.Loaded(api.getCalendarFeedStatus().enabled)
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: IOException) {
            CalendarFeedStatusOutcome.Offline
        } catch (ex: HttpException) {
            CalendarFeedStatusOutcome.Failed(extractHttpMessage(ex))
        }
    }

    suspend fun createOrRotateCalendarFeed(): CalendarFeedCreatedOutcome = withContext(Dispatchers.IO) {
        try {
            CalendarFeedCreatedOutcome.Created(api.createCalendarFeed().url)
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: IOException) {
            CalendarFeedCreatedOutcome.Offline
        } catch (ex: HttpException) {
            CalendarFeedCreatedOutcome.Failed(extractHttpMessage(ex))
        }
    }

    suspend fun disableCalendarFeed(): MutationOutcome = withContext(Dispatchers.IO) {
        try {
            val response = api.deleteCalendarFeed()
            if (!response.isSuccessful) {
                return@withContext MutationOutcome.Failed("HTTP ${response.code()}")
            }
            MutationOutcome.Success
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: IOException) {
            MutationOutcome.Offline
        } catch (ex: HttpException) {
            MutationOutcome.Failed(extractHttpMessage(ex))
        }
    }

    private fun extractHttpMessage(ex: HttpException): String {
        val body = ex.response()?.errorBody()?.string()
        val parsed = body?.let {
            runCatching { RecuraJson.decodeFromString<ProblemDetailsDto>(it) }.getOrNull()?.firstMessage()
        }
        return parsed ?: "HTTP ${ex.code()}"
    }
}
