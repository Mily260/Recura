import Foundation
import Testing
@testable import Recura

struct LedgerStep93Tests {
    @Test func decodesDashboardAndPriceHistoryWithExactDecimals() throws {
        let dashboardJSON = """
        {
          "baseCurrency": "PLN",
          "asOfDate": "2026-12-26",
          "exchangeRateDate": "2026-12-26",
          "missingCurrencies": ["JPY"],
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
              "monthlyAmount": 90.99,
              "yearlyAmount": 1091.88,
              "percentage": 26.5,
              "subscriptionCount": 2
            }
          ],
          "upcoming7Days": [
            {
              "subscriptionId": "sub-1",
              "name": "Netflix",
              "icon": "netflix.svg",
              "status": "Active",
              "dueDate": "2026-12-28",
              "daysUntilDue": 2,
              "amountOriginal": 67.00,
              "currencyOriginal": "PLN",
              "amountBase": 67.00,
              "isTrialEnding": false
            }
          ],
          "upcoming30Days": []
        }
        """

        let dashboard = try JSONDecoder().decode(DashboardDTO.self, from: Data(dashboardJSON.utf8))
        #expect(dashboard.baseCurrency == "PLN")
        #expect(dashboard.normalizedMonthlyTotal.value == Decimal(string: "342.80", locale: Locale(identifier: "en_US_POSIX")))
        #expect(dashboard.missingCurrencies == ["JPY"])
        #expect(dashboard.upcoming7Days.first?.dueDate.isoString == "2026-12-28")

        let historyJSON = """
        {
          "subscriptionId": "sub-1",
          "subscriptionName": "Netflix",
          "baseCurrency": "PLN",
          "lifetimeSpendBase": 1482.00,
          "paymentCount": 24,
          "skippedOtherBaseCurrencyCount": 0,
          "points": [
            { "billingDate": "2025-01-15", "amountOriginal": 60.00, "currencyOriginal": "PLN" },
            { "billingDate": "2026-06-15", "amountOriginal": 67.00, "currencyOriginal": "PLN" }
          ],
          "latestChange": {
            "subscriptionId": "sub-1",
            "subscriptionName": "Netflix",
            "previousAmount": 60.00,
            "currentAmount": 67.00,
            "currency": "PLN",
            "percentChange": 11.7,
            "changedOn": "2026-06-15"
          }
        }
        """

        let history = try JSONDecoder().decode(SubscriptionPriceHistoryDTO.self, from: Data(historyJSON.utf8))
        #expect(history.lifetimeSpendBase.value == Decimal(1482))
        #expect(history.points.count == 2)
        #expect(history.latestChange?.percentChange.value == Decimal(string: "11.7", locale: Locale(identifier: "en_US_POSIX")))
    }

