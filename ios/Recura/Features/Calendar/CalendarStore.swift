import Foundation
import Observation

@Observable
@MainActor
final class CalendarStore {
    private(set) var selectedMonth: YearMonth = .current()
    var selectedDate: CalendarDate? = .today()
    private(set) var calendar: CalendarDTO?
    private(set) var forecast: ForecastDTO?
    private(set) var lastSyncedAt: Date?

    private(set) var isLoading = false
    private(set) var isOffline = false
    private(set) var errorMessage: String?

    private(set) var isFeedLoading = false
    private(set) var isFeedEnabled = false
    private(set) var createdFeedRawUrl: String?
    private(set) var feedErrorMessage: String?

    private let repository: LedgerRepository
    private let cacheStore: RecuraCacheStore
    private var hasLoadedInitial = false

    init(apiClient: RecuraAPIClient, cacheStore: RecuraCacheStore) {
        self.repository = LedgerRepository(apiClient: apiClient)
        self.cacheStore = cacheStore
        hydrateSelectedMonth()
        self.forecast = cacheStore.decode("forecast")
    }

    func loadInitialIfNeeded() async {
        guard !hasLoadedInitial else { return }
        hasLoadedInitial = true
        await refreshAll()
    }

    func refreshAll() async {
        await refreshMonth(selectedMonth)
        await refreshForecast()
    }

    func previousMonth() async {
        selectedMonth = selectedMonth.previous()
        selectedDate = nil
        hydrateSelectedMonth()
        await refreshMonth(selectedMonth)
    }

    func nextMonth() async {
        selectedMonth = selectedMonth.next()
        selectedDate = nil
        hydrateSelectedMonth()
        await refreshMonth(selectedMonth)
    }

    func toggleDate(_ date: CalendarDate) {
        selectedDate = (selectedDate == date) ? nil : date
    }

    func refreshMonth(_ month: YearMonth) async {
        isLoading = true
        errorMessage = nil
        defer { isLoading = false }

        do {
            let loaded = try await repository.fetchCalendar(month: month)
            let now = Date()
            if selectedMonth == month {
                calendar = loaded
                lastSyncedAt = now
                isOffline = false
            }
            cacheStore.save(key: Self.monthCacheKey(month), value: loaded, syncedAt: now)
        } catch let error as APIError {
            if error == .serverUnreachable {
                isOffline = true
            } else if error != .sessionExpired {
                errorMessage = mapError(error)
            }
        } catch {
            isOffline = true
        }
    }

    func refreshForecast() async {
        do {
            let loaded = try await repository.fetchForecast(months: 12)
            forecast = loaded
            isOffline = false
            cacheStore.save(key: "forecast", value: loaded)
        } catch let error as APIError {
            if error == .serverUnreachable {
                isOffline = true
            } else if error != .sessionExpired {
                errorMessage = mapError(error)
            }
        } catch {
            isOffline = true
        }
    }

    func loadFeedStatus() async {
        isFeedLoading = true
        feedErrorMessage = nil
        createdFeedRawUrl = nil
        defer { isFeedLoading = false }

        do {
            let status = try await repository.getCalendarFeedStatus()
            isFeedEnabled = status.enabled
        } catch let error as APIError {
            feedErrorMessage = mapError(error)
        } catch {
            feedErrorMessage = String(localized: "offline_banner_message")
        }
    }

    func createOrRotateFeed() async {
        isFeedLoading = true
        feedErrorMessage = nil
        defer { isFeedLoading = false }

        do {
            let created = try await repository.createOrRotateCalendarFeed()
            isFeedEnabled = true
            createdFeedRawUrl = created.url
        } catch let error as APIError {
            feedErrorMessage = mapError(error)
        } catch {
            feedErrorMessage = String(localized: "offline_banner_message")
        }
    }

    func disableFeed() async {
        isFeedLoading = true
        feedErrorMessage = nil
        defer { isFeedLoading = false }

        do {
            try await repository.disableCalendarFeed()
            isFeedEnabled = false
            createdFeedRawUrl = nil
        } catch let error as APIError {
            feedErrorMessage = mapError(error)
        } catch {
            feedErrorMessage = String(localized: "offline_banner_message")
        }
    }

    private func hydrateSelectedMonth() {
        calendar = cacheStore.decode(Self.monthCacheKey(selectedMonth))
    }

    private static func monthCacheKey(_ month: YearMonth) -> String {
        "calendar:\(month.isoString)"
    }

    private func mapError(_ error: APIError) -> String {
        switch error {
        case .serverUnreachable, .transportRejected:
            String(localized: "offline_banner_message")
        case .serverMessage(let msg):
            msg
        default:
            String(localized: "error_generic_load")
        }
    }
}
