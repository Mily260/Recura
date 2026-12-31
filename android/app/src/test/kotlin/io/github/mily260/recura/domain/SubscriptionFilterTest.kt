package io.github.mily260.recura.domain

import io.github.mily260.recura.data.remote.SubscriptionDto
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigDecimal
import java.time.LocalDate

class SubscriptionFilterTest {
    private val today = LocalDate.of(2026, 3, 15)

    private fun sampleSub(
        id: String,
        name: String,
        status: String = "Active",
        amount: String = "29.99",
        currency: String = "PLN",
        nextBilling: LocalDate = LocalDate.of(2026, 3, 20),
        categoryId: String? = "cat-1",
        paymentMethodId: String? = "pm-1",
        promoAmount: String? = null,
        promoEndsOn: LocalDate? = null,
        notes: String? = null,
        isUnderReview: Boolean = false,
    ) = SubscriptionDto(
        id = id,
        name = name,
        notes = notes,
        categoryId = categoryId,
        paymentMethodId = paymentMethodId,
        status = status,
        amount = BigDecimal(amount),
        currency = currency,
        intervalUnit = "Month",
        intervalCount = 1,
        billingAnchorDate = LocalDate.of(2026, 1, 20),
        nextBillingDate = nextBilling,
        notifyDaysBefore = 3,
        createdAt = "2026-01-20T00:00:00Z",
        updatedAt = "2026-01-20T00:00:00Z",
        promoAmount = promoAmount?.let(::BigDecimal),
        promoEndsOn = promoEndsOn,
        isUnderReview = isUnderReview,
    )

    @Test
    fun promoIsActiveThroughEndDateInclusiveAndInactiveNextDay() {
        val promoSub = sampleSub(
            id = "1",
            name = "Apple TV+",
            amount = "34.99",
            promoAmount = "9.99",
            promoEndsOn = LocalDate.of(2026, 3, 15),
        )

        assertTrue(SubscriptionFilter.isPromoActive(promoSub, LocalDate.of(2026, 3, 15)))
        assertEquals(BigDecimal("9.99"), SubscriptionFilter.effectiveAmount(promoSub, LocalDate.of(2026, 3, 15)))

        assertFalse(SubscriptionFilter.isPromoActive(promoSub, LocalDate.of(2026, 3, 16)))
        assertEquals(BigDecimal("34.99"), SubscriptionFilter.effectiveAmount(promoSub, LocalDate.of(2026, 3, 16)))
    }

    @Test
    fun filtersByQueryStatusCategoryPaymentMethodCurrencyAndSortsByEffectiveAmount() {
        val items = listOf(
            sampleSub(
                id = "1",
                name = "Netflix",
                amount = "43.00",
                nextBilling = LocalDate.of(2026, 3, 25),
                categoryId = "stream",
            ),
            sampleSub(
                id = "2",
                name = "Apple TV+",
                amount = "34.99",
                promoAmount = "9.99",
                promoEndsOn = LocalDate.of(2026, 4, 1),
                nextBilling = LocalDate.of(2026, 3, 18),
                categoryId = "stream",
            ),
            sampleSub(
                id = "3",
                name = "Hetzner",
                status = "Paused",
                amount = "5.35",
                currency = "EUR",
                categoryId = "cloud",
                paymentMethodId = "pm-2",
                notes = "VPS production",
            ),
        )

        // Sort ascending uses effective promo price (9.99 < 43.00)
        val activeStream = SubscriptionFilter.apply(
            items,
            SubscriptionFilterCriteria(
                status = "Active",
                categoryId = "stream",
                sort = SubscriptionSort.AmountAsc,
            ),
            onDate = today,
        )
        assertEquals(listOf("2", "1"), activeStream.map { it.id })

        // Query matches notes + currency + payment method
        val vpsSearch = SubscriptionFilter.apply(
            items,
            SubscriptionFilterCriteria(
                query = "vps",
                paymentMethodId = "pm-2",
                currency = "EUR",
            ),
            onDate = today,
        )
        assertEquals(listOf("3"), vpsSearch.map { it.id })
    }

    @Test
    fun filtersUnderReviewOnlySubscriptions() {
        val items = listOf(
            sampleSub(id = "1", name = "Keep", isUnderReview = false),
            sampleSub(id = "2", name = "Reconsider", isUnderReview = true),
        )
        val filtered = SubscriptionFilter.apply(
            items,
            SubscriptionFilterCriteria(underReviewOnly = true),
            onDate = today,
        )
        assertEquals(listOf("2"), filtered.map { it.id })
    }
}
