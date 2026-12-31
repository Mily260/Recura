import Foundation
import Observation

@Observable
@MainActor
final class AnalyticsStore {
    var periodKind: WrappedPeriodKind = .monthly
    private(set) var selectedMonth: YearMonth = .current()
    private(set) var selectedYear: Int = CalendarDate.today().year
    private(set) var monthlyReport: MonthlyWrappedResponseDTO?
    private(set) var yearlyReport: YearlyWrappedResponseDTO?
    private(set) var lastSyncedAt: Date?

    private(set) var isLoading = false
    private(set) var isOffline = false
    private(set) var isSending = false
    private(set) var errorMessage: String?
    private(set) var sendStatusMessage: String?
    private(set) var sendErrorMessage: String?

    private let repository: AnalyticsRepository
    private let cacheStore: RecuraCacheStore
    private var hasLoadedInitial = false

    init(apiClient: RecuraAPIClient, cacheStore: RecuraCacheStore) {
        self.repository = AnalyticsRepository(apiClient: apiClient)
        self.cacheStore = cacheStore
        hydrateCurrent()
    }

    func loadInitialIfNeeded() async {
        guard !hasLoadedInitial else { return }
        hasLoadedInitial = true
        await refreshCurrent()
    }

    func selectPeriodKind(_ kind: WrappedPeriodKind) async {
        guard periodKind != kind else { return }
        periodKind = kind
        clearSendFeedback()
        hydrateCurrent()
        await refreshCurrent()
    }

    func previousPeriod() async {
        clearSendFeedback()
        switch periodKind {
        case .monthly:
            guard selectedMonth.year > 2000 || selectedMonth.month > 1 else { return }
            selectedMonth = selectedMonth.previous()
        case .yearly:
            guard selectedYear > 2000 else { return }
            selectedYear -= 1
        }
        hydrateCurrent()
        await refreshCurrent()
    }

    func nextPeriod() async {
        clearSendFeedback()
        switch periodKind {
        case .monthly:
            guard selectedMonth.year < 2100 || selectedMonth.month < 12 else { return }
            selectedMonth = selectedMonth.next()
        case .yearly:
            guard selectedYear < 2100 else { return }
            selectedYear += 1
        }
        hydrateCurrent()
        await refreshCurrent()
    }

    func refreshCurrent() async {
        isLoading = true
        errorMessage = nil
        defer { isLoading = false }

        switch periodKind {
        case .monthly:
            let target = selectedMonth
            do {
                let loaded = try await repository.fetchMonthlyWrapped(year: target.year, month: target.month)
                let now = Date()
                if selectedMonth == target && periodKind == .monthly {
                    monthlyReport = loaded
                    lastSyncedAt = now
                    isOffline = false
                }
                cacheStore.save(key: Self.monthlyCacheKey(target), value: loaded, syncedAt: now)
            } catch let error as APIError {
                handleLoadError(error)
            } catch {
                isOffline = true
            }

        case .yearly:
            let target = selectedYear
            do {
                let loaded = try await repository.fetchYearlyWrapped(year: target)
                let now = Date()
                if selectedYear == target && periodKind == .yearly {
                    yearlyReport = loaded
                    lastSyncedAt = now
                    isOffline = false
                }
                cacheStore.save(key: Self.yearlyCacheKey(target), value: loaded, syncedAt: now)
            } catch let error as APIError {
                handleLoadError(error)
            } catch {
                isOffline = true
            }
        }
    }

    func sendCurrentReport() async {
        isSending = true
        clearSendFeedback()
        defer { isSending = false }

        do {
            let response: SendWrappedResponseDTO
            switch periodKind {
            case .monthly:
                response = try await repository.sendWrapped(
                    kind: .monthly,
                    year: selectedMonth.year,
                    month: selectedMonth.month
                )
            case .yearly:
                response = try await repository.sendWrapped(
                    kind: .yearly,
                    year: selectedYear,
                    month: nil
                )
            }

            if response.failedCount > 0 {
                sendErrorMessage = String(
                    format: String(localized: "reports_send_partial_format"),
                    response.sentCount,
                    response.failedCount
                )
            } else {
                sendStatusMessage = String(
                    format: String(localized: "reports_send_success_format"),
                    response.sentCount
                )
            }
        } catch let error as APIError {
            sendErrorMessage = mapError(error)
        } catch {
            sendErrorMessage = String(localized: "offline_banner_message")
        }
    }

    private func clearSendFeedback() {
        sendStatusMessage = nil
        sendErrorMessage = nil
    }

    private func hydrateCurrent() {
        switch periodKind {
        case .monthly:
            monthlyReport = cacheStore.decode(Self.monthlyCacheKey(selectedMonth))
        case .yearly:
            yearlyReport = cacheStore.decode(Self.yearlyCacheKey(selectedYear))
        }
    }

    private func handleLoadError(_ error: APIError) {
        if error == .serverUnreachable {
            isOffline = true
        } else if error != .sessionExpired {
            errorMessage = mapError(error)
        }
    }

    private func mapError(_ error: APIError) -> String {
        switch error {
        case .serverUnreachable, .transportRejected:
            String(localized: "offline_banner_message")
        case .rateLimited:
            String(localized: "error_rate_limited")
        case .serverMessage(let msg):
            msg
        default:
            String(localized: "error_generic_load")
        }
    }

    private static func monthlyCacheKey(_ month: YearMonth) -> String {
        "wrapped:monthly:\(month.isoString)"
    }

    private static func yearlyCacheKey(_ year: Int) -> String {
        "wrapped:yearly:\(year)"
    }
}
