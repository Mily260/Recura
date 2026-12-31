package io.github.mily260.recura.data.remote

import io.github.mily260.recura.data.local.db.toDto
import io.github.mily260.recura.data.local.db.toEntity
import org.junit.Assert.assertEquals
import org.junit.Test
import java.math.BigDecimal
import java.time.LocalDate

class LedgerSerializationTest {
    @Test
    fun deserializesExactBigDecimalAndLocalDateFromDashboardAndPriceHistoryJson() {
        val dashboardJson = """
            {
              "baseCurrency": "PLN",
              "asOfDate": "2026-12-25",
              "exchangeRateDate": "2026-12-24",
              "missingCurrencies": [],
              "normalizedMonthlyTotal": 342.80,
              "normalizedYearlyTotal": 4113.60,
              "currentMonthSpent": 218.90,
              "currentMonthRemaining": 123.90,
              "activeSubscriptionsCount": 6,
              "trialSubscriptionsCount": 1,
              "categoryBreakdown": [
                {
                  "categoryId": "cat-1",
                  "categoryName": "Streaming",
                  "colorHex": "#047857",
                  "monthlyAmount": 134.00,
                  "yearlyAmount": 1608.00,
                  "percentage": 39.1,
                  "subscriptionCount": 2
                }
              ],
              "upcoming7Days": [
                {
                  "subscriptionId": "sub-1",
                  "name": "Hetzner",
                  "icon": "hetzner.svg",
                  "status": "Active",
                  "dueDate": "2026-12-31",
                  "daysUntilDue": 6,
                  "amountOriginal": 5.35,
                  "currencyOriginal": "EUR",
                  "amountBase": 22.90,
                  "isTrialEnding": false
                }
              ],
              "upcoming30Days": [],
              "underReviewCount": 2,
              "underReviewMonthlyTotal": 74.98
            }
        """.trimIndent()

        val parsed = RecuraJson.decodeFromString<DashboardDto>(dashboardJson)
        assertEquals(BigDecimal("342.80"), parsed.normalizedMonthlyTotal)
        assertEquals(BigDecimal("4113.60"), parsed.normalizedYearlyTotal)
        assertEquals(2, parsed.underReviewCount)
        assertEquals(BigDecimal("74.98"), parsed.underReviewMonthlyTotal)
        assertEquals(LocalDate.of(2026, 12, 25), parsed.asOfDate)
        assertEquals(BigDecimal("5.35"), parsed.upcoming7Days.single().amountOriginal)

        val recordJson = """
            {
              "id": "rec-1",
              "subscriptionId": "sub-1",
              "subscriptionName": "Hetzner",
              "billingDate": "2026-11-30",
              "amountOriginal": 5.35,
              "currencyOriginal": "EUR",
              "exchangeRateUsed": 4.281456,
              "amountBase": 22.91,
              "currencyBase": "PLN",
              "createdAt": "2026-11-30T08:00:00Z"
            }
        """.trimIndent()
        val record = RecuraJson.decodeFromString<PaymentRecordDto>(recordJson)
        assertEquals(BigDecimal("4.281456"), record.exchangeRateUsed)
        assertEquals(BigDecimal("22.91"), record.amountBase)
    }

    @Test
    fun cachedSubscriptionRoundTripPreservesExactAmountsAndPromoFields() {
        val original = SubscriptionDto(
            id = "sub-1",
            name = "Apple TV+",
            notes = "Family promo",
            icon = "apple-tv.svg",
            catalogSlug = "apple-tv",
            categoryId = "cat-1",
            categoryName = "Streaming",
            categoryColorHex = "#047857",
            paymentMethodId = "pm-1",
            paymentMethodName = "Revolut",
            status = "Active",
            amount = BigDecimal("34.99"),
            currency = "PLN",
            intervalUnit = "Month",
            intervalCount = 1,
            billingAnchorDate = LocalDate.of(2026, 1, 31),
            nextBillingDate = LocalDate.of(2026, 2, 28),
            trialEndDate = null,
            notifyDaysBefore = 3,
            cancelUrl = "https://tv.apple.com/settings",
            createdAt = "2026-01-31T00:00:00Z",
            updatedAt = "2026-02-01T00:00:00Z",
            promoAmount = BigDecimal("9.99"),
            promoEndsOn = LocalDate.of(2026, 3, 15),
            isUnderReview = true,
            auditIntervalMonths = 6,
            lastAuditedAt = "2026-01-31T10:00:00Z",
            nextAuditDate = LocalDate.of(2026, 7, 31),
            cancelledAt = null,
        )

        val restored = original.toEntity().toDto()
        assertEquals(original, restored)
    }