    @Test func filtersAndSortsSubscriptionsWithPromotionalPricingBoundary() throws {
        let dec26 = try #require(CalendarDate(isoString: "2026-12-26"))
        let dec27 = try #require(CalendarDate(isoString: "2026-12-27"))

        let subPromo = SubscriptionDTO(
            id: "1",
            name: "Spotify",
            notes: "Family music",
            icon: "spotify.svg",
            catalogSlug: "spotify",
            categoryId: "cat-music",
            categoryName: "Music",
            categoryColorHex: "#047857",
            paymentMethodId: "pm-1",
            paymentMethodName: "Revolut",
            status: "Active",
            amount: DecimalNumber(Decimal(string: "37.99", locale: Locale(identifier: "en_US_POSIX"))!),
            currency: "PLN",
            intervalUnit: "Month",
            intervalCount: 1,
            billingAnchorDate: dec26,
            nextBillingDate: try #require(CalendarDate(isoString: "2027-01-05")),
            trialEndDate: nil,
            notifyDaysBefore: 3,
            cancelUrl: nil,
            createdAt: "2026-01-01T00:00:00Z",
            updatedAt: "2026-01-01T00:00:00Z",
            promoAmount: DecimalNumber(Decimal(string: "9.99", locale: Locale(identifier: "en_US_POSIX"))!),
            promoEndsOn: dec26
        )

        let subRegular = SubscriptionDTO(
            id: "2",
            name: "Hetzner",
            notes: "VPS",
            icon: "hetzner.svg",
            catalogSlug: "hetzner",
            categoryId: "cat-cloud",
            categoryName: "Cloud",
            categoryColorHex: "#1E1D1B",
            paymentMethodId: "pm-2",
            paymentMethodName: "Visa",
            status: "Trial",
            amount: DecimalNumber(Decimal(string: "20.00", locale: Locale(identifier: "en_US_POSIX"))!),
            currency: "EUR",
            intervalUnit: "Month",
            intervalCount: 1,
            billingAnchorDate: dec26,
            nextBillingDate: try #require(CalendarDate(isoString: "2026-12-30")),
            trialEndDate: CalendarDate(isoString: "2026-12-30"),
            notifyDaysBefore: 2,
            cancelUrl: nil,
            createdAt: "2026-01-01T00:00:00Z",
            updatedAt: "2026-01-01T00:00:00Z",
            promoAmount: nil,
            promoEndsOn: nil
        )

        // Inclusive boundary: promo is active ON promoEndsOn and expires the next day.
        #expect(SubscriptionFilter.isPromoActive(subPromo, onDate: dec26) == true)
        #expect(SubscriptionFilter.effectiveAmount(subPromo, onDate: dec26) == Decimal(string: "9.99", locale: Locale(identifier: "en_US_POSIX")))
        #expect(SubscriptionFilter.isPromoActive(subPromo, onDate: dec27) == false)
        #expect(SubscriptionFilter.effectiveAmount(subPromo, onDate: dec27) == Decimal(string: "37.99", locale: Locale(identifier: "en_US_POSIX")))

        // AmountDesc uses effectiveAmount: on Dec 26 Hetzner (20) > Spotify promo (9.99); on Dec 27 Spotify (37.99) > Hetzner (20).
        let sortedOnPromoDay = SubscriptionFilter.apply([subPromo, subRegular], criteria: SubscriptionFilterCriteria(sort: .amountDesc), onDate: dec26)
        #expect(sortedOnPromoDay.map(\.id) == ["2", "1"])

        let sortedAfterPromo = SubscriptionFilter.apply([subPromo, subRegular], criteria: SubscriptionFilterCriteria(sort: .amountDesc), onDate: dec27)
        #expect(sortedAfterPromo.map(\.id) == ["1", "2"])

        // Search & facet filtering
        let byNotes = SubscriptionFilter.apply([subPromo, subRegular], criteria: SubscriptionFilterCriteria(query: "vps"), onDate: dec26)
        #expect(byNotes.map(\.id) == ["2"])

        let byCurrency = SubscriptionFilter.apply([subPromo, subRegular], criteria: SubscriptionFilterCriteria(currency: "PLN"), onDate: dec26)
        #expect(byCurrency.map(\.id) == ["1"])
    }

    @MainActor
    @Test func swiftDataCacheStorePersistsAndClearsAllEntries() throws {
        let cache = RecuraCacheStore(inMemory: true)
        let now = Date(timeIntervalSince1970: 1_798_310_000)

        let category = CategoryDTO(id: "c1", name: "Streaming", colorHex: "#047857", icon: nil, updatedAt: "2026-12-26T00:00:00Z")
        cache.save(key: RecuraCacheStore.Key.categories, value: [category], syncedAt: now)

        let loaded: [CategoryDTO]? = cache.decode(RecuraCacheStore.Key.categories)
        #expect(loaded == [category])

        cache.clearAll()
        let afterWipe = cache.loadSnapshot()
        #expect(afterWipe.dashboard == nil)
        #expect(afterWipe.categories.isEmpty)
        #expect(afterWipe.subscriptions.isEmpty)
    }
}
