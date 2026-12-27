import Foundation
import Testing
@testable import Recura

struct Step94CrudAndCalendarTests {
    @Test func subscriptionFormValidatorValidatesRegularTrialAndPromoDrafts() throws {
        let anchor = try #require(CalendarDate(isoString: "2026-12-26"))
        let promoEnd = try #require(CalendarDate(isoString: "2027-03-15"))

        var draft = SubscriptionFormDraft(
            name: "Spotify",
            notes: "Family plan",
            icon: "spotify.svg",
            catalogSlug: "spotify",
            status: "Active",
            amountInput: "37,99",
            currency: "pln",
            intervalUnit: "Month",
            intervalCountInput: "1",
            billingAnchorDate: anchor,
            notifyDaysBeforeInput: "3",
            cancelUrl: "https://www.spotify.com/account/subscription/",
            promoEnabled: true,
            promoAmountInput: "9.99",
            promoEndsOn: promoEnd
        )

        guard case .valid(let request) = SubscriptionFormValidator.validate(draft) else {
            Issue.record("Expected valid request")
            return
        }
        #expect(request.currency == "PLN")
        #expect(request.amount.value == Decimal(string: "37.99", locale: Locale(identifier: "en_US_POSIX")))
        #expect(request.promoAmount?.value == Decimal(string: "9.99", locale: Locale(identifier: "en_US_POSIX")))
        #expect(request.promoEndsOn == promoEnd)

        // Reject >2 fractional digits
        draft.amountInput = "12.345"
        #expect(SubscriptionFormValidator.validate(draft) == .invalid(.invalidAmount))

        // Reject missing trial end date for Trial status
        draft.amountInput = "23.99"
        draft.status = "Trial"
        draft.trialEndDate = nil
        #expect(SubscriptionFormValidator.validate(draft) == .invalid(.trialEndDateRequired))

        // Reject invalid cancelUrl scheme
        draft.status = "Active"
        draft.cancelUrl = "javascript:alert(1)"
        #expect(SubscriptionFormValidator.validate(draft) == .invalid(.invalidCancelUrl))

        // Reject excessive interval count
        draft.cancelUrl = ""
        draft.intervalUnit = "Month"
        draft.intervalCountInput = "121"
        #expect(SubscriptionFormValidator.validate(draft) == .invalid(.invalidIntervalCount))
    }

    @Test func catalogSearchCategoryMatchAndWebcalFeedUrlResolution() {
        let services = [
            CatalogServiceDTO(
                slug: "spotify",
                name: "Spotify",
                aliases: ["Spotify Music"],
                category: "streaming",
                icon: "spotify.svg",
                websiteUrl: "https://spotify.com",
                cancelUrl: "https://spotify.com/account",
                defaultCurrency: "PLN"
            ),
            CatalogServiceDTO(
                slug: "hetzner",
                name: "Hetzner",
                aliases: ["Hetzner Cloud"],
                category: "cloud",
                icon: "hetzner.svg",
                websiteUrl: "https://hetzner.com",
                cancelUrl: "https://console.hetzner.cloud",
                defaultCurrency: "EUR"
            ),
        ]

        #expect(SubscriptionFormValidator.filterCatalog(services, query: "music").map(\.slug) == ["spotify"])
        #expect(SubscriptionFormValidator.filterCatalog(services, query: "cloud").map(\.slug) == ["hetzner"])

        let categories = [
            CategoryDTO(id: "c1", name: "Streaming & Media", colorHex: "#047857", icon: nil, updatedAt: ""),
        ]
        #expect(SubscriptionFormValidator.matchCategoryId(catalogCategory: "streaming", categories: categories) == "c1")

        let full = SubscriptionFormValidator.resolveFullFeedUrl(
            rawUrl: "/api/v1/calendar/feed/secret-token.ics",
            serverBaseUrl: "https://recura.mojdom.pl/"
        )
        #expect(full == "https://recura.mojdom.pl/api/v1/calendar/feed/secret-token.ics")
        #expect(
            SubscriptionFormValidator.toWebcalURL(fullFeedUrl: full)?.absoluteString
                == "webcal://recura.mojdom.pl/api/v1/calendar/feed/secret-token.ics"
        )
    }

    @Test func yearMonthNavigationAndCalendarForecastDecoding() throws {
        let dec2026 = try #require(YearMonth(isoString: "2026-12"))
        #expect(dec2026.next().isoString == "2027-01")
        #expect(dec2026.previous().isoString == "2026-11")
        #expect(dec2026.daysInMonth == 31)
        #expect(dec2026.leadingMondayOffset == 1) // 2026-12-01 is Tuesday -> Mon offset 1

        let calJSON = """
        {
          "baseCurrency": "PLN",
          "from": "2026-12-01",
          "to": "2026-12-31",
          "missingCurrencies": [],
          "items": [
            {
              "subscriptionId": "s1",
              "name": "Netflix",
              "icon": "netflix.svg",
              "date": "2026-12-28",
              "amountOriginal": 67.00,
              "currencyOriginal": "PLN",
              "amountBase": 67.00,
              "kind": "Scheduled"
            }
          ]
        }
        """
        let calendar = try JSONDecoder().decode(CalendarDTO.self, from: Data(calJSON.utf8))
        #expect(calendar.items.count == 1)
        #expect(calendar.items.first?.amountOriginal.value == Decimal(67))

        let forecastJSON = """
        {
          "baseCurrency": "PLN",
          "exchangeRateDate": "2026-12-26",
          "missingCurrencies": [],
          "months": [
            { "month": "2026-12", "totalBase": 342.80 },
            { "month": "2027-01", "totalBase": 389.90 }
          ]
        }
        """
        let forecast = try JSONDecoder().decode(ForecastDTO.self, from: Data(forecastJSON.utf8))
        #expect(forecast.months.count == 2)
        #expect(forecast.months[1].totalBase.value == Decimal(string: "389.90", locale: Locale(identifier: "en_US_POSIX")))
    }
}
