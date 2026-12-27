import Foundation

/// Preserves open subscription / settings selection across compact <-> regular transitions (iPhone Duo fold/unfold).
struct AdaptiveNavigationState: Equatable, Sendable {
    var selectedSubscriptionId: String? = nil
    var subscriptionsPath: [String] = []

    var selectedSettingsDestination: SettingsDestination? = nil
    var settingsPath: [SettingsDestination] = []
    /// Tracks whether the user explicitly chose a settings screen (vs auto-defaulting to Profile in wide layout).
    var hasExplicitSettingsSelection: Bool = false

    mutating func selectSubscription(_ id: String?, isRegular: Bool) {
        selectedSubscriptionId = id
        if !isRegular {
            subscriptionsPath = id.map { [$0] } ?? []
        }
    }

    mutating func selectSettings(_ destination: SettingsDestination?, isRegular: Bool) {
        selectedSettingsDestination = destination
        hasExplicitSettingsSelection = (destination != nil)
        if !isRegular {
            settingsPath = destination.map { [$0] } ?? []
        }
    }

    mutating func syncForSizeClassChange(isRegular: Bool) {
        if isRegular {
            if let topSub = subscriptionsPath.last {
                selectedSubscriptionId = topSub
            }
            if let topSettings = settingsPath.last {
                selectedSettingsDestination = topSettings
                hasExplicitSettingsSelection = true
            } else if selectedSettingsDestination == nil {
                selectedSettingsDestination = .profile
            }
        } else {
            subscriptionsPath = selectedSubscriptionId.map { [$0] } ?? []
            if hasExplicitSettingsSelection, let dest = selectedSettingsDestination {
                settingsPath = [dest]
            } else {
                settingsPath = []
            }
        }
    }

    mutating func handleSubscriptionDeleted(_ id: String) {
        if selectedSubscriptionId == id {
            selectedSubscriptionId = nil
        }
        subscriptionsPath.removeAll { $0 == id }
    }
}
