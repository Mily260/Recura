import Foundation
import Testing
@testable import Recura

struct Section1FinanceBudgetsTests {
    @Test func decodesLegacyAndExtendedDashboardWithBudgetsSharesAndContracts() throws {
        let legacyJSON = """
        {
          "baseCurrency": "PLN",
          "asOfDate": "2026-12-31",
          "exchangeRateDate": "2026-12-30",
          "missingCurrencies": [],
          "normalizedMonthlyTotal": 200.00,
          "normalizedYearlyTotal": 2400.00,
          "currentMonthSpent": 100.00,
          "currentMonthRemaining": 100.00,
          "activeSubscriptionsCount": 2,
          "trialSubscriptionsCount": 0,
          "categoryBreakdown": [],
          "upcoming7Days": [],
          "upcoming30Days": []
        }
        """
        let legacy = try JSONDecoder().decode(DashboardDTO.self, from: Data(legacyJSON.utf8))
        #expect(legacy.hasSharedSubscriptions == false)
        #expect(legacy.ownerNormalizedMonthlyTotal == nil)
        #expect(legacy.pendingSettlementsCount == 0)
        #expect(legacy.pendingSettlementsTotal.value == 0)
        #expect(legacy.budgetSummary == nil)
        #expect(legacy.upcomingContractDeadlines.isEmpty)

        let extendedJSON = """
        {
          "baseCurrency": "PLN",
          "asOfDate": "2026-12-31",
          "exchangeRateDate": "2026-12-30",
          "missingCurrencies": [],
          "normalizedMonthlyTotal": 300.00,
          "normalizedYearlyTotal": 3600.00,
          "currentMonthSpent": 150.00,
          "currentMonthRemaining": 150.00,
          "activeSubscriptionsCount": 3,
          "trialSubscriptionsCount": 0,
          "categoryBreakdown": [],
          "upcoming7Days": [],
          "upcoming30Days": [],
          "ownerNormalizedMonthlyTotal": 215.50,
          "ownerNormalizedYearlyTotal": 2586.00,
          "hasSharedSubscriptions": true,
          "pendingSettlementsTotal": 84.50,
          "pendingSettlementsCount": 2,
          "budgetSummary": {
            "baseCurrency": "PLN",
            "overallMonthlyLimit": 250.00,
            "overallMonthlySpend": 215.50,
            "overallUtilizationPercent": 86.2,
            "isOverallWarning": true,
            "isOverallExceeded": false,
            "categories": [
              {
                "categoryId": "cat-1",
                "categoryName": "Streaming",
                "colorHex": "#047857",
                "monthlyLimit": 60.00,
                "currentMonthlySpend": 67.00,
                "utilizationPercent": 111.7,
                "isWarning": false,
                "isExceeded": true
              }
            ]
          },
          "upcomingContractDeadlines": [
            {
              "subscriptionId": "sub-1",
              "name": "Gym Pro",
              "icon": null,
              "contractEndDate": "2027-02-28",
              "cancellationDeadline": "2027-01-29",
              "daysUntilDeadline": 29,
              "noticePeriodDays": 30,
              "autoRenewMonths": 12
            }
          ]
        }
        """
        let extended = try JSONDecoder().decode(DashboardDTO.self, from: Data(extendedJSON.utf8))
        #expect(extended.hasSharedSubscriptions == true)
        #expect(extended.ownerNormalizedMonthlyTotal?.value == dec("215.50"))
        #expect(extended.pendingSettlementsTotal.value == dec("84.50"))
        #expect(extended.pendingSettlementsCount == 2)
        #expect(extended.budgetSummary?.isOverallWarning == true)
        #expect(extended.budgetSummary?.limitedCategories.first?.isExceeded == true)
        #expect(extended.upcomingContractDeadlines.first?.cancellationDeadline == CalendarDate(isoString: "2027-01-29"))
        #expect(extended.upcomingContractDeadlines.first?.autoRenewMonths == 12)
    }

