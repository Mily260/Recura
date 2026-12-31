package io.github.mily260.recura.domain

import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.SubscriptionDto
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigDecimal
import java.time.LocalDate
import java.time.LocalTime

class LocalReminderEvaluatorTest {
    private val today = LocalDate.of(2026, 3, 15)
    private val notifyAt = LocalTime.of(9, 0)

    private fun sub(
        id: String,
        name: String,
        status: String = "Active",
        amount: String = "39.99",
        currency: String = "PLN",
        nextBilling: LocalDate = LocalDate.of(2026, 3, 17),
        trialEnd: LocalDate? = null,
        notifyDaysBefore: Int = 3,
        paymentMethodId: String? = "pm-1",
        promoAmount: String? = null,
        promoEndsOn: LocalDate? = null,
        isUnderReview: Boolean = false,
        auditIntervalMonths: Int? = null,
        nextAuditDate: LocalDate? = null,
    ) = SubscriptionDto(
        id = id,
        name = name,
        paymentMethodId = paymentMethodId,
        status = status,
        amount = BigDecimal(amount),
        currency = currency,
        intervalUnit = "Month",
        intervalCount = 1,
        billingAnchorDate = LocalDate.of(2026, 1, 17),
        nextBillingDate = nextBilling,
        trialEndDate = trialEnd,
        notifyDaysBefore = notifyDaysBefore,
        createdAt = "2026-01-17T00:00:00Z",
        updatedAt = "2026-01-17T00:00:00Z",
        promoAmount = promoAmount?.let(::BigDecimal),
        promoEndsOn = promoEndsOn,
        isUnderReview = isUnderReview,
        auditIntervalMonths = auditIntervalMonths,
        nextAuditDate = nextAuditDate,
    )

    private fun card(
        id: String,
        name: String,
        expiryMonth: Int?,
        expiryYear: Int?,
    ) = PaymentMethodDto(
        id = id,
        name = name,
        type = "Card",
        expiryMonth = expiryMonth,
        expiryYear = expiryYear,
        updatedAt = "2026-01-01T00:00:00Z",
    )

    @Test
    fun returnsEmptyBeforePreferredNotifyTime() {
        val result = LocalReminderEvaluator.evaluate(
            today = today,
            nowTime = LocalTime.of(8, 59),
            preferredNotifyTime = notifyAt,
            subscriptions = listOf(sub(id = "s1", name = "Netflix", nextBilling = today)),
            paymentMethods = emptyList(),
            alreadySent = emptySet(),
        )
        assertTrue(result.isEmpty())
    }

    @Test
    fun emitsActiveRenewalWithPromoAmountAndRespectsIdempotency() {
        val promoSub = sub(
            id = "s1",
            name = "Apple TV+",
            amount = "34.99",
            promoAmount = "9.99",
            promoEndsOn = LocalDate.of(2026, 3, 20),
            nextBilling = LocalDate.of(2026, 3, 17),
            notifyDaysBefore = 3,
        )
        val outOfWindowSub = sub(
            id = "s2",
            name = "Spotify",
            nextBilling = LocalDate.of(2026, 3, 25),
            notifyDaysBefore = 3,
        )

        val firstRun = LocalReminderEvaluator.evaluate(
            today = today,
            nowTime = LocalTime.of(9, 0),
            preferredNotifyTime = notifyAt,
            subscriptions = listOf(promoSub, outOfWindowSub),
            paymentMethods = emptyList(),
            alreadySent = emptySet(),
        )

        assertEquals(1, firstRun.size)
        val due = firstRun.single()
        assertEquals(ReminderLogKey("s1", LocalDate.of(2026, 3, 17), LocalReminderKind.Renewal), due.key)
        assertEquals(BigDecimal("9.99"), due.amount)
        assertEquals(2, due.daysRemaining)

        // Second evaluation with the claimed key produces zero duplicates
        val secondRun = LocalReminderEvaluator.evaluate(
            today = today,
            nowTime = LocalTime.of(15, 0),
            preferredNotifyTime = notifyAt,
            subscriptions = listOf(promoSub, outOfWindowSub),
            paymentMethods = emptyList(),
            alreadySent = setOf(due.key),
        )
        assertTrue(secondRun.isEmpty())
    }

    @Test
    fun emitsTrialEndingAndIgnoresPausedOrCancelledSubscriptions() {
        val subs = listOf(
            sub(
                id = "t1",
                name = "Figma Pro",
                status = "Trial",
                amount = "15.00",
                currency = "USD",
                trialEnd = LocalDate.of(2026, 3, 16),
                notifyDaysBefore = 2,
            ),
            sub(id = "p1", name = "Paused Sub", status = "Paused", nextBilling = today),
            sub(id = "c1", name = "Cancelled Sub", status = "Cancelled", nextBilling = today),
        )

        val result = LocalReminderEvaluator.evaluate(
            today = today,
            nowTime = LocalTime.of(10, 0),
            preferredNotifyTime = notifyAt,
            subscriptions = subs,
            paymentMethods = emptyList(),
            alreadySent = emptySet(),
        )

        assertEquals(1, result.size)
        assertEquals(LocalReminderKind.TrialEnding, result.single().key.kind)
        assertEquals("t1", result.single().subscriptionId)
        assertEquals(1, result.single().daysRemaining)
    }

