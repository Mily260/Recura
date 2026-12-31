import Foundation
import SwiftUI

struct YearMonth: Hashable, Comparable, Sendable {
    let year: Int
    let month: Int

    init?(year: Int, month: Int) {
        guard (1...9999).contains(year), (1...12).contains(month) else { return nil }
        self.year = year
        self.month = month
    }

    init?(isoString: String) {
        let parts = isoString.trimmingCharacters(in: .whitespacesAndNewlines).split(separator: "-")
        guard parts.count == 2, parts[0].count == 4, parts[1].count == 2,
              let y = Int(parts[0]), let m = Int(parts[1])
        else { return nil }
        self.init(year: y, month: m)
    }

    static func current(in timeZone: TimeZone = .current) -> YearMonth {
        let today = CalendarDate.today(in: timeZone)
        return YearMonth(year: today.year, month: today.month)!
    }

    var isoString: String {
        String(format: "%04d-%02d", year, month)
    }

    func previous() -> YearMonth {
        if month == 1 {
            return YearMonth(year: max(1, year - 1), month: 12)!
        }
        return YearMonth(year: year, month: month - 1)!
    }

    func next() -> YearMonth {
        if month == 12 {
            return YearMonth(year: min(9999, year + 1), month: 1)!
        }
        return YearMonth(year: year, month: month + 1)!
    }

    var daysInMonth: Int {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(secondsFromGMT: 0) ?? .gmt
        guard let date = cal.date(from: DateComponents(year: year, month: month, day: 1)),
              let range = cal.range(of: .day, in: .month, for: date)
        else { return 30 }
        return range.count
    }

    /// 0-based leading empty cells for a Monday-first 7-column calendar grid (Mon = 0 ... Sun = 6).
    var leadingMondayOffset: Int {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(secondsFromGMT: 0) ?? .gmt
        guard let date = cal.date(from: DateComponents(year: year, month: month, day: 1)) else { return 0 }
        let weekday = cal.component(.weekday, from: date) // Sun=1, Mon=2, ..., Sat=7
        return (weekday + 5) % 7
    }

    func localizedTitle(locale: Locale = .current) -> String {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(secondsFromGMT: 0) ?? .gmt
        guard let date = cal.date(from: DateComponents(year: year, month: month, day: 1)) else {
            return isoString
        }
        let formatter = DateFormatter()
        formatter.locale = locale
        formatter.timeZone = cal.timeZone
        formatter.setLocalizedDateFormatFromTemplate("LLLL yyyy")
        return formatter.string(from: date).capitalized(with: locale)
    }

    func shortMonthLabel(locale: Locale = .current) -> String {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = TimeZone(secondsFromGMT: 0) ?? .gmt
        guard let date = cal.date(from: DateComponents(year: year, month: month, day: 1)) else {
            return isoString
        }
        let formatter = DateFormatter()
        formatter.locale = locale
        formatter.timeZone = cal.timeZone
        formatter.setLocalizedDateFormatFromTemplate("LLL")
        return formatter.string(from: date)
    }

    static func < (lhs: YearMonth, rhs: YearMonth) -> Bool {
        lhs.year != rhs.year ? lhs.year < rhs.year : lhs.month < rhs.month
    }
}

struct SubscriptionFormDraft: Equatable, Sendable {
    var name: String = ""
    var notes: String = ""
    var icon: String? = nil
    var catalogSlug: String? = nil
    var categoryId: String? = nil
    var paymentMethodId: String? = nil
    var status: String = "Active"
    var amountInput: String = ""
    var currency: String = "PLN"
    var intervalUnit: String = "Month"
    var intervalCountInput: String = "1"
    var billingAnchorDate: CalendarDate = .today()
    var trialEndDate: CalendarDate? = nil
    var notifyDaysBeforeInput: String = "3"
    var cancelUrl: String = ""
    var promoEnabled: Bool = false
    var promoAmountInput: String = ""
    var promoEndsOn: CalendarDate? = nil
    var isUnderReview: Bool = false
    var auditIntervalMonths: Int? = nil
    var contractEndDate: CalendarDate? = nil
    var noticePeriodDaysInput: String = ""
    var autoRenewMonthsInput: String = ""
}

enum SubscriptionFormError: Equatable, Sendable {
    case nameRequired
    case invalidAmount
    case invalidCurrency
    case invalidIntervalCount
    case invalidBillingDate
    case trialEndDateRequired
    case invalidTrialEndDate
    case invalidNotifyDays
    case invalidCancelUrl
    case invalidPromoAmount
    case promoEndDateRequired
    case invalidPromoEndDate
    case invalidAuditInterval
    case contractEndDateRequired
    case invalidContractEndDate
    case invalidNoticePeriodDays
    case invalidAutoRenewMonths

