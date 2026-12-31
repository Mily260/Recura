package io.github.mily260.recura.ui.analytics

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import io.github.mily260.recura.data.analytics.AnalyticsRepository
import io.github.mily260.recura.data.analytics.AnalyticsResult
import io.github.mily260.recura.data.remote.MonthlyWrappedResponseDto
import io.github.mily260.recura.data.remote.SendWrappedResponseDto
import io.github.mily260.recura.data.remote.YearlyWrappedResponseDto
import io.github.mily260.recura.di.AppContainer
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import java.time.LocalDate
import java.time.YearMonth

enum class AnalyticsPeriodMode {
    Monthly,
    Yearly,
}

data class SendWrappedFeedback(
    val response: SendWrappedResponseDto? = null,
    val isOffline: Boolean = false,
    val errorMessage: String? = null,
)

data class AnalyticsUiState(
    val mode: AnalyticsPeriodMode = AnalyticsPeriodMode.Monthly,
    val selectedYear: Int = LocalDate.now().year,
    val selectedMonth: Int = LocalDate.now().monthValue,
    val monthlyReport: MonthlyWrappedResponseDto? = null,
    val yearlyReport: YearlyWrappedResponseDto? = null,
    val isLoading: Boolean = false,
    val isOffline: Boolean = false,
    val errorMessage: String? = null,
    val isSending: Boolean = false,
    val sendFeedback: SendWrappedFeedback? = null,
)

class AnalyticsViewModel(
    private val repository: AnalyticsRepository,
) : ViewModel() {

    private val _uiState = MutableStateFlow(AnalyticsUiState())
    val uiState: StateFlow<AnalyticsUiState> = _uiState.asStateFlow()
    private var refreshJob: Job? = null

    fun setMode(mode: AnalyticsPeriodMode) {
        if (_uiState.value.mode == mode) return
        _uiState.update {
            it.copy(mode = mode, errorMessage = null, sendFeedback = null)
        }
        refresh()
    }

    fun previousPeriod() {
        _uiState.update { current ->
            when (current.mode) {
                AnalyticsPeriodMode.Monthly -> {
                    val prev = YearMonth.of(current.selectedYear, current.selectedMonth).minusMonths(1)
                    if (prev.year < MIN_YEAR) {
                        current
                    } else {
                        current.copy(
                            selectedYear = prev.year,
                            selectedMonth = prev.monthValue,
                            sendFeedback = null,
                        )
                    }
                }
                AnalyticsPeriodMode.Yearly -> {
                    val prevYear = (current.selectedYear - 1).coerceAtLeast(MIN_YEAR)
                    current.copy(selectedYear = prevYear, sendFeedback = null)
                }
            }
        }
        refresh()
    }

    fun nextPeriod() {
        _uiState.update { current ->
            when (current.mode) {
                AnalyticsPeriodMode.Monthly -> {
                    val next = YearMonth.of(current.selectedYear, current.selectedMonth).plusMonths(1)
                    if (next.year > MAX_YEAR) {
                        current
                    } else {
                        current.copy(
                            selectedYear = next.year,
                            selectedMonth = next.monthValue,
                            sendFeedback = null,
                        )
                    }
                }
                AnalyticsPeriodMode.Yearly -> {
                    val nextYear = (current.selectedYear + 1).coerceAtMost(MAX_YEAR)
                    current.copy(selectedYear = nextYear, sendFeedback = null)
                }
            }
        }
        refresh()
    }

    fun refresh() {
        val snapshot = _uiState.value
        refreshJob?.cancel()
        refreshJob = viewModelScope.launch {
            _uiState.update { it.copy(isLoading = true, isOffline = false, errorMessage = null) }
            when (snapshot.mode) {
                AnalyticsPeriodMode.Monthly -> {
                    when (val res = repository.loadMonthlyWrapped(snapshot.selectedYear, snapshot.selectedMonth)) {
                        is AnalyticsResult.Success -> _uiState.update {
                            if (it.mode == AnalyticsPeriodMode.Monthly &&
                                it.selectedYear == snapshot.selectedYear &&
                                it.selectedMonth == snapshot.selectedMonth
                            ) {
                                it.copy(isLoading = false, monthlyReport = res.data, isOffline = false)
                            } else {
                                it
                            }
                        }
                        AnalyticsResult.Offline -> _uiState.update { it.copy(isLoading = false, isOffline = true) }
                        is AnalyticsResult.Failed -> _uiState.update {
                            it.copy(isLoading = false, errorMessage = res.message)
                        }
                    }
                }
                AnalyticsPeriodMode.Yearly -> {
                    when (val res = repository.loadYearlyWrapped(snapshot.selectedYear)) {
                        is AnalyticsResult.Success -> _uiState.update {
                            if (it.mode == AnalyticsPeriodMode.Yearly &&
                                it.selectedYear == snapshot.selectedYear
                            ) {
                                it.copy(isLoading = false, yearlyReport = res.data, isOffline = false)
                            } else {
                                it
                            }
                        }
                        AnalyticsResult.Offline -> _uiState.update { it.copy(isLoading = false, isOffline = true) }
                        is AnalyticsResult.Failed -> _uiState.update {
                            it.copy(isLoading = false, errorMessage = res.message)
                        }
                    }
                }
            }
        }
    }

    fun sendCurrentSummary() {
        val snapshot = _uiState.value
        val kind = if (snapshot.mode == AnalyticsPeriodMode.Monthly) "Monthly" else "Yearly"
        val month = if (snapshot.mode == AnalyticsPeriodMode.Monthly) snapshot.selectedMonth else null
        viewModelScope.launch {
            _uiState.update { it.copy(isSending = true, sendFeedback = null) }
            val feedback = when (val res = repository.sendWrapped(kind, snapshot.selectedYear, month)) {
                is AnalyticsResult.Success -> SendWrappedFeedback(response = res.data)
                AnalyticsResult.Offline -> SendWrappedFeedback(isOffline = true)
                is AnalyticsResult.Failed -> SendWrappedFeedback(errorMessage = res.message)
            }
            _uiState.update { it.copy(isSending = false, sendFeedback = feedback) }
        }
    }

    fun resetSessionState() {
        refreshJob?.cancel()
        _uiState.value = AnalyticsUiState()
    }

    companion object {
        private const val MIN_YEAR = 2000
        private const val MAX_YEAR = 2100

        fun factory(container: AppContainer): ViewModelProvider.Factory =
            object : ViewModelProvider.Factory {
                @Suppress("UNCHECKED_CAST")
                override fun <T : ViewModel> create(modelClass: Class<T>): T {
                    return AnalyticsViewModel(container.analyticsRepository) as T
                }
            }
    }
}
