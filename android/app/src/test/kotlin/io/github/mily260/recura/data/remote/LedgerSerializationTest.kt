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
}