    @Test func decodesAndEncodesSharesSettlementsPaymentRecordsAndNotificationKinds() throws {
        let sharesJSON = """
        {
          "subscriptionId": "sub-1",
          "fullAmountOriginal": 60.00,
          "ownerAmountOriginal": 20.00,
          "currency": "PLN",
          "shares": [
            {
              "id": "sh-1",
              "participantName": "Anna",
              "participantEmail": "anna@example.com",
              "linkedUserId": "usr-2",
              "splitType": "Equal",
              "splitValue": 0,
              "isActive": true,
              "calculatedAmountOriginal": 20.00
            },
            {
              "id": "sh-2",
              "participantName": "Jan",
              "participantEmail": null,
              "linkedUserId": null,
              "splitType": "FixedAmount",
              "splitValue": 20.00,
              "isActive": true,
              "calculatedAmountOriginal": 20.00
            }
          ]
        }
        """
        let sharesResp = try JSONDecoder().decode(SubscriptionSharesResponseDTO.self, from: Data(sharesJSON.utf8))
        #expect(sharesResp.ownerAmountOriginal.value == dec("20.00"))
        #expect(sharesResp.shares[0].splitType == .equal)
        #expect(sharesResp.shares[0].linkedUserId == "usr-2")
        #expect(sharesResp.shares[1].splitType == .fixedAmount)

        // Legacy PaymentRecord JSON without override/refund/settlement fields.
        let legacyPaymentJSON = """
        {
          "id": "pr-1",
          "subscriptionId": "sub-1",
          "subscriptionName": "Netflix",
          "billingDate": "2026-12-01",
          "amountOriginal": 67.00,
          "currencyOriginal": "PLN",
          "exchangeRateUsed": 1.000000,
          "amountBase": 67.00,
          "currencyBase": "PLN",
          "createdAt": "2026-12-01T08:00:00Z"
        }
        """
        let legacyPayment = try JSONDecoder().decode(PaymentRecordDTO.self, from: Data(legacyPaymentJSON.utf8))
        #expect(legacyPayment.isManualEntry == false)
        #expect(legacyPayment.isRefunded == false)
        #expect(legacyPayment.effectiveNetAmountBase == dec("67.00"))
        #expect(legacyPayment.settlements.isEmpty)

        // Extended refunded payment with settlements.
        let extPaymentJSON = """
        {
          "id": "pr-2",
          "subscriptionId": "sub-1",
          "subscriptionName": "Netflix",
          "billingDate": "2026-12-15",
          "amountOriginal": 100.00,
          "currencyOriginal": "PLN",
          "exchangeRateUsed": 1.000000,
          "amountBase": 100.00,
          "currencyBase": "PLN",
          "createdAt": "2026-12-15T08:00:00Z",
          "isManualOverride": true,
          "isManualEntry": true,
          "isRefunded": true,
          "refundedAmountBase": 35.25,
          "netAmountBase": 64.75,
          "notes": "Partial promo credit",
          "settlements": [
            {
              "id": "st-1",
              "paymentRecordId": "pr-2",
              "subscriptionId": "sub-1",
              "subscriptionName": "Netflix",
              "billingDate": "2026-12-15",
              "participantName": "Anna",
              "amountOriginal": 50.00,
              "currencyOriginal": "PLN",
              "amountBase": 50.00,
              "currencyBase": "PLN",
              "isPaid": false,
              "paidAt": null
            }
          ]
        }
        """
        let extPayment = try JSONDecoder().decode(PaymentRecordDTO.self, from: Data(extPaymentJSON.utf8))
        #expect(extPayment.isManualOverride == true)
        #expect(extPayment.isManualEntry == true)
        #expect(extPayment.effectiveNetAmountBase == dec("64.75"))
        #expect(extPayment.notes == "Partial promo credit")
        #expect(extPayment.settlements.count == 1)

        // Explicit null encoding for clearing budgets.
        let budgetReq = UpdateBudgetsRequestDTO(
            overallMonthlyLimit: nil,
            categoryLimits: [CategoryBudgetLimitInputDTO(categoryId: "c1", monthlyBudgetLimit: nil)]
        )
        let budgetData = try JSONEncoder().encode(budgetReq)
        let budgetStr = String(decoding: budgetData, as: UTF8.self)
        #expect(budgetStr.contains("\"overallMonthlyLimit\":null"))
        #expect(budgetStr.contains("\"monthlyBudgetLimit\":null"))

        // NotificationLogKind including new kinds and unknown fallback.
        #expect(try JSONDecoder().decode(NotificationLogKind.self, from: Data(#""BudgetExceeded""#.utf8)) == .budgetExceeded)
        #expect(try JSONDecoder().decode(NotificationLogKind.self, from: Data(#""ContractNotice""#.utf8)) == .contractNotice)
        #expect(try JSONDecoder().decode(NotificationLogKind.self, from: Data(#""FutureAlert""#.utf8)) == .unknown("FutureAlert"))
    }

