import Foundation
import WidgetKit

struct WidgetUpcomingItem: Codable, Equatable, Identifiable, Sendable {
    let subscriptionId: String
    let name: String
    let dueLabel: String
    let formattedAmount: String
    let isUrgent: Bool

    var id: String { "\(subscriptionId)-\(dueLabel)" }
}

struct WidgetSnapshot: Codable, Equatable, Sendable {
    let monthlyFormatted: String
    let yearlyFormatted: String
    let paidFormatted: String
    let remainingFormatted: String
    /// Clamped 0...1 visual progress ratio (UI layout only, not financial math).
    let paidProgress: Double
    let privacyMode: Bool
    let upcoming: [WidgetUpcomingItem]
    let updatedAt: Date
}

enum WidgetSnapshotStore {
    private static let snapshotKey = "recura.widget.snapshot.v1"

    static var appGroupId: String {
        let fromPlist = Bundle.main.object(forInfoDictionaryKey: "RecuraAppGroupID") as? String
        if let fromPlist, !fromPlist.isEmpty, !fromPlist.contains("$(") {
            return fromPlist
        }
        return "group.io.github.mily260.recura"
    }

    static func save(_ snapshot: WidgetSnapshot, suiteName: String? = nil) {
        guard let data = try? JSONEncoder().encode(snapshot) else { return }
        let defaults = resolveDefaults(suiteName: suiteName ?? appGroupId)
        defaults.set(data, forKey: snapshotKey)
        WidgetCenter.shared.reloadAllTimelines()
    }

    static func load(suiteName: String? = nil) -> WidgetSnapshot? {
        let defaults = resolveDefaults(suiteName: suiteName ?? appGroupId)
        guard let data = defaults.data(forKey: snapshotKey) else { return nil }
        return try? JSONDecoder().decode(WidgetSnapshot.self, from: data)
    }

    static func clear(suiteName: String? = nil) {
        let defaults = resolveDefaults(suiteName: suiteName ?? appGroupId)
        defaults.removeObject(forKey: snapshotKey)
        WidgetCenter.shared.reloadAllTimelines()
    }

    private static func resolveDefaults(suiteName: String) -> UserDefaults {
        // shortcut: falls back to standard defaults on free Personal Team without App Group; enable App Group on both targets for device widget sync.
        UserDefaults(suiteName: suiteName) ?? .standard
    }
}
