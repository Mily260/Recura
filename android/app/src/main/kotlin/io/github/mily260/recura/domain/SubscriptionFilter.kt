package io.github.mily260.recura.domain

import io.github.mily260.recura.data.remote.SubscriptionDto
import java.math.BigDecimal
import java.time.LocalDate

enum class SubscriptionSort {
    NextBilling,
    AmountDesc,
    AmountAsc,
    NameAsc,
}

data class SubscriptionFilterCriteria(
    val query: String = "",
    val status: String? = null,
    val categoryId: String? = null,
    val paymentMethodId: String? = null,
    val currency: String? = null,
    val underReviewOnly: Boolean = false,
    val sort: SubscriptionSort = SubscriptionSort.NextBilling,
)

/**
 * Pure domain filter, sort, and promotional-pricing evaluator mirroring backend GetEffectiveAmount(onDate).
 */
object SubscriptionFilter {
    fun isPromoActive(sub: SubscriptionDto, onDate: LocalDate = LocalDate.now()): Boolean {
        val promo = sub.promoAmount ?: return false
        val endsOn = sub.promoEndsOn ?: return false
        return promo >= BigDecimal.ZERO && !onDate.isAfter(endsOn)
    }

    fun effectiveAmount(sub: SubscriptionDto, onDate: LocalDate = LocalDate.now()): BigDecimal {
        return if (isPromoActive(sub, onDate)) sub.promoAmount!! else sub.amount
    }

    fun apply(
        subscriptions: List<SubscriptionDto>,
        criteria: SubscriptionFilterCriteria,
        onDate: LocalDate = LocalDate.now(),
    ): List<SubscriptionDto> {
        val trimmedQuery = criteria.query.trim()
        val filtered = subscriptions.filter { sub ->
            val matchesQuery = trimmedQuery.isEmpty() ||
                sub.name.contains(trimmedQuery, ignoreCase = true) ||
                (sub.notes?.contains(trimmedQuery, ignoreCase = true) == true) ||
                (sub.catalogSlug?.contains(trimmedQuery, ignoreCase = true) == true)

            val matchesStatus = criteria.status == null ||
                sub.status.equals(criteria.status, ignoreCase = true)
            val matchesCategory = criteria.categoryId == null || sub.categoryId == criteria.categoryId
            val matchesPaymentMethod = criteria.paymentMethodId == null || sub.paymentMethodId == criteria.paymentMethodId
            val matchesCurrency = criteria.currency == null ||
                sub.currency.equals(criteria.currency, ignoreCase = true)
            val matchesUnderReview = !criteria.underReviewOnly || sub.isUnderReview

            matchesQuery && matchesStatus && matchesCategory && matchesPaymentMethod &&
                matchesCurrency && matchesUnderReview
        }

        return when (criteria.sort) {
            SubscriptionSort.NextBilling -> filtered.sortedWith(
                compareBy<SubscriptionDto> { it.nextBillingDate }
                    .thenBy(String.CASE_INSENSITIVE_ORDER) { it.name },
            )
            SubscriptionSort.AmountDesc -> filtered.sortedWith(
                compareByDescending<SubscriptionDto> { effectiveAmount(it, onDate) }
                    .thenBy(String.CASE_INSENSITIVE_ORDER) { it.name },
            )
            SubscriptionSort.AmountAsc -> filtered.sortedWith(
                compareBy<SubscriptionDto> { effectiveAmount(it, onDate) }
                    .thenBy(String.CASE_INSENSITIVE_ORDER) { it.name },
            )
            SubscriptionSort.NameAsc -> filtered.sortedBy { it.name.lowercase() }
        }
    }
}
