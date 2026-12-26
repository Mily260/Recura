import SwiftUI
import UIKit

/// Warm Ledger semantic palette from docs/BRAND.md (Light: paper & ink, Dark: charcoal & ivory).
enum RecuraColors {
    static let background = adaptive(light: 0xFAF8F4, dark: 0x161513)
    static let surfaceLow = adaptive(light: 0xF5F2EC, dark: 0x1C1A18)
    static let surface = adaptive(light: 0xFFFFFF, dark: 0x1E1C1A)
    static let raised = adaptive(light: 0xEFECE4, dark: 0x24211E)
    static let active = adaptive(light: 0xE7E2D8, dark: 0x2E2A26)

    static let border = adaptive(light: 0xDDD7CB, dark: 0x2F2B27)
    static let borderStrong = adaptive(light: 0xC8C0B1, dark: 0x443E38)

    /// Expense amounts strictly use `text` or `textSecondary` — never green.
    static let text = adaptive(light: 0x1E1D1B, dark: 0xEFE9DE)
    static let textSecondary = adaptive(light: 0x59554E, dark: 0xB5ADA0)
    static let textMuted = adaptive(light: 0x6D675F, dark: 0x948C80)

    static let accent = adaptive(light: 0x047857, dark: 0x4CC38A)
    static let accentSoft = adaptive(light: 0xE6F2ED, dark: 0x163829)

    static let warning = adaptive(light: 0x9A5B00, dark: 0xE5A93C)
    static let warningSoft = adaptive(light: 0xFEF3C7, dark: 0x3A2C12)

    static let danger = adaptive(light: 0xB42318, dark: 0xF07167)
    static let dangerSoft = adaptive(light: 0xFDECEB, dark: 0x3D1C19)

    private static func adaptive(light: UInt32, dark: UInt32) -> Color {
        Color(uiColor: UIColor { traits in
            traits.userInterfaceStyle == .dark ? uiColor(hex: dark) : uiColor(hex: light)
        })
    }

    private static func uiColor(hex: UInt32) -> UIColor {
        UIColor(
            red: CGFloat((hex >> 16) & 0xFF) / 255.0,
            green: CGFloat((hex >> 8) & 0xFF) / 255.0,
            blue: CGFloat(hex & 0xFF) / 255.0,
            alpha: 1.0
        )
    }

    static func fromHex(_ hexString: String?, fallback: Color = accent) -> Color {
        guard let hexString else { return fallback }
        let cleaned = hexString.trimmingCharacters(in: .whitespacesAndNewlines).trimmingCharacters(in: CharacterSet(charactersIn: "#"))
        guard cleaned.count == 6, let value = UInt32(cleaned, radix: 16) else { return fallback }
        return Color(uiColor: uiColor(hex: value))
    }
}

enum ThemeMode: String, CaseIterable, Identifiable, Sendable {
    case system
    case light
    case dark

    var id: String { rawValue }

    var colorScheme: ColorScheme? {
        switch self {
        case .system: nil
        case .light: .light
        case .dark: .dark
        }
    }

    var localizationKey: LocalizedStringKey {
        switch self {
        case .system: "theme_system"
        case .light: "theme_light"
        case .dark: "theme_dark"
        }
    }
}
