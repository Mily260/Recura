import Foundation

struct LedgerRefreshPayload: Sendable {
    let dashboard: DashboardDTO
    let priceChanges: [PriceChangeSummaryDTO]
    let subscriptions: [SubscriptionDTO]
    let categories: [CategoryDTO]
    let paymentMethods: [PaymentMethodDTO]
    let unpaidSettlements: SettlementsListResponseDTO?
}

struct SubscriptionDetailBundle: Equatable, Sendable {
    let priceHistory: SubscriptionPriceHistoryDTO?
    let paymentRecords: [PaymentRecordDTO]
    let shares: SubscriptionSharesResponseDTO?
    let isOffline: Bool
}

final class LedgerRepository: Sendable {
    private let apiClient: RecuraAPIClient

    init(apiClient: RecuraAPIClient) {
        self.apiClient = apiClient
    }

    func fetchLedger() async throws -> LedgerRefreshPayload {
        async let dashboard: DashboardDTO = apiClient.send(method: "GET", path: "/api/v1/dashboard")
        async let priceChanges: [PriceChangeSummaryDTO] = (try? await apiClient.send(method: "GET", path: "/api/v1/price-changes")) ?? []
        async let subscriptions: [SubscriptionDTO] = apiClient.send(method: "GET", path: "/api/v1/subscriptions")
        async let categories: [CategoryDTO] = apiClient.send(method: "GET", path: "/api/v1/categories")
        async let paymentMethods: [PaymentMethodDTO] = apiClient.send(method: "GET", path: "/api/v1/payment-methods")
        async let unpaidSettlements: SettlementsListResponseDTO? = try? await apiClient.send(
            method: "GET",
            path: "/api/v1/settlements",
            queryItems: [URLQueryItem(name: "unpaidOnly", value: "true")]
        )

        return try await LedgerRefreshPayload(
            dashboard: dashboard,
            priceChanges: priceChanges,
            subscriptions: subscriptions,
            categories: categories,
            paymentMethods: paymentMethods,
            unpaidSettlements: unpaidSettlements
        )
    }

    func fetchSubscriptionDetail(subscriptionId: String) async -> SubscriptionDetailBundle {
        do {
            async let history: SubscriptionPriceHistoryDTO = apiClient.send(
                method: "GET",
                path: "/api/v1/subscriptions/\(subscriptionId)/price-history"
            )
            async let records: [PaymentRecordDTO] = apiClient.send(
                method: "GET",
                path: "/api/v1/payment-records",
                queryItems: [URLQueryItem(name: "subscriptionId", value: subscriptionId)]
            )
            async let shares: SubscriptionSharesResponseDTO? = try? await apiClient.send(
                method: "GET",
                path: "/api/v1/subscriptions/\(subscriptionId)/shares"
            )
            return try await SubscriptionDetailBundle(
                priceHistory: history,
                paymentRecords: records,
                shares: shares,
                isOffline: false
            )
        } catch let error as APIError where error == .serverUnreachable {
            return SubscriptionDetailBundle(priceHistory: nil, paymentRecords: [], shares: nil, isOffline: true)
        } catch {
            return SubscriptionDetailBundle(priceHistory: nil, paymentRecords: [], shares: nil, isOffline: false)
        }
    }

    func updateSubscriptionStatus(_ sub: SubscriptionDTO, newStatus: String) async throws -> SubscriptionDTO {
        let request = SubscriptionRequestDTO(
            name: sub.name,
            notes: sub.notes,
            icon: sub.icon,
            catalogSlug: sub.catalogSlug,
            categoryId: sub.categoryId,
            paymentMethodId: sub.paymentMethodId,
            status: newStatus,
            amount: sub.amount,
            currency: sub.currency,
            intervalUnit: sub.intervalUnit,
            intervalCount: sub.intervalCount,
            billingAnchorDate: sub.billingAnchorDate,
            trialEndDate: sub.trialEndDate,
            notifyDaysBefore: sub.notifyDaysBefore,
            cancelUrl: sub.cancelUrl,
            promoAmount: sub.promoAmount,
            promoEndsOn: sub.promoEndsOn,
            isUnderReview: newStatus.caseInsensitiveCompare("Cancelled") == .orderedSame ? false : sub.isUnderReview,
            auditIntervalMonths: sub.auditIntervalMonths,
            contractEndDate: sub.contractEndDate,
            noticePeriodDays: sub.noticePeriodDays,
            autoRenewMonths: sub.autoRenewMonths
        )
        return try await apiClient.send(
            method: "PUT",
            path: "/api/v1/subscriptions/\(sub.id)",
            body: request
        )
    }

    func fetchSubscriptionShares(subscriptionId: String) async throws -> SubscriptionSharesResponseDTO {
        try await apiClient.send(
            method: "GET",
            path: "/api/v1/subscriptions/\(subscriptionId)/shares"
        )
    }

