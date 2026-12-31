package io.github.mily260.recura.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigDecimal
import java.util.Locale

class MoneyFormatAndOidcTest {
    @Test
    fun formatPreservesBigDecimalPrecisionAndMasksInPrivacyMode() {
        val pl = Locale.forLanguageTag("pl-PL")
        val formatted = MoneyFormat.format(BigDecimal("342.80"), "PLN", privacyMode = false, locale = pl)
        assertTrue("Expected formatted PLN amount, got: $formatted", formatted.contains("342,80"))

        val masked = MoneyFormat.format(BigDecimal("342.80"), "PLN", privacyMode = true, locale = pl)
        assertEquals(MoneyFormat.MASKED_PLACEHOLDER, masked)
    }

    @Test
    fun oidcCallbackParserHandlesCodeErrorAndForeignSchemes() {
        val ok = OidcCallbackParser.parse("recura://auth/callback?oidc_code=abc-123_XYZ")
        assertEquals(OidcCallbackResult.Success("abc-123_XYZ"), ok)

        val err = OidcCallbackParser.parse("recura://auth/callback?oidc_error=denied")
        assertEquals(OidcCallbackResult.Failure("denied"), err)

        assertNull(OidcCallbackParser.parse("https://evil.example/callback?oidc_code=steal"))
        assertNull(OidcCallbackParser.parse("recura://auth/other?oidc_code=wrong-path"))
        assertNull(OidcCallbackParser.parse("recura://auth/callback?oidc_code=%ZZ"))
        assertNull(OidcCallbackParser.parse(null))
    }
}
