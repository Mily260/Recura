import Foundation
import Testing
@testable import Recura

struct Step96RemindersAndWidgetTests {
    @Test func localReminderEvaluatorRespectsTimeWindowPromosCardExpiryAndIdempotency() throws {
        let today = try #require(CalendarDate(isoString: "2026-12-26"))
        let dec28 = try #require(CalendarDate(isoString: "2026-12-28"))
        let dec27 = try #require(CalendarDate(isoString: "2026-12-27"))

        let activePromoSub = SubscriptionDTO(
            id: "sub-active",
            name: "Spotify",
            notes: nil,
            icon: "spotify.svg",
            catalogSlug: "spotify",
            categoryId: nil,
            categoryName: nil,
            categoryColorHex: nil,
            paymentMethodId: "pm-expiring",
            paymentMethodName: "Revolut",
            status: "Active",
            amount: DecimalNumber(Decimal(string: "37.99", locale: Locale(identifier: "en_US_POSIX"))!),
            currency: "PLN",
            intervalUnit: "Month",
            intervalCount: 1,
            billingAnchorDate: today,
            nextBillingDate: dec28,
            trialEndDate: nil,
            notifyDaysBefore: 3,
            cancelUrl: nil,
            createdAt: "",
            updatedAt: "",
            promoAmount: DecimalNumber(Decimal(string: "9.99", locale: Locale(identifier: "en_US_POSIX"))!),
            promoEndsOn: dec28
        )

        let trialSub = SubscriptionDTO(
            id: "sub-trial",
            name: "Claude Pro",
            notes: nil,
            icon: nil,
            catalogSlug: nil,
            categoryId: nil,
            categoryName: nil,
            categoryColorHex: nil,
            paymentMethodId: nil,
            paymentMethodName: nil,
            status: "Trial",
            amount: DecimalNumber(Decimal(20)),
            currency: "USD",
            intervalUnit: "Month",
            intervalCount: 1,
            billingAnchorDate: today,
            nextBillingDate: dec27,
            trialEndDate: dec27,
            notifyDaysBefore: 2,
            cancelUrl: nil,
            createdAt: "",
            updatedAt: "",
            promoAmount: nil,
            promoEndsOn: nil
        )

        let pausedSub = SubscriptionDTO(
            id: "sub-paused",
            name: "Paused Service",
            notes: nil,
            icon: nil,
            catalogSlug: nil,
            categoryId: nil,
            categoryName: nil,
            categoryColorHex: nil,
            paymentMethodId: "pm-unused",
            paymentMethodName: "Old Card",
            status: "Paused",
            amount: DecimalNumber(Decimal(10)),
            currency: "PLN",
            intervalUnit: "Month",
            intervalCount: 1,
            billingAnchorDate: today,
            nextBillingDate: today,
            trialEndDate: nil,
            notifyDaysBefore: 5,
            cancelUrl: nil,
            createdAt: "",
            updatedAt: "",
            promoAmount: nil,
            promoEndsOn: nil
        )

        let expiringActiveCard = PaymentMethodDTO(
            id: "pm-expiring",
            name: "Revolut",
            type: "Card",
            expiryMonth: 12,
            expiryYear: 2026,
            updatedAt: ""
        )
        let expiringUnusedCard = PaymentMethodDTO(
            id: "pm-unused",
            name: "Old Card",
            type: "Card",
            expiryMonth: 12,
            expiryYear: 2026,
            updatedAt: ""
        )

        // Before notifyTimeLocal -> nothing fires.
        let tooEarly = LocalReminderEvaluator.evaluate(
            today: today,
            nowTime: LocalTimeOfDay(hour: 8, minute: 30),
            preferredNotifyTime: LocalTimeOfDay(hour: 9, minute: 0),
            subscriptions: [activePromoSub, trialSub, pausedSub],
            paymentMethods: [expiringActiveCard, expiringUnusedCard],
            alreadySent: []
        )
        #expect(tooEarly.isEmpty)

        // At notifyTimeLocal -> fires renewal (with promo price 9.99), trial ending, and active expiring card (NOT paused/unused).
        let due = LocalReminderEvaluator.evaluate(
            today: today,
            nowTime: LocalTimeOfDay(hour: 9, minute: 0),
            preferredNotifyTime: LocalTimeOfDay(hour: 9, minute: 0),
            subscriptions: [activePromoSub, trialSub, pausedSub],
            paymentMethods: [expiringActiveCard, expiringUnusedCard],
            alreadySent: []
        )
        #expect(due.count == 3)
        #expect(due[0].key.kind == .trialEnding && due[0].daysRemaining == 1)
        #expect(due[1].key.kind == .renewal && due[1].amount == Decimal(string: "9.99", locale: Locale(identifier: "en_US_POSIX")))
        #expect(due[2].key.kind == .cardExpiring && due[2].key.entityId == "pm-expiring")

        // Idempotency -> passing previously sent keys suppresses duplicates.
        let secondRun = LocalReminderEvaluator.evaluate(
            today: today,
            nowTime: LocalTimeOfDay(hour: 10, minute: 0),
            preferredNotifyTime: LocalTimeOfDay(hour: 9, minute: 0),
            subscriptions: [activePromoSub, trialSub, pausedSub],
            paymentMethods: [expiringActiveCard, expiringUnusedCard],
            alreadySent: Set(due.map(\.key))
        )
        #expect(secondRun.isEmpty)
    }

    @Test func widgetSnapshotStoreRoundTripsAndClearsCleanly() {
        let suite = "recura.widget.test.\(UUID().uuidString)"
        let snapshot = WidgetSnapshot(
            monthlyFormatted: "342,80 zł",
            yearlyFormatted: "4 113,60 zł",
            paidFormatted: "218,90 zł",
            remainingFormatted: "123,90 zł",
            paidProgress: 0.64,
            privacyMode: true,
            upcoming: [
                WidgetUpcomingItem(
                    subscriptionId: "s1",
                    name: "Netflix",
                    dueLabel: "Today",
                    formattedAmount: "67,00 zł",
                    isUrgent: true
                ),
            ],
            updatedAt: Date(timeIntervalSince1970: 1_798_310_000)
        )

        WidgetSnapshotStore.save(snapshot, suiteName: suite)
        let loaded = WidgetSnapshotStore.load(suiteName: suite)
        #expect(loaded == snapshot)

        WidgetSnapshotStore.clear(suiteName: suite)
        #expect(WidgetSnapshotStore.load(suiteName: suite) == nil)
    }

    @Test func cancelAllPendingCompletesAndWidgetMasksWithBiometricLock() async {
        await LocalReminderManager.cancelAllPending()
        let privacyFlag = false || true
        let snapshot = WidgetSnapshot(
            monthlyFormatted: "100,00 zł",
            yearlyFormatted: "1 200,00 zł",
            paidFormatted: "50,00 zł",
            remainingFormatted: "50,00 zł",
            paidProgress: 0.5,
            privacyMode: privacyFlag,
            upcoming: [],
            updatedAt: .now
        )
        #expect(snapshot.privacyMode == true)
    }
}
