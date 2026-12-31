package io.github.mily260.recura.ui.ledger

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import io.github.mily260.recura.data.analytics.AnalyticsRepository
import io.github.mily260.recura.data.analytics.AnalyticsResult
import io.github.mily260.recura.data.ledger.CachedDashboardBundle
import io.github.mily260.recura.data.ledger.LedgerRepository
import io.github.mily260.recura.data.ledger.LedgerResult
import io.github.mily260.recura.data.ledger.LedgerSyncOutcome
import io.github.mily260.recura.data.ledger.MutationOutcome
import io.github.mily260.recura.data.ledger.SubscriptionDetailBundle
import io.github.mily260.recura.data.remote.CatalogServiceDto
import io.github.mily260.recura.data.remote.CategoryDto
import io.github.mily260.recura.data.remote.CreateManualPaymentRecordRequestDto
import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.PriceChangeSummaryDto
import io.github.mily260.recura.data.remote.ShareSettlementDto
import io.github.mily260.recura.data.remote.SubscriptionDto
import io.github.mily260.recura.data.remote.SubscriptionRequestDto
import io.github.mily260.recura.data.remote.SubscriptionShareInputDto
import io.github.mily260.recura.data.remote.UpdatePaymentRecordRequestDto
import io.github.mily260.recura.data.remote.WhatIfResponseDto
import io.github.mily260.recura.di.AppContainer
import io.github.mily260.recura.domain.SubscriptionFilter
import io.github.mily260.recura.domain.SubscriptionFilterCriteria
import io.github.mily260.recura.domain.SubscriptionSort
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

data class DetailUiState(
    val subscriptionId: String,
    val isLoading: Boolean = true,
    val bundle: SubscriptionDetailBundle? = null,
    val isMutating: Boolean = false,
    val actionErrorOffline: Boolean = false,
    val actionErrorMessage: String? = null,
)

data class SubscriptionEditorState(
    val editingSubscription: SubscriptionDto? = null,
    val catalog: List<CatalogServiceDto> = emptyList(),
    val isLoadingCatalog: Boolean = false,
    val isSaving: Boolean = false,
    val saveErrorOffline: Boolean = false,
    val saveErrorMessage: String? = null,
)

enum class BulkActionMessage {
    Flagged,
    Cancelled,
}

data class WhatIfUiState(
    val isActive: Boolean = false,
    val selectedIds: Set<String> = emptySet(),
    val isCalculating: Boolean = false,
    val result: WhatIfResponseDto? = null,
    val isOffline: Boolean = false,
    val errorMessage: String? = null,
    val isMutating: Boolean = false,
    val successMessage: BulkActionMessage? = null,
)

data class LedgerUiState(
    val dashboardBundle: CachedDashboardBundle? = null,
    val pendingSettlements: List<ShareSettlementDto> = emptyList(),
    val allSubscriptions: List<SubscriptionDto> = emptyList(),
    val filteredSubscriptions: List<SubscriptionDto> = emptyList(),
    val underReviewCount: Int = 0,
    val priceChangeBySubscriptionId: Map<String, PriceChangeSummaryDto> = emptyMap(),
    val categories: List<CategoryDto> = emptyList(),
    val paymentMethods: List<PaymentMethodDto> = emptyList(),
    val availableCurrencies: List<String> = emptyList(),
    val filter: SubscriptionFilterCriteria = SubscriptionFilterCriteria(),
    val isRefreshing: Boolean = false,
    val isOffline: Boolean = false,
    val syncError: String? = null,
    val quickActionBusyIds: Set<String> = emptySet(),
    val whatIf: WhatIfUiState = WhatIfUiState(),
    val detail: DetailUiState? = null,
    val editor: SubscriptionEditorState? = null,
) {
    val selectedSubscription: SubscriptionDto?
        get() = detail?.let { d -> allSubscriptions.firstOrNull { it.id == d.subscriptionId } }
}

private data class SyncStatusState(
    val isRefreshing: Boolean = false,
    val isOffline: Boolean = false,
    val syncError: String? = null,
    val quickActionBusyIds: Set<String> = emptySet(),
)