    @Test func validatesContractFieldsAndComputesCancellationDeadline() throws {
        let anchor = try #require(CalendarDate(isoString: "2026-01-01"))
        let contractEnd = try #require(CalendarDate(isoString: "2027-03-31"))

        var draft = SubscriptionFormDraft(
            name: "Internet",
            status: "Active",
            amountInput: "99.99",
            currency: "PLN",
            intervalUnit: "Month",
            intervalCountInput: "1",
            billingAnchorDate: anchor,
            notifyDaysBeforeInput: "7",
            contractEndDate: nil,
            noticePeriodDaysInput: "30",
            autoRenewMonthsInput: "12"
        )

        #expect(SubscriptionFormValidator.validate(draft) == .invalid(.contractEndDateRequired))

        draft.contractEndDate = contractEnd
        draft.noticePeriodDaysInput = "366"
        #expect(SubscriptionFormValidator.validate(draft) == .invalid(.invalidNoticePeriodDays))

        draft.noticePeriodDaysInput = "30"
        draft.autoRenewMonthsInput = "121"
        #expect(SubscriptionFormValidator.validate(draft) == .invalid(.invalidAutoRenewMonths))

        draft.autoRenewMonthsInput = "12"
        guard case .valid(let valid) = SubscriptionFormValidator.validate(draft) else {
            Issue.record("Expected valid request")
            return
        }
        #expect(valid.contractEndDate == contractEnd)
        #expect(valid.noticePeriodDays == 30)
        #expect(valid.autoRenewMonths == 12)

        let deadline = FinanceCalculations.cancellationDeadline(
            contractEndDate: contractEnd,
            noticePeriodDays: 30
        )
        #expect(deadline == CalendarDate(isoString: "2027-03-01"))
        #expect(FinanceCalculations.cancellationDeadline(contractEndDate: nil, noticePeriodDays: 30) == nil)
    }

    @Test func evaluatesBudgetOverflowAndCostSplitPreviewWithExactDecimalMath() throws {
        let today = try #require(CalendarDate(isoString: "2026-12-31"))
        let summary = BudgetSummaryDTO(
            baseCurrency: "PLN",
            overallMonthlyLimit: DecimalNumber(dec("200.00")),
            overallMonthlySpend: DecimalNumber(dec("170.00")),
            overallUtilizationPercent: DecimalNumber(dec("85.0")),
            isOverallWarning: true,
            isOverallExceeded: false,
            categories: [
                CategoryBudgetItemDTO(
                    categoryId: "cat-stream",
                    categoryName: "Streaming",
                    colorHex: "#047857",
                    monthlyLimit: DecimalNumber(dec("80.00")),
                    currentMonthlySpend: DecimalNumber(dec("60.00")),
                    utilizationPercent: DecimalNumber(dec("75.0")),
                    isWarning: false,
                    isExceeded: false
                ),
            ]
        )

        // New yearly subscription (480 PLN/year = 40 PLN/month) pushes both overall (210 > 200) and Streaming (100 > 80).
        let draft = SubscriptionFormDraft(
            name: "Video Pass",
            categoryId: "cat-stream",
            status: "Active",
            amountInput: "480.00",
            currency: "PLN",
            intervalUnit: "Year",
            intervalCountInput: "1",
            billingAnchorDate: today,
            notifyDaysBeforeInput: "3"
        )
        let warning = try #require(
            FinanceCalculations.evaluateBudgetOverflow(
                draft: draft,
                editing: nil,
                budgetSummary: summary,
                baseCurrency: "PLN",
                asOfDate: today
            )
        )
        #expect(warning.overall?.projectedSpend == dec("210.00"))
        #expect(warning.category?.projectedSpend == dec("100.00"))

