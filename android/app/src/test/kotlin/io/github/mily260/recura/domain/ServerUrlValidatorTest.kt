package io.github.mily260.recura.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ServerUrlValidatorTest {
    @Test
    fun acceptsHttpsAndNormalizesTrailingSlashAndDefaultPort() {
        val result = ServerUrlValidator.validate("  https://recura.example.com:443/  ", allowLanHttp = false)
        assertEquals(ServerUrlValidationResult.Valid("https://recura.example.com", isLanHttp = false), result)

        val customPort = ServerUrlValidator.validate("https://recura.example.com:8443/app/", allowLanHttp = false)
        assertEquals(ServerUrlValidationResult.Valid("https://recura.example.com:8443/app", isLanHttp = false), customPort)
    }

    @Test
    fun rejectsPublicHttpEvenWhenLanConsentEnabled() {
        assertEquals(
            ServerUrlValidationResult.PublicHttpNotAllowed,
            ServerUrlValidator.validate("http://recura.example.com", allowLanHttp = false),
        )
        assertEquals(
            ServerUrlValidationResult.PublicHttpNotAllowed,
            ServerUrlValidator.validate("http://recura.example.com", allowLanHttp = true),
        )
        assertEquals(
            ServerUrlValidationResult.PublicHttpNotAllowed,
            ServerUrlValidator.validate("http://8.8.8.8:8080", allowLanHttp = true),
        )
    }

    @Test
    fun requiresExplicitConsentForLanAndEmulatorHttp() {
        val lanHosts = listOf(
            "http://192.168.1.50:8080",
            "http://10.0.2.2:8080",
            "http://localhost:8080",
            "http://127.0.0.1:8080",
            "http://172.20.0.5:8080",
            "http://100.80.1.2:8080",
            "http://nas.local:8080",
        )
        for (url in lanHosts) {
            assertEquals(
                "Expected consent prompt for $url",
                ServerUrlValidationResult.NeedsLanHttpConsent(url),
                ServerUrlValidator.validate(url, allowLanHttp = false),
            )
            assertEquals(
                "Expected valid LAN HTTP for $url",
                ServerUrlValidationResult.Valid(url, isLanHttp = true),
                ServerUrlValidator.validate(url, allowLanHttp = true),
            )
        }
    }

    @Test
    fun rejectsMalformedOrCredentialedUrls() {
        assertEquals(ServerUrlValidationResult.InvalidUrl, ServerUrlValidator.validate("", false))
        assertEquals(ServerUrlValidationResult.InvalidUrl, ServerUrlValidator.validate("ftp://recura.local", true))
        assertEquals(ServerUrlValidationResult.InvalidUrl, ServerUrlValidator.validate("https://user:pass@recura.example.com", false))
        assertEquals(ServerUrlValidationResult.InvalidUrl, ServerUrlValidator.validate("https://recura.example.com?foo=bar", false))
        assertFalse(ServerUrlValidator.isPrivateOrLocalHost("recura.example.com"))
        assertTrue(ServerUrlValidator.isPrivateOrLocalHost("fd00::1"))
    }

    @Test
    fun buildsMobileOidcLoginUrl() {
        assertEquals(
            "https://recura.mojdom.pl/api/v1/auth/oidc/authentik/login?client=mobile",
            ServerUrlValidator.buildOidcLoginUrl("https://recura.mojdom.pl/", "authentik"),
        )
    }
}
