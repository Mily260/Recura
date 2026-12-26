import SwiftUI

/// Native Apple typography adapted to Warm Ledger: New York serif for hero spend/brand,
/// SF Pro with tabular lining digits for ledger rows, SF Mono for technical URLs/tokens.
enum RecuraTypography {
    static let heroAmount = Font.system(size: 38, weight: .medium, design: .serif).monospacedDigit()
    static let brandTitle = Font.system(size: 22, weight: .semibold, design: .serif)
    static let screenTitle = Font.system(.title2, design: .serif, weight: .semibold)
    static let sectionHeader = Font.system(.caption, design: .default, weight: .semibold)
    static let moneyPrimary = Font.system(.body, design: .default, weight: .semibold).monospacedDigit()
    static let moneySecondary = Font.system(.subheadline, design: .default, weight: .regular).monospacedDigit()
    static let monoTechnical = Font.system(.footnote, design: .monospaced)
}
