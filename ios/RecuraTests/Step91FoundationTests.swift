import Testing
import UIKit
@testable import Recura

struct Step91FoundationTests {
    @Test func resolvesCatalogIconKeysFromSlugsAndSvgFilenames() {
        #expect(CatalogIconKey.resolve("spotify.svg") == "catalog-spotify")
        #expect(CatalogIconKey.resolve("Spotify") == "catalog-spotify")
        #expect(CatalogIconKey.resolve("/catalog/icons/apple-icloud.svg") == "catalog-apple-icloud")
        #expect(CatalogIconKey.resolve("  1password.svg ") == "catalog-1password")
        #expect(CatalogIconKey.resolve("../secret.svg") == nil)
        #expect(CatalogIconKey.resolve("   ") == nil)
        #expect(CatalogIconKey.resolve(nil) == nil)
    }

    @Test func masksMoneyInPrivacyMode() {
        #expect(MoneyMasker.display("342,80 zł", isPrivate: false) == "342,80 zł")
        #expect(MoneyMasker.display("342,80 zł", isPrivate: true) == MoneyMasker.placeholder)
    }

    @Test func mapsThemeModeColorSchemes() {
        #expect(ThemeMode.system.colorScheme == nil)
        #expect(ThemeMode.light.colorScheme == .light)
        #expect(ThemeMode.dark.colorScheme == .dark)
        #expect(RecuraTab.allCases == [.dashboard, .subscriptions, .calendar, .reports, .settings])
    }

    @MainActor
    @Test func loadsBundledBrandAndCatalogVectorIcons() {
        #expect(UIImage(named: "RecuraMark") != nil)
        #expect(UIImage(named: "catalog-spotify") != nil)
        #expect(UIImage(named: "catalog-netflix") != nil)
        #expect(UIImage(named: "catalog-allegro-smart") != nil)
    }
}
