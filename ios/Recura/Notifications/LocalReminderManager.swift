import BackgroundTasks
import Foundation
@preconcurrency import UserNotifications

/// Schedules idempotent local reminders via `UNUserNotificationCenter` and registers `BGAppRefreshTask`.
@MainActor
enum LocalReminderManager {
    static let backgroundTaskIdentifier = "io.github.mily260.recura.refresh"
    private static let sentRemindersCacheKey = "sentLocalReminders"
    private static let lookaheadDays = 7

    static func registerBackgroundTask(onRefresh: @escaping @Sendable () async -> Bool) {
        BGTaskScheduler.shared.register(forTaskWithIdentifier: backgroundTaskIdentifier, using: nil) { task in
            guard let refreshTask = task as? BGAppRefreshTask else {
                task.setTaskCompleted(success: false)
                return
            }
            let work = Task {
                let success = await onRefresh()
                refreshTask.setTaskCompleted(success: success && !Task.isCancelled)
            }
            refreshTask.expirationHandler = {
                work.cancel()
            }
        }
    }

    static func cancelAllPending() async {
        BGTaskScheduler.shared.cancel(taskRequestWithIdentifier: backgroundTaskIdentifier)
        await cancelPendingRecuraReminders(center: UNUserNotificationCenter.current())
    }

    static func scheduleBackgroundRefresh() {
        let request = BGAppRefreshTaskRequest(identifier: backgroundTaskIdentifier)
        request.earliestBeginDate = Date(timeIntervalSinceNow: 6 * 60 * 60)
        try? BGTaskScheduler.shared.submit(request)
    }

    static func requestAuthorization() async -> Bool {
        let center = UNUserNotificationCenter.current()
        let settings = await center.notificationSettings()
        switch settings.authorizationStatus {
        case .authorized, .provisional, .ephemeral:
            return true
        case .notDetermined:
            return (try? await center.requestAuthorization(options: [.alert, .sound, .badge])) ?? false
        default:
            return false
        }
    }

    static func syncReminders(
        enabled: Bool,
        notifyTimeLocal: String,
        subscriptions: [SubscriptionDTO],
        paymentMethods: [PaymentMethodDTO],
        cacheStore: RecuraCacheStore
    ) async {
        let center = UNUserNotificationCenter.current()
        guard enabled, !subscriptions.isEmpty else {
            await cancelPendingRecuraReminders(center: center)
            return
        }

        let authorized = await requestAuthorization()
        guard authorized, !Task.isCancelled else { return }

        let today = CalendarDate.today()
        let nowTime = LocalTimeOfDay.now()
        let preferredTime = LocalTimeOfDay(parsing: notifyTimeLocal)

        // Load idempotency log from SwiftData and prune entries older than 90 days.
        let cutoff = today.addingDays(-90)
        var sentKeys = Set((cacheStore.decode(sentRemindersCacheKey) as [ReminderLogKey]?).map {
            $0.filter { $0.targetDate >= cutoff }
        } ?? [])

        // 1) Fire any reminder already due right now (respecting preferredNotifyTime).
        let dueNow = LocalReminderEvaluator.evaluate(
            today: today,
            nowTime: nowTime,
            preferredNotifyTime: preferredTime,
            subscriptions: subscriptions,
            paymentMethods: paymentMethods,
            alreadySent: sentKeys
        )
        for reminder in dueNow {
            if Task.isCancelled { break }
            let content = makeNotificationContent(for: reminder)
            let trigger = UNTimeIntervalNotificationTrigger(timeInterval: 2, repeats: false)
            let request = UNNotificationRequest(
                identifier: reminder.key.notificationIdentifier,
                content: content,
                trigger: trigger
            )
            if (try? await center.add(request)) != nil {
                sentKeys.insert(reminder.key)
            }
        }

        // 2) Pre-schedule upcoming reminders for the next 7 days at preferredNotifyTime
        //    so notifications still fire on time even if iOS defers BGAppRefreshTask.
        var scheduledKeys = sentKeys
        let startDayOffset = (nowTime < preferredTime) ? 0 : 1
        for offset in startDayOffset...lookaheadDays {
            if Task.isCancelled { break }
            let day = today.addingDays(offset)
            let candidates = LocalReminderEvaluator.evaluateForDay(
                day: day,
                subscriptions: subscriptions,
                paymentMethods: paymentMethods,
                alreadySent: scheduledKeys
            )
            for reminder in candidates {
                if Task.isCancelled { break }
                var dateComponents = DateComponents()
                dateComponents.year = day.year
                dateComponents.month = day.month
                dateComponents.day = day.day
                dateComponents.hour = preferredTime.hour
                dateComponents.minute = preferredTime.minute

                let content = makeNotificationContent(for: reminder)
                let trigger = UNCalendarNotificationTrigger(dateMatching: dateComponents, repeats: false)
                let request = UNNotificationRequest(
                    identifier: reminder.key.notificationIdentifier,
                    content: content,
                    trigger: trigger
                )
                if (try? await center.add(request)) != nil {
                    scheduledKeys.insert(reminder.key)
                }
            }
        }

        cacheStore.save(key: sentRemindersCacheKey, value: Array(sentKeys))
        if !Task.isCancelled {
            scheduleBackgroundRefresh()
        }
    }

    private static func cancelPendingRecuraReminders(center: UNUserNotificationCenter) async {
        let requests = await center.pendingNotificationRequests()
        let ids = requests.map(\.identifier).filter { $0.hasPrefix("recura.") }
        if !ids.isEmpty {
            center.removePendingNotificationRequests(withIdentifiers: ids)
        }
    }

    private static func makeNotificationContent(for reminder: DueLocalReminder) -> UNMutableNotificationContent {
        let content = UNMutableNotificationContent()
        content.sound = .default
        if let subId = reminder.subscriptionId {
            content.userInfo["subscriptionId"] = subId
        }

        let amountStr = reminder.amount.flatMap { amount in
            reminder.currency.map { MoneyFormatter.format(amount, currencyCode: $0) }
        }

        switch reminder.key.kind {
        case .renewal:
            content.title = String(format: String(localized: "reminder_renewal_title_format"), reminder.titleName)
            if reminder.daysRemaining <= 0 {
                content.body = String(
                    format: String(localized: "reminder_renewal_today_body_format"),
                    amountStr ?? ""
                )
            } else {
                content.body = String(
                    format: String(localized: "reminder_renewal_days_body_format"),
                    reminder.daysRemaining,
                    amountStr ?? ""
                )
            }

        case .trialEnding:
            content.title = String(format: String(localized: "reminder_trial_title_format"), reminder.titleName)
            if reminder.daysRemaining <= 0 {
                content.body = String(
                    format: String(localized: "reminder_trial_today_body_format"),
                    amountStr ?? ""
                )
            } else {
                content.body = String(
                    format: String(localized: "reminder_trial_days_body_format"),
                    reminder.daysRemaining,
                    amountStr ?? ""
                )
            }

        case .cardExpiring:
            content.title = String(format: String(localized: "reminder_card_title_format"), reminder.titleName)
            content.body = String(
                format: String(localized: "reminder_card_body_format"),
                BillingFormatters.shortDate(reminder.key.targetDate)
            )

        case .usageAudit:
            content.title = String(format: String(localized: "reminder_usage_check_title_format"), reminder.titleName)
            content.body = String(localized: "reminder_usage_check_body")
        }

        return content
    }
}
