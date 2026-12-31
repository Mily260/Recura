import Foundation

struct NotificationsBundle: Equatable, Sendable {
    let config: NotificationConfigDTO
    let channels: [NotificationChannelDTO]
}

final class SettingsRepository: Sendable {
    private let apiClient: RecuraAPIClient

    init(apiClient: RecuraAPIClient) {
        self.apiClient = apiClient
    }

    func updateProfile(_ request: UpdateProfileRequestDTO) async throws -> UserProfileDTO {
        try await apiClient.send(method: "PUT", path: "/api/v1/auth/me", body: request)
    }

    func createCategory(_ request: CategoryRequestDTO) async throws -> CategoryDTO {
        try await apiClient.send(method: "POST", path: "/api/v1/categories", body: request)
    }

    func updateCategory(id: String, request: CategoryRequestDTO) async throws -> CategoryDTO {
        try await apiClient.send(method: "PUT", path: "/api/v1/categories/\(id)", body: request)
    }

    func deleteCategory(id: String) async throws {
        try await apiClient.sendNoContent(method: "DELETE", path: "/api/v1/categories/\(id)")
    }

    func createPaymentMethod(_ request: PaymentMethodRequestDTO) async throws -> PaymentMethodDTO {
        try await apiClient.send(method: "POST", path: "/api/v1/payment-methods", body: request)
    }

    func updatePaymentMethod(id: String, request: PaymentMethodRequestDTO) async throws -> PaymentMethodDTO {
        try await apiClient.send(method: "PUT", path: "/api/v1/payment-methods/\(id)", body: request)
    }

    func deletePaymentMethod(id: String) async throws {
        try await apiClient.sendNoContent(method: "DELETE", path: "/api/v1/payment-methods/\(id)")
    }

    func fetchBudgets() async throws -> BudgetSummaryDTO {
        try await apiClient.send(method: "GET", path: "/api/v1/budgets")
    }

    func updateBudgets(_ request: UpdateBudgetsRequestDTO) async throws -> BudgetSummaryDTO {
        try await apiClient.send(method: "PUT", path: "/api/v1/budgets", body: request)
    }

    func loadNotifications() async throws -> NotificationsBundle {
        async let config: NotificationConfigDTO = apiClient.send(method: "GET", path: "/api/v1/notifications/config")
        async let channels: [NotificationChannelDTO] = apiClient.send(method: "GET", path: "/api/v1/notifications/channels")
        return try await NotificationsBundle(config: config, channels: channels)
    }

    func upsertNotificationChannel(_ request: UpsertNotificationChannelRequestDTO) async throws -> NotificationChannelDTO {
        try await apiClient.send(method: "POST", path: "/api/v1/notifications/channels", body: request)
    }

    func updateNotificationChannel(id: String, request: UpdateNotificationChannelRequestDTO) async throws -> NotificationChannelDTO {
        try await apiClient.send(method: "PUT", path: "/api/v1/notifications/channels/\(id)", body: request)
    }

    func deleteNotificationChannel(id: String) async throws {
        try await apiClient.sendNoContent(method: "DELETE", path: "/api/v1/notifications/channels/\(id)")
    }

    func testNotificationChannel(id: String) async throws -> NotificationTestDTO {
        try await apiClient.send(method: "POST", path: "/api/v1/notifications/channels/\(id)/test")
    }

    func loadSummaryPreferences() async throws -> NotificationSummaryPreferencesDTO {
        try await apiClient.send(method: "GET", path: "/api/v1/notifications/summary-preferences")
    }

    func updateSummaryPreferences(_ request: NotificationSummaryPreferencesDTO) async throws -> NotificationSummaryPreferencesDTO {
        try await apiClient.send(
            method: "PUT",
            path: "/api/v1/notifications/summary-preferences",
            body: request
        )
    }

    func loadApiTokens() async throws -> [ApiTokenDTO] {
        try await apiClient.send(method: "GET", path: "/api/v1/auth/tokens")
    }

    func createApiToken(_ request: CreateApiTokenRequestDTO) async throws -> CreateApiTokenResponseDTO {
        try await apiClient.send(method: "POST", path: "/api/v1/auth/tokens", body: request)
    }

    func revokeApiToken(id: String) async throws {
        try await apiClient.sendNoContent(method: "DELETE", path: "/api/v1/auth/tokens/\(id)")
    }

    func loadAdminOidcProviders() async throws -> [AdminOidcProviderDTO] {
        try await apiClient.send(method: "GET", path: "/api/v1/admin/oidc/providers")
    }

    func createAdminOidcProvider(_ request: UpsertOidcProviderRequestDTO) async throws -> AdminOidcProviderDTO {
        try await apiClient.send(method: "POST", path: "/api/v1/admin/oidc/providers", body: request)
    }

    func updateAdminOidcProvider(id: String, request: UpsertOidcProviderRequestDTO) async throws -> AdminOidcProviderDTO {
        try await apiClient.send(method: "PUT", path: "/api/v1/admin/oidc/providers/\(id)", body: request)
    }

    func deleteAdminOidcProvider(id: String) async throws {
        try await apiClient.sendNoContent(method: "DELETE", path: "/api/v1/admin/oidc/providers/\(id)")
    }

    func exportJsonBackup() async throws -> Data {
        try await apiClient.downloadData(path: "/api/v1/data/export/json")
    }

    func exportCsv(dataset: String) async throws -> Data {
        try await apiClient.downloadData(
            path: "/api/v1/data/export/csv",
            queryItems: [URLQueryItem(name: "dataset", value: dataset)]
        )
    }

    func importJsonBackup(wrappedPayload: Data) async throws -> ImportDataResponseDTO {
        try await apiClient.postRawJSON(path: "/api/v1/data/import", rawJSONData: wrappedPayload)
    }
}
