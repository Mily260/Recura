import Foundation

final class AnalyticsRepository: Sendable {
    private let apiClient: RecuraAPIClient

    init(apiClient: RecuraAPIClient) {
        self.apiClient = apiClient
    }

    func computeWhatIf(subscriptionIds: [String]) async throws -> WhatIfResponseDTO {
        try await apiClient.send(
            method: "POST",
            path: "/api/v1/analytics/what-if",
            body: WhatIfRequestDTO(subscriptionIds: subscriptionIds)
        )
    }

    func fetchMonthlyWrapped(year: Int, month: Int) async throws -> MonthlyWrappedResponseDTO {
        try await apiClient.send(
            method: "GET",
            path: "/api/v1/analytics/wrapped/monthly",
            queryItems: [
                URLQueryItem(name: "year", value: String(year)),
                URLQueryItem(name: "month", value: String(month)),
            ]
        )
    }

    func fetchYearlyWrapped(year: Int) async throws -> YearlyWrappedResponseDTO {
        try await apiClient.send(
            method: "GET",
            path: "/api/v1/analytics/wrapped/yearly",
            queryItems: [URLQueryItem(name: "year", value: String(year))]
        )
    }

    func sendWrapped(kind: WrappedPeriodKind, year: Int, month: Int?) async throws -> SendWrappedResponseDTO {
        try await apiClient.send(
            method: "POST",
            path: "/api/v1/analytics/wrapped/send",
            body: SendWrappedRequestDTO(kind: kind, year: year, month: kind == .monthly ? month : nil)
        )
    }
}
