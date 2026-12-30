package io.github.mily260.recura.data.remote

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigDecimal
import java.time.LocalDate

class AnalyticsSerializationTest {
    @Test
    fun deserializesWhatIfAndMonthlyWrappedWithExactBigDecimals() {
        val whatIfJson = """
            {
              "baseCurrency": "PLN",
              "asOfDate": "2026-12-30",
              "exchangeRateDate": "2026-12-29",
              "missingCurrencies": ["JPY"],
              "currentMonthlyTotal": 250.50,
              "currentYearlyTotal": 3006.00,
              "savingsMonthly": 43.99,
              "savingsYearly": 527.88,
              "savingsPercent": 17.6,
              "projectedMonthlyTotal": 206.51,
              "projectedYearlyTotal": 2478.12,
              "selectedActiveCount": 1,
              "selectedItems": [
                {
                  "subscriptionId": "sub-1",
                  "name": "Netflix",
                  "monthlyAmountBase": 43.99,
                  "yearlyAmountBase": 527.88,
                  "missingRate": false
                }
              ]
            }
        """.trimIndent()

        val whatIf = RecuraJson.decodeFromString<WhatIfResponseDto>(whatIfJson)
        assertEquals(BigDecimal("43.99"), whatIf.savingsMonthly)
        assertEquals(BigDecimal("527.88"), whatIf.savingsYearly)
        assertEquals(BigDecimal("17.6"), whatIf.savingsPercent)
        assertEquals(BigDecimal("206.51"), whatIf.projectedMonthlyTotal)
        assertEquals(LocalDate.of(2026, 12, 30), whatIf.asOfDate)
        assertEquals(listOf("JPY"), whatIf.missingCurrencies)

        val monthlyJson = """
            {
              "year": 2026,
              "month": 12,
              "baseCurrency": "PLN",
              "exchangeRateDate": "2026-12-29",
              "missingCurrencies": [],
              "totalSpent": 199.90,
              "projectedRemaining": 49.99,
              "previousMonthSpent": 180.00,
              "deltaPercent": 11.1,
              "paymentCount": 4,
              "activeSubscriptionCount": 5,
              "categoryBreakdown": [
                {
                  "categoryId": "cat-1",
                  "categoryName": "Streaming",
                  "colorHex": "#047857",
                  "amount": 99.90,
                  "percentage": 50.0,
                  "paymentCount": 2
                }
              ],
              "priceIncreases": [
                {
                  "subscriptionId": "sub-1",
                  "subscriptionName": "Spotify",
                  "previousAmount": 23.99,
                  "currentAmount": 29.99,
                  "currency": "PLN",
                  "percentChange": 25.0,
                  "changedOn": "2026-12-10"
                }
              ],
              "cancelledSavingsThisMonth": 34.99,
              "cancelledServices": [
                {
                  "subscriptionId": "sub-2",
                  "name": "Apple TV+",
                  "savedAmountInPeriod": 34.99,
                  "annualizedSavings": 419.88,
                  "cancelledOn": "2026-12-01"
                }
              ],
              "underReviewCount": 2,
              "underReviewMonthlyPotential": 79.98
            }
        """.trimIndent()

        val monthly = RecuraJson.decodeFromString<MonthlyWrappedResponseDto>(monthlyJson)
        assertEquals(2026, monthly.year)
        assertEquals(12, monthly.month)
        assertEquals(BigDecimal("199.90"), monthly.totalSpent)
        assertEquals(BigDecimal("34.99"), monthly.cancelledSavingsThisMonth)
        assertEquals(BigDecimal("419.88"), monthly.cancelledServices.single().annualizedSavings)
        assertEquals(2, monthly.underReviewCount)
        assertEquals(BigDecimal("79.98"), monthly.underReviewMonthlyPotential)
    }

    @Test
    fun deserializesYearlyWrappedAndSummaryPreferencesAndBulkResponses() {
        val yearlyJson = """
            {
              "year": 2026,
              "baseCurrency": "PLN",
              "exchangeRateDate": "2026-12-29",
              "missingCurrencies": [],
              "totalSpent": 2400.00,
              "previousYearSpent": 2100.00,
              "deltaPercent": 14.3,
              "averageMonthlySpend": 200.00,
              "heaviestPastMonth": "2026-09",
              "heaviestPastMonthAmount": 410.00,
              "paymentCount": 42,
              "activeSubscriptionCount": 7,
              "monthlySpendSeries": [
                { "month": "2026-09", "amount": 410.00, "chargeCount": 5, "isHeaviest": true }
              ],
              "categoryBreakdown": [],
              "topPriceIncreases": [],
              "cancelledSavingsInYear": 120.00,
              "cancelledAnnualizedSavings": 360.00,
              "cancelledServices": [],
              "upcomingYear": 2027,
              "heaviestUpcomingMonth": "2027-03",
              "heaviestUpcomingMonthAmount": 520.50,
              "upcomingYearHeatmap": [
                { "month": "2027-03", "amount": 520.50, "chargeCount": 6, "isHeaviest": true }
              ],
              "underReviewCount": 1,
              "underReviewYearlyPotential": 239.88
            }
        """.trimIndent()

        val yearly = RecuraJson.decodeFromString<YearlyWrappedResponseDto>(yearlyJson)
        assertEquals(2027, yearly.upcomingYear)
        assertEquals("2027-03", yearly.heaviestUpcomingMonth)
        assertEquals(BigDecimal("520.50"), yearly.heaviestUpcomingMonthAmount)
        assertTrue(yearly.upcomingYearHeatmap.single().isHeaviest)
        assertEquals(BigDecimal("239.88"), yearly.underReviewYearlyPotential)

        val prefs = RecuraJson.decodeFromString<NotificationSummaryPreferencesDto>(
            """{"monthlySummaryEnabled":true,"yearlySummaryEnabled":false}""",
        )
        assertTrue(prefs.monthlySummaryEnabled)
        assertEquals(false, prefs.yearlySummaryEnabled)

        val bulk = RecuraJson.decodeFromString<BulkSubscriptionActionResponseDto>("""{"affectedCount":3}""")
        assertEquals(3, bulk.affectedCount)

        val sendReq = RecuraJson.encodeToString(SendWrappedRequestDto(kind = "Monthly", year = 2026, month = 12))
        assertTrue(sendReq.contains("\"kind\":\"Monthly\""))
        assertTrue(sendReq.contains("\"month\":12"))
    }
}
