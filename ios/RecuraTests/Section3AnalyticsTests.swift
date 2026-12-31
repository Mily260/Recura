import Foundation
import Testing
@testable import Recura

struct Section3AnalyticsTests {
    @Test func decodesLegacyAndExtendedSubscriptionAndDashboardDTOs() throws {
        // Legacy Dashboard JSON without underReview fields (backwards compatibility).
        let legacyDashboardJSON = """
        {
          "baseCurrency": "PLN",
          "asOfDate": "2026-12-26",
          "exchangeRateDate": "2026-12-26",
          "missingCurrencies": [],
          "normalizedMonthlyTotal": 100.00,
          "normalizedYearlyTotal": 1200.00,
          "currentMonthSpent": 50.00,
          "currentMonthRemaining": 50.00,
          "activeSubscriptionsCount": 2,
          "trialSubscriptionsCount": 0,
          "categoryBreakdown": [],
          "upcoming7Days": [],
          "upcoming30Days": []
        }
        """
        let legacyDashboard = try JSONDecoder().decode(DashboardDTO.self, from: Data(legacyDashboardJSON.utf8))
        #expect(legacyDashboard.underReviewCount == 0)
        #expect(legacyDashboard.underReviewMonthlyTotal.value == 0)

        // Extended Dashboard JSON with underReview fields.
        let extendedDashboardJSON = """
        {
          "baseCurrency": "PLN",
          "asOfDate": "2026-12-30",
          "exchangeRateDate": "2026-12-30",
          "missingCurrencies": [],
          "normalizedMonthlyTotal": 300.00,
          "normalizedYearlyTotal": 3600.00,
          "currentMonthSpent": 120.00,
          "currentMonthRemaining": 180.00,
          "activeSubscriptionsCount": 5,
          "trialSubscriptionsCount": 1,
          "categoryBreakdown": [],
          "upcoming7Days": [],
          "upcoming30Days": [],
          "underReviewCount": 2,
          "underReviewMonthlyTotal": 89.98
        }
        """
        let extendedDashboard = try JSONDecoder().decode(DashboardDTO.self, from: Data(extendedDashboardJSON.utf8))
        #expect(extendedDashboard.underReviewCount == 2)
        #expect(extendedDashboard.underReviewMonthlyTotal.value == Decimal(string: "89.98", locale: Locale(identifier: "en_US_POSIX")))

        // Legacy Subscription JSON without review/audit/cancelled fields.
        let legacySubJSON = """
        {
          "id": "sub-legacy",
          "name": "Spotify",
          "notes": null,
          "icon": "spotify.svg",
          "catalogSlug": "spotify",
          "categoryId": null,
          "categoryName": null,
          "categoryColorHex": null,
          "paymentMethodId": null,
          "paymentMethodName": null,
          "status": "Active",
          "amount": 23.99,
          "currency": "PLN",
          "intervalUnit": "Month",
          "intervalCount": 1,
          "billingAnchorDate": "2026-01-15",
          "nextBillingDate": "2027-01-15",
          "trialEndDate": null,
          "notifyDaysBefore": 3,
          "cancelUrl": null,
          "createdAt": "2026-01-15T00:00:00Z",
          "updatedAt": "2026-01-15T00:00:00Z"
        }
        """
        let legacySub = try JSONDecoder().decode(SubscriptionDTO.self, from: Data(legacySubJSON.utf8))
        #expect(legacySub.isUnderReview == false)
        #expect(legacySub.auditIntervalMonths == nil)
        #expect(legacySub.lastAuditedAt == nil)
        #expect(legacySub.nextAuditDate == nil)
        #expect(legacySub.cancelledAt == nil)

        // Extended Subscription JSON with review/audit/cancelled fields.
        let extendedSubJSON = """
        {
          "id": "sub-ext",
          "name": "Adobe CC",
          "notes": null,
          "icon": null,
          "catalogSlug": null,
          "categoryId": null,
          "categoryName": null,
          "categoryColorHex": null,
          "paymentMethodId": null,
          "paymentMethodName": null,
          "status": "Active",
          "amount": 259.00,
          "currency": "PLN",
          "intervalUnit": "Month",
          "intervalCount": 1,
          "billingAnchorDate": "2026-01-01",
          "nextBillingDate": "2027-01-01",
          "trialEndDate": null,
          "notifyDaysBefore": 3,
          "cancelUrl": null,
          "createdAt": "2026-01-01T00:00:00Z",
          "updatedAt": "2026-12-30T00:00:00Z",
          "isUnderReview": true,
          "auditIntervalMonths": 6,
          "lastAuditedAt": "2026-06-30T10:00:00Z",
          "nextAuditDate": "2026-12-30",
          "cancelledAt": null
        }
        """
        let extendedSub = try JSONDecoder().decode(SubscriptionDTO.self, from: Data(extendedSubJSON.utf8))
        #expect(extendedSub.isUnderReview == true)
        #expect(extendedSub.auditIntervalMonths == 6)
        #expect(extendedSub.lastAuditedAt == "2026-06-30T10:00:00Z")
        #expect(extendedSub.nextAuditDate == CalendarDate(isoString: "2026-12-30"))
    }

