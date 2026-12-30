package io.github.mily260.recura.data.remote

import kotlinx.serialization.Serializable
import java.math.BigDecimal
import java.time.LocalDate

@Serializable
data class CategoryBreakdownItemDto(
    val categoryId: String? = null,
    val categoryName: String,
    val colorHex: String,
    @Serializable(with = BigDecimalSerializer::class)
    val monthlyAmount: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val yearlyAmount: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val percentage: BigDecimal,
    val subscriptionCount: Int,
)

@Serializable
data class UpcomingPaymentItemDto(
    val subscriptionId: String,
    val name: String,
    val icon: String? = null,
    val status: String,
    @Serializable(with = LocalDateSerializer::class)
    val dueDate: LocalDate,
    val daysUntilDue: Int,
    @Serializable(with = BigDecimalSerializer::class)
    val amountOriginal: BigDecimal,
    val currencyOriginal: String,
    @Serializable(with = BigDecimalSerializer::class)
    val amountBase: BigDecimal? = null,
    val isTrialEnding: Boolean = false,
)

@Serializable
data class DashboardDto(
    val baseCurrency: String,
    @Serializable(with = LocalDateSerializer::class)
    val asOfDate: LocalDate,
    @Serializable(with = LocalDateSerializer::class)
    val exchangeRateDate: LocalDate? = null,
    val missingCurrencies: List<String> = emptyList(),
    @Serializable(with = BigDecimalSerializer::class)
    val normalizedMonthlyTotal: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val normalizedYearlyTotal: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val currentMonthSpent: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val currentMonthRemaining: BigDecimal,
    val activeSubscriptionsCount: Int,
    val trialSubscriptionsCount: Int,
    val categoryBreakdown: List<CategoryBreakdownItemDto> = emptyList(),
    val upcoming7Days: List<UpcomingPaymentItemDto> = emptyList(),
    val upcoming30Days: List<UpcomingPaymentItemDto> = emptyList(),
    val underReviewCount: Int = 0,
    @Serializable(with = BigDecimalSerializer::class)
    val underReviewMonthlyTotal: BigDecimal = BigDecimal.ZERO,
)

@Serializable
data class SubscriptionDto(
    val id: String,
    val name: String,
    val notes: String? = null,
    val icon: String? = null,
    val catalogSlug: String? = null,
    val categoryId: String? = null,
    val categoryName: String? = null,
    val categoryColorHex: String? = null,
    val paymentMethodId: String? = null,
    val paymentMethodName: String? = null,
    val status: String,
    @Serializable(with = BigDecimalSerializer::class)
    val amount: BigDecimal,
    val currency: String,
    val intervalUnit: String,
    val intervalCount: Int,
    @Serializable(with = LocalDateSerializer::class)
    val billingAnchorDate: LocalDate,
    @Serializable(with = LocalDateSerializer::class)
    val nextBillingDate: LocalDate,
    @Serializable(with = LocalDateSerializer::class)
    val trialEndDate: LocalDate? = null,
    val notifyDaysBefore: Int,
    val cancelUrl: String? = null,
    val createdAt: String,
    val updatedAt: String,
    @Serializable(with = BigDecimalSerializer::class)
    val promoAmount: BigDecimal? = null,
    @Serializable(with = LocalDateSerializer::class)
    val promoEndsOn: LocalDate? = null,
    val isUnderReview: Boolean = false,
    val auditIntervalMonths: Int? = null,
    val lastAuditedAt: String? = null,
    @Serializable(with = LocalDateSerializer::class)
    val nextAuditDate: LocalDate? = null,
    val cancelledAt: String? = null,
)

@Serializable
data class SubscriptionRequestDto(
    val name: String,
    val notes: String? = null,
    val icon: String? = null,
    val catalogSlug: String? = null,
    val categoryId: String? = null,
    val paymentMethodId: String? = null,
    val status: String,
    @Serializable(with = BigDecimalSerializer::class)
    val amount: BigDecimal,
    val currency: String,
    val intervalUnit: String,
    val intervalCount: Int,
    @Serializable(with = LocalDateSerializer::class)
    val billingAnchorDate: LocalDate,
    @Serializable(with = LocalDateSerializer::class)
    val trialEndDate: LocalDate? = null,
    val notifyDaysBefore: Int,
    val cancelUrl: String? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val promoAmount: BigDecimal? = null,
    @Serializable(with = LocalDateSerializer::class)
    val promoEndsOn: LocalDate? = null,
    val isUnderReview: Boolean = false,
    val auditIntervalMonths: Int? = null,
)

