package io.github.mily260.recura.domain

import io.github.mily260.recura.data.remote.BudgetSummaryDto
import io.github.mily260.recura.data.remote.ShareSplitType
import io.github.mily260.recura.data.remote.SubscriptionDto
import io.github.mily260.recura.data.remote.SubscriptionShareInputDto
import java.math.BigDecimal
import java.math.RoundingMode
import java.time.LocalDate
import java.util.Locale

data class BudgetOverflowWarning(
    val baseCurrency: String,
    val overallExceeded: Boolean,
    val overallProjected: BigDecimal?,
    val overallLimit: BigDecimal?,
    val categoryExceeded: Boolean,
    val categoryName: String?,
    val categoryProjected: BigDecimal?,
    val categoryLimit: BigDecimal?,
)

enum class ShareValidationError {
    NameRequired,
    InvalidEmail,
    InvalidPercentage,
    InvalidFixedAmount,
    TotalPercentageExceeded,
    CombinedSharesExceeded,
}

/**
 * Pure BigDecimal domain helpers for budgets, contract warnings, and cost splitting previews.
 */
object FinanceHelpers {
    private val MONTHS_PER_YEAR = BigDecimal("12")
    private val WEEKS_PER_YEAR = BigDecimal("52")
    private val DAYS_PER_YEAR = BigDecimal("365")
    private val ONE_HUNDRED = BigDecimal("100")
    private val MAX_FX_RATE = BigDecimal("999999.999999")
    private val SIMPLE_EMAIL_REGEX = Regex("^[^\\s@]+@[^\\s@]+\\.[^\\s@]+$")

    fun toMonthlyEquivalent(
        amount: BigDecimal,
        intervalUnit: String,
        intervalCount: Int,
    ): BigDecimal {
        if (amount <= BigDecimal.ZERO || intervalCount <= 0) {
            return BigDecimal.ZERO.setScale(2, RoundingMode.HALF_UP)
        }
        val count = BigDecimal.valueOf(intervalCount.toLong())
        val monthly = when (intervalUnit.lowercase(Locale.ROOT)) {
            "day" -> amount.multiply(DAYS_PER_YEAR).divide(count.multiply(MONTHS_PER_YEAR), 6, RoundingMode.HALF_UP)
            "week" -> amount.multiply(WEEKS_PER_YEAR).divide(count.multiply(MONTHS_PER_YEAR), 6, RoundingMode.HALF_UP)
            "month" -> amount.divide(count, 6, RoundingMode.HALF_UP)
            "year" -> amount.divide(count.multiply(MONTHS_PER_YEAR), 6, RoundingMode.HALF_UP)
            else -> amount
        }
        return monthly.setScale(2, RoundingMode.HALF_UP)
    }

    fun parseOptionalPositiveMoney(raw: String): Pair<Boolean, BigDecimal?> {
        val trimmed = raw.trim()
        if (trimmed.isEmpty()) return true to null
        val parsed = SubscriptionFormValidator.parseMoney(trimmed) ?: return false to null
        if (parsed <= BigDecimal.ZERO) return false to null
        return true to parsed.setScale(2, RoundingMode.HALF_UP)
    }

    fun parseOptionalPositiveFxRate(raw: String): Pair<Boolean, BigDecimal?> {
        val normalized = raw.trim().replace(" ", "").replace(',', '.')
        if (normalized.isEmpty()) return true to null
        val value = runCatching { BigDecimal(normalized) }.getOrNull() ?: return false to null
        if (value <= BigDecimal.ZERO || value > MAX_FX_RATE) return false to null
        if (value.stripTrailingZeros().scale() > 6) return false to null
        return true to value
    }