    @Test
    fun deserializesFinanceDashboardBudgetsSharesSettlementsAndManualPaymentRecords() {
        val dashboardJson = """
            {
              "baseCurrency": "PLN",
              "asOfDate": "2026-12-25",
              "normalizedMonthlyTotal": 400.00,
              "normalizedYearlyTotal": 4800.00,
              "currentMonthSpent": 120.00,
              "currentMonthRemaining": 80.00,
              "activeSubscriptionsCount": 4,
              "trialSubscriptionsCount": 0,
              "ownerNormalizedMonthlyTotal": 280.55,
              "ownerNormalizedYearlyTotal": 3366.60,
              "hasSharedSubscriptions": true,
              "pendingSettlementsTotal": 119.45,
              "pendingSettlementsCount": 2,
              "budgetSummary": {
                "baseCurrency": "PLN",
                "overallMonthlyLimit": 300.00,
                "overallMonthlySpend": 280.55,
                "overallUtilizationPercent": 93.5,
                "isOverallWarning": true,
                "isOverallExceeded": false,
                "categories": [
                  {
                    "categoryId": "cat-1",
                    "categoryName": "Streaming",
                    "colorHex": "#047857",
                    "monthlyLimit": 100.00,
                    "currentMonthlySpend": 112.50,
                    "utilizationPercent": 112.5,
                    "isWarning": false,
                    "isExceeded": true
                  }
                ]
              },
              "upcomingContractDeadlines": [
                {
                  "subscriptionId": "sub-gym",
                  "name": "Gym Pro",
                  "contractEndDate": "2027-02-01",
                  "cancellationDeadline": "2027-01-02",
                  "daysUntilDeadline": 8,
                  "noticePeriodDays": 30,
                  "autoRenewMonths": 12
                }
              ]
            }
        """.trimIndent()
        val dashboard = RecuraJson.decodeFromString<DashboardDto>(dashboardJson)
        assertEquals(true, dashboard.hasSharedSubscriptions)
        assertEquals(BigDecimal("280.55"), dashboard.ownerNormalizedMonthlyTotal)
        assertEquals(BigDecimal("119.45"), dashboard.pendingSettlementsTotal)
        assertEquals(2, dashboard.pendingSettlementsCount)
        assertEquals(BigDecimal("93.5"), dashboard.budgetSummary?.overallUtilizationPercent)
        assertEquals(true, dashboard.budgetSummary?.isOverallWarning)
        assertEquals(true, dashboard.budgetSummary?.categories?.single()?.isExceeded)
        assertEquals(LocalDate.of(2027, 1, 2), dashboard.upcomingContractDeadlines.single().cancellationDeadline)

        // Explicit null optional lists from backend/cache default cleanly without throwing.
        val legacyDashboardJson = """
            {
              "baseCurrency": "PLN",
              "asOfDate": "2026-12-25",
              "normalizedMonthlyTotal": 100.00,
              "normalizedYearlyTotal": 1200.00,
              "currentMonthSpent": 0,
              "currentMonthRemaining": 100.00,
              "activeSubscriptionsCount": 1,
              "trialSubscriptionsCount": 0,
              "upcomingContractDeadlines": null
            }
        """.trimIndent()
        val legacyDashboard = RecuraJson.decodeFromString<DashboardDto>(legacyDashboardJson)
        assertEquals(false, legacyDashboard.hasSharedSubscriptions)
        assertEquals(null, legacyDashboard.ownerNormalizedMonthlyTotal)
        assertEquals(0, legacyDashboard.upcomingContractDeadlines.size)

        val sharesJson = """
            {
              "subscriptionId": "sub-1",
              "fullAmountOriginal": 60.00,
              "ownerAmountOriginal": 20.00,
              "currency": "PLN",
              "shares": [
                {
                  "id": "sh-1",
                  "participantName": "Ala",
                  "participantEmail": "ala@example.com",
                  "linkedUserId": "u-2",
                  "splitType": "FixedAmount",
                  "splitValue": 25.00,
                  "isActive": true,
                  "calculatedAmountOriginal": 25.00
                },
                {
                  "id": "sh-2",
                  "participantName": "Jan",
                  "splitType": "Percentage",
                  "splitValue": 25.00,
                  "isActive": true,
                  "calculatedAmountOriginal": 15.00
                }
              ]
            }
        """.trimIndent()
        val shares = RecuraJson.decodeFromString<SubscriptionSharesResponseDto>(sharesJson)
        assertEquals(BigDecimal("20.00"), shares.ownerAmountOriginal)
        assertEquals(ShareSplitType.FixedAmount, shares.shares[0].splitType)
        assertEquals(ShareSplitType.Percentage, shares.shares[1].splitType)
        assertEquals("u-2", shares.shares[0].linkedUserId)

        val paymentJson = """
            {
              "id": "pr-1",
              "subscriptionId": "sub-1",
              "subscriptionName": "Spotify",
              "billingDate": "2026-12-01",
              "amountOriginal": 49.99,
              "currencyOriginal": "PLN",
              "exchangeRateUsed": 1.000000,
              "amountBase": 49.99,
              "currencyBase": "PLN",
              "createdAt": "2026-12-01T12:00:00Z",
              "isManualOverride": true,
              "isManualEntry": true,
              "isRefunded": true,
              "refundedAmountBase": 10.00,
              "netAmountBase": 39.99,
              "notes": "Partial promo credit",
              "settlements": [
                {
                  "id": "st-1",
                  "paymentRecordId": "pr-1",
                  "subscriptionId": "sub-1",
                  "subscriptionName": "Spotify",
                  "billingDate": "2026-12-01",
                  "participantName": "Ala",
                  "amountOriginal": 25.00,
                  "currencyOriginal": "PLN",
                  "amountBase": 25.00,
                  "currencyBase": "PLN",
                  "isPaid": false
                }
              ]
            }
        """.trimIndent()
        val payment = RecuraJson.decodeFromString<PaymentRecordDto>(paymentJson)
        assertEquals(true, payment.isManualEntry)
        assertEquals(true, payment.isManualOverride)
        assertEquals(true, payment.isRefunded)
        assertEquals(BigDecimal("10.00"), payment.refundedAmountBase)
        assertEquals(BigDecimal("39.99"), payment.netAmountBase)
        assertEquals("Ala", payment.settlements.single().participantName)
    }

