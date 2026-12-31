import Foundation
import Testing
@testable import Recura

struct Step95SettingsTests {
    @Test func profileCategoryAndPaymentMethodValidators() {
        let profile = SettingsValidators.buildProfileRequest(
            baseCurrency: "pln",
            timezone: "Europe/Warsaw",
            locale: "PL",
            notifyTimeHHmm: "09:30"
        )
        #expect(profile == UpdateProfileRequestDTO(
            baseCurrency: "PLN",
            timezone: "Europe/Warsaw",
            locale: "pl",
            notifyTimeLocal: "09:30:00"
        ))
        #expect(SettingsValidators.buildProfileRequest(baseCurrency: "PL", timezone: "Europe/Warsaw", locale: "pl", notifyTimeHHmm: "09:00") == nil)
        #expect(SettingsValidators.buildProfileRequest(baseCurrency: "PLN", timezone: "Mars/Olympus", locale: "pl", notifyTimeHHmm: "09:00") == nil)
        #expect(SettingsValidators.formatTimeShort("09:05:00") == "09:05")

        #expect(SettingsValidators.buildCategoryRequest(name: "Streaming", colorHex: "#047857")?.colorHex == "#047857")
        #expect(SettingsValidators.buildCategoryRequest(name: "Bad", colorHex: "green") == nil)

        let card = SettingsValidators.buildPaymentMethodRequest(name: "Revolut", type: "Card", expiryMonthInput: "08", expiryYearInput: "2028")
        #expect(card?.expiryMonth == 8 && card?.expiryYear == 2028)
        #expect(SettingsValidators.buildPaymentMethodRequest(name: "Half", type: "Card", expiryMonthInput: "08", expiryYearInput: "") == nil)
        #expect(SettingsValidators.buildPaymentMethodRequest(name: "PayPal", type: "PayPal", expiryMonthInput: "", expiryYearInput: "")?.expiryMonth == nil)
    }

    @Test func webhookConfigPreservesSecretWhenTokenLeftBlankAndValidatesTelegram() throws {
        let ntfyKeepSecret = try #require(
            SettingsValidators.buildWebhookConfigJson(
                url: "https://ntfy.mojdom.pl/recura",
                preset: "Ntfy",
                chatId: "",
                token: ""
            )
        )
        // Omitting `token` key guarantees backend PUT preserves the existing secret.
        #expect(!ntfyKeepSecret.contains("\"token\""))

        let ntfyNewSecret = try #require(
            SettingsValidators.buildWebhookConfigJson(
                url: "https://ntfy.mojdom.pl/recura",
                preset: "Ntfy",
                chatId: "",
                token: "tk_secret"
            )
        )
        #expect(ntfyNewSecret.contains("\"token\":\"tk_secret\""))

        #expect(
            SettingsValidators.buildWebhookConfigJson(
                url: "https://api.telegram.org/bot123/sendMessage",
                preset: "Telegram",
                chatId: "",
                token: ""
            ) == nil
        )
        #expect(
            SettingsValidators.buildWebhookConfigJson(
                url: "https://api.telegram.org/bot123/sendMessage",
                preset: "Telegram",
                chatId: "-10012345",
                token: ""
            ) != nil
        )
    }

    @Test func oidcAdminValidatorAndBackupImportWrapper() throws {
        let oidc = try #require(
            SettingsValidators.buildOidcProviderRequest(
                slug: "Pocket-ID",
                displayName: "Pocket ID",
                issuer: "https://id.mojdom.pl/",
                clientId: "recura-client",
                clientSecret: "",
                clearClientSecret: false,
                scopes: "openid   profile email",
                isEnabled: true,
                autoRegister: true
            )
        )
        #expect(oidc.slug == "pocket-id")
        #expect(oidc.issuer == "https://id.mojdom.pl")
        #expect(oidc.clientSecret == nil)
        #expect(oidc.scopes == "openid profile email")
        #expect(
            SettingsValidators.buildOidcCallbackUrl(serverUrl: "https://recura.mojdom.pl/", slug: "Pocket-ID")
                == "https://recura.mojdom.pl/api/v1/auth/oidc/pocket-id/callback"
        )

        // Reject missing openid scope or public HTTP issuer
        #expect(
            SettingsValidators.buildOidcProviderRequest(
                slug: "bad", displayName: "Bad", issuer: "http://auth.example.com",
                clientId: "cid", clientSecret: "", clearClientSecret: false,
                scopes: "openid", isEnabled: true, autoRegister: true
            ) == nil
        )
        #expect(
            SettingsValidators.buildOidcProviderRequest(
                slug: "bad", displayName: "Bad", issuer: "https://auth.example.com",
                clientId: "cid", clientSecret: "", clearClientSecret: false,
                scopes: "profile email", isEnabled: true, autoRegister: true
            ) == nil
        )

        // Reject LAN HTTP issuer, accept loopback HTTP issuer
        #expect(
            SettingsValidators.buildOidcProviderRequest(
                slug: "lan", displayName: "LAN", issuer: "http://192.168.1.10:9000",
                clientId: "cid", clientSecret: "", clearClientSecret: false,
                scopes: "openid", isEnabled: true, autoRegister: true
            ) == nil
        )
        #expect(
            SettingsValidators.buildOidcProviderRequest(
                slug: "local", displayName: "Local", issuer: "http://localhost:8080/realms/recura",
                clientId: "cid", clientSecret: "", clearClientSecret: false,
                scopes: "openid", isEnabled: true, autoRegister: true
            ) != nil
        )

        let rawBackup = Data("{\"version\":1,\"subscriptions\":[]}".utf8)
        let wrapped = try #require(SettingsValidators.wrapImportBackupJson(rawDocumentData: rawBackup, mode: "Merge"))
        let obj = try #require(JSONSerialization.jsonObject(with: wrapped) as? [String: Any])
        #expect(obj["mode"] as? String == "Merge")
        #expect((obj["data"] as? [String: Any])?["version"] as? Int == 1)
        #expect(SettingsValidators.wrapImportBackupJson(rawDocumentData: Data("[]".utf8), mode: "Merge") == nil)
    }

    @Test func masksWebhookSecretsAndEnforcesImportFileSizeLimit() throws {
        let discord = SettingsValidators.maskWebhookUrlForDisplay(
            "https://discord.com/api/webhooks/123456/super-secret-token"
        )
        #expect(discord.hasPrefix("https://discord.com/"))
        #expect(!discord.contains("super-secret-token"))

        let telegram = SettingsValidators.maskWebhookUrlForDisplay(
            "https://user:pass@api.telegram.org/bot12345:AAHsecret/sendMessage?token=xyz"
        )
        #expect(!telegram.contains("user:pass"))
        #expect(!telegram.contains("AAHsecret"))
        #expect(!telegram.contains("xyz"))

        let dir = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: dir) }

        let okFile = dir.appendingPathComponent("ok.json")
        try Data("0123456789".utf8).write(to: okFile)
        #expect(SettingsValidators.readDataWithLimit(from: okFile, maxBytes: 10) == Data("0123456789".utf8))

        let bigFile = dir.appendingPathComponent("big.json")
        try Data("01234567890".utf8).write(to: bigFile)
        #expect(SettingsValidators.readDataWithLimit(from: bigFile, maxBytes: 10) == nil)
    }
}
