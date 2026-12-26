package io.github.mily260.recura.ui.ledger

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import io.github.mily260.recura.data.ledger.CachedDashboardBundle
import io.github.mily260.recura.data.ledger.LedgerRepository
import io.github.mily260.recura.data.ledger.LedgerSyncOutcome
import io.github.mily260.recura.data.ledger.MutationOutcome
import io.github.mily260.recura.data.ledger.SubscriptionDetailBundle
import io.github.mily260.recura.data.remote.CatalogServiceDto
import io.github.mily260.recura.data.remote.CategoryDto
import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.PriceChangeSummaryDto
import io.github.mily260.recura.data.remote.SubscriptionDto
import io.github.mily260.recura.data.remote.SubscriptionRequestDto
import io.github.mily260.recura.di.AppContainer
import io.github.mily260.recura.domain.SubscriptionFilter
import io.github.mily260.recura.domain.SubscriptionFilterCriteria
import io.github.mily260.recura.domain.SubscriptionSort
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

data class LedgerUiState(
    val dashboardBundle: CachedDashboardBundle? = null,
    val allSubscriptions: List<SubscriptionDto> = emptyList(),
    val filteredSubscriptions: List<SubscriptionDto> = emptyList(),
    val priceChangeBySubscriptionId: Map<String, PriceChangeSummaryDto> = emptyMap(),
    val categories: List<CategoryDto> = emptyList(),
    val paymentMethods: List<PaymentMethodDto> = emptyList(),
    val availableCurrencies: List<String> = emptyList(),
    val filter: SubscriptionFilterCriteria = SubscriptionFilterCriteria(),
    val isRefreshing: Boolean = false,
    val isOffline: Boolean = false,
    val syncError: String? = null,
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
)

class LedgerViewModel(
    private val repository: LedgerRepository,
) : ViewModel() {

    private val filterFlow = MutableStateFlow(SubscriptionFilterCriteria())
    private val syncStatusFlow = MutableStateFlow(SyncStatusState())
    private val detailFlow = MutableStateFlow<DetailUiState?>(null)
    private val editorFlow = MutableStateFlow<SubscriptionEditorState?>(null)

    private val baseDataFlow = combine(
        repository.dashboardFlow,
        repository.subscriptionsFlow,
        repository.categoriesFlow,
        repository.paymentMethodsFlow,
    ) { dashboard, subscriptions, categories, paymentMethods ->
        BaseLedgerData(dashboard, subscriptions, categories, paymentMethods)
    }

    val uiState: StateFlow<LedgerUiState> = combine(
        baseDataFlow,
        filterFlow,
        syncStatusFlow,
        detailFlow,
        editorFlow,
    ) { base, filter, sync, detail, editor ->
        val currencies = base.subscriptions.map { it.currency }.distinct().sorted()
        val priceChanges = base.dashboard?.priceChanges.orEmpty().associateBy { it.subscriptionId }
        LedgerUiState(
            dashboardBundle = base.dashboard,
            allSubscriptions = base.subscriptions,
            filteredSubscriptions = SubscriptionFilter.apply(base.subscriptions, filter),
            priceChangeBySubscriptionId = priceChanges,
            categories = base.categories,
            paymentMethods = base.paymentMethods,
            availableCurrencies = currencies,
            filter = filter,
            isRefreshing = sync.isRefreshing,
            isOffline = sync.isOffline,
            syncError = sync.syncError,
            detail = detail,
            editor = editor,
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

    fun setSort(sort: SubscriptionSort) {
        filterFlow.update { it.copy(sort = sort) }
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

    private data class BaseLedgerData(
        val dashboard: CachedDashboardBundle?,
        val subscriptions: List<SubscriptionDto>,
        val categories: List<CategoryDto>,
        val paymentMethods: List<PaymentMethodDto>,
    )

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory =
            object : ViewModelProvider.Factory {
                @Suppress("UNCHECKED_CAST")
                override fun <T : ViewModel> create(modelClass: Class<T>): T {
                    return LedgerViewModel(container.ledgerRepository) as T
                }
            }
    }
}
