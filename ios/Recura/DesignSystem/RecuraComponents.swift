import SwiftUI
import UIKit

enum CatalogIconKey {
    /// Normalizes a backend icon identifier (`"spotify.svg"`, `"catalog/icons/spotify.svg"`, or `"spotify"`)
    /// into its bundled Asset Catalog image name (`"catalog-spotify"`).
    static func resolve(_ raw: String?) -> String? {
        guard let raw else { return nil }
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty, !trimmed.contains("..") else { return nil }

        let filename = trimmed.split(separator: "/").last.map(String.init) ?? trimmed
        let stem = filename.lowercased().hasSuffix(".svg")
            ? String(filename.dropLast(4))
            : filename
        let slug = stem.lowercased()
        guard !slug.isEmpty, slug.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-") }) else {
            return nil
        }
        return "catalog-\(slug)"
    }
}

enum MoneyMasker {
    static let placeholder = "••••"

    static func display(_ formattedAmount: String, isPrivate: Bool) -> String {
        isPrivate ? placeholder : formattedAmount
    }
}

/// Renders a monetary figure in neutral Warm Ledger ink/ivory with tabular digits and Privacy Mode support.
struct MaskedMoneyText: View {
    let formattedAmount: String
    let isPrivate: Bool
    var font: Font = RecuraTypography.moneyPrimary
    var color: Color = RecuraColors.text

    var body: some View {
        Text(MoneyMasker.display(formattedAmount, isPrivate: isPrivate))
            .font(font)
            .foregroundStyle(color)
            .accessibilityLabel(isPrivate ? Text("accessibility_amount_hidden") : Text(formattedAmount))
    }
}

struct ServiceIconView: View {
    let icon: String?
    let fallbackName: String
    var size: CGFloat = 36

    var body: some View {
        ZStack {
            RoundedRectangle(cornerRadius: size * 0.25, style: .continuous)
                .fill(RecuraColors.surfaceLow)
                .overlay(
                    RoundedRectangle(cornerRadius: size * 0.25, style: .continuous)
                        .stroke(RecuraColors.border, lineWidth: 1)
                )

            if let assetName = CatalogIconKey.resolve(icon), UIImage(named: assetName) != nil {
                Image(assetName)
                    .resizable()
                    .scaledToFit()
                    .padding(size * 0.18)
            } else {
                Text(monogram)
                    .font(.system(size: size * 0.42, weight: .semibold, design: .serif))
                    .foregroundStyle(RecuraColors.textSecondary)
            }
        }
        .frame(width: size, height: size)
        .accessibilityHidden(true)
    }

    private var monogram: String {
        let letter = fallbackName.trimmingCharacters(in: .whitespacesAndNewlines).first
        return letter.map { String($0).uppercased() } ?? "R"
    }
}

struct StatusPill: View {
    enum Tone {
        case neutral
        case accent
        case warning
        case danger

        var foreground: Color {
            switch self {
            case .neutral: RecuraColors.textSecondary
            case .accent: RecuraColors.accent
            case .warning: RecuraColors.warning
            case .danger: RecuraColors.danger
            }
        }

        var background: Color {
            switch self {
            case .neutral: RecuraColors.raised
            case .accent: RecuraColors.accentSoft
            case .warning: RecuraColors.warningSoft
            case .danger: RecuraColors.dangerSoft
            }
        }
    }

    let text: LocalizedStringKey
    var tone: Tone = .neutral

    var body: some View {
        Text(text)
            .font(.caption.weight(.medium))
            .foregroundStyle(tone.foreground)
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .background(tone.background, in: Capsule())
    }
}

struct HairlineDivider: View {
    var body: some View {
        Rectangle()
            .fill(RecuraColors.border)
            .frame(height: 1)
    }
}

struct RecuraMonogramBadge: View {
    var size: CGFloat = 28

    var body: some View {
        ZStack {
            RoundedRectangle(cornerRadius: size * 0.28, style: .continuous)
                .fill(RecuraColors.accentSoft)
                .overlay(
                    RoundedRectangle(cornerRadius: size * 0.28, style: .continuous)
                        .stroke(RecuraColors.accent.opacity(0.45), lineWidth: 1)
                )
            Image("RecuraMark")
                .resizable()
                .scaledToFit()
                .foregroundStyle(RecuraColors.accent)
                .padding(size * 0.2)
        }
        .frame(width: size, height: size)
        .accessibilityLabel(Text("cd_brand_logo"))
    }
}