    func upsertSubscriptionShares(
        subscriptionId: String,
        request: UpsertSubscriptionSharesRequestDTO
    ) async throws -> SubscriptionSharesResponseDTO {
        try await apiClient.send(
            method: "PUT",
            path: "/api/v1/subscriptions/\(subscriptionId)/shares",
            body: request
        )
    }

    func fetchSettlements(
        subscriptionId: String? = nil,
        unpaidOnly: Bool = false
    ) async throws -> SettlementsListResponseDTO {
        var query: [URLQueryItem] = []
        if let subscriptionId {
            query.append(URLQueryItem(name: "subscriptionId", value: subscriptionId))
        }
        if unpaidOnly {
            query.append(URLQueryItem(name: "unpaidOnly", value: "true"))
        }
        return try await apiClient.send(
            method: "GET",
            path: "/api/v1/settlements",
            queryItems: query
        )
    }

    func updateSettlement(id: String, isPaid: Bool) async throws -> ShareSettlementDTO {
        try await apiClient.send(
            method: "PATCH",
            path: "/api/v1/settlements/\(id)",
            body: UpdateSettlementRequestDTO(isPaid: isPaid)
        )
    }

    func createManualPaymentRecord(_ request: CreateManualPaymentRecordRequestDTO) async throws -> PaymentRecordDTO {
        try await apiClient.send(
            method: "POST",
            path: "/api/v1/payment-records",
            body: request
        )
    }

    func updatePaymentRecord(
        id: String,
        request: UpdatePaymentRecordRequestDTO
    ) async throws -> PaymentRecordDTO {
        try await apiClient.send(
            method: "PUT",
            path: "/api/v1/payment-records/\(id)",
            body: request
        )
    }

    func deleteManualPaymentRecord(id: String) async throws {
        try await apiClient.sendNoContent(
            method: "DELETE",
            path: "/api/v1/payment-records/\(id)"
        )
    }

    func setSubscriptionReview(id: String, isUnderReview: Bool) async throws -> SubscriptionDTO {
        try await apiClient.send(
            method: "POST",
            path: "/api/v1/subscriptions/\(id)/review",
            body: SetSubscriptionReviewRequestDTO(isUnderReview: isUnderReview)
        )
    }

    func confirmSubscriptionUsage(id: String) async throws -> SubscriptionDTO {
        try await apiClient.send(
            method: "POST",
            path: "/api/v1/subscriptions/\(id)/audit-confirm"
        )
    }

    func bulkSetSubscriptionReview(ids: [String], isUnderReview: Bool) async throws -> BulkSubscriptionActionResponseDTO {
        try await apiClient.send(
            method: "POST",
            path: "/api/v1/subscriptions/bulk-review",
            body: BulkSubscriptionReviewRequestDTO(subscriptionIds: ids, isUnderReview: isUnderReview)
        )
    }

    func bulkCancelSubscriptions(ids: [String]) async throws -> BulkSubscriptionActionResponseDTO {
        try await apiClient.send(
            method: "POST",
            path: "/api/v1/subscriptions/bulk-cancel",
            body: BulkSubscriptionCancelRequestDTO(subscriptionIds: ids)
        )
    }

    func deleteSubscription(id: String) async throws {
        try await apiClient.sendNoContent(method: "DELETE", path: "/api/v1/subscriptions/\(id)")
    }

    func fetchCatalog() async throws -> [CatalogServiceDTO] {
        try await apiClient.send(method: "GET", path: "/api/v1/catalog")
    }

    func createSubscription(_ request: SubscriptionRequestDTO) async throws -> SubscriptionDTO {
        try await apiClient.send(method: "POST", path: "/api/v1/subscriptions", body: request)
    }

    func updateSubscription(id: String, request: SubscriptionRequestDTO) async throws -> SubscriptionDTO {
        try await apiClient.send(method: "PUT", path: "/api/v1/subscriptions/\(id)", body: request)
    }

    func fetchCalendar(month: YearMonth) async throws -> CalendarDTO {
        try await apiClient.send(
            method: "GET",
            path: "/api/v1/calendar",
            queryItems: [URLQueryItem(name: "month", value: month.isoString)]
        )
    }

    func fetchForecast(months: Int = 12) async throws -> ForecastDTO {
        try await apiClient.send(
            method: "GET",
            path: "/api/v1/forecast",
            queryItems: [URLQueryItem(name: "months", value: String(months))]
        )
    }

    func getCalendarFeedStatus() async throws -> CalendarFeedStatusDTO {
        try await apiClient.send(method: "GET", path: "/api/v1/calendar/feed")
    }

    func createOrRotateCalendarFeed() async throws -> CalendarFeedCreatedDTO {
        try await apiClient.send(method: "POST", path: "/api/v1/calendar/feed")
    }

    func disableCalendarFeed() async throws {
        try await apiClient.sendNoContent(method: "DELETE", path: "/api/v1/calendar/feed")
    }
}
