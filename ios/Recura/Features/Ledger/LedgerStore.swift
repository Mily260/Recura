import Foundation
import Observation

@Observable
@MainActor
final class LedgerStore {
    private(set) var dashboard: DashboardDTO?
    private(set) var priceChanges: [PriceChangeSummaryDTO] = []
    private(set) var subscriptions: [SubscriptionDTO] = []
    private(set) var categories: [CategoryDTO] = []
    private(set) var paymentMethods: [PaymentMethodDTO] = []
    private(set) var catalogServices: [CatalogServiceDTO] = []
    private(set) var lastSyncedAt: Date?

    private(set) var isLoading = false
    private(set) var isOffline = false
    private(set) var errorMessage: String?
    private(set) var isMutating = false

    var criteria = SubscriptionFilterCriteria()

    private let repository: LedgerRepository
    private let cacheStore: RecuraCacheStore
    private var hasLoadedInitial = false

    init(apiClient: RecuraAPIClient, cacheStore: RecuraCacheStore) {
        self.repository = LedgerRepository(apiClient: apiClient)
        self.cacheStore = cacheStore
        hydrateFromCache()
    }

    var filteredSubscriptions: [SubscriptionDTO] {
        SubscriptionFilter.apply(subscriptions, criteria: criteria)
    }

    var availableCurrencies: [String] {
        Array(Set(subscriptions.map { $0.currency.uppercased() })).sorted()
    }

    var priceChangeBySubscriptionId: [String: PriceChangeSummaryDTO] {
        Dictionary(priceChanges.map { ($0.subscriptionId, $0) }, uniquingKeysWith: { first, _ in first })
    }

    func subscription(byId id: String) -> SubscriptionDTO? {
        subscriptions.first { $0.id == id }
    }

    func loadInitialIfNeeded() async {
        guard !hasLoadedInitial else { return }
        hasLoadedInitial = true
        await refreshAll()
    }

    func refreshAll() async {
        isLoading = true
        errorMessage = nil
        defer { isLoading = false }

        do {
            let payload = try await repository.fetchLedger()
            let now = Date()
            dashboard = payload.dashboard
            priceChanges = payload.priceChanges
            subscriptions = payload.subscriptions
            categories = payload.categories
            paymentMethods = payload.paymentMethods
            lastSyncedAt = now
            isOffline = false
            cacheStore.saveLedger(
                dashboard: payload.dashboard,
                priceChanges: payload.priceChanges,
                subscriptions: payload.subscriptions,
                categories: payload.categories,
                paymentMethods: payload.paymentMethods,
                syncedAt: now
            )
        } catch let error as APIError {
            if error == .serverUnreachable {
                isOffline = true
            } else if error != .sessionExpired {
                errorMessage = mapErrorMessage(error)
            }
        } catch {
            isOffline = true
        }
    }

    func loadSubscriptionDetail(subscriptionId: String) async -> SubscriptionDetailBundle {
        await repository.fetchSubscriptionDetail(subscriptionId: subscriptionId)
    }

    func loadCatalogIfNeeded() async {
        guard catalogServices.isEmpty else { return }
        if let loaded = try? await repository.fetchCatalog() {
            catalogServices = loaded
        }
    }

    func saveSubscription(editingId: String?, request: SubscriptionRequestDTO) async -> String? {
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            if let editingId {
                _ = try await repository.updateSubscription(id: editingId, request: request)
            } else {
                _ = try await repository.createSubscription(request)
            }
            await refreshAll()
            return nil
        } catch let error as APIError {
            isOffline = (error == .serverUnreachable)
            return mapErrorMessage(error)
        } catch {
            isOffline = true
            return String(localized: "offline_banner_message")
        }
    }

    func togglePauseResume(_ sub: SubscriptionDTO) async -> Bool {
        let nextStatus = sub.status.caseInsensitiveCompare("Paused") == .orderedSame ? "Active" : "Paused"
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            _ = try await repository.updateSubscriptionStatus(sub, newStatus: nextStatus)
            await refreshAll()
            return true
        } catch let error as APIError {
            isOffline = (error == .serverUnreachable)
            errorMessage = mapErrorMessage(error)
            return false
        } catch {
            isOffline = true
            return false
        }
    }

    func deleteSubscription(id: String) async -> Bool {
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            try await repository.deleteSubscription(id: id)
            subscriptions.removeAll { $0.id == id }
            await refreshAll()
            return true
        } catch let error as APIError {
            isOffline = (error == .serverUnreachable)
            errorMessage = mapErrorMessage(error)
            return false
        } catch {
            isOffline = true
            return false
        }
    }

    func resetFilters() {
        criteria.status = nil
        criteria.categoryId = nil
        criteria.paymentMethodId = nil
        criteria.currency = nil
    }

    private func hydrateFromCache() {
        let snapshot = cacheStore.loadSnapshot()
        dashboard = snapshot.dashboard
        priceChanges = snapshot.priceChanges
        subscriptions = snapshot.subscriptions
        categories = snapshot.categories
        paymentMethods = snapshot.paymentMethods
        lastSyncedAt = snapshot.syncedAt
    }

    private func mapErrorMessage(_ error: APIError) -> String {
        switch error {
        case .serverUnreachable, .transportRejected:
            String(localized: "offline_banner_message")
        case .serverMessage(let message):
            message
        default:
            String(localized: "error_generic_load")
        }
    }

    func publishWidgetSnapshot(privacyMode: Bool) {
        guard let dashboard else { return }
        let spent = dashboard.currentMonthSpent.value
        let remaining = dashboard.currentMonthRemaining.value
        let total = spent + remaining
        let progress: Double
        if total > 0 {
            let ratio = NSDecimalNumber(decimal: spent).dividing(by: NSDecimalNumber(decimal: total)).doubleValue
            progress = min(max(ratio, 0), 1)
        } else {
            progress = 0
        }

        let upcomingItems = dashboard.upcoming30Days.prefix(3).map { item in
            let dueLabel: String
            if item.isTrialEnding {
                dueLabel = String(localized: "status_trial")
            } else if item.daysUntilDue <= 0 {
                dueLabel = String(localized: "due_today")
            } else if item.daysUntilDue == 1 {
                dueLabel = String(localized: "due_tomorrow")
            } else {
                dueLabel = BillingFormatters.shortDate(item.dueDate)
            }

            return WidgetUpcomingItem(
                subscriptionId: item.subscriptionId,
                name: item.name,
                dueLabel: dueLabel,
                formattedAmount: MoneyFormatter.format(
                    item.amountOriginal.value,
                    currencyCode: item.currencyOriginal
                ),
                isUrgent: item.daysUntilDue <= 0 || item.isTrialEnding
            )
        }

        let snapshot = WidgetSnapshot(
            monthlyFormatted: MoneyFormatter.format(
                dashboard.normalizedMonthlyTotal.value,
                currencyCode: dashboard.baseCurrency
            ),
            yearlyFormatted: MoneyFormatter.format(
                dashboard.normalizedYearlyTotal.value,
                currencyCode: dashboard.baseCurrency
            ),
            paidFormatted: MoneyFormatter.format(spent, currencyCode: dashboard.baseCurrency),
            remainingFormatted: MoneyFormatter.format(remaining, currencyCode: dashboard.baseCurrency),
            paidProgress: progress,
            privacyMode: privacyMode,
            upcoming: upcomingItems,
            updatedAt: lastSyncedAt ?? Date()
        )
        WidgetSnapshotStore.save(snapshot)
    }
}
