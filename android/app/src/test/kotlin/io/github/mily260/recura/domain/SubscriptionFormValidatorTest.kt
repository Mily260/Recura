package io.github.mily260.recura.domain

import io.github.mily260.recura.data.remote.CatalogServiceDto
import io.github.mily260.recura.data.remote.CategoryDto
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigDecimal
import java.time.LocalDate

class SubscriptionFormValidatorTest {
    private fun baseDraft() = SubscriptionFormDraft(
        name = "Spotify Duo",
        notes = "Shared with partner",
        icon = "spotify.svg",
        catalogSlug = "spotify",
        categoryId = "cat-music",
        paymentMethodId = "pm-1",
        status = "Active",
        amountInput = "30,99",
        currency = "pln",
        intervalUnit = "Month",
        intervalCountInput = "1",
        billingAnchorDate = LocalDate.of(2026, 1, 31),
        trialEndDate = null,
        notifyDaysBeforeInput = "3",
        cancelUrl = "https://www.spotify.com/account/subscription/",
        promoEnabled = false,
        promoAmountInput = "",
        promoEndsOn = null,
    )

    @Test
    fun parsesPolishAndDotDecimalsAndRejectsExcessPrecision() {
        assertEquals(BigDecimal("30.99"), SubscriptionFormValidator.parseMoney(" 30,99 "))
        assertEquals(BigDecimal("5.35"), SubscriptionFormValidator.parseMoney("5.35"))
        assertEquals(BigDecimal("0"), SubscriptionFormValidator.parseMoney("0"))
        assertNull(SubscriptionFormValidator.parseMoney("-1.00"))
        assertNull(SubscriptionFormValidator.parseMoney("12.345"))
        assertNull(SubscriptionFormValidator.parseMoney("abc"))
    }

    @Test
    fun validatesValidDraftWithPromoPricingAndNormalizesFields() {
        val draft = baseDraft().copy(
            promoEnabled = true,
            promoAmountInput = "9,99",
            promoEndsOn = LocalDate.of(2026, 6, 30),
        )
        val result = SubscriptionFormValidator.validate(draft)
        assertTrue(result is SubscriptionFormValidationResult.Valid)
        val req = (result as SubscriptionFormValidationResult.Valid).request
        assertEquals("PLN", req.currency)
        assertEquals(BigDecimal("30.99"), req.amount)
        assertEquals(BigDecimal("9.99"), req.promoAmount)
        assertEquals(LocalDate.of(2026, 6, 30), req.promoEndsOn)
    }

