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
    private(set) var unpaidSettlements: SettlementsListResponseDTO?
    private(set) var catalogServices: [CatalogServiceDTO] = []
    private(set) var lastSyncedAt: Date?

    private(set) var isLoading = false
    private(set) var isOffline = false
    private(set) var errorMessage: String?
    private(set) var isMutating = false

    private(set) var isSimulationMode = false
    private(set) var selectedForSimulation: Set<String> = []
    private(set) var whatIfResult: WhatIfResponseDTO?
    private(set) var isComputingWhatIf = false
    private(set) var whatIfErrorMessage: String?

    var criteria = SubscriptionFilterCriteria()

    private let repository: LedgerRepository
    private let analyticsRepository: AnalyticsRepository
    private let cacheStore: RecuraCacheStore
    private var hasLoadedInitial = false
    private var whatIfGeneration = 0

    init(apiClient: RecuraAPIClient, cacheStore: RecuraCacheStore) {
        self.repository = LedgerRepository(apiClient: apiClient)
        self.analyticsRepository = AnalyticsRepository(apiClient: apiClient)
        self.cacheStore = cacheStore
        hydrateFromCache()
    }

    var underReviewCount: Int {
        subscriptions.filter(\.isUnderReview).count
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
            if let settlements = payload.unpaidSettlements {
                unpaidSettlements = settlements
            }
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
            if isSimulationMode {
                let validActiveIds = Set(
                    payload.subscriptions
                        .filter { $0.status.caseInsensitiveCompare("Active") == .orderedSame }
                        .map(\.id)
                )
                selectedForSimulation.formIntersection(validActiveIds)
                await refreshWhatIf()
            }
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
        criteria.underReviewOnly = false
    }

    func toggleSimulationMode() {
        isSimulationMode.toggle()
        if !isSimulationMode {
            clearSimulationSelection()
        }
    }

    func clearSimulationSelection() {
        whatIfGeneration += 1
        selectedForSimulation.removeAll()
        whatIfResult = nil
        whatIfErrorMessage = nil
        isComputingWhatIf = false
    }

    func toggleSimulationSelection(for sub: SubscriptionDTO) {
        guard sub.status.caseInsensitiveCompare("Active") == .orderedSame else { return }
        if selectedForSimulation.contains(sub.id) {
            selectedForSimulation.remove(sub.id)
        } else {
            selectedForSimulation.insert(sub.id)
        }
        Task { await refreshWhatIf() }
    }

    func refreshWhatIf() async {
        whatIfGeneration += 1
        let generation = whatIfGeneration
        let ids = Array(selectedForSimulation)
        whatIfErrorMessage = nil

        guard !ids.isEmpty else {
            whatIfResult = nil
            isComputingWhatIf = false
            return
        }

        isComputingWhatIf = true
        defer {
            if whatIfGeneration == generation {
                isComputingWhatIf = false
            }
        }

        do {
            let result = try await analyticsRepository.computeWhatIf(subscriptionIds: ids)
            if whatIfGeneration == generation {
                whatIfResult = result
                isOffline = false
            }
        } catch let error as APIError {
            if whatIfGeneration == generation {
                isOffline = (error == .serverUnreachable)
                whatIfErrorMessage = mapErrorMessage(error)
            }
        } catch {
            if whatIfGeneration == generation {
                isOffline = true
                whatIfErrorMessage = String(localized: "offline_banner_message")
            }
        }
    }

    func setSubscriptionReview(id: String, isUnderReview: Bool) async -> Bool {
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            _ = try await repository.setSubscriptionReview(id: id, isUnderReview: isUnderReview)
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

    func confirmSubscriptionUsage(id: String) async -> Bool {
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            _ = try await repository.confirmSubscriptionUsage(id: id)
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

    func bulkFlagSelectedForReview() async -> Bool {
        let ids = Array(selectedForSimulation)
        guard !ids.isEmpty else { return false }
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            _ = try await repository.bulkSetSubscriptionReview(ids: ids, isUnderReview: true)
            isSimulationMode = false
            clearSimulationSelection()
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

    func bulkCancelSelected() async -> Bool {
        let ids = Array(selectedForSimulation)
        guard !ids.isEmpty else { return false }
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            _ = try await repository.bulkCancelSubscriptions(ids: ids)
            isSimulationMode = false
            clearSimulationSelection()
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

    func upsertSubscriptionShares(
        subscriptionId: String,
        shares: [SubscriptionShareInputDTO]
    ) async -> (response: SubscriptionSharesResponseDTO?, error: String?) {
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            let response = try await repository.upsertSubscriptionShares(
                subscriptionId: subscriptionId,
                request: UpsertSubscriptionSharesRequestDTO(shares: shares)
            )
            await refreshAll()
            return (response, nil)
        } catch let error as APIError {
            isOffline = (error == .serverUnreachable)
            return (nil, mapErrorMessage(error))
        } catch {
            isOffline = true
            return (nil, String(localized: "offline_banner_message"))
        }
    }

    func setSettlementPaid(
        id: String,
        isPaid: Bool
    ) async -> (updated: ShareSettlementDTO?, error: String?) {
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            let updated = try await repository.updateSettlement(id: id, isPaid: isPaid)
            await refreshAll()
            return (updated, nil)
        } catch let error as APIError {
            isOffline = (error == .serverUnreachable)
            let msg = mapErrorMessage(error)
            errorMessage = msg
            return (nil, msg)
        } catch {
            isOffline = true
            let msg = String(localized: "offline_banner_message")
            errorMessage = msg
            return (nil, msg)
        }
    }

    func createManualPaymentRecord(
        _ request: CreateManualPaymentRecordRequestDTO
    ) async -> (record: PaymentRecordDTO?, error: String?) {
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            let created = try await repository.createManualPaymentRecord(request)
            await refreshAll()
            return (created, nil)
        } catch let error as APIError {
            isOffline = (error == .serverUnreachable)
            return (nil, mapErrorMessage(error))
        } catch {
            isOffline = true
            return (nil, String(localized: "offline_banner_message"))
        }
    }

    func updatePaymentRecord(
        id: String,
        request: UpdatePaymentRecordRequestDTO
    ) async -> (record: PaymentRecordDTO?, error: String?) {
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            let updated = try await repository.updatePaymentRecord(id: id, request: request)
            await refreshAll()
            return (updated, nil)
        } catch let error as APIError {
            isOffline = (error == .serverUnreachable)
            return (nil, mapErrorMessage(error))
        } catch {
            isOffline = true
            return (nil, String(localized: "offline_banner_message"))
        }
    }

    func deleteManualPaymentRecord(id: String) async -> String? {
        isMutating = true
        errorMessage = nil
        defer { isMutating = false }

        do {
            try await repository.deleteManualPaymentRecord(id: id)
            await refreshAll()
            return nil
        } catch let error as APIError {
            isOffline = (error == .serverUnreachable)
            let msg = mapErrorMessage(error)
            errorMessage = msg
            return msg
        } catch {
            isOffline = true
            let msg = String(localized: "offline_banner_message")
            errorMessage = msg
            return msg
        }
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