    var localizationKey: LocalizedStringKey {
        switch self {
        case .nameRequired: "form_error_name_required"
        case .invalidAmount: "form_error_invalid_amount"
        case .invalidCurrency: "form_error_invalid_currency"
        case .invalidIntervalCount: "form_error_invalid_interval"
        case .invalidBillingDate: "form_error_invalid_date"
        case .trialEndDateRequired: "form_error_trial_end_required"
        case .invalidTrialEndDate: "form_error_invalid_date"
        case .invalidNotifyDays: "form_error_invalid_notify_days"
        case .invalidCancelUrl: "form_error_invalid_cancel_url"
        case .invalidPromoAmount: "form_error_invalid_promo_amount"
        case .promoEndDateRequired: "form_error_promo_end_required"
        case .invalidPromoEndDate: "form_error_invalid_date"
        case .invalidAuditInterval: "form_error_invalid_audit_interval"
        case .contractEndDateRequired: "form_error_contract_end_required"
        case .invalidContractEndDate: "form_error_invalid_date"
        case .invalidNoticePeriodDays: "form_error_invalid_notice_period"
        case .invalidAutoRenewMonths: "form_error_invalid_auto_renew"
        }
    }
}

enum SubscriptionFormValidationResult: Equatable, Sendable {
    case valid(SubscriptionRequestDTO)
    case invalid(SubscriptionFormError)
}

enum SubscriptionFormValidator {
    private static let minDate = CalendarDate(year: 1970, month: 1, day: 1)!
    private static let maxDate = CalendarDate(year: 2100, month: 12, day: 31)!
    private static let maxAmount = Decimal(string: "9999999999.99", locale: Locale(identifier: "en_US_POSIX"))!

    static func parseMoney(_ raw: String) -> Decimal? {
        let normalized = raw
            .trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: " ", with: "")
            .replacingOccurrences(of: ",", with: ".")
        guard !normalized.isEmpty else { return nil }
        // Reject scientific notation or multiple dots.
        let allowed = CharacterSet(charactersIn: "0123456789.")
        guard normalized.unicodeScalars.allSatisfy({ allowed.contains($0) }),
              normalized.filter({ $0 == "." }).count <= 1
        else { return nil }

        if let dotIndex = normalized.firstIndex(of: ".") {
            let fraction = normalized[normalized.index(after: dotIndex)...]
            if fraction.count > 2 { return nil }
        }