    @Test
    fun enforcesTrialEndDatePromoPairIntervalBoundsAndCancelUrl() {
        assertEquals(
            SubscriptionFormValidationResult.Invalid(SubscriptionFormError.TrialEndDateRequired),
            SubscriptionFormValidator.validate(baseDraft().copy(status = "Trial", trialEndDate = null)),
        )
        assertEquals(
            SubscriptionFormValidationResult.Invalid(SubscriptionFormError.PromoEndDateRequired),
            SubscriptionFormValidator.validate(
                baseDraft().copy(promoEnabled = true, promoAmountInput = "9.99", promoEndsOn = null),
            ),
        )
        assertEquals(
            SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidIntervalCount),
            SubscriptionFormValidator.validate(baseDraft().copy(intervalUnit = "Year", intervalCountInput = "101")),
        )
        assertEquals(
            SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidCancelUrl),
            SubscriptionFormValidator.validate(baseDraft().copy(cancelUrl = "javascript:alert(1)")),
        )
    }

    @Test
    fun filtersCatalogMatchesCategoryAndResolvesRelativeFeedUrls() {
        val services = listOf(
            CatalogServiceDto(
                slug = "spotify",
                name = "Spotify",
                aliases = listOf("Spotify Music"),
                category = "streaming",
                icon = "spotify.svg",
                websiteUrl = "https://spotify.com",
                cancelUrl = "https://spotify.com/account",
                defaultCurrency = "PLN",
            ),
            CatalogServiceDto(
                slug = "hetzner",
                name = "Hetzner",
                aliases = listOf("Hetzner Cloud"),
                category = "cloud",
                icon = "hetzner.svg",
                websiteUrl = "https://hetzner.com",
                cancelUrl = "https://console.hetzner.cloud",
                defaultCurrency = "EUR",
            ),
        )
        assertEquals(listOf("hetzner"), SubscriptionFormValidator.filterCatalog(services, "cloud").map { it.slug })

        val categories = listOf(
            CategoryDto("1", "Streaming", "#047857", null, "2026-01-01T00:00:00Z"),
            CategoryDto("2", "Cloud & Hosting", "#3B82F6", null, "2026-01-01T00:00:00Z"),
        )
        assertEquals("1", SubscriptionFormValidator.matchCategoryId("streaming", categories))
        assertEquals("2", SubscriptionFormValidator.matchCategoryId("cloud", categories))

        assertEquals(
            "https://recura.mojdom.pl/api/v1/calendar/feed/abc.ics",
            SubscriptionFormValidator.resolveFullFeedUrl("/api/v1/calendar/feed/abc.ics", "https://recura.mojdom.pl/"),
        )
        assertEquals(
            "https://public.example/api/v1/calendar/feed/abc.ics",
            SubscriptionFormValidator.resolveFullFeedUrl(
                "https://public.example/api/v1/calendar/feed/abc.ics",
                "https://recura.mojdom.pl",
            ),
        )
    }

    @Test
    fun validatesUnderReviewFlagAndAuditIntervalMonths() {
        val valid = SubscriptionFormValidator.validate(
            baseDraft().copy(isUnderReview = true, auditIntervalMonths = 6),
        )
        assertTrue(valid is SubscriptionFormValidationResult.Valid)
        val req = (valid as SubscriptionFormValidationResult.Valid).request
        assertEquals(true, req.isUnderReview)
        assertEquals(6, req.auditIntervalMonths)

        val cancelledClearsFlag = SubscriptionFormValidator.validate(
            baseDraft().copy(status = "Cancelled", isUnderReview = true, auditIntervalMonths = 3),
        )
        assertTrue(cancelledClearsFlag is SubscriptionFormValidationResult.Valid)
        assertEquals(false, (cancelledClearsFlag as SubscriptionFormValidationResult.Valid).request.isUnderReview)

        assertEquals(
            SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidAuditInterval),
            SubscriptionFormValidator.validate(baseDraft().copy(auditIntervalMonths = 25)),
        )
    }

    @Test
    fun validatesContractLockInNoticePeriodAndCancellationDeadline() {
        val valid = SubscriptionFormValidator.validate(
            baseDraft().copy(
                contractEndDate = LocalDate.of(2027, 6, 30),
                noticePeriodDaysInput = "30",
                autoRenewMonthsInput = "12",
            ),
        )
        assertTrue(valid is SubscriptionFormValidationResult.Valid)
        val req = (valid as SubscriptionFormValidationResult.Valid).request
        assertEquals(LocalDate.of(2027, 6, 30), req.contractEndDate)
        assertEquals(30, req.noticePeriodDays)
        assertEquals(12, req.autoRenewMonths)

        assertEquals(
            SubscriptionFormValidationResult.Invalid(SubscriptionFormError.ContractEndDateRequired),
            SubscriptionFormValidator.validate(baseDraft().copy(noticePeriodDaysInput = "30")),
        )
        assertEquals(
            SubscriptionFormValidationResult.Invalid(SubscriptionFormError.ContractEndDateRequired),
            SubscriptionFormValidator.validate(baseDraft().copy(autoRenewMonthsInput = "12")),
        )
        assertEquals(
            SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidNoticePeriodDays),
            SubscriptionFormValidator.validate(
                baseDraft().copy(
                    contractEndDate = LocalDate.of(2027, 6, 30),
                    noticePeriodDaysInput = "366",
                ),
            ),
        )
        assertEquals(
            SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidAutoRenewMonths),
            SubscriptionFormValidator.validate(
                baseDraft().copy(
                    contractEndDate = LocalDate.of(2027, 6, 30),
                    autoRenewMonthsInput = "0",
                ),
            ),
        )
        assertEquals(
            LocalDate.of(2027, 5, 31),
            SubscriptionFormValidator.computeCancellationDeadline(LocalDate.of(2027, 6, 30), 30),
        )
        assertNull(
            SubscriptionFormValidator.computeCancellationDeadline(LocalDate.of(2027, 6, 30), null),
        )
    }
}
