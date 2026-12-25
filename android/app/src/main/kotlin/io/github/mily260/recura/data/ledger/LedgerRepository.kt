package io.github.mily260.recura.data.ledger

import io.github.mily260.recura.data.local.db.CachedDashboardEntity
import io.github.mily260.recura.data.local.db.RecuraCacheDao
import io.github.mily260.recura.data.local.db.toDto
import io.github.mily260.recura.data.local.db.toEntity
import io.github.mily260.recura.data.remote.CategoryDto
import io.github.mily260.recura.data.remote.DashboardDto
import io.github.mily260.recura.data.remote.LedgerApi
import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.PaymentRecordDto
import io.github.mily260.recura.data.remote.PriceChangeSummaryDto
import io.github.mily260.recura.data.remote.RecuraJson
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

data class CachedDashboardBundle(
    val dashboard: DashboardDto,
    val priceChanges: List<PriceChangeSummaryDto>,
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

class LedgerRepository(
    private val api: LedgerApi,
    private val cacheDao: RecuraCacheDao,
    private val clockEpochMs: () -> Long = System::currentTimeMillis,
) {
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

                LedgerSyncOutcome.Synced(now)
            }
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: IOException) {
            LedgerSyncOutcome.Offline
        } catch (ex: HttpException) {
            LedgerSyncOutcome.Failed("HTTP ${ex.code()}")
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

    suspend fun updateSubscriptionStatus(sub: SubscriptionDto, newStatus: String): MutationOutcome =
        withContext(Dispatchers.IO) {
            try {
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
                )
                val updated = api.updateSubscription(sub.id, request)
                cacheDao.upsertSubscription(updated.toEntity())
                refreshAll()
                MutationOutcome.Success
            } catch (ex: CancellationException) {
                throw ex
            } catch (_: IOException) {
                MutationOutcome.Offline
            } catch (ex: HttpException) {
                MutationOutcome.Failed("HTTP ${ex.code()}")
            }
        }

    suspend fun deleteSubscription(id: String): MutationOutcome = withContext(Dispatchers.IO) {
        try {
            val response = api.deleteSubscription(id)
            if (!response.isSuccessful) {
                return@withContext MutationOutcome.Failed("HTTP ${response.code()}")
            }
            cacheDao.deleteSubscriptionById(id)
            refreshAll()
            MutationOutcome.Success
        } catch (ex: CancellationException) {
            throw ex
        } catch (_: IOException) {
            MutationOutcome.Offline
        } catch (ex: HttpException) {
            MutationOutcome.Failed("HTTP ${ex.code()}")
        }
    }
}