@Serializable
data class SetSubscriptionReviewRequestDto(
    val isUnderReview: Boolean,
)

@Serializable
data class BulkSubscriptionReviewRequestDto(
    val subscriptionIds: List<String>,
    val isUnderReview: Boolean,
)

@Serializable
data class BulkSubscriptionCancelRequestDto(
    val subscriptionIds: List<String>,
)

@Serializable
data class BulkSubscriptionActionResponseDto(
    val affectedCount: Int,
)

@Serializable
data class CategoryDto(
    val id: String,
    val name: String,
    val colorHex: String,
    val icon: String? = null,
    val updatedAt: String,
)

@Serializable
data class PaymentMethodDto(
    val id: String,
    val name: String,
    val type: String,
    val expiryMonth: Int? = null,
    val expiryYear: Int? = null,
    val updatedAt: String,
)

@Serializable
data class PaymentRecordDto(
    val id: String,
    val subscriptionId: String,
    val subscriptionName: String,
    @Serializable(with = LocalDateSerializer::class)
    val billingDate: LocalDate,
    @Serializable(with = BigDecimalSerializer::class)
    val amountOriginal: BigDecimal,
    val currencyOriginal: String,
    @Serializable(with = BigDecimalSerializer::class)
    val exchangeRateUsed: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val amountBase: BigDecimal,
    val currencyBase: String,
    val createdAt: String,
)

@Serializable
data class PricePointDto(
    @Serializable(with = LocalDateSerializer::class)
    val billingDate: LocalDate,
    @Serializable(with = BigDecimalSerializer::class)
    val amountOriginal: BigDecimal,
    val currencyOriginal: String,
)

@Serializable
data class PriceChangeSummaryDto(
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
data class SubscriptionPriceHistoryDto(
    val subscriptionId: String,
    val subscriptionName: String,
    val baseCurrency: String,
    @Serializable(with = BigDecimalSerializer::class)
    val lifetimeSpendBase: BigDecimal,
    val paymentCount: Int,
    val skippedOtherBaseCurrencyCount: Int,
    val points: List<PricePointDto> = emptyList(),
    val latestChange: PriceChangeSummaryDto? = null,
)

@Serializable
data class CatalogPlanDto(
    val name: String,
    @Serializable(with = BigDecimalSerializer::class)
    val price: BigDecimal,
    val intervalUnit: String,
    val intervalCount: Int,
)

@Serializable
data class CatalogServiceDto(
    val slug: String,
    val name: String,
    val aliases: List<String> = emptyList(),
    val category: String,
    val icon: String,
    val websiteUrl: String,
    val cancelUrl: String,
    val defaultCurrency: String,
    val plans: List<CatalogPlanDto> = emptyList(),
)

@Serializable
data class CalendarItemDto(
    val subscriptionId: String,
    val name: String,
    val icon: String? = null,
    @Serializable(with = LocalDateSerializer::class)
    val date: LocalDate,
    @Serializable(with = BigDecimalSerializer::class)
    val amountOriginal: BigDecimal,
    val currencyOriginal: String,
    @Serializable(with = BigDecimalSerializer::class)
    val amountBase: BigDecimal? = null,
    val kind: String,
)

@Serializable
data class CalendarDto(
    val baseCurrency: String,
    @Serializable(with = LocalDateSerializer::class)
    val from: LocalDate,
    @Serializable(with = LocalDateSerializer::class)
    val to: LocalDate,
    val missingCurrencies: List<String> = emptyList(),
    val items: List<CalendarItemDto> = emptyList(),
)

@Serializable
data class ForecastMonthDto(
    val month: String,
    @Serializable(with = BigDecimalSerializer::class)
    val totalBase: BigDecimal,
)

@Serializable
data class ForecastDto(
    val baseCurrency: String,
    @Serializable(with = LocalDateSerializer::class)
    val exchangeRateDate: LocalDate? = null,
    val missingCurrencies: List<String> = emptyList(),
    val months: List<ForecastMonthDto> = emptyList(),
)

@Serializable
data class CalendarFeedStatusDto(
    val enabled: Boolean,
)

@Serializable
data class CalendarFeedCreatedDto(
    val url: String,
)