    @Test
    fun emitsCardExpiringOnlyWithin30DaysWhenLinkedToActiveOrTrialSub() {
        val subs = listOf(
            sub(id = "s-active", name = "Hetzner", status = "Active", nextBilling = LocalDate.of(2026, 4, 1), paymentMethodId = "pm-expiring"),
            sub(id = "s-paused", name = "Old", status = "Paused", nextBilling = LocalDate.of(2026, 4, 1), paymentMethodId = "pm-paused-only"),
            sub(id = "s-far", name = "Domain", status = "Active", nextBilling = LocalDate.of(2026, 4, 1), paymentMethodId = "pm-far"),
        )
        val cards = listOf(
            // Expires 2026-03-31 -> 16 days from 2026-03-15 -> linked to active -> SHOULD alert
            card(id = "pm-expiring", name = "mBank Visa", expiryMonth = 3, expiryYear = 2026),
            // Expires 2026-03-31 -> linked only to Paused -> ignore
            card(id = "pm-paused-only", name = "Paused Card", expiryMonth = 3, expiryYear = 2026),
            // Expires 2026-03-31 -> unlinked -> ignore
            card(id = "pm-unlinked", name = "Unused Card", expiryMonth = 3, expiryYear = 2026),
            // Expires 2026-05-31 -> >30 days -> ignore
            card(id = "pm-far", name = "Revolut", expiryMonth = 5, expiryYear = 2026),
        )

        val result = LocalReminderEvaluator.evaluate(
            today = today,
            nowTime = LocalTime.of(12, 0),
            preferredNotifyTime = notifyAt,
            subscriptions = subs,
            paymentMethods = cards,
            alreadySent = emptySet(),
        )

        assertEquals(1, result.size)
        val due = result.single()
        assertEquals(ReminderLogKey("pm-expiring", LocalDate.of(2026, 3, 31), LocalReminderKind.CardExpiring), due.key)
        assertEquals("mBank Visa", due.titleName)
        assertEquals(16, due.daysRemaining)
        assertEquals(null, due.subscriptionId)
    }

    @Test
    fun emitsIdempotentUsageCheckReminderWhenActiveSubscriptionNextAuditDateIsDueOrPast() {
        val subs = listOf(
            sub(
                id = "a-due",
                name = "Adobe CC",
                status = "Active",
                amount = "99.99",
                nextBilling = LocalDate.of(2026, 4, 20),
                nextAuditDate = LocalDate.of(2026, 3, 15),
            ),
            sub(
                id = "a-overdue",
                name = "Hetzner",
                status = "Active",
                amount = "5.35",
                currency = "EUR",
                nextBilling = LocalDate.of(2026, 4, 20),
                nextAuditDate = LocalDate.of(2026, 3, 10),
            ),
            sub(
                id = "a-future",
                name = "Spotify",
                status = "Active",
                nextBilling = LocalDate.of(2026, 4, 20),
                nextAuditDate = LocalDate.of(2026, 3, 16),
            ),
            sub(
                id = "a-paused",
                name = "Old Tool",
                status = "Paused",
                nextBilling = LocalDate.of(2026, 4, 20),
                nextAuditDate = LocalDate.of(2026, 3, 1),
            ),
        )

        val firstRun = LocalReminderEvaluator.evaluate(
            today = today,
            nowTime = LocalTime.of(10, 0),
            preferredNotifyTime = notifyAt,
            subscriptions = subs,
            paymentMethods = emptyList(),
            alreadySent = emptySet(),
        )

        assertEquals(2, firstRun.size)
        assertTrue(firstRun.all { it.key.kind == LocalReminderKind.UsageAudit })
        assertEquals(listOf("Adobe CC", "Hetzner"), firstRun.map { it.titleName })
        assertEquals(BigDecimal("99.99"), firstRun[0].amount)
        assertEquals(0, firstRun[0].daysRemaining)

        // Idempotency: claimed keys must not re-fire
        val secondRun = LocalReminderEvaluator.evaluate(
            today = today,
            nowTime = LocalTime.of(18, 0),
            preferredNotifyTime = notifyAt,
            subscriptions = subs,
            paymentMethods = emptyList(),
            alreadySent = firstRun.map { it.key }.toSet(),
        )
        assertTrue(secondRun.isEmpty())
    }
}
