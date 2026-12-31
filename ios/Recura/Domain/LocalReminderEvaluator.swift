import Foundation

enum LocalReminderKind: String, Codable, Equatable, Hashable, Sendable {
    case renewal
    case trialEnding
    case cardExpiring
    case usageAudit
}

struct ReminderLogKey: Hashable, Codable, Sendable {
    let entityId: String
    let targetDate: CalendarDate
    let kind: LocalReminderKind

    var notificationIdentifier: String {
        "recura.\(kind.rawValue).\(entityId).\(targetDate.isoString)"
    }
}

struct DueLocalReminder: Equatable, Sendable {
    let key: ReminderLogKey
    let titleName: String
    let subscriptionId: String?
    let amount: Decimal?
    let currency: String?
    let daysRemaining: Int
}

struct LocalTimeOfDay: Equatable, Comparable, Sendable {
    let hour: Int
    let minute: Int

    init(hour: Int, minute: Int) {
        self.hour = min(max(hour, 0), 23)
        self.minute = min(max(minute, 0), 59)
    }

    init(parsing raw: String, fallback: LocalTimeOfDay = LocalTimeOfDay(hour: 9, minute: 0)) {
        let parts = raw.trimmingCharacters(in: .whitespacesAndNewlines).split(separator: ":")
        guard parts.count >= 2,
              let h = Int(parts[0]), (0...23).contains(h),
              let m = Int(parts[1]), (0...59).contains(m)
        else {
            self = fallback
            return
        }
        self.hour = h
        self.minute = m
    }

    static func now(in timeZone: TimeZone = .current) -> LocalTimeOfDay {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = timeZone
        let comps = calendar.dateComponents([.hour, .minute], from: Date())
        return LocalTimeOfDay(hour: comps.hour ?? 9, minute: comps.minute ?? 0)
    }

    static func < (lhs: LocalTimeOfDay, rhs: LocalTimeOfDay) -> Bool {
        lhs.hour != rhs.hour ? lhs.hour < rhs.hour : lhs.minute < rhs.minute
    }
}

/// Pure domain evaluator for local device reminders from offline cache (1:1 with Android).
/// Enforces `notifyTimeLocal`, promotional effective pricing, 30-day expiring card check
/// (only when active/trial subscriptions reference the card), and idempotency against `alreadySent`.
enum LocalReminderEvaluator {
    private static let cardExpiryNoticeDays = 30

    static func evaluate(
        today: CalendarDate,
        nowTime: LocalTimeOfDay,
        preferredNotifyTime: LocalTimeOfDay,
        subscriptions: [SubscriptionDTO],
        paymentMethods: [PaymentMethodDTO],
        alreadySent: Set<ReminderLogKey>
    ) -> [DueLocalReminder] {
        guard nowTime >= preferredNotifyTime else { return [] }
        return evaluateForDay(
            day: today,
            subscriptions: subscriptions,
            paymentMethods: paymentMethods,
            alreadySent: alreadySent
        )
    }

    /// Evaluates reminders that become due on `day`, ignoring time-of-day (used for upcoming calendar triggers).
    static func evaluateForDay(
        day: CalendarDate,
        subscriptions: [SubscriptionDTO],
        paymentMethods: [PaymentMethodDTO],
        alreadySent: Set<ReminderLogKey>
    ) -> [DueLocalReminder] {
        var due: [DueLocalReminder] = []

        for sub in subscriptions {
            let noticeDays = max(sub.notifyDaysBefore, 0)
            let windowEnd = day.addingDays(noticeDays)

            if sub.status.caseInsensitiveCompare("Active") == .orderedSame {
                let target = sub.nextBillingDate
                if target >= day && target <= windowEnd {
                    let key = ReminderLogKey(entityId: sub.id, targetDate: target, kind: .renewal)
                    if !alreadySent.contains(key) {
                        due.append(
                            DueLocalReminder(
                                key: key,
                                titleName: sub.name,
                                subscriptionId: sub.id,
                                amount: SubscriptionFilter.effectiveAmount(sub, onDate: target),
                                currency: sub.currency,
                                daysRemaining: day.days(until: target)
                            )
                        )
                    }
                }

                if let nextAudit = sub.nextAuditDate, nextAudit <= day {
                    let auditKey = ReminderLogKey(entityId: sub.id, targetDate: nextAudit, kind: .usageAudit)
                    if !alreadySent.contains(auditKey) {
                        due.append(
                            DueLocalReminder(
                                key: auditKey,
                                titleName: sub.name,
                                subscriptionId: sub.id,
                                amount: nil,
                                currency: nil,
                                daysRemaining: day.days(until: nextAudit)
                            )
                        )
                    }
                }
            } else if sub.status.caseInsensitiveCompare("Trial") == .orderedSame,
                      let trialEnd = sub.trialEndDate {
                if trialEnd >= day && trialEnd <= windowEnd {
                    let key = ReminderLogKey(entityId: sub.id, targetDate: trialEnd, kind: .trialEnding)
                    if !alreadySent.contains(key) {
                        due.append(
                            DueLocalReminder(
                                key: key,
                                titleName: sub.name,
                                subscriptionId: sub.id,
                                amount: sub.amount.value,
                                currency: sub.currency,
                                daysRemaining: day.days(until: trialEnd)
                            )
                        )
                    }
                }
            }
        }

        let activePaymentMethodIds = Set(
            subscriptions
                .filter {
                    $0.status.caseInsensitiveCompare("Active") == .orderedSame
                        || $0.status.caseInsensitiveCompare("Trial") == .orderedSame
                }
                .compactMap(\.paymentMethodId)
        )

        let cardWindowEnd = day.addingDays(cardExpiryNoticeDays)
        for pm in paymentMethods {
            guard activePaymentMethodIds.contains(pm.id),
                  let month = pm.expiryMonth,
                  let year = pm.expiryYear,
                  (1...12).contains(month),
                  (2000...2100).contains(year),
                  let ym = YearMonth(year: year, month: month),
                  let expiryDate = CalendarDate(year: year, month: month, day: ym.daysInMonth)
            else { continue }

            if expiryDate >= day && expiryDate <= cardWindowEnd {
                let key = ReminderLogKey(entityId: pm.id, targetDate: expiryDate, kind: .cardExpiring)
                if !alreadySent.contains(key) {
                    due.append(
                        DueLocalReminder(
                            key: key,
                            titleName: pm.name,
                            subscriptionId: nil,
                            amount: nil,
                            currency: nil,
                            daysRemaining: day.days(until: expiryDate)
                        )
                    )
                }
            }
        }

        return due.sorted { lhs, rhs in
            if lhs.daysRemaining != rhs.daysRemaining {
                return lhs.daysRemaining < rhs.daysRemaining
            }
            return lhs.titleName.localizedCaseInsensitiveCompare(rhs.titleName) == .orderedAscending
        }
    }
}
