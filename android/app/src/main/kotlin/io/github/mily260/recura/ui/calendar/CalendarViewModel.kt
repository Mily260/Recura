package io.github.mily260.recura.ui.calendar

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import io.github.mily260.recura.data.ledger.CachedCalendarBundle
import io.github.mily260.recura.data.ledger.CalendarFeedCreatedOutcome
import io.github.mily260.recura.data.ledger.CalendarFeedStatusOutcome
import io.github.mily260.recura.data.ledger.ForecastOutcome
import io.github.mily260.recura.data.ledger.LedgerRepository
import io.github.mily260.recura.data.ledger.LedgerSyncOutcome
import io.github.mily260.recura.data.ledger.MutationOutcome
import io.github.mily260.recura.data.remote.ForecastDto
import io.github.mily260.recura.di.AppContainer
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.flatMapLatest
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import java.time.LocalDate
import java.time.YearMonth

data class CalendarFeedDialogState(
    val isLoading: Boolean = false,
    val isEnabled: Boolean = false,
    val newlyCreatedRawUrl: String? = null,
    val isOffline: Boolean = false,
    val errorMessage: String? = null,
)

data class CalendarUiState(
    val selectedMonth: YearMonth = YearMonth.now(),
    val selectedDate: LocalDate? = LocalDate.now(),
    val calendarBundle: CachedCalendarBundle? = null,
    val forecast: ForecastDto? = null,
    val isRefreshing: Boolean = false,
    val isLoadingForecast: Boolean = false,
    val isOffline: Boolean = false,
    val syncError: String? = null,
    val feedDialog: CalendarFeedDialogState? = null,
)

private data class CalendarMetaState(
    val selectedDate: LocalDate? = LocalDate.now(),
    val forecast: ForecastDto? = null,
    val isRefreshing: Boolean = false,
    val isLoadingForecast: Boolean = false,
    val isOffline: Boolean = false,
    val syncError: String? = null,
)

