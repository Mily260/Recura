package io.github.mily260.recura.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class SettingsValidatorsTest {
    @Test
    fun validatesProfileAndNormalizesTimeAndCurrency() {
        val ok = SettingsValidators.buildProfileRequest(" pln ", "Europe/Warsaw", "PL", "09:30")
        assertNotNull(ok)
        assertEquals("PLN", ok!!.baseCurrency)
        assertEquals("pl", ok.locale)
        assertEquals("09:30:00", ok.notifyTimeLocal)
        assertEquals("09:30", SettingsValidators.formatTimeShort("09:30:00"))

        assertNull(SettingsValidators.buildProfileRequest("PL", "Europe/Warsaw", "pl", "09:30"))
        assertNull(SettingsValidators.buildProfileRequest("PLN", "Mars/Olympus", "pl", "09:30"))
        assertNull(SettingsValidators.buildProfileRequest("PLN", "Europe/Warsaw", "de", "09:30"))
        assertNull(SettingsValidators.buildProfileRequest("PLN", "Europe/Warsaw", "pl", "25:99"))
    }

    @Test
    fun validatesCategoryColorAndPaymentMethodExpiryPair() {
        val cat = SettingsValidators.buildCategoryRequest("Streaming", "#047857")
        assertEquals("#047857", cat?.colorHex)
        assertNull(SettingsValidators.buildCategoryRequest("Streaming", "green"))

        val pmNoExpiry = SettingsValidators.buildPaymentMethodRequest("PayPal", "PayPal", "", "")
        assertNotNull(pmNoExpiry)
        assertNull(pmNoExpiry!!.expiryMonth)

        val pmWithExpiry = SettingsValidators.buildPaymentMethodRequest("Revolut", "Card", "12", "2028")
        assertEquals(12, pmWithExpiry?.expiryMonth)
        assertEquals(2028, pmWithExpiry?.expiryYear)

        // Month without year is invalid
        assertNull(SettingsValidators.buildPaymentMethodRequest("Revolut", "Card", "12", ""))
        assertNull(SettingsValidators.buildPaymentMethodRequest("Revolut", "Card", "13", "2028"))
    }

    @Test
    fun validatesWebhookPresetsAndTelegramChatId() {
        val ntfy = SettingsValidators.buildWebhookConfigJson(
            url = "https://ntfy.sh/recura-alerts",
            preset = "Ntfy",
            chatId = "",
            token = "tk_123",
        )
        assertNotNull(ntfy)
        val parsed = SettingsValidators.parseWebhookConfig(ntfy!!)
        assertEquals("Ntfy", parsed.preset)
        assertEquals("https://ntfy.sh/recura-alerts", parsed.url)

        // Telegram requires chatId
        assertNull(
            SettingsValidators.buildWebhookConfigJson(
                url = "https://api.telegram.org/bot123/sendMessage",
                preset = "Telegram",
                chatId = "",
                token = "",
            ),
        )
        assertNotNull(
            SettingsValidators.buildWebhookConfigJson(
                url = "https://api.telegram.org/bot123/sendMessage",
                preset = "Telegram",
                chatId = "123456789",
                token = "",
            ),
        )
    }

    @Test
    fun validatesOidcProviderAndBuildsCallbackUrl() {
        val req = SettingsValidators.buildOidcProviderRequest(
            slug = "Authentik",
            displayName = "Home Authentik",
            issuer = "https://auth.example.com/application/o/recura/",
            clientId = "client-1",
            clientSecret = "",
            clearClientSecret = false,
            scopes = "openid  profile   email",
            isEnabled = true,
            autoRegister = true,
        )
        assertNotNull(req)
        assertEquals("authentik", req!!.slug)
        assertEquals("https://auth.example.com/application/o/recura", req.issuer)
        assertEquals("openid profile email", req.scopes)

        // Missing openid scope or public HTTP issuer rejected
        assertNull(
            SettingsValidators.buildOidcProviderRequest(
                slug = "bad",
                displayName = "Bad",
                issuer = "https://auth.example.com",
                clientId = "id",
                clientSecret = "",
                clearClientSecret = false,
                scopes = "profile email",
                isEnabled = true,
                autoRegister = true,
            ),
        )
        assertNull(
            SettingsValidators.buildOidcProviderRequest(
                slug = "bad",
                displayName = "Bad",
                issuer = "http://auth.example.com",
                clientId = "id",
                clientSecret = "",
                clearClientSecret = false,
                scopes = "openid",
                isEnabled = true,
                autoRegister = true,
            ),
        )

        assertEquals(
            "https://recura.mojdom.pl/api/v1/auth/oidc/authentik/callback",
            SettingsValidators.buildOidcCallbackUrl("https://recura.mojdom.pl/", "Authentik"),
        )
    }

    @Test
    fun wrapsValidBackupJsonAndRejectsMalformedJson() {
        val wrapped = SettingsValidators.wrapImportBackupJson("""{"version":1,"subscriptions":[]}""", "Merge")
        assertNotNull(wrapped)
        assertTrue(wrapped!!.contains("\"mode\":\"Merge\""))
        assertTrue(wrapped.contains("\"version\":1"))

        assertNull(SettingsValidators.wrapImportBackupJson("not-json", "Merge"))
        assertNull(SettingsValidators.wrapImportBackupJson("[1,2,3]", "Merge"))
        assertNull(SettingsValidators.wrapImportBackupJson("""{"version":1}""", "InvalidMode"))
    }
}