    @Test
    fun cachedContractShareAndCategoryBudgetRoundTripPreservesExactValues() {
        val sub = SubscriptionDto(
            id = "sub-contract",
            name = "Mobile Plan",
            status = "Active",
            amount = BigDecimal("79.99"),
            currency = "PLN",
            intervalUnit = "Month",
            intervalCount = 1,
            billingAnchorDate = LocalDate.of(2026, 1, 15),
            nextBillingDate = LocalDate.of(2027, 1, 15),
            notifyDaysBefore = 7,
            createdAt = "2026-01-15T00:00:00Z",
            updatedAt = "2026-01-15T00:00:00Z",
            contractEndDate = LocalDate.of(2027, 6, 30),
            noticePeriodDays = 30,
            autoRenewMonths = 12,
            cancellationDeadline = LocalDate.of(2027, 5, 31),
            activeSharesCount = 1,
            ownerAmountOriginal = BigDecimal("39.99"),
        )
        assertEquals(sub, sub.toEntity().toDto())

        val cat = CategoryDto(
            id = "cat-telecom",
            name = "Telecom",
            colorHex = "#2563EB",
            updatedAt = "2026-01-15T00:00:00Z",
            monthlyBudgetLimit = BigDecimal("150.00"),
        )
        assertEquals(cat, cat.toEntity().toDto())
    }
}