    fun evaluateBudgetOverflow(
        draftStatus: String,
        draftCurrency: String,
        draftAmount: BigDecimal?,
        draftIntervalUnit: String,
        draftIntervalCount: Int?,
        selectedCategoryId: String?,
        editingSubscription: SubscriptionDto?,
        budgetSummary: BudgetSummaryDto?,
        today: LocalDate = LocalDate.now(),
    ): BudgetOverflowWarning? {
        if (budgetSummary == null) return null
        if (!draftStatus.equals("Active", ignoreCase = true)) return null
        if (draftAmount == null || draftAmount <= BigDecimal.ZERO) return null
        if (draftIntervalCount == null || draftIntervalCount <= 0) return null
        if (!draftCurrency.trim().equals(budgetSummary.baseCurrency.trim(), ignoreCase = true)) {
            return null
        }

        val overallLimit = budgetSummary.overallMonthlyLimit
        val catBudget = selectedCategoryId?.let { id ->
            budgetSummary.categories.firstOrNull { it.categoryId == id && it.monthlyLimit != null }
        }
        if (overallLimit == null && catBudget == null) return null

        val newFullMonthly = toMonthlyEquivalent(draftAmount, draftIntervalUnit, draftIntervalCount)

        // When editing an active base-currency subscription, subtract its old owner share first.
        val editingMatchesBase = editingSubscription != null &&
            editingSubscription.status.equals("Active", ignoreCase = true) &&
            editingSubscription.currency.equals(budgetSummary.baseCurrency, ignoreCase = true)

        val oldOwnerMonthly = if (editingMatchesBase) {
            val baseEffective = SubscriptionFilter.effectiveAmount(editingSubscription, today)
            val ownerOrig = editingSubscription.ownerAmountOriginal ?: baseEffective
            toMonthlyEquivalent(ownerOrig, editingSubscription.intervalUnit, editingSubscription.intervalCount)
        } else {
            BigDecimal.ZERO
        }

        // Preserve owner ratio on edit when shares exist, otherwise use full amount.
        val newOwnerMonthly = if (editingMatchesBase && editingSubscription.activeSharesCount > 0 && editingSubscription.amount > BigDecimal.ZERO) {
            val oldOwner = editingSubscription.ownerAmountOriginal ?: editingSubscription.amount
            val ratio = oldOwner.divide(editingSubscription.amount, 6, RoundingMode.HALF_UP)
                .coerceIn(BigDecimal.ZERO, BigDecimal.ONE)
            newFullMonthly.multiply(ratio).setScale(2, RoundingMode.HALF_UP)
        } else {
            newFullMonthly
        }

        val overallProjected = if (overallLimit != null) {
            (budgetSummary.overallMonthlySpend - oldOwnerMonthly + newOwnerMonthly)
                .coerceAtLeast(BigDecimal.ZERO)
        } else {
            null
        }
        val overallExceeded = overallLimit != null && overallProjected != null && overallProjected > overallLimit

        val categoryProjected = if (catBudget?.monthlyLimit != null) {
            val oldCatContribution = if (editingMatchesBase && editingSubscription.categoryId == selectedCategoryId) {
                oldOwnerMonthly
            } else {
                BigDecimal.ZERO
            }
            (catBudget.currentMonthlySpend - oldCatContribution + newOwnerMonthly)
                .coerceAtLeast(BigDecimal.ZERO)
        } else {
            null
        }
        val categoryExceeded = catBudget?.monthlyLimit != null &&
            categoryProjected != null &&
            categoryProjected > catBudget.monthlyLimit

        if (!overallExceeded && !categoryExceeded) return null

        return BudgetOverflowWarning(
            baseCurrency = budgetSummary.baseCurrency,
            overallExceeded = overallExceeded,
            overallProjected = overallProjected,
            overallLimit = overallLimit,
            categoryExceeded = categoryExceeded,
            categoryName = catBudget?.categoryName,
            categoryProjected = categoryProjected,
            categoryLimit = catBudget?.monthlyLimit,
        )
    }

