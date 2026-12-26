package io.github.mily260.recura.data.remote

import org.junit.Assert.assertEquals
import org.junit.Test
import java.math.BigDecimal
import java.time.LocalDate

class CalendarAndCatalogSerializationTest {
    @Test
    fun deserializesCatalogCalendarForecastAndValidationProblemDetails() {
        val catalogJson = """
            [
              {
                "slug": "spotify",
                "name": "Spotify",
                "aliases": ["Spotify Music"],
                "category": "streaming",
                "icon": "spotify.svg",
                "websiteUrl": "https://www.spotify.com",
                "cancelUrl": "https://www.spotify.com/account/subscription/",
                "defaultCurrency": "PLN",
                "plans": [
                  { "name": "Individual", "price": 23.99, "intervalUnit": "Month", "intervalCount": 1 }
                ]
              }
            ]
        """.trimIndent()
        val catalog = RecuraJson.decodeFromString<List<CatalogServiceDto>>(catalogJson)
        assertEquals(BigDecimal("23.99"), catalog.single().plans.single().price)

        val calendarJson = """
            {
              "baseCurrency": "PLN",
              "from": "2026-12-01",
              "to": "2026-12-31",
              "missingCurrencies": [],
              "items": [
                {
                  "subscriptionId": "sub-1",
                  "name": "Netflix",
                  "icon": "netflix.svg",
                  "date": "2026-12-25",
                  "amountOriginal": 43.00,
                  "currencyOriginal": "PLN",
                  "amountBase": 43.00,
                  "kind": "Upcoming"
                }
              ]
            }
        """.trimIndent()
        val cal = RecuraJson.decodeFromString<CalendarDto>(calendarJson)
        assertEquals(LocalDate.of(2026, 12, 25), cal.items.single().date)
        assertEquals(BigDecimal("43.00"), cal.items.single().amountBase)

        val forecastJson = """
            {
              "baseCurrency": "PLN",
              "exchangeRateDate": "2026-12-25",
              "missingCurrencies": [],
              "months": [
                { "month": "2026-12", "totalBase": 342.80 },
                { "month": "2027-01", "totalBase": 355.10 }
              ]
            }
        """.trimIndent()
        val forecast = RecuraJson.decodeFromString<ForecastDto>(forecastJson)
        assertEquals(2, forecast.months.size)
        assertEquals(BigDecimal("355.10"), forecast.months[1].totalBase)

        val problemJson = """
            {
              "title": "One or more validation errors occurred.",
              "status": 400,
              "errors": {
                "promoEndsOn": ["PromoEndsOn is required when PromoAmount is set."]
              }
            }
        """.trimIndent()
        val problem = RecuraJson.decodeFromString<ProblemDetailsDto>(problemJson)
        assertEquals("PromoEndsOn is required when PromoAmount is set.", problem.firstMessage())
    }
}
