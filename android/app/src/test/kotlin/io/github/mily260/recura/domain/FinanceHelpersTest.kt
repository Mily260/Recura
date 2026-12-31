package io.github.mily260.recura.domain

import io.github.mily260.recura.data.remote.BudgetSummaryDto
import io.github.mily260.recura.data.remote.CategoryBudgetItemDto
import io.github.mily260.recura.data.remote.ShareSplitType
import io.github.mily260.recura.data.remote.SubscriptionDto
import io.github.mily260.recura.data.remote.SubscriptionShareInputDto
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.math.BigDecimal
import java.time.LocalDate

class FinanceHelpersTest {
    private val baseBudget = BudgetSummaryDto(
        baseCurrency = "PLN",
        overallMonthlyLimit = BigDecimal("200.00"),
        overallMonthlySpend = BigDecimal("170.00"),
        overallUtilizationPercent = BigDecimal("85.0"),
        isOverallWarning = true,
        isOverallExceeded = false,
        categories = listOf(
            CategoryBudgetItemDto(
                categoryId = "cat-stream",
                categoryName = "Streaming",
                colorHex = "#047857",
                monthlyLimit = BigDecimal("100.00"),
                currentMonthlySpend = BigDecimal("85.00"),
                utilizationPercent = BigDecimal("85.0"),
                isWarning = true,
                isExceeded = false,
            ),
        ),
    )

    @Test
    fun normalizesIntervalsToMonthlyUsingExactBigDecimal() {
        assertEquals(BigDecimal("50.00"), FinanceHelpers.toMonthlyEquivalent(BigDecimal("600"), "Year", 1))
        assertEquals(BigDecimal("25.00"), FinanceHelpers.toMonthlyEquivalent(BigDecimal("50"), "Month", 2))
        assertEquals(BigDecimal("43.33"), FinanceHelpers.toMonthlyEquivalent(BigDecimal("10"), "Week", 1))
        assertEquals(BigDecimal("30.42"), FinanceHelpers.toMonthlyEquivalent(BigDecimal("1"), "Day", 1))
    }

    @Test
    fun evaluatesBudgetOverflowAndSubtractsExistingShareWhenEditing() {
        val warning = FinanceHelpers.evaluateBudgetOverflow(
            draftStatus = "Active",
            draftCurrency = "PLN",
            draftAmount = BigDecimal("40.00"),
            draftIntervalUnit = "Month",
            draftIntervalCount = 1,
            selectedCategoryId = "cat-stream",
            editingSubscription = null,
            budgetSummary = baseBudget,
        )
        assertNotNull(warning)
        assertTrue(warning!!.overallExceeded)
        assertEquals(BigDecimal("210.00"), warning.overallProjected)
        assertTrue(warning.categoryExceeded)
        assertEquals(BigDecimal("125.00"), warning.categoryProjected)

        // Editing an existing active sub replaces its prior contribution instead of double counting.
        val existing = SubscriptionDto(
            id = "sub-1",
            name = "Netflix",
            categoryId = "cat-stream",
            status = "Active",
            amount = BigDecimal("60.00"),
            currency = "PLN",
            intervalUnit = "Month",
            intervalCount = 1,
            billingAnchorDate = LocalDate.of(2026, 1, 1),
            nextBillingDate = LocalDate.of(2026, 12, 1),
            notifyDaysBefore = 3,
            createdAt = "2026-01-01T00:00:00Z",
            updatedAt = "2026-01-01T00:00:00Z",
            activeSharesCount = 1,
            ownerAmountOriginal = BigDecimal("30.00"),
        )
        val noOverflowOnEdit = FinanceHelpers.evaluateBudgetOverflow(
            draftStatus = "Active",
            draftCurrency = "PLN",
            draftAmount = BigDecimal("60.00"),
            draftIntervalUnit = "Month",
            draftIntervalCount = 1,
            selectedCategoryId = "cat-stream",
            editingSubscription = existing,
            budgetSummary = baseBudget,
        )
        assertNull(noOverflowOnEdit)

        // Non-base currency or non-active status does not trigger a budget warning.
        assertNull(
            FinanceHelpers.evaluateBudgetOverflow(
                draftStatus = "Active",
                draftCurrency = "EUR",
                draftAmount = BigDecimal("100.00"),
                draftIntervalUnit = "Month",
                draftIntervalCount = 1,
                selectedCategoryId = "cat-stream",
                editingSubscription = null,
                budgetSummary = baseBudget,
            ),
        )
        assertNull(
            FinanceHelpers.evaluateBudgetOverflow(
                draftStatus = "Paused",
                draftCurrency = "PLN",
                draftAmount = BigDecimal("500.00"),
                draftIntervalUnit = "Month",
                draftIntervalCount = 1,
                selectedCategoryId = "cat-stream",
                editingSubscription = null,
                budgetSummary = baseBudget,
            ),
        )
    }

