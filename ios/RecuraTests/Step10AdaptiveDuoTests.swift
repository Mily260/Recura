import Testing
@testable import Recura

struct Step10AdaptiveDuoTests {
    @Test func preservesOpenSubscriptionAcrossFoldAndUnfoldTransitions() {
        var state = AdaptiveNavigationState()

        // User opens Netflix on compact (folded Cover) screen.
        state.selectSubscription("sub-netflix", isRegular: false)
        #expect(state.subscriptionsPath == ["sub-netflix"])
        #expect(state.selectedSubscriptionId == "sub-netflix")

        // User unfolds iPhone Duo -> stays selected in Master-Detail right pane.
        state.syncForSizeClassChange(isRegular: true)
        #expect(state.selectedSubscriptionId == "sub-netflix")

        // User taps Spotify in Master-Detail right pane.
        state.selectSubscription("sub-spotify", isRegular: true)
        #expect(state.selectedSubscriptionId == "sub-spotify")

        // User folds iPhone Duo back -> Spotify stays pushed in compact NavigationStack.
        state.syncForSizeClassChange(isRegular: false)
        #expect(state.subscriptionsPath == ["sub-spotify"])

        // Deleting currently open subscription clears both selection and stack.
        state.handleSubscriptionDeleted("sub-spotify")
        #expect(state.selectedSubscriptionId == nil)
        #expect(state.subscriptionsPath.isEmpty)
    }

    @Test func settingsDefaultsToProfileWhenUnfoldedWithoutForcingCompactPushOnFold() {
        var state = AdaptiveNavigationState()

        // Unfolding without explicit choice shows Profile on right pane.
        state.syncForSizeClassChange(isRegular: true)
        #expect(state.selectedSettingsDestination == .profile)
        #expect(state.hasExplicitSettingsSelection == false)

        // Folding back stays on Settings Hub (does not push Profile unexpectedly).
        state.syncForSizeClassChange(isRegular: false)
        #expect(state.settingsPath.isEmpty)

        // Explicitly choosing Notifications in unfolded mode preserves it when folded.
        state.syncForSizeClassChange(isRegular: true)
        state.selectSettings(.notifications, isRegular: true)
        state.syncForSizeClassChange(isRegular: false)
        #expect(state.settingsPath == [.notifications])
    }
}
