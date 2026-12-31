import Foundation
import SwiftUI

enum SubscriptionSort: String, CaseIterable, Identifiable, Sendable {
    case nextBilling
    case amountDesc
    case amountAsc
    case nameAsc

    var id: String { rawValue }

    var titleKey: LocalizedStringKey {
        switch self {
        case .nextBilling: "sort_next_billing"
        case .amountDesc: "sort_amount_desc"
        case .amountAsc: "sort_amount_asc"
        case .nameAsc: "sort_name_asc"
        }
    }
}

struct SubscriptionFilterCriteria: Equatable, Sendable {
    var query: String = ""
    var status: String? = nil
    var categoryId: String? = nil
    var paymentMethodId: String? = nil
    var currency: String? = nil
    var underReviewOnly: Bool = false
    var sort: SubscriptionSort = .nextBilling

    var hasActiveFilters: Bool {
        status != nil || categoryId != nil || paymentMethodId != nil || currency != nil || underReviewOnly
    }
}

/// Pure domain filter, sort, and promotional-pricing evaluator mirroring backend `GetEffectiveAmount(onDate)`.
enum SubscriptionFilter {
    static func isAuditDue(_ sub: SubscriptionDTO, onDate: CalendarDate = .today()) -> Bool {
        guard sub.status.caseInsensitiveCompare("Active") == .orderedSame,
              let nextAudit = sub.nextAuditDate
        else { return false }
        return nextAudit <= onDate
    }

    static func isPromoActive(_ sub: SubscriptionDTO, onDate: CalendarDate = .today()) -> Bool {
        guard let promo = sub.promoAmount?.value, let endsOn = sub.promoEndsOn else {
            return false
        }
        return promo >= 0 && onDate <= endsOn
    }

    static func effectiveAmount(_ sub: SubscriptionDTO, onDate: CalendarDate = .today()) -> Decimal {
        if isPromoActive(sub, onDate: onDate), let promo = sub.promoAmount?.value {
            return promo
        }
        return sub.amount.value
    }

    static func apply(
        _ subscriptions: [SubscriptionDTO],
        criteria: SubscriptionFilterCriteria,
        onDate: CalendarDate = .today()
    ) -> [SubscriptionDTO] {
        let trimmedQuery = criteria.query.trimmingCharacters(in: .whitespacesAndNewlines)

        let filtered = subscriptions.filter { sub in
            let matchesQuery = trimmedQuery.isEmpty
                || sub.name.localizedCaseInsensitiveContains(trimmedQuery)
                || (sub.notes?.localizedCaseInsensitiveContains(trimmedQuery) == true)
                || (sub.catalogSlug?.localizedCaseInsensitiveContains(trimmedQuery) == true)

            let matchesStatus = criteria.status == nil
                || sub.status.caseInsensitiveCompare(criteria.status ?? "") == .orderedSame
            let matchesCategory = criteria.categoryId == nil || sub.categoryId == criteria.categoryId
            let matchesPaymentMethod = criteria.paymentMethodId == nil || sub.paymentMethodId == criteria.paymentMethodId
            let matchesCurrency = criteria.currency == nil
                || sub.currency.caseInsensitiveCompare(criteria.currency ?? "") == .orderedSame
            let matchesUnderReview = !criteria.underReviewOnly || sub.isUnderReview

            return matchesQuery && matchesStatus && matchesCategory && matchesPaymentMethod && matchesCurrency && matchesUnderReview
        }

        return filtered.sorted { lhs, rhs in
            switch criteria.sort {
            case .nextBilling:
                if lhs.nextBillingDate != rhs.nextBillingDate {
                    return lhs.nextBillingDate < rhs.nextBillingDate
                }
                return lhs.name.localizedCaseInsensitiveCompare(rhs.name) == .orderedAscending

            case .amountDesc:
                let lAmount = effectiveAmount(lhs, onDate: onDate)
                let rAmount = effectiveAmount(rhs, onDate: onDate)
                if lAmount != rAmount { return lAmount > rAmount }
                return lhs.name.localizedCaseInsensitiveCompare(rhs.name) == .orderedAscending

            case .amountAsc:
                let lAmount = effectiveAmount(lhs, onDate: onDate)
                let rAmount = effectiveAmount(rhs, onDate: onDate)
                if lAmount != rAmount { return lAmount < rAmount }
                return lhs.name.localizedCaseInsensitiveCompare(rhs.name) == .orderedAscending

            case .nameAsc:
                return lhs.name.localizedCaseInsensitiveCompare(rhs.name) == .orderedAscending
            }
        }
    }
}

enum BillingFormatters {
    static func cadence(unit: String, count: Int) -> String {
        let normalized = unit.lowercased()
        if count == 1 {
            switch normalized {
            case "day": return String(localized: "cadence_daily")
            case "week": return String(localized: "cadence_weekly")
            case "month": return String(localized: "cadence_monthly")
            case "year": return String(localized: "cadence_yearly")
            default: return unit
            }
        }
        switch normalized {
        case "day": return String(format: String(localized: "cadence_every_days_format"), count)
        case "week": return String(format: String(localized: "cadence_every_weeks_format"), count)
        case "month": return String(format: String(localized: "cadence_every_months_format"), count)
        case "year": return String(format: String(localized: "cadence_every_years_format"), count)
        default: return "\(count) \(unit)"
        }
    }

    static func shortDate(_ date: CalendarDate, locale: Locale = .current) -> String {
        guard let foundationDate = date.toDate() else { return date.isoString }
        let formatter = DateFormatter()
        formatter.locale = locale
        formatter.dateStyle = .medium
        formatter.timeStyle = .none
        return formatter.string(from: foundationDate)
    }

    static func percent(_ value: Decimal) -> String {
        let formatter = NumberFormatter()
        formatter.numberStyle = .decimal
        formatter.minimumFractionDigits = 0
        formatter.maximumFractionDigits = 1
        return "\(formatter.string(from: NSDecimalNumber(decimal: value)) ?? "\(value)")%"
    }

    static func percentChange(_ value: Decimal) -> String {
        let sign = value > 0 ? "+" : ""
        return "\(sign)\(percent(value))"
    }
}
