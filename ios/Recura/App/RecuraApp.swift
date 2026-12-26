import SwiftUI

@main
struct RecuraApp: App {
    @AppStorage("recura.themeMode") private var themeModeRaw: String = ThemeMode.system.rawValue
    @AppStorage("recura.privacyMode") private var privacyMode: Bool = false

    private var themeMode: ThemeMode {
        ThemeMode(rawValue: themeModeRaw) ?? .system
    }

    var body: some Scene {
        WindowGroup {
            AppRootView(
                themeMode: Binding(
                    get: { themeMode },
                    set: { themeModeRaw = $0.rawValue }
                ),
                privacyMode: $privacyMode
            )
            .tint(RecuraColors.accent)
            .preferredColorScheme(themeMode.colorScheme)
        }
    }
}