@OptIn(ExperimentalCoroutinesApi::class)
class CalendarViewModel(
    private val repository: LedgerRepository,
) : ViewModel() {

    private val selectedMonthFlow = MutableStateFlow(YearMonth.now())
    private val metaFlow = MutableStateFlow(CalendarMetaState())
    private val feedDialogFlow = MutableStateFlow<CalendarFeedDialogState?>(null)
    private var monthRefreshJob: Job? = null

    private val calendarCacheFlow = selectedMonthFlow.flatMapLatest { month ->
        repository.observeCalendarMonth(month)
    }

    val uiState: StateFlow<CalendarUiState> = combine(
        selectedMonthFlow,
        calendarCacheFlow,
        metaFlow,
        feedDialogFlow,
    ) { month, cache, meta, feedDialog ->
        CalendarUiState(
            selectedMonth = month,
            selectedDate = meta.selectedDate,
            calendarBundle = cache,
            forecast = meta.forecast,
            isRefreshing = meta.isRefreshing,
            isLoadingForecast = meta.isLoadingForecast,
            isOffline = meta.isOffline,
            syncError = meta.syncError,
            feedDialog = feedDialog,
        )
    }.stateIn(
        scope = viewModelScope,
        started = SharingStarted.WhileSubscribed(5_000),
        initialValue = CalendarUiState(),
    )

    fun refreshAll() {
        refreshMonth(selectedMonthFlow.value)
        refreshForecast()
    }

    fun previousMonth() {
        val prev = selectedMonthFlow.value.minusMonths(1)
        selectedMonthFlow.value = prev
        metaFlow.update { it.copy(selectedDate = null) }
        refreshMonth(prev)
    }

    fun nextMonth() {
        val next = selectedMonthFlow.value.plusMonths(1)
        selectedMonthFlow.value = next
        metaFlow.update { it.copy(selectedDate = null) }
        refreshMonth(next)
    }

    fun selectDate(date: LocalDate?) {
        metaFlow.update { current ->
            val toggled = if (current.selectedDate == date) null else date
            current.copy(selectedDate = toggled)
        }
    }

    fun refreshMonth(month: YearMonth = selectedMonthFlow.value) {
        monthRefreshJob?.cancel()
        monthRefreshJob = viewModelScope.launch {
            metaFlow.update { it.copy(isRefreshing = true, syncError = null) }
            when (val outcome = repository.refreshCalendarMonth(month)) {
                is LedgerSyncOutcome.Synced -> {
                    metaFlow.update { it.copy(isRefreshing = false, isOffline = false, syncError = null) }
                }
                LedgerSyncOutcome.Offline -> {
                    metaFlow.update { it.copy(isRefreshing = false, isOffline = true) }
                }
                is LedgerSyncOutcome.Failed -> {
                    metaFlow.update { it.copy(isRefreshing = false, isOffline = false, syncError = outcome.message) }
                }
            }
        }
    }

    fun refreshForecast() {
        viewModelScope.launch {
            metaFlow.update { it.copy(isLoadingForecast = true) }
            when (val outcome = repository.loadForecast(months = 12)) {
                is ForecastOutcome.Loaded -> {
                    metaFlow.update {
                        it.copy(
                            forecast = outcome.forecast,
                            isLoadingForecast = false,
                            isOffline = false,
                        )
                    }
                }
                ForecastOutcome.Offline -> {
                    metaFlow.update { it.copy(isLoadingForecast = false, isOffline = true) }
                }
                is ForecastOutcome.Failed -> {
                    metaFlow.update { it.copy(isLoadingForecast = false, syncError = outcome.message) }
                }
            }
        }
    }

    fun openFeedDialog() {
        feedDialogFlow.value = CalendarFeedDialogState(isLoading = true)
        viewModelScope.launch {
            when (val outcome = repository.getCalendarFeedStatus()) {
                is CalendarFeedStatusOutcome.Loaded -> {
                    feedDialogFlow.value = CalendarFeedDialogState(
                        isLoading = false,
                        isEnabled = outcome.enabled,
                    )
                }
                CalendarFeedStatusOutcome.Offline -> {
                    feedDialogFlow.value = CalendarFeedDialogState(isLoading = false, isOffline = true)
                }
                is CalendarFeedStatusOutcome.Failed -> {
                    feedDialogFlow.value = CalendarFeedDialogState(
                        isLoading = false,
                        errorMessage = outcome.message,
                    )
                }
            }
        }
    }

    fun closeFeedDialog() {
        feedDialogFlow.value = null
    }

    fun createOrRotateFeed() {
        viewModelScope.launch {
            feedDialogFlow.update {
                (it ?: CalendarFeedDialogState()).copy(
                    isLoading = true,
                    isOffline = false,
                    errorMessage = null,
                )
            }
            when (val outcome = repository.createOrRotateCalendarFeed()) {
                is CalendarFeedCreatedOutcome.Created -> {
                    feedDialogFlow.value = CalendarFeedDialogState(
                        isLoading = false,
                        isEnabled = true,
                        newlyCreatedRawUrl = outcome.rawUrl,
                    )
                }
                CalendarFeedCreatedOutcome.Offline -> {
                    feedDialogFlow.update { it?.copy(isLoading = false, isOffline = true) }
                }
                is CalendarFeedCreatedOutcome.Failed -> {
                    feedDialogFlow.update { it?.copy(isLoading = false, errorMessage = outcome.message) }
                }
            }
        }
    }

    fun disableFeed() {
        viewModelScope.launch {
            feedDialogFlow.update {
                (it ?: CalendarFeedDialogState()).copy(
                    isLoading = true,
                    isOffline = false,
                    errorMessage = null,
                )
            }
            when (val outcome = repository.disableCalendarFeed()) {
                MutationOutcome.Success -> {
                    feedDialogFlow.value = CalendarFeedDialogState(
                        isLoading = false,
                        isEnabled = false,
                        newlyCreatedRawUrl = null,
                    )
                }
                MutationOutcome.Offline -> {
                    feedDialogFlow.update { it?.copy(isLoading = false, isOffline = true) }
                }
                is MutationOutcome.Failed -> {
                    feedDialogFlow.update { it?.copy(isLoading = false, errorMessage = outcome.message) }
                }
            }
        }
    }

    fun resetSessionState() {
        monthRefreshJob?.cancel()
        feedDialogFlow.value = null
        metaFlow.value = CalendarMetaState()
    }

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory =
            object : ViewModelProvider.Factory {
                @Suppress("UNCHECKED_CAST")
                override fun <T : ViewModel> create(modelClass: Class<T>): T {
                    return CalendarViewModel(container.ledgerRepository) as T
                }
            }
    }
}