private data class OverlayUiState(
    val detail: DetailUiState?,
    val editor: SubscriptionEditorState?,
    val whatIf: WhatIfUiState,
)

class LedgerViewModel(
    private val repository: LedgerRepository,
    private val analyticsRepository: AnalyticsRepository,
) : ViewModel() {

    private val filterFlow = MutableStateFlow(SubscriptionFilterCriteria())
    private val syncStatusFlow = MutableStateFlow(SyncStatusState())
    private val detailFlow = MutableStateFlow<DetailUiState?>(null)
    private val editorFlow = MutableStateFlow<SubscriptionEditorState?>(null)
    private val whatIfFlow = MutableStateFlow(WhatIfUiState())
    private var whatIfJob: Job? = null

    private val baseDataFlow = combine(
        repository.dashboardFlow,
        repository.pendingSettlementsFlow,
        repository.subscriptionsFlow,
        repository.categoriesFlow,
        repository.paymentMethodsFlow,
    ) { dashboard, pendingSettlements, subscriptions, categories, paymentMethods ->
        BaseLedgerData(dashboard, pendingSettlements, subscriptions, categories, paymentMethods)
    }

    private val overlayFlow = combine(
        detailFlow,
        editorFlow,
        whatIfFlow,
    ) { detail, editor, whatIf ->
        OverlayUiState(detail, editor, whatIf)
    }

    private val derivedLedgerFlow = combine(
        baseDataFlow,
        filterFlow,
    ) { base, filter ->
        val currencies = base.subscriptions.map { it.currency }.distinct().sorted()
        val priceChanges = base.dashboard?.priceChanges.orEmpty().associateBy { it.subscriptionId }
        val flaggedCount = base.subscriptions.count { it.isUnderReview }
        DerivedLedgerData(
            base = base,
            filter = filter,
            filteredSubscriptions = SubscriptionFilter.apply(base.subscriptions, filter),
            underReviewCount = flaggedCount,
            priceChangeBySubscriptionId = priceChanges,
            availableCurrencies = currencies,
        )
    }

    val uiState: StateFlow<LedgerUiState> = combine(
        derivedLedgerFlow,
        syncStatusFlow,
        overlayFlow,
    ) { derived, sync, overlay ->
        LedgerUiState(
            dashboardBundle = derived.base.dashboard,
            pendingSettlements = derived.base.pendingSettlements,
            allSubscriptions = derived.base.subscriptions,
            filteredSubscriptions = derived.filteredSubscriptions,
            underReviewCount = derived.underReviewCount,
            priceChangeBySubscriptionId = derived.priceChangeBySubscriptionId,
            categories = derived.base.categories,
            paymentMethods = derived.base.paymentMethods,
            availableCurrencies = derived.availableCurrencies,
            filter = derived.filter,
            isRefreshing = sync.isRefreshing,
            isOffline = sync.isOffline,
            syncError = sync.syncError,
            quickActionBusyIds = sync.quickActionBusyIds,
            whatIf = overlay.whatIf,
            detail = overlay.detail,
            editor = overlay.editor,
        )
    }.stateIn(
        scope = viewModelScope,
        started = SharingStarted.WhileSubscribed(5_000),
        initialValue = LedgerUiState(),
    )

    fun refresh() {
        viewModelScope.launch {
            syncStatusFlow.update { it.copy(isRefreshing = true, syncError = null) }
            when (val outcome = repository.refreshAll()) {
                is LedgerSyncOutcome.Synced -> {
                    syncStatusFlow.value = SyncStatusState(isRefreshing = false, isOffline = false)
                }
                LedgerSyncOutcome.Offline -> {
                    syncStatusFlow.value = SyncStatusState(isRefreshing = false, isOffline = true)
                }
                is LedgerSyncOutcome.Failed -> {
                    syncStatusFlow.value = SyncStatusState(
                        isRefreshing = false,
                        isOffline = false,
                        syncError = outcome.message,
                    )
                }
            }
        }
    }

    fun setSearchQuery(query: String) {
        filterFlow.update { it.copy(query = query) }
    }

    fun setStatusFilter(status: String?) {
        filterFlow.update { it.copy(status = status) }
    }

    fun setCategoryFilter(categoryId: String?) {
        filterFlow.update { it.copy(categoryId = categoryId) }
    }

    fun setPaymentMethodFilter(paymentMethodId: String?) {
        filterFlow.update { it.copy(paymentMethodId = paymentMethodId) }
    }

    fun setCurrencyFilter(currency: String?) {
        filterFlow.update { it.copy(currency = currency) }
    }

    fun setUnderReviewOnly(enabled: Boolean) {
        filterFlow.update { it.copy(underReviewOnly = enabled) }
    }

    fun openUnderReviewFilter() {
        filterFlow.update {
            SubscriptionFilterCriteria(underReviewOnly = true, sort = it.sort)
        }
    }

    fun setSort(sort: SubscriptionSort) {
        filterFlow.update { it.copy(sort = sort) }
    }

    fun toggleWhatIfMode() {
        val nextActive = !whatIfFlow.value.isActive
        whatIfJob?.cancel()
        whatIfFlow.value = WhatIfUiState(isActive = nextActive)
    }

    fun toggleWhatIfSelection(subscriptionId: String) {
        val current = whatIfFlow.value
        if (!current.isActive) return
        val updatedIds = if (subscriptionId in current.selectedIds) {
            current.selectedIds - subscriptionId
        } else {
            current.selectedIds + subscriptionId
        }
        whatIfFlow.update {
            it.copy(
                selectedIds = updatedIds,
                errorMessage = null,
                isOffline = false,
                successMessage = null,
                result = if (updatedIds.isEmpty()) null else it.result,
            )
        }
        recalculateWhatIf(updatedIds)
    }

    private fun recalculateWhatIf(ids: Set<String>) {
        whatIfJob?.cancel()
        if (ids.isEmpty()) {
            whatIfFlow.update { it.copy(isCalculating = false, result = null) }
            return
        }
        whatIfJob = viewModelScope.launch {
            whatIfFlow.update { it.copy(isCalculating = true, errorMessage = null, isOffline = false) }
            when (val res = analyticsRepository.computeWhatIf(ids.toList())) {
                is AnalyticsResult.Success -> whatIfFlow.update {
                    it.copy(isCalculating = false, result = res.data, isOffline = false)
                }
                AnalyticsResult.Offline -> whatIfFlow.update {
                    it.copy(isCalculating = false, isOffline = true)
                }
                is AnalyticsResult.Failed -> whatIfFlow.update {
                    it.copy(isCalculating = false, errorMessage = res.message)
                }
            }
        }
    }

    fun bulkFlagSelectedForReview() {
        val ids = whatIfFlow.value.selectedIds.toList()
        if (ids.isEmpty()) return
        viewModelScope.launch {
            whatIfFlow.update {
                it.copy(isMutating = true, isOffline = false, errorMessage = null, successMessage = null)
            }
            when (val outcome = repository.bulkSetFlagged(ids, isUnderReview = true)) {
                MutationOutcome.Success -> whatIfFlow.update {
                    it.copy(
                        isMutating = false,
                        selectedIds = emptySet(),
                        result = null,
                        successMessage = BulkActionMessage.Flagged,
                    )
                }
                MutationOutcome.Offline -> whatIfFlow.update { it.copy(isMutating = false, isOffline = true) }
                is MutationOutcome.Failed -> whatIfFlow.update {
                    it.copy(isMutating = false, errorMessage = outcome.message)
                }
            }
        }
    }

    fun bulkCancelSelected() {
        val ids = whatIfFlow.value.selectedIds.toList()
        if (ids.isEmpty()) return
        viewModelScope.launch {
            whatIfFlow.update {
                it.copy(isMutating = true, isOffline = false, errorMessage = null, successMessage = null)
            }
            when (val outcome = repository.bulkCancelSubscriptions(ids)) {
                MutationOutcome.Success -> whatIfFlow.update {
                    it.copy(
                        isMutating = false,
                        selectedIds = emptySet(),
                        result = null,
                        successMessage = BulkActionMessage.Cancelled,
                    )
                }
                MutationOutcome.Offline -> whatIfFlow.update { it.copy(isMutating = false, isOffline = true) }
                is MutationOutcome.Failed -> whatIfFlow.update {
                    it.copy(isMutating = false, errorMessage = outcome.message)
                }
            }
        }
    }

    fun setSubscriptionFlagged(subscriptionId: String, isUnderReview: Boolean) {
        viewModelScope.launch {
            syncStatusFlow.update { it.copy(quickActionBusyIds = it.quickActionBusyIds + subscriptionId, syncError = null) }
            if (detailFlow.value?.subscriptionId == subscriptionId) {
                detailFlow.update { it?.copy(isMutating = true, actionErrorOffline = false, actionErrorMessage = null) }
            }
            when (val outcome = repository.setSubscriptionFlagged(subscriptionId, isUnderReview)) {
                MutationOutcome.Success -> {
                    if (detailFlow.value?.subscriptionId == subscriptionId) {
                        detailFlow.update { it?.copy(isMutating = false) }
                    }
                }
                MutationOutcome.Offline -> {
                    syncStatusFlow.update { it.copy(isOffline = true) }
                    if (detailFlow.value?.subscriptionId == subscriptionId) {
                        detailFlow.update { it?.copy(isMutating = false, actionErrorOffline = true) }
                    }
                }
                is MutationOutcome.Failed -> {
                    syncStatusFlow.update { it.copy(syncError = outcome.message) }
                    if (detailFlow.value?.subscriptionId == subscriptionId) {
                        detailFlow.update { it?.copy(isMutating = false, actionErrorMessage = outcome.message) }
                    }
                }
            }
            syncStatusFlow.update { it.copy(quickActionBusyIds = it.quickActionBusyIds - subscriptionId) }
        }
    }

    fun confirmUsageCheck(subscriptionId: String) {
        viewModelScope.launch {
            syncStatusFlow.update { it.copy(quickActionBusyIds = it.quickActionBusyIds + subscriptionId, syncError = null) }
            if (detailFlow.value?.subscriptionId == subscriptionId) {
                detailFlow.update { it?.copy(isMutating = true, actionErrorOffline = false, actionErrorMessage = null) }
            }
            when (val outcome = repository.confirmUsageCheck(subscriptionId)) {
                MutationOutcome.Success -> {
                    if (detailFlow.value?.subscriptionId == subscriptionId) {
                        detailFlow.update { it?.copy(isMutating = false) }
                    }
                }
                MutationOutcome.Offline -> {
                    syncStatusFlow.update { it.copy(isOffline = true) }
                    if (detailFlow.value?.subscriptionId == subscriptionId) {
                        detailFlow.update { it?.copy(isMutating = false, actionErrorOffline = true) }
                    }
                }
                is MutationOutcome.Failed -> {
                    syncStatusFlow.update { it.copy(syncError = outcome.message) }
                    if (detailFlow.value?.subscriptionId == subscriptionId) {
                        detailFlow.update { it?.copy(isMutating = false, actionErrorMessage = outcome.message) }
                    }
                }
            }
            syncStatusFlow.update { it.copy(quickActionBusyIds = it.quickActionBusyIds - subscriptionId) }
        }
    }

    fun resetWhatIfState() {
        whatIfJob?.cancel()
        whatIfFlow.value = WhatIfUiState()
    }

    fun openSubscription(subscriptionId: String) {
        detailFlow.value = DetailUiState(subscriptionId = subscriptionId, isLoading = true)
        viewModelScope.launch {
            val bundle = repository.loadSubscriptionDetail(subscriptionId)
            detailFlow.update { current ->
                if (current?.subscriptionId == subscriptionId) {
                    current.copy(isLoading = false, bundle = bundle)
                } else {
                    current
                }
            }
        }
    }

    fun closeSubscription() {
        detailFlow.value = null
    }

    fun openCreateSubscription() {
        editorFlow.value = SubscriptionEditorState(editingSubscription = null, isLoadingCatalog = true)
        loadCatalogIntoEditor()
    }

    fun openEditSubscription(subscription: SubscriptionDto) {
        editorFlow.value = SubscriptionEditorState(editingSubscription = subscription, isLoadingCatalog = true)
        loadCatalogIntoEditor()
    }

    fun closeEditor() {
        editorFlow.value = null
    }

    private fun loadCatalogIntoEditor() {
        viewModelScope.launch {
            val catalog = repository.loadCatalog()
            editorFlow.update { current ->
                current?.copy(catalog = catalog, isLoadingCatalog = false)
            }
        }
    }

    fun saveSubscription(request: SubscriptionRequestDto) {
        val currentEditor = editorFlow.value ?: return
        val editingId = currentEditor.editingSubscription?.id
        viewModelScope.launch {
            editorFlow.update {
                it?.copy(isSaving = true, saveErrorOffline = false, saveErrorMessage = null)
            }
            val outcome = if (editingId == null) {
                repository.createSubscription(request)
            } else {
                repository.updateSubscription(editingId, request)
            }
            when (outcome) {
                MutationOutcome.Success -> {
                    editorFlow.value = null
                    if (editingId != null && detailFlow.value?.subscriptionId == editingId) {
                        openSubscription(editingId)
                    }
                }
                MutationOutcome.Offline -> {
                    editorFlow.update { it?.copy(isSaving = false, saveErrorOffline = true) }
                }
                is MutationOutcome.Failed -> {
                    editorFlow.update { it?.copy(isSaving = false, saveErrorMessage = outcome.message) }
                }
            }
        }
    }

    fun togglePauseResume(subscription: SubscriptionDto) {
        val targetStatus = if (subscription.status.equals("Paused", ignoreCase = true)) "Active" else "Paused"
        viewModelScope.launch {
            detailFlow.update {
                it?.copy(isMutating = true, actionErrorOffline = false, actionErrorMessage = null)
            }
            when (val outcome = repository.updateSubscriptionStatus(subscription, targetStatus)) {
                MutationOutcome.Success -> {
                    detailFlow.update { it?.copy(isMutating = false) }
                }
                MutationOutcome.Offline -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorOffline = true) }
                }
                is MutationOutcome.Failed -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorMessage = outcome.message) }
                }
            }
        }
    }

    fun deleteSubscription(subscriptionId: String) {
        viewModelScope.launch {
            detailFlow.update {
                it?.copy(isMutating = true, actionErrorOffline = false, actionErrorMessage = null)
            }
            when (val outcome = repository.deleteSubscription(subscriptionId)) {
                MutationOutcome.Success -> {
                    detailFlow.value = null
                }
                MutationOutcome.Offline -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorOffline = true) }
                }
                is MutationOutcome.Failed -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorMessage = outcome.message) }
                }
            }
        }
    }

    fun markSettlementPaid(settlementId: String, isPaid: Boolean) {
        viewModelScope.launch {
            syncStatusFlow.update { it.copy(quickActionBusyIds = it.quickActionBusyIds + settlementId, syncError = null) }
            val activeSubId = detailFlow.value?.subscriptionId
            if (activeSubId != null) {
                detailFlow.update { it?.copy(isMutating = true, actionErrorOffline = false, actionErrorMessage = null) }
            }
            when (val outcome = repository.updateSettlement(settlementId, isPaid)) {
                is LedgerResult.Success -> {
                    if (activeSubId != null) {
                        val bundle = repository.loadSubscriptionDetail(activeSubId)
                        detailFlow.update { current ->
                            if (current?.subscriptionId == activeSubId) {
                                current.copy(isMutating = false, bundle = bundle)
                            } else {
                                current
                            }
                        }
                    }
                }
                LedgerResult.Offline -> {
                    syncStatusFlow.update { it.copy(isOffline = true) }
                    if (activeSubId != null) {
                        detailFlow.update { it?.copy(isMutating = false, actionErrorOffline = true) }
                    }
                }
                is LedgerResult.Failed -> {
                    syncStatusFlow.update { it.copy(syncError = outcome.message) }
                    if (activeSubId != null) {
                        detailFlow.update { it?.copy(isMutating = false, actionErrorMessage = outcome.message) }
                    }
                }
            }
            syncStatusFlow.update { it.copy(quickActionBusyIds = it.quickActionBusyIds - settlementId) }
        }
    }

    fun saveSubscriptionShares(subscriptionId: String, shares: List<SubscriptionShareInputDto>) {
        viewModelScope.launch {
            detailFlow.update {
                it?.copy(isMutating = true, actionErrorOffline = false, actionErrorMessage = null)
            }
            when (val outcome = repository.upsertSubscriptionShares(subscriptionId, shares)) {
                is LedgerResult.Success -> {
                    val bundle = repository.loadSubscriptionDetail(subscriptionId)
                    detailFlow.update { current ->
                        if (current?.subscriptionId == subscriptionId) {
                            current.copy(isMutating = false, bundle = bundle)
                        } else {
                            current
                        }
                    }
                }
                LedgerResult.Offline -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorOffline = true) }
                }
                is LedgerResult.Failed -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorMessage = outcome.message) }
                }
            }
        }
    }

    fun createManualPaymentRecord(request: CreateManualPaymentRecordRequestDto) {
        val subscriptionId = request.subscriptionId
        viewModelScope.launch {
            detailFlow.update {
                it?.copy(isMutating = true, actionErrorOffline = false, actionErrorMessage = null)
            }
            when (val outcome = repository.createManualPaymentRecord(request)) {
                is LedgerResult.Success -> {
                    val bundle = repository.loadSubscriptionDetail(subscriptionId)
                    detailFlow.update { current ->
                        if (current?.subscriptionId == subscriptionId) {
                            current.copy(isMutating = false, bundle = bundle)
                        } else {
                            current
                        }
                    }
                }
                LedgerResult.Offline -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorOffline = true) }
                }
                is LedgerResult.Failed -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorMessage = outcome.message) }
                }
            }
        }
    }

    fun updatePaymentRecord(
        recordId: String,
        subscriptionId: String,
        request: UpdatePaymentRecordRequestDto,
    ) {
        viewModelScope.launch {
            detailFlow.update {
                it?.copy(isMutating = true, actionErrorOffline = false, actionErrorMessage = null)
            }
            when (val outcome = repository.updatePaymentRecord(recordId, request)) {
                is LedgerResult.Success -> {
                    val bundle = repository.loadSubscriptionDetail(subscriptionId)
                    detailFlow.update { current ->
                        if (current?.subscriptionId == subscriptionId) {
                            current.copy(isMutating = false, bundle = bundle)
                        } else {
                            current
                        }
                    }
                }
                LedgerResult.Offline -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorOffline = true) }
                }
                is LedgerResult.Failed -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorMessage = outcome.message) }
                }
            }
        }
    }

    fun deleteManualPaymentRecord(recordId: String, subscriptionId: String) {
        viewModelScope.launch {
            detailFlow.update {
                it?.copy(isMutating = true, actionErrorOffline = false, actionErrorMessage = null)
            }
            when (val outcome = repository.deleteManualPaymentRecord(recordId)) {
                MutationOutcome.Success -> {
                    val bundle = repository.loadSubscriptionDetail(subscriptionId)
                    detailFlow.update { current ->
                        if (current?.subscriptionId == subscriptionId) {
                            current.copy(isMutating = false, bundle = bundle)
                        } else {
                            current
                        }
                    }
                }
                MutationOutcome.Offline -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorOffline = true) }
                }
                is MutationOutcome.Failed -> {
                    detailFlow.update { it?.copy(isMutating = false, actionErrorMessage = outcome.message) }
                }
            }
        }
    }

    private data class BaseLedgerData(
        val dashboard: CachedDashboardBundle?,
        val pendingSettlements: List<ShareSettlementDto>,
        val subscriptions: List<SubscriptionDto>,
        val categories: List<CategoryDto>,
        val paymentMethods: List<PaymentMethodDto>,
    )

    private data class DerivedLedgerData(
        val base: BaseLedgerData,
        val filter: SubscriptionFilterCriteria,
        val filteredSubscriptions: List<SubscriptionDto>,
        val underReviewCount: Int,
        val priceChangeBySubscriptionId: Map<String, PriceChangeSummaryDto>,
        val availableCurrencies: List<String>,
    )

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory =
            object : ViewModelProvider.Factory {
                @Suppress("UNCHECKED_CAST")
                override fun <T : ViewModel> create(modelClass: Class<T>): T {
                    return LedgerViewModel(
                        repository = container.ledgerRepository,
                        analyticsRepository = container.analyticsRepository,
                    ) as T
                }
            }
    }
}