        // Non-base currency and Paused subscriptions do not trigger local overflow warnings.
        var fxDraft = draft
        fxDraft.currency = "EUR"
        #expect(
            FinanceCalculations.evaluateBudgetOverflow(
                draft: fxDraft, editing: nil, budgetSummary: summary, baseCurrency: "PLN", asOfDate: today
            ) == nil
        )
        var pausedDraft = draft
        pausedDraft.status = "Paused"
        #expect(
            FinanceCalculations.evaluateBudgetOverflow(
                draft: pausedDraft, editing: nil, budgetSummary: summary, baseCurrency: "PLN", asOfDate: today
            ) == nil
        )

        // Cost split preview: 100.00 with 20.00 fixed + 1 equal participant -> remaining 80 split between owner & participant = 40 each.
        let fixedItem = ShareDraftItem(participantName: "Ala", splitType: .fixedAmount, splitValueInput: "20.00")
        let equalItem = ShareDraftItem(participantName: "Ola", splitType: .equal)
        let preview = FinanceCalculations.computeCostSplitPreview(
            fullAmount: dec("100.00"),
            drafts: [fixedItem, equalItem]
        )
        #expect(preview.validationError == nil)
        #expect(preview.amountsByDraftId[fixedItem.id] == dec("20.00"))
        #expect(preview.amountsByDraftId[equalItem.id] == dec("40.00"))
        #expect(preview.ownerAmount == dec("40.00"))

        // Combined exceeding amount rejected.
        let tooHigh = ShareDraftItem(participantName: "Max", splitType: .fixedAmount, splitValueInput: "105.00")
        let invalidPreview = FinanceCalculations.computeCostSplitPreview(
            fullAmount: dec("100.00"),
            drafts: [tooHigh]
        )
        #expect(invalidPreview.validationError == .combinedSharesExceedAmount)

        // Fixed share > 0 on a 0.00 subscription must also be rejected.
        let fixedOnZero = ShareDraftItem(participantName: "Ala", splitType: .fixedAmount, splitValueInput: "1.00")
        let zeroPreview = FinanceCalculations.computeCostSplitPreview(
            fullAmount: dec("0.00"),
            drafts: [fixedOnZero]
        )
        #expect(zeroPreview.validationError == .combinedSharesExceedAmount)

        // Exchange rate parser allows up to 6 fractional digits.
        #expect(FinanceCalculations.parseExchangeRate("4,234567") == dec("4.234567"))
        #expect(FinanceCalculations.parseExchangeRate("4.2345678") == nil)
        #expect(FinanceCalculations.parseExchangeRate("0") == nil)

        // Settings budget limit validation & CategoryRequestDTO preserves limit.
        #expect(SettingsValidators.parseOptionalBudgetLimit("").value == nil)
        #expect(SettingsValidators.parseOptionalBudgetLimit("").isValid == true)
        #expect(SettingsValidators.parseOptionalBudgetLimit("0").isValid == false)
        let catReq = SettingsValidators.buildCategoryRequest(
            name: "Streaming",
            colorHex: "#047857",
            monthlyBudgetLimit: DecimalNumber(dec("120.50"))
        )
        #expect(catReq?.monthlyBudgetLimit?.value == dec("120.50"))
    }

    private func dec(_ string: String) -> Decimal {
        Decimal(string: string, locale: Locale(identifier: "en_US_POSIX"))!
    }
}
