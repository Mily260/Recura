package io.github.mily260.recura.data.remote

import kotlinx.serialization.Serializable
import java.math.BigDecimal
import java.time.LocalDate

@Serializable
data class WhatIfRequestDto(
    val subscriptionIds: List<String>,
)

@Serializable
data class WhatIfSelectedItemDto(
    val subscriptionId: String,
    val name: String,
    @Serializable(with = BigDecimalSerializer::class)
    val monthlyAmountBase: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val yearlyAmountBase: BigDecimal,
    val missingRate: Boolean = false,
)

@Serializable
data class WhatIfResponseDto(
    val baseCurrency: String,
    @Serializable(with = LocalDateSerializer::class)
    val asOfDate: LocalDate,
    @Serializable(with = LocalDateSerializer::class)
    val exchangeRateDate: LocalDate? = null,
    val missingCurrencies: List<String> = emptyList(),
    @Serializable(with = BigDecimalSerializer::class)
    val currentMonthlyTotal: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val currentYearlyTotal: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val savingsMonthly: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val savingsYearly: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val savingsPercent: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val projectedMonthlyTotal: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val projectedYearlyTotal: BigDecimal,
    val selectedActiveCount: Int,
    val selectedItems: List<WhatIfSelectedItemDto> = emptyList(),
)

@Serializable
data class WrappedCategoryItemDto(
    val categoryId: String? = null,
    val categoryName: String,
    val colorHex: String,
    @Serializable(with = BigDecimalSerializer::class)
    val amount: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val percentage: BigDecimal,
    val paymentCount: Int,
)

@Serializable
data class WrappedPriceIncreaseItemDto(
    val subscriptionId: String,
    val subscriptionName: String,
    @Serializable(with = BigDecimalSerializer::class)
    val previousAmount: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val currentAmount: BigDecimal,
    val currency: String,
    @Serializable(with = BigDecimalSerializer::class)
    val percentChange: BigDecimal,
    @Serializable(with = LocalDateSerializer::class)
    val changedOn: LocalDate,
)

@Serializable
data class WrappedCancelledServiceItemDto(
    val subscriptionId: String,
    val name: String,
    @Serializable(with = BigDecimalSerializer::class)
    val savedAmountInPeriod: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val annualizedSavings: BigDecimal,
    @Serializable(with = LocalDateSerializer::class)
    val cancelledOn: LocalDate,
)

@Serializable
data class WrappedMonthLoadItemDto(
    val month: String,
    @Serializable(with = BigDecimalSerializer::class)
    val amount: BigDecimal,
    val chargeCount: Int,
    val isHeaviest: Boolean = false,
)

@Serializable
data class MonthlyWrappedResponseDto(
    val year: Int,
    val month: Int,
    val baseCurrency: String,
    @Serializable(with = LocalDateSerializer::class)
    val exchangeRateDate: LocalDate? = null,
    val missingCurrencies: List<String> = emptyList(),
    @Serializable(with = BigDecimalSerializer::class)
    val totalSpent: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val projectedRemaining: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val previousMonthSpent: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val deltaPercent: BigDecimal? = null,
    val paymentCount: Int,
    val activeSubscriptionCount: Int,
    val categoryBreakdown: List<WrappedCategoryItemDto> = emptyList(),
    val priceIncreases: List<WrappedPriceIncreaseItemDto> = emptyList(),
    @Serializable(with = BigDecimalSerializer::class)
    val cancelledSavingsThisMonth: BigDecimal,
    val cancelledServices: List<WrappedCancelledServiceItemDto> = emptyList(),
    val underReviewCount: Int = 0,
    @Serializable(with = BigDecimalSerializer::class)
    val underReviewMonthlyPotential: BigDecimal = BigDecimal.ZERO,
)

@Serializable
data class YearlyWrappedResponseDto(
    val year: Int,
    val baseCurrency: String,
    @Serializable(with = LocalDateSerializer::class)
    val exchangeRateDate: LocalDate? = null,
    val missingCurrencies: List<String> = emptyList(),
    @Serializable(with = BigDecimalSerializer::class)
    val totalSpent: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val previousYearSpent: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val deltaPercent: BigDecimal? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val averageMonthlySpend: BigDecimal,
    val heaviestPastMonth: String? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val heaviestPastMonthAmount: BigDecimal,
    val paymentCount: Int,
    val activeSubscriptionCount: Int,
    val monthlySpendSeries: List<WrappedMonthLoadItemDto> = emptyList(),
    val categoryBreakdown: List<WrappedCategoryItemDto> = emptyList(),
    val topPriceIncreases: List<WrappedPriceIncreaseItemDto> = emptyList(),
    @Serializable(with = BigDecimalSerializer::class)
    val cancelledSavingsInYear: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val cancelledAnnualizedSavings: BigDecimal,
    val cancelledServices: List<WrappedCancelledServiceItemDto> = emptyList(),
    val upcomingYear: Int,
    val heaviestUpcomingMonth: String? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val heaviestUpcomingMonthAmount: BigDecimal,
    val upcomingYearHeatmap: List<WrappedMonthLoadItemDto> = emptyList(),
    val underReviewCount: Int = 0,
    @Serializable(with = BigDecimalSerializer::class)
    val underReviewYearlyPotential: BigDecimal = BigDecimal.ZERO,
)

@Serializable
data class SendWrappedRequestDto(
    val kind: String,
    val year: Int,
    val month: Int? = null,
)

@Serializable
data class SendWrappedResponseDto(
    val sentCount: Int,
    val failedCount: Int,
)
