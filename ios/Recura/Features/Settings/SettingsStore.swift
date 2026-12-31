import Foundation
import Observation

@Observable
@MainActor
final class SettingsStore {
    private(set) var notificationConfig = NotificationConfigDTO()
    private(set) var notificationChannels: [NotificationChannelDTO] = []
    private(set) var summaryPreferences: NotificationSummaryPreferencesDTO?
    private(set) var summaryPreferencesLoadFailed = false
    private(set) var isSavingSummaryPreferences = false
    private(set) var apiTokens: [ApiTokenDTO] = []
    private(set) var newlyCreatedTokenPlaintext: String?
    private(set) var oidcProviders: [AdminOidcProviderDTO] = []
    private(set) var lastImportResult: ImportDataResponseDTO?
    private(set) var budgetSummary: BudgetSummaryDTO?

    private(set) var isBusy = false
    private(set) var errorMessage: String?
    private(set) var statusMessage: String?

    private let repository: SettingsRepository
    private let ledgerStore: LedgerStore

    init(apiClient: RecuraAPIClient, ledgerStore: LedgerStore) {
        self.repository = SettingsRepository(apiClient: apiClient)
        self.ledgerStore = ledgerStore
    }

    func clearMessages() {
        errorMessage = nil
        statusMessage = nil
    }

    func saveProfile(_ request: UpdateProfileRequestDTO) async -> UserProfileDTO? {
        await runTask {
            let updated = try await repository.updateProfile(request)
            await ledgerStore.refreshAll()
            statusMessage = String(localized: "settings_saved_feedback")
            return updated
        }
    }

    func saveCategory(id: String?, request: CategoryRequestDTO) async -> Bool {
        let result: CategoryDTO? = await runTask {
            let saved = if let id {
                try await repository.updateCategory(id: id, request: request)
            } else {
                try await repository.createCategory(request)
            }
            await ledgerStore.refreshAll()
            return saved
        }
        return result != nil
    }

    func deleteCategory(id: String) async {
        await runVoidTask {
            try await repository.deleteCategory(id: id)
            await ledgerStore.refreshAll()
        }
    }

    func savePaymentMethod(id: String?, request: PaymentMethodRequestDTO) async -> Bool {
        let result: PaymentMethodDTO? = await runTask {
            let saved = if let id {
                try await repository.updatePaymentMethod(id: id, request: request)
            } else {
                try await repository.createPaymentMethod(request)
            }
            await ledgerStore.refreshAll()
            return saved
        }
        return result != nil
    }

    func deletePaymentMethod(id: String) async {
        await runVoidTask {
            try await repository.deletePaymentMethod(id: id)
            await ledgerStore.refreshAll()
        }
    }

    func loadBudgets() async {
        await runVoidTask {
            budgetSummary = try await repository.fetchBudgets()
        }
    }

    func saveBudgets(
        overallMonthlyLimit: Decimal?,
        categoryLimits: [CategoryBudgetLimitInputDTO]
    ) async -> Bool {
        let saved: BudgetSummaryDTO? = await runTask {
            let request = UpdateBudgetsRequestDTO(
                overallMonthlyLimit: overallMonthlyLimit.map { DecimalNumber($0) },
                categoryLimits: categoryLimits
            )
            let updated = try await repository.updateBudgets(request)
            budgetSummary = updated
            await ledgerStore.refreshAll()
            statusMessage = String(localized: "settings_saved_feedback")
            return updated
        }
        return saved != nil
    }

    func loadNotifications() async {
        isBusy = true
        errorMessage = nil
        statusMessage = nil
        summaryPreferencesLoadFailed = false
        defer { isBusy = false }

        do {
            let bundle = try await repository.loadNotifications()
            notificationConfig = bundle.config
            notificationChannels = bundle.channels
        } catch let error as APIError {
            errorMessage = mapError(error)
        } catch {
            errorMessage = String(localized: "offline_banner_message")
        }

        do {
            summaryPreferences = try await repository.loadSummaryPreferences()
        } catch {
            summaryPreferences = nil
            summaryPreferencesLoadFailed = true
        }
    }

    func updateSummaryPreferences(monthly: Bool, yearly: Bool) async {
        guard let previous = summaryPreferences else { return }
        let updated = NotificationSummaryPreferencesDTO(
            monthlySummaryEnabled: monthly,
            yearlySummaryEnabled: yearly
        )
        summaryPreferences = updated
        isSavingSummaryPreferences = true
        errorMessage = nil
        statusMessage = nil
        defer { isSavingSummaryPreferences = false }

        do {
            summaryPreferences = try await repository.updateSummaryPreferences(updated)
            summaryPreferencesLoadFailed = false
            statusMessage = String(localized: "settings_saved_feedback")
        } catch let error as APIError {
            summaryPreferences = previous
            errorMessage = mapError(error)
        } catch {
            summaryPreferences = previous
            errorMessage = String(localized: "offline_banner_message")
        }
    }

