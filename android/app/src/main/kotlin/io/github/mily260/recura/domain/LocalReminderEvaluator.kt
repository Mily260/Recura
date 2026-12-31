package io.github.mily260.recura.domain

import io.github.mily260.recura.data.remote.PaymentMethodDto
import io.github.mily260.recura.data.remote.SubscriptionDto
import java.math.BigDecimal
import java.time.LocalDate
import java.time.LocalTime
import java.time.YearMonth

enum class LocalReminderKind {
    Renewal,
    TrialEnding,
    CardExpiring,
    UsageAudit,
}

data class ReminderLogKey(
    val entityId: String,
    val targetDate: LocalDate,
    val kind: LocalReminderKind,
)

data class DueLocalReminder(
    val key: ReminderLogKey,
    val titleName: String,
    val subscriptionId: String?,
    val amount: BigDecimal?,
    val currency: String?,
    val daysRemaining: Int,
)

/**
 * Pure domain evaluator for local device reminders from Room cache.
 * Enforces notifyTimeLocal window, promo effective pricing, 30-day expiring card check
 * (only when active/trial subscriptions are attached), and idempotency against [alreadySent].
 */
object LocalReminderEvaluator {
    private const val CARD_EXPIRY_NOTICE_DAYS = 30L

    fun evaluate(
        today: LocalDate,
        nowTime: LocalTime,
        preferredNotifyTime: LocalTime,
        subscriptions: List<SubscriptionDto>,
        paymentMethods: List<PaymentMethodDto>,
        alreadySent: Set<ReminderLogKey>,
    ): List<DueLocalReminder> {
        if (nowTime.isBefore(preferredNotifyTime)) {
            return emptyList()
        }

        val due = mutableListOf<DueLocalReminder>()

        for (sub in subscriptions) {
            when {
                sub.status.equals("Active", ignoreCase = true) -> {
                    val noticeDays = sub.notifyDaysBefore.coerceAtLeast(0).toLong()
                    val target = sub.nextBillingDate
                    if (!target.isBefore(today) && !target.isAfter(today.plusDays(noticeDays))) {
                        val key = ReminderLogKey(sub.id, target, LocalReminderKind.Renewal)
                        if (key !in alreadySent) {
                            val effective = SubscriptionFilter.effectiveAmount(sub, target)
                            due += DueLocalReminder(
                                key = key,
                                titleName = sub.name,
                                subscriptionId = sub.id,
                                amount = effective,
                                currency = sub.currency,
                                daysRemaining = (target.toEpochDay() - today.toEpochDay()).toInt(),
                            )
                        }
                    }

                    val auditDate = sub.nextAuditDate
                    if (auditDate != null && !auditDate.isAfter(today)) {
                        val auditKey = ReminderLogKey(sub.id, auditDate, LocalReminderKind.UsageAudit)
                        if (auditKey !in alreadySent) {
                            val effective = SubscriptionFilter.effectiveAmount(sub, today)
                            due += DueLocalReminder(
                                key = auditKey,
                                titleName = sub.name,
                                subscriptionId = sub.id,
                                amount = effective,
                                currency = sub.currency,
                                daysRemaining = 0,
                            )
                        }
                    }
                }
                sub.status.equals("Trial", ignoreCase = true) -> {
                    val trialEnd = sub.trialEndDate ?: continue
                    val noticeDays = sub.notifyDaysBefore.coerceAtLeast(0).toLong()
                    if (!trialEnd.isBefore(today) && !trialEnd.isAfter(today.plusDays(noticeDays))) {
                        val key = ReminderLogKey(sub.id, trialEnd, LocalReminderKind.TrialEnding)
                        if (key !in alreadySent) {
                            due += DueLocalReminder(
                                key = key,
                                titleName = sub.name,
                                subscriptionId = sub.id,
                                amount = sub.amount,
                                currency = sub.currency,
                                daysRemaining = (trialEnd.toEpochDay() - today.toEpochDay()).toInt(),
                            )
                        }
                    }
                }
            }
        }

        // Card expiring within 30 days — only when at least one Active or Trial subscription uses it.
        val activePaymentMethodIds = subscriptions
            .filter {
                it.status.equals("Active", ignoreCase = true) || it.status.equals("Trial", ignoreCase = true)
            }
            .mapNotNull { it.paymentMethodId }
            .toSet()

        for (pm in paymentMethods) {
            if (pm.id !in activePaymentMethodIds) continue
            val month = pm.expiryMonth ?: continue
            val year = pm.expiryYear ?: continue
            if (month !in 1..12 || year !in 2000..2100) continue
            val expiryDate = YearMonth.of(year, month).atEndOfMonth()
            if (!expiryDate.isBefore(today) && !expiryDate.isAfter(today.plusDays(CARD_EXPIRY_NOTICE_DAYS))) {
                val key = ReminderLogKey(pm.id, expiryDate, LocalReminderKind.CardExpiring)
                if (key !in alreadySent) {
                    due += DueLocalReminder(
                        key = key,
                        titleName = pm.name,
                        subscriptionId = null,
                        amount = null,
                        currency = null,
                        daysRemaining = (expiryDate.toEpochDay() - today.toEpochDay()).toInt(),
                    )
                }
            }
        }

        return due.sortedWith(compareBy<DueLocalReminder> { it.daysRemaining }.thenBy { it.titleName })
    }
}