    @Test
    fun computesCostSplitPreviewAndValidatesRules() {
        val mixed = listOf(
            SubscriptionShareInputDto("Ala", "ala@example.com", ShareSplitType.FixedAmount, BigDecimal("20.00"), true),
            SubscriptionShareInputDto("Jan", null, ShareSplitType.Equal, BigDecimal.ZERO, true),
        )
        assertNull(FinanceHelpers.validateShareInputs(BigDecimal("100.00"), mixed))
        // Remaining 80 split equally between owner and Jan => 40 each.
        assertEquals(BigDecimal("40.00"), FinanceHelpers.computeOwnerSharePreview(BigDecimal("100.00"), mixed))

        val tooHighPct = listOf(
            SubscriptionShareInputDto("Ala", null, ShareSplitType.Percentage, BigDecimal("60"), true),
            SubscriptionShareInputDto("Jan", null, ShareSplitType.Percentage, BigDecimal("50"), true),
        )
        assertEquals(
            ShareValidationError.TotalPercentageExceeded,
            FinanceHelpers.validateShareInputs(BigDecimal("100.00"), tooHighPct),
        )

        val combinedExceeded = listOf(
            SubscriptionShareInputDto("Ala", null, ShareSplitType.FixedAmount, BigDecimal("60"), true),
            SubscriptionShareInputDto("Jan", null, ShareSplitType.Percentage, BigDecimal("50"), true),
        )
        assertEquals(
            ShareValidationError.CombinedSharesExceeded,
            FinanceHelpers.validateShareInputs(BigDecimal("100.00"), combinedExceeded),
        )

        val fixedOnZeroAmount = listOf(
            SubscriptionShareInputDto("Ala", null, ShareSplitType.FixedAmount, BigDecimal("1.00"), true),
        )
        assertEquals(
            ShareValidationError.CombinedSharesExceeded,
            FinanceHelpers.validateShareInputs(BigDecimal.ZERO, fixedOnZeroAmount),
        )
    }

    @Test
    fun parsesOptionalPositiveMoneyAndFxRate() {
        assertEquals(true to null, FinanceHelpers.parseOptionalPositiveMoney("  "))
        assertEquals(true to BigDecimal("125.50"), FinanceHelpers.parseOptionalPositiveMoney("125,5"))
        assertFalse(FinanceHelpers.parseOptionalPositiveMoney("0").first)
        assertFalse(FinanceHelpers.parseOptionalPositiveMoney("-5").first)

        assertEquals(true to null, FinanceHelpers.parseOptionalPositiveFxRate(""))
        assertEquals(true to BigDecimal("4.281456"), FinanceHelpers.parseOptionalPositiveFxRate("4,281456"))
        assertFalse(FinanceHelpers.parseOptionalPositiveFxRate("4.1234567").first)
        assertFalse(FinanceHelpers.parseOptionalPositiveFxRate("0").first)
    }
}
