import Foundation

/// Exact decimal wrapper for financial amounts and exchange rates (never passes through Double).
struct DecimalNumber: Hashable, Comparable, Codable, Sendable {
    let value: Decimal

    init(_ value: Decimal) {
        self.value = value
    }

    init?(string: String) {
        let normalized = string.trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: ",", with: ".")
        guard !normalized.isEmpty,
              let parsed = Decimal(string: normalized, locale: Locale(identifier: "en_US_POSIX")),
              !parsed.isNaN
        else {
            return nil
        }
        self.value = parsed
    }

    init(from decoder: Decoder) throws {
        let container = try decoder.singleValueContainer()
        if let stringValue = try? container.decode(String.self),
           let parsed = DecimalNumber(string: stringValue) {
            self = parsed
            return
        }
        let decimalValue = try container.decode(Decimal.self)
        guard !decimalValue.isNaN else {
            throw DecodingError.dataCorruptedError(in: container, debugDescription: "NaN decimal value")
        }
        self.value = decimalValue
    }

    func encode(to encoder: Encoder) throws {
        var container = encoder.singleValueContainer()
        try container.encode(value)
    }

    static func < (lhs: DecimalNumber, rhs: DecimalNumber) -> Bool {
        lhs.value < rhs.value
    }
}

enum MoneyFormatter {
    static func format(_ amount: Decimal, currencyCode: String, locale: Locale = .current) -> String {
        let normalizedCode = currencyCode.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        let formatter = NumberFormatter()
        formatter.numberStyle = .currency
        formatter.locale = locale
        formatter.currencyCode = normalizedCode.isEmpty ? "PLN" : normalizedCode
        formatter.minimumFractionDigits = 2
        formatter.maximumFractionDigits = 2
        if let formatted = formatter.string(from: NSDecimalNumber(decimal: amount)) {
            return formatted
        }
        return "\(amount) \(normalizedCode)"
    }
}