    func saveNotificationChannel(
        editingId: String?,
        type: String,
        isEnabled: Bool,
        configJson: String?
    ) async -> Bool {
        let saved: NotificationChannelDTO? = await runTask {
            let channel: NotificationChannelDTO
            if let editingId {
                channel = try await repository.updateNotificationChannel(
                    id: editingId,
                    request: UpdateNotificationChannelRequestDTO(isEnabled: isEnabled, configJson: configJson)
                )
            } else {
                channel = try await repository.upsertNotificationChannel(
                    UpsertNotificationChannelRequestDTO(type: type, isEnabled: isEnabled, configJson: configJson)
                )
            }
            let bundle = try await repository.loadNotifications()
            notificationConfig = bundle.config
            notificationChannels = bundle.channels
            return channel
        }
        return saved != nil
    }

    func deleteNotificationChannel(id: String) async {
        await runVoidTask {
            try await repository.deleteNotificationChannel(id: id)
            notificationChannels.removeAll { $0.id == id }
        }
    }

    func testNotificationChannel(id: String) async {
        await runVoidTask {
            let res = try await repository.testNotificationChannel(id: id)
            if res.success {
                statusMessage = String(localized: "notifications_test_success")
            } else {
                errorMessage = res.errorMessage ?? String(localized: "notifications_test_failed")
            }
        }
    }

    func loadApiTokens() async {
        await runVoidTask {
            apiTokens = try await repository.loadApiTokens()
        }
    }

    func createApiToken(_ request: CreateApiTokenRequestDTO) async -> Bool {
        let created: CreateApiTokenResponseDTO? = await runTask {
            let resp = try await repository.createApiToken(request)
            newlyCreatedTokenPlaintext = resp.plaintextToken
            apiTokens = try await repository.loadApiTokens()
            return resp
        }
        return created != nil
    }

    func dismissPlaintextToken() {
        newlyCreatedTokenPlaintext = nil
    }

    func revokeApiToken(id: String) async {
        await runVoidTask {
            try await repository.revokeApiToken(id: id)
            apiTokens.removeAll { $0.id == id }
        }
    }

    func loadAdminOidcProviders() async {
        await runVoidTask {
            oidcProviders = try await repository.loadAdminOidcProviders()
        }
    }

    func saveAdminOidcProvider(id: String?, request: UpsertOidcProviderRequestDTO) async -> Bool {
        let saved: AdminOidcProviderDTO? = await runTask {
            let provider = if let id {
                try await repository.updateAdminOidcProvider(id: id, request: request)
            } else {
                try await repository.createAdminOidcProvider(request)
            }
            oidcProviders = try await repository.loadAdminOidcProviders()
            return provider
        }
        return saved != nil
    }

    func deleteAdminOidcProvider(id: String) async {
        await runVoidTask {
            try await repository.deleteAdminOidcProvider(id: id)
            oidcProviders.removeAll { $0.id == id }
        }
    }

    func exportJsonBackup() async -> Data? {
        await runTask { try await repository.exportJsonBackup() }
    }

    func exportCsv(dataset: String) async -> Data? {
        await runTask { try await repository.exportCsv(dataset: dataset) }
    }

    func importJsonBackup(rawFileData: Data, mode: String) async {
        guard let wrapped = SettingsValidators.wrapImportBackupJson(rawDocumentData: rawFileData, mode: mode) else {
            errorMessage = String(localized: "data_import_invalid_json")
            return
        }
        await runVoidTask {
            let result = try await repository.importJsonBackup(wrappedPayload: wrapped)
            lastImportResult = result
            await ledgerStore.refreshAll()
        }
    }

    private func runTask<T>(_ block: () async throws -> T) async -> T? {
        isBusy = true
        errorMessage = nil
        statusMessage = nil
        defer { isBusy = false }
        do {
            return try await block()
        } catch let error as APIError {
            errorMessage = mapError(error)
            return nil
        } catch {
            errorMessage = String(localized: "offline_banner_message")
            return nil
        }
    }

    private func runVoidTask(_ block: () async throws -> Void) async {
        _ = await runTask {
            try await block()
            return true
        }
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
