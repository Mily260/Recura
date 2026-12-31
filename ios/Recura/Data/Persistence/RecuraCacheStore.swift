import Foundation
import SwiftData

@Model
final class CachedLedgerEntry {
    @Attribute(.unique) var key: String
    var payload: Data
    var syncedAt: Date

    init(key: String, payload: Data, syncedAt: Date) {
        self.key = key
        self.payload = payload
        self.syncedAt = syncedAt
    }
}

struct CachedLedgerSnapshot: Sendable {
    let dashboard: DashboardDTO?
    let priceChanges: [PriceChangeSummaryDTO]
    let subscriptions: [SubscriptionDTO]
    let categories: [CategoryDTO]
    let paymentMethods: [PaymentMethodDTO]
    let syncedAt: Date?
}

/// Offline-read SwiftData cache storing versioned JSON snapshots per entity bucket.
@MainActor
final class RecuraCacheStore {
    enum Key {
        static let dashboard = "dashboard"
        static let priceChanges = "priceChanges"
        static let subscriptions = "subscriptions"
        static let categories = "categories"
        static let paymentMethods = "paymentMethods"
        static let userProfile = "userProfile"
    }

    private let container: ModelContainer
    private let context: ModelContext

    init(inMemory: Bool = false) {
        let schema = Schema([CachedLedgerEntry.self])
        let configuration = ModelConfiguration(schema: schema, isStoredInMemoryOnly: inMemory)
        do {
            let modelContainer = try ModelContainer(for: schema, configurations: [configuration])
            self.container = modelContainer
            self.context = ModelContext(modelContainer)
        } catch {
            // Fallback to in-memory cache rather than crashing if local store is corrupted.
            let fallback = ModelConfiguration(schema: schema, isStoredInMemoryOnly: true)
            let modelContainer = try! ModelContainer(for: schema, configurations: [fallback])
            self.container = modelContainer
            self.context = ModelContext(modelContainer)
        }
    }

    func loadSnapshot() -> CachedLedgerSnapshot {
        let dashboardEntry = fetchEntry(for: Key.dashboard)
        let dashboard: DashboardDTO? = dashboardEntry.flatMap { try? JSONDecoder().decode(DashboardDTO.self, from: $0.payload) }
        let priceChanges: [PriceChangeSummaryDTO] = decode(Key.priceChanges) ?? []
        let subscriptions: [SubscriptionDTO] = decode(Key.subscriptions) ?? []
        let categories: [CategoryDTO] = decode(Key.categories) ?? []
        let paymentMethods: [PaymentMethodDTO] = decode(Key.paymentMethods) ?? []

        return CachedLedgerSnapshot(
            dashboard: dashboard,
            priceChanges: priceChanges,
            subscriptions: subscriptions,
            categories: categories,
            paymentMethods: paymentMethods,
            syncedAt: dashboardEntry?.syncedAt
        )
    }

    func saveLedger(
        dashboard: DashboardDTO,
        priceChanges: [PriceChangeSummaryDTO],
        subscriptions: [SubscriptionDTO],
        categories: [CategoryDTO],
        paymentMethods: [PaymentMethodDTO],
        syncedAt: Date = Date()
    ) {
        upsert(key: Key.dashboard, value: dashboard, syncedAt: syncedAt)
        upsert(key: Key.priceChanges, value: priceChanges, syncedAt: syncedAt)
        upsert(key: Key.subscriptions, value: subscriptions, syncedAt: syncedAt)
        upsert(key: Key.categories, value: categories, syncedAt: syncedAt)
        upsert(key: Key.paymentMethods, value: paymentMethods, syncedAt: syncedAt)
        try? context.save()
    }

    func save<T: Encodable>(key: String, value: T, syncedAt: Date = Date()) {
        upsert(key: key, value: value, syncedAt: syncedAt)
        try? context.save()
    }

    func decode<T: Decodable>(_ key: String) -> T? {
        guard let entry = fetchEntry(for: key) else { return nil }
        return try? JSONDecoder().decode(T.self, from: entry.payload)
    }

    func clearAll() {
        try? context.delete(model: CachedLedgerEntry.self)
        try? context.save()
    }

    private func fetchEntry(for key: String) -> CachedLedgerEntry? {
        let predicate = #Predicate<CachedLedgerEntry> { $0.key == key }
        var descriptor = FetchDescriptor<CachedLedgerEntry>(predicate: predicate)
        descriptor.fetchLimit = 1
        return try? context.fetch(descriptor).first
    }

    private func upsert<T: Encodable>(key: String, value: T, syncedAt: Date) {
        guard let data = try? JSONEncoder().encode(value) else { return }
        if let existing = fetchEntry(for: key) {
            existing.payload = data
            existing.syncedAt = syncedAt
        } else {
            context.insert(CachedLedgerEntry(key: key, payload: data, syncedAt: syncedAt))
        }
    }
}