    fun validateShareInputs(
        subscriptionAmount: BigDecimal,
        shares: List<SubscriptionShareInputDto>,
    ): ShareValidationError? {
        var totalPct = BigDecimal.ZERO
        var totalFixed = BigDecimal.ZERO

        for (share in shares) {
            if (share.participantName.trim().isEmpty()) {
                return ShareValidationError.NameRequired
            }
            val email = share.participantEmail?.trim().orEmpty()
            if (email.isNotEmpty() && !SIMPLE_EMAIL_REGEX.matches(email)) {
                return ShareValidationError.InvalidEmail
            }
            if (!share.isActive) continue

            when (share.splitType) {
                ShareSplitType.Percentage -> {
                    if (share.splitValue <= BigDecimal.ZERO || share.splitValue > ONE_HUNDRED) {
                        return ShareValidationError.InvalidPercentage
                    }
                    totalPct = totalPct.add(share.splitValue)
                }
                ShareSplitType.FixedAmount -> {
                    if (share.splitValue <= BigDecimal.ZERO) {
                        return ShareValidationError.InvalidFixedAmount
                    }
                    totalFixed = totalFixed.add(share.splitValue)
                }
                ShareSplitType.Equal -> Unit
            }
        }

        if (totalPct > ONE_HUNDRED) {
            return ShareValidationError.TotalPercentageExceeded
        }
        if (subscriptionAmount > BigDecimal.ZERO) {
            val pctAmount = subscriptionAmount.multiply(totalPct)
                .divide(ONE_HUNDRED, 2, RoundingMode.HALF_UP)
            if (totalFixed.add(pctAmount) > subscriptionAmount) {
                return ShareValidationError.CombinedSharesExceeded
            }
        }
        return null
    }

    fun computeOwnerSharePreview(
        fullAmount: BigDecimal,
        shares: List<SubscriptionShareInputDto>,
    ): BigDecimal {
        val roundedFull = fullAmount.coerceAtLeast(BigDecimal.ZERO).setScale(2, RoundingMode.HALF_UP)
        val active = shares.filter { it.isActive }
        if (active.isEmpty()) return roundedFull

        var nonEqualTotal = BigDecimal.ZERO
        val equalShares = mutableListOf<SubscriptionShareInputDto>()
        val amounts = mutableListOf<BigDecimal>()

        for (share in active) {
            when (share.splitType) {
                ShareSplitType.FixedAmount -> {
                    val v = share.splitValue.coerceAtLeast(BigDecimal.ZERO).setScale(2, RoundingMode.HALF_UP)
                    nonEqualTotal = nonEqualTotal.add(v)
                    amounts += v
                }
                ShareSplitType.Percentage -> {
                    val pct = share.splitValue.coerceIn(BigDecimal.ZERO, ONE_HUNDRED)
                    val v = roundedFull.multiply(pct).divide(ONE_HUNDRED, 2, RoundingMode.HALF_UP)
                    nonEqualTotal = nonEqualTotal.add(v)
                    amounts += v
                }
                ShareSplitType.Equal -> equalShares += share
            }
        }

        if (equalShares.isNotEmpty()) {
            val remaining = (roundedFull - nonEqualTotal).coerceAtLeast(BigDecimal.ZERO)
            val divisor = BigDecimal.valueOf((equalShares.size + 1).toLong())
            val perEqual = remaining.divide(divisor, 2, RoundingMode.HALF_UP)
            repeat(equalShares.size) { amounts += perEqual }
        }

        var running = BigDecimal.ZERO
        for (a in amounts) {
            val clamped = a.min((roundedFull - running).coerceAtLeast(BigDecimal.ZERO))
            running = running.add(clamped)
        }
        return (roundedFull - running).coerceAtLeast(BigDecimal.ZERO)
    }

    fun progressFraction(spend: BigDecimal, limit: BigDecimal): Float {
        if (limit <= BigDecimal.ZERO || spend <= BigDecimal.ZERO) return 0f
        return spend.divide(limit, 4, RoundingMode.HALF_UP)
            .toPlainString()
            .toFloat()
            .coerceIn(0f, 1f)
    }
}