    @Test func decodesWhatIfWrappedAndSummaryPreferencesDTOsWithExactDecimals() throws {
        let whatIfJSON = """
        {
          "baseCurrency": "PLN",
          "asOfDate": "2026-12-30",
          "exchangeRateDate": "2026-12-30",
          "missingCurrencies": ["JPY"],
          "currentMonthlyTotal": 200.00,
          "currentYearlyTotal": 2400.00,
          "savingsMonthly": 50.00,
          "savingsYearly": 600.00,
          "savingsPercent": 25.0,
          "projectedMonthlyTotal": 150.00,
          "projectedYearlyTotal": 1800.00,
          "selectedActiveCount": 1,
          "selectedItems": [
            {
              "subscriptionId": "s1",
              "name": "Max",
              "monthlyAmountBase": 50.00,
              "yearlyAmountBase": 600.00,
              "missingRate": false
            }
          ]
        }
        """
        let whatIf = try JSONDecoder().decode(WhatIfResponseDTO.self, from: Data(whatIfJSON.utf8))
        #expect(whatIf.savingsMonthly.value == Decimal(50))
        #expect(whatIf.savingsYearly.value == Decimal(600))
        #expect(whatIf.savingsPercent.value == Decimal(25))
        #expect(whatIf.projectedMonthlyTotal.value == Decimal(150))
        #expect(whatIf.missingCurrencies == ["JPY"])
        #expect(whatIf.selectedItems.count == 1)

        let monthlyJSON = """
        {
          "year": 2026,
          "month": 12,
          "baseCurrency": "PLN",
          "exchangeRateDate": "2026-12-30",
          "missingCurrencies": [],
          "totalSpent": 249.50,
          "projectedRemaining": 49.99,
          "previousMonthSpent": 199.50,
          "deltaPercent": 25.1,
          "paymentCount": 4,
          "activeSubscriptionCount": 5,
          "categoryBreakdown": [
            {
              "categoryId": "c1",
              "categoryName": "Streaming",
              "colorHex": "#047857",
              "amount": 120.00,
              "percentage": 48.1,
              "paymentCount": 2
            }
          ],
          "priceIncreases": [
            {
              "subscriptionId": "s1",
              "subscriptionName": "Netflix",
              "previousAmount": 60.00,
              "currentAmount": 67.00,
              "currency": "PLN",
              "percentChange": 11.7,
              "changedOn": "2026-12-10"
            }
          ],
          "cancelledSavingsThisMonth": 34.99,
          "cancelledServices": [
            {
              "subscriptionId": "s9",
              "name": "Hulu",
              "savedAmountInPeriod": 34.99,
              "annualizedSavings": 419.88,
              "cancelledOn": "2026-12-01"
            }
          ],
          "underReviewCount": 1,
          "underReviewMonthlyPotential": 67.00
        }
        """
        let monthly = try JSONDecoder().decode(MonthlyWrappedResponseDTO.self, from: Data(monthlyJSON.utf8))
        #expect(monthly.totalSpent.value == Decimal(string: "249.50", locale: Locale(identifier: "en_US_POSIX")))
        #expect(monthly.deltaPercent?.value == Decimal(string: "25.1", locale: Locale(identifier: "en_US_POSIX")))
        #expect(monthly.priceIncreases.count == 1)
        #expect(monthly.cancelledServices.count == 1)
        #expect(monthly.underReviewCount == 1)

        let yearlyJSON = """
        {
          "year": 2026,
          "baseCurrency": "PLN",
          "exchangeRateDate": "2026-12-30",
          "missingCurrencies": [],
          "totalSpent": 2400.00,
          "previousYearSpent": 2000.00,
          "deltaPercent": 20.0,
          "averageMonthlySpend": 200.00,
          "heaviestPastMonth": "2026-11",
          "heaviestPastMonthAmount": 380.00,
          "paymentCount": 42,
          "activeSubscriptionCount": 6,
          "monthlySpendSeries": [
            { "month": "2026-11", "amount": 380.00, "chargeCount": 5, "isHeaviest": true }
          ],
          "categoryBreakdown": [],
          "topPriceIncreases": [],
          "cancelledSavingsInYear": 210.00,
          "cancelledAnnualizedSavings": 420.00,
          "cancelledServices": [],
          "upcomingYear": 2027,
          "heaviestUpcomingMonth": "2027-03",
          "heaviestUpcomingMonthAmount": 499.00,
          "upcomingYearHeatmap": [
            { "month": "2027-03", "amount": 499.00, "chargeCount": 6, "isHeaviest": true }
          ],
          "underReviewCount": 2,
          "underReviewYearlyPotential": 720.00
        }
        """
        let yearly = try JSONDecoder().decode(YearlyWrappedResponseDTO.self, from: Data(yearlyJSON.utf8))
        #expect(yearly.upcomingYear == 2027)
        #expect(yearly.heaviestUpcomingMonth == "2027-03")
        #expect(yearly.upcomingYearHeatmap.first?.isHeaviest == true)
        #expect(yearly.cancelledAnnualizedSavings.value == Decimal(420))

        let prefs = try JSONDecoder().decode(
            NotificationSummaryPreferencesDTO.self,
            from: Data(#"{"monthlySummaryEnabled": true}"#.utf8)
        )
        #expect(prefs.monthlySummaryEnabled == true)
        #expect(prefs.yearlySummaryEnabled == false)

        let sendReq = SendWrappedRequestDTO(kind: .yearly, year: 2026, month: nil)
        let encoded = try JSONEncoder().encode(sendReq)
        let jsonString = String(decoding: encoded, as: UTF8.self)
        #expect(jsonString.contains("\"Yearly\""))
    }

    @Test func localReminderEvaluatorEmitsIdempotentUsageAuditRemindersForActiveOnly() throws {
        let today = try #require(CalendarDate(isoString: "2026-12-30"))
        let yesterday = try #require(CalendarDate(isoString: "2026-12-29"))
        let nextWeek = try #require(CalendarDate(isoString: "2027-01-06"))
        let farFuture = try #require(CalendarDate(isoString: "2027-06-30"))

        let dueActive = makeSub(id: "s-due", name: "Notion", status: "Active", nextBilling: farFuture, nextAudit: yesterday)
        let dueTodayActive = makeSub(id: "s-today", name: "Figma", status: "Active", nextBilling: farFuture, nextAudit: today)
        let futureAuditActive = makeSub(id: "s-future", name: "Spotify", status: "Active", nextBilling: farFuture, nextAudit: nextWeek)
        let pausedOverdue = makeSub(id: "s-paused", name: "Paused App", status: "Paused", nextBilling: farFuture, nextAudit: yesterday)
        let trialOverdue = makeSub(id: "s-trial", name: "Trial App", status: "Trial", nextBilling: farFuture, nextAudit: yesterday)
        let cancelledOverdue = makeSub(id: "s-cancelled", name: "Old App", status: "Cancelled", nextBilling: farFuture, nextAudit: yesterday)

        let subs = [dueActive, dueTodayActive, futureAuditActive, pausedOverdue, trialOverdue, cancelledOverdue]

        let first = LocalReminderEvaluator.evaluate(
            today: today,
            nowTime: LocalTimeOfDay(hour: 9, minute: 0),
            preferredNotifyTime: LocalTimeOfDay(hour: 9, minute: 0),
            subscriptions: subs,
            paymentMethods: [],
            alreadySent: []
        )
        #expect(first.count == 2)
        #expect(first.allSatisfy { $0.key.kind == .usageAudit })
        #expect(Set(first.map(\.key.entityId)) == Set(["s-due", "s-today"]))
        #expect(first.first(where: { $0.key.entityId == "s-due" })?.daysRemaining == -1)
        #expect(first.first(where: { $0.key.entityId == "s-today" })?.daysRemaining == 0)

        // Running again on the following day suppresses duplicates until nextAuditDate advances.
        let second = LocalReminderEvaluator.evaluate(
            today: today.addingDays(1),
            nowTime: LocalTimeOfDay(hour: 10, minute: 0),
            preferredNotifyTime: LocalTimeOfDay(hour: 9, minute: 0),
            subscriptions: subs,
            paymentMethods: [],
            alreadySent: Set(first.map(\.key))
        )
        #expect(second.isEmpty)
    }

    @Test func filterAndFormValidatorHandleUnderReviewAndAuditIntervals() throws {
        let today = try #require(CalendarDate(isoString: "2026-12-30"))
        let future = try #require(CalendarDate(isoString: "2027-02-01"))

        let flagged = makeSub(
            id: "s1",
            name: "Gym",
            status: "Active",
            nextBilling: future,
            nextAudit: today,
            isUnderReview: true,
            auditIntervalMonths: 3
        )
        let normal = makeSub(
            id: "s2",
            name: "Cloud",
            status: "Active",
            nextBilling: future,
            nextAudit: future,
            isUnderReview: false,
            auditIntervalMonths: 6
        )

        #expect(SubscriptionFilter.isAuditDue(flagged, onDate: today) == true)
        #expect(SubscriptionFilter.isAuditDue(normal, onDate: today) == false)

        let criteria = SubscriptionFilterCriteria(underReviewOnly: true)
        #expect(criteria.hasActiveFilters == true)
        #expect(SubscriptionFilter.apply([flagged, normal], criteria: criteria, onDate: today).map(\.id) == ["s1"])

        var draft = SubscriptionFormDraft(
            name: "Gym",
            status: "Active",
            amountInput: "159.00",
            currency: "PLN",
            intervalUnit: "Month",
            intervalCountInput: "1",
            billingAnchorDate: today,
            notifyDaysBeforeInput: "3",
            isUnderReview: true,
            auditIntervalMonths: 6
        )
        guard case .valid(let validReq) = SubscriptionFormValidator.validate(draft) else {
            Issue.record("Expected valid request")
            return
        }
        #expect(validReq.isUnderReview == true)
        #expect(validReq.auditIntervalMonths == 6)

        // Cancelled subscriptions force isUnderReview to false.
        draft.status = "Cancelled"
        guard case .valid(let cancelledReq) = SubscriptionFormValidator.validate(draft) else {
            Issue.record("Expected valid cancelled request")
            return
        }
        #expect(cancelledReq.isUnderReview == false)

        // Invalid audit interval rejected.
        draft.status = "Active"
        draft.auditIntervalMonths = 25
        #expect(SubscriptionFormValidator.validate(draft) == .invalid(.invalidAuditInterval))
        draft.auditIntervalMonths = 0
        #expect(SubscriptionFormValidator.validate(draft) == .invalid(.invalidAuditInterval))
    }

    private func makeSub(
        id: String,
        name: String,
        status: String,
        nextBilling: CalendarDate,
        nextAudit: CalendarDate?,
        isUnderReview: Bool = false,
        auditIntervalMonths: Int? = nil
    ) -> SubscriptionDTO {
        SubscriptionDTO(
            id: id,
            name: name,
            notes: nil,
            icon: nil,
            catalogSlug: nil,
            categoryId: nil,
            categoryName: nil,
            categoryColorHex: nil,
            paymentMethodId: nil,
            paymentMethodName: nil,
            status: status,
            amount: DecimalNumber(Decimal(49)),
            currency: "PLN",
            intervalUnit: "Month",
            intervalCount: 1,
            billingAnchorDate: nextBilling,
            nextBillingDate: nextBilling,
            trialEndDate: nil,
            notifyDaysBefore: 3,
            cancelUrl: nil,
            createdAt: "",
            updatedAt: "",
            promoAmount: nil,
            promoEndsOn: nil,
            isUnderReview: isUnderReview,
            auditIntervalMonths: auditIntervalMonths,
            lastAuditedAt: nil,
            nextAuditDate: nextAudit,
            cancelledAt: nil
        )
    }
}
