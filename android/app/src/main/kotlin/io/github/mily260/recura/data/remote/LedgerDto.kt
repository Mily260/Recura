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
data class UpcomingContractDeadlineDto(
    val subscriptionId: String,
    val name: String,
    val icon: String? = null,
    @Serializable(with = LocalDateSerializer::class)
    val contractEndDate: LocalDate,
    @Serializable(with = LocalDateSerializer::class)
    val cancellationDeadline: LocalDate,
    val daysUntilDeadline: Int,
    val noticePeriodDays: Int,
    val autoRenewMonths: Int? = null,
)

@Serializable
data class CategoryBudgetItemDto(
    val categoryId: String,
    val categoryName: String,
    val colorHex: String,
    @Serializable(with = BigDecimalSerializer::class)
    val monthlyLimit: BigDecimal? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val currentMonthlySpend: BigDecimal = BigDecimal.ZERO,
    @Serializable(with = BigDecimalSerializer::class)
    val utilizationPercent: BigDecimal? = null,
    val isWarning: Boolean = false,
    val isExceeded: Boolean = false,
)

@Serializable
data class BudgetSummaryDto(
    val baseCurrency: String,
    @Serializable(with = BigDecimalSerializer::class)
    val overallMonthlyLimit: BigDecimal? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val overallMonthlySpend: BigDecimal = BigDecimal.ZERO,
    @Serializable(with = BigDecimalSerializer::class)
    val overallUtilizationPercent: BigDecimal? = null,
    val isOverallWarning: Boolean = false,
    val isOverallExceeded: Boolean = false,
    val categories: List<CategoryBudgetItemDto> = emptyList(),
)

@Serializable
data class CategoryBudgetLimitInputDto(
    val categoryId: String,
    @Serializable(with = BigDecimalSerializer::class)
    val monthlyBudgetLimit: BigDecimal? = null,
)

@Serializable
data class UpdateBudgetsRequestDto(
    @Serializable(with = BigDecimalSerializer::class)
    val overallMonthlyLimit: BigDecimal? = null,
    val categoryLimits: List<CategoryBudgetLimitInputDto> = emptyList(),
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
    @Serializable(with = BigDecimalSerializer::class)
    val ownerNormalizedMonthlyTotal: BigDecimal? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val ownerNormalizedYearlyTotal: BigDecimal? = null,
    val hasSharedSubscriptions: Boolean = false,
    @Serializable(with = BigDecimalSerializer::class)
    val pendingSettlementsTotal: BigDecimal = BigDecimal.ZERO,
    val pendingSettlementsCount: Int = 0,
    val budgetSummary: BudgetSummaryDto? = null,
    val upcomingContractDeadlines: List<UpcomingContractDeadlineDto> = emptyList(),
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
    @Serializable(with = LocalDateSerializer::class)
    val contractEndDate: LocalDate? = null,
    val noticePeriodDays: Int? = null,
    val autoRenewMonths: Int? = null,
    @Serializable(with = LocalDateSerializer::class)
    val cancellationDeadline: LocalDate? = null,
    val activeSharesCount: Int = 0,
    @Serializable(with = BigDecimalSerializer::class)
    val ownerAmountOriginal: BigDecimal? = null,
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
    @Serializable(with = LocalDateSerializer::class)
    val contractEndDate: LocalDate? = null,
    val noticePeriodDays: Int? = null,
    val autoRenewMonths: Int? = null,
)

@Serializable
enum class ShareSplitType {
    Equal,
    FixedAmount,
    Percentage,
}

@Serializable
data class SubscriptionShareInputDto(
    val participantName: String,
    val participantEmail: String? = null,
    val splitType: ShareSplitType = ShareSplitType.Equal,
    @Serializable(with = BigDecimalSerializer::class)
    val splitValue: BigDecimal = BigDecimal.ZERO,
    val isActive: Boolean = true,
)

@Serializable
data class UpsertSubscriptionSharesRequestDto(
    val shares: List<SubscriptionShareInputDto>,
)

@Serializable
data class SubscriptionShareDto(
    val id: String,
    val participantName: String,
    val participantEmail: String? = null,
    val linkedUserId: String? = null,
    val splitType: ShareSplitType = ShareSplitType.Equal,
    @Serializable(with = BigDecimalSerializer::class)
    val splitValue: BigDecimal = BigDecimal.ZERO,
    val isActive: Boolean = true,
    @Serializable(with = BigDecimalSerializer::class)
    val calculatedAmountOriginal: BigDecimal = BigDecimal.ZERO,
)

@Serializable
data class SubscriptionSharesResponseDto(
    val subscriptionId: String,
    @Serializable(with = BigDecimalSerializer::class)
    val fullAmountOriginal: BigDecimal,
    @Serializable(with = BigDecimalSerializer::class)
    val ownerAmountOriginal: BigDecimal,
    val currency: String,
    val shares: List<SubscriptionShareDto> = emptyList(),
)

@Serializable
data class ShareSettlementDto(
    val id: String,
    val paymentRecordId: String,
    val subscriptionId: String,
    val subscriptionName: String,
    @Serializable(with = LocalDateSerializer::class)
    val billingDate: LocalDate,
    val participantName: String,
    @Serializable(with = BigDecimalSerializer::class)
    val amountOriginal: BigDecimal,
    val currencyOriginal: String,
    @Serializable(with = BigDecimalSerializer::class)
    val amountBase: BigDecimal,
    val currencyBase: String,
    val isPaid: Boolean = false,
    val paidAt: String? = null,
)

@Serializable
data class SettlementsListResponseDto(
    val baseCurrency: String,
    @Serializable(with = BigDecimalSerializer::class)
    val pendingTotalBase: BigDecimal = BigDecimal.ZERO,
    val pendingCount: Int = 0,
    val items: List<ShareSettlementDto> = emptyList(),
)

@Serializable
data class UpdateSettlementRequestDto(
    val isPaid: Boolean,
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
    @Serializable(with = BigDecimalSerializer::class)
    val monthlyBudgetLimit: BigDecimal? = null,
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
    val isManualOverride: Boolean = false,
    val isManualEntry: Boolean = false,
    val isRefunded: Boolean = false,
    @Serializable(with = BigDecimalSerializer::class)
    val refundedAmountBase: BigDecimal? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val netAmountBase: BigDecimal = BigDecimal.ZERO,
    val notes: String? = null,
    val settlements: List<ShareSettlementDto> = emptyList(),
)

@Serializable
data class CreateManualPaymentRecordRequestDto(
    val subscriptionId: String,
    @Serializable(with = LocalDateSerializer::class)
    val billingDate: LocalDate,
    @Serializable(with = BigDecimalSerializer::class)
    val amountOriginal: BigDecimal,
    val currencyOriginal: String,
    @Serializable(with = BigDecimalSerializer::class)
    val exchangeRateUsed: BigDecimal? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val amountBase: BigDecimal? = null,
    val notes: String? = null,
)

@Serializable
data class UpdatePaymentRecordRequestDto(
    @Serializable(with = BigDecimalSerializer::class)
    val amountOriginal: BigDecimal? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val exchangeRateUsed: BigDecimal? = null,
    @Serializable(with = BigDecimalSerializer::class)
    val amountBase: BigDecimal? = null,
    val isRefunded: Boolean = false,
    @Serializable(with = BigDecimalSerializer::class)
    val refundedAmountBase: BigDecimal? = null,
    val notes: String? = null,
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