        guard let value = Decimal(string: normalized, locale: Locale(identifier: "en_US_POSIX")),
              !value.isNaN,
              value >= 0,
              value <= maxAmount
        else {
            return nil
        }
        return value
    }

    static func isAllowedDate(_ date: CalendarDate) -> Bool {
        date >= minDate && date <= maxDate
    }

    static func maxIntervalCount(unit: String) -> Int {
        switch unit.lowercased() {
        case "day": 3650
        case "week": 520
        case "month": 120
        case "year": 100
        default: 0
        }
    }

    static func validate(_ draft: SubscriptionFormDraft) -> SubscriptionFormValidationResult {
        let name = draft.name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !name.isEmpty, name.count <= 150 else {
            return .invalid(.nameRequired)
        }

        guard let amount = parseMoney(draft.amountInput) else {
            return .invalid(.invalidAmount)
        }

        let currency = draft.currency.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        guard currency.count == 3, currency.allSatisfy({ $0.isASCII && $0.isLetter }) else {
            return .invalid(.invalidCurrency)
        }

        let maxInterval = maxIntervalCount(unit: draft.intervalUnit)
        guard let intervalCount = Int(draft.intervalCountInput.trimmingCharacters(in: .whitespacesAndNewlines)),
              intervalCount > 0,
              intervalCount <= maxInterval
        else {
            return .invalid(.invalidIntervalCount)
        }

        guard isAllowedDate(draft.billingAnchorDate) else {
            return .invalid(.invalidBillingDate)
        }

        let isTrial = draft.status.caseInsensitiveCompare("Trial") == .orderedSame
        if isTrial && draft.trialEndDate == nil {
            return .invalid(.trialEndDateRequired)
        }
        if let trialEnd = draft.trialEndDate, !isAllowedDate(trialEnd) {
            return .invalid(.invalidTrialEndDate)
        }

        guard let notifyDays = Int(draft.notifyDaysBeforeInput.trimmingCharacters(in: .whitespacesAndNewlines)),
              (0...365).contains(notifyDays)
        else {
            return .invalid(.invalidNotifyDays)
        }

        let trimmedCancel = draft.cancelUrl.trimmingCharacters(in: .whitespacesAndNewlines)
        let cancelUrl: String? = trimmedCancel.isEmpty ? nil : trimmedCancel
        if let cancelUrl, !isValidHttpUrl(cancelUrl) {
            return .invalid(.invalidCancelUrl)
        }

        var promoAmount: DecimalNumber? = nil
        var promoEndsOn: CalendarDate? = nil
        if draft.promoEnabled {
            guard let parsedPromo = parseMoney(draft.promoAmountInput) else {
                return .invalid(.invalidPromoAmount)
            }
            guard let end = draft.promoEndsOn else {
                return .invalid(.promoEndDateRequired)
            }
            guard isAllowedDate(end) else {
                return .invalid(.invalidPromoEndDate)
            }
            promoAmount = DecimalNumber(parsedPromo)
            promoEndsOn = end
        }

        if let auditMonths = draft.auditIntervalMonths, !(1...24).contains(auditMonths) {
            return .invalid(.invalidAuditInterval)
        }

        if let contractEnd = draft.contractEndDate, !isAllowedDate(contractEnd) {
            return .invalid(.invalidContractEndDate)
        }

        let trimmedNotice = draft.noticePeriodDaysInput.trimmingCharacters(in: .whitespacesAndNewlines)
        let noticePeriodDays: Int?
        if trimmedNotice.isEmpty {
            noticePeriodDays = nil
        } else if let parsed = Int(trimmedNotice), (0...365).contains(parsed) {
            noticePeriodDays = parsed
        } else {
            return .invalid(.invalidNoticePeriodDays)
        }

        let trimmedAutoRenew = draft.autoRenewMonthsInput.trimmingCharacters(in: .whitespacesAndNewlines)
        let autoRenewMonths: Int?
        if trimmedAutoRenew.isEmpty {
            autoRenewMonths = nil
        } else if let parsed = Int(trimmedAutoRenew), (1...120).contains(parsed) {
            autoRenewMonths = parsed
        } else {
            return .invalid(.invalidAutoRenewMonths)
        }

        if (noticePeriodDays != nil || autoRenewMonths != nil), draft.contractEndDate == nil {
            return .invalid(.contractEndDateRequired)
        }

        let isCancelled = draft.status.caseInsensitiveCompare("Cancelled") == .orderedSame
        let trimmedNotes = draft.notes.trimmingCharacters(in: .whitespacesAndNewlines)
        let notes: String? = trimmedNotes.isEmpty ? nil : String(trimmedNotes.prefix(2000))
        let icon = draft.icon?.trimmingCharacters(in: .whitespacesAndNewlines)
        let slug = draft.catalogSlug?.trimmingCharacters(in: .whitespacesAndNewlines)

        return .valid(
            SubscriptionRequestDTO(
                name: name,
                notes: notes,
                icon: (icon?.isEmpty == false) ? icon : nil,
                catalogSlug: (slug?.isEmpty == false) ? slug : nil,
                categoryId: draft.categoryId,
                paymentMethodId: draft.paymentMethodId,
                status: draft.status,
                amount: DecimalNumber(amount),
                currency: currency,
                intervalUnit: draft.intervalUnit,
                intervalCount: intervalCount,
                billingAnchorDate: draft.billingAnchorDate,
                trialEndDate: isTrial ? draft.trialEndDate : nil,
                notifyDaysBefore: notifyDays,
                cancelUrl: cancelUrl,
                promoAmount: promoAmount,
                promoEndsOn: promoEndsOn,
                isUnderReview: isCancelled ? false : draft.isUnderReview,
                auditIntervalMonths: draft.auditIntervalMonths,
                contractEndDate: draft.contractEndDate,
                noticePeriodDays: noticePeriodDays,
                autoRenewMonths: autoRenewMonths
            )
        )
    }

    static func filterCatalog(_ services: [CatalogServiceDTO], query: String) -> [CatalogServiceDTO] {
        let q = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !q.isEmpty else { return services }
        return services.filter { svc in
            svc.name.localizedCaseInsensitiveContains(q)
                || svc.slug.localizedCaseInsensitiveContains(q)
                || svc.category.localizedCaseInsensitiveContains(q)
                || svc.aliases.contains(where: { $0.localizedCaseInsensitiveContains(q) })
        }
    }

    static func matchCategoryId(catalogCategory: String, categories: [CategoryDTO]) -> String? {
        let needle = catalogCategory.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !needle.isEmpty else { return nil }
        return categories.first(where: { $0.name.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() == needle })?.id
            ?? categories.first(where: { $0.name.trimmingCharacters(in: .whitespacesAndNewlines).lowercased().contains(needle) })?.id
    }

    static func resolveFullFeedUrl(rawUrl: String, serverBaseUrl: String) -> String {
        let trimmed = rawUrl.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.lowercased().hasPrefix("https://") || trimmed.lowercased().hasPrefix("http://") {
            return trimmed
        }
        let cleanBase = serverBaseUrl.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        let cleanPath = trimmed.hasPrefix("/") ? trimmed : "/\(trimmed)"
        return "\(cleanBase)\(cleanPath)"
    }

    static func toWebcalURL(fullFeedUrl: String) -> URL? {
        let lower = fullFeedUrl.lowercased()
        if lower.hasPrefix("https://") {
            return URL(string: "webcal://" + fullFeedUrl.dropFirst("https://".count))
        }
        if lower.hasPrefix("http://") {
            return URL(string: "webcal://" + fullFeedUrl.dropFirst("http://".count))
        }
        return URL(string: fullFeedUrl)
    }

    private static func isValidHttpUrl(_ value: String) -> Bool {
        guard value.count <= 500,
              let url = URL(string: value),
              let scheme = url.scheme?.lowercased(),
              scheme == "https" || scheme == "http",
              let host = url.host,
              !host.isEmpty
        else { return false }
        return true
    }
}
