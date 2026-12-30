using FluentValidation;

namespace Recura.Application.Analytics;

public sealed record WhatIfRequest(IReadOnlyList<Guid> SubscriptionIds);

public sealed record WhatIfSelectedItem(
    Guid SubscriptionId,
    string Name,
    decimal MonthlyAmountBase,
    decimal YearlyAmountBase,
    bool MissingRate);

public sealed record WhatIfResponse(
    string BaseCurrency,
    DateOnly AsOfDate,
    DateOnly? ExchangeRateDate,
    IReadOnlyList<string> MissingCurrencies,
    decimal CurrentMonthlyTotal,
    decimal CurrentYearlyTotal,
    decimal SavingsMonthly,
    decimal SavingsYearly,
    decimal SavingsPercent,
    decimal ProjectedMonthlyTotal,
    decimal ProjectedYearlyTotal,
    int SelectedActiveCount,
    IReadOnlyList<WhatIfSelectedItem> SelectedItems);

public sealed record WrappedCategoryItem(
    Guid? CategoryId,
    string CategoryName,
    string ColorHex,
    decimal Amount,
    decimal Percentage,
    int PaymentCount);

public sealed record WrappedPriceIncreaseItem(
    Guid SubscriptionId,
    string SubscriptionName,
    decimal PreviousAmount,
    decimal CurrentAmount,
    string Currency,
    decimal PercentChange,
    DateOnly ChangedOn);

public sealed record WrappedCancelledServiceItem(
    Guid SubscriptionId,
    string Name,
    decimal SavedAmountInPeriod,
    decimal AnnualizedSavings,
    DateOnly CancelledOn);

public sealed record WrappedMonthLoadItem(
    string Month,
    decimal Amount,
    int ChargeCount,
    bool IsHeaviest);

public sealed record MonthlyWrappedResponse(
    int Year,
    int Month,
    string BaseCurrency,
    DateOnly? ExchangeRateDate,
    IReadOnlyList<string> MissingCurrencies,
    decimal TotalSpent,
    decimal ProjectedRemaining,
    decimal PreviousMonthSpent,
    decimal? DeltaPercent,
    int PaymentCount,
    int ActiveSubscriptionCount,
    IReadOnlyList<WrappedCategoryItem> CategoryBreakdown,
    IReadOnlyList<WrappedPriceIncreaseItem> PriceIncreases,
    decimal CancelledSavingsThisMonth,
    IReadOnlyList<WrappedCancelledServiceItem> CancelledServices,
    int UnderReviewCount,
    decimal UnderReviewMonthlyPotential);

public sealed record YearlyWrappedResponse(
    int Year,
    string BaseCurrency,
    DateOnly? ExchangeRateDate,
    IReadOnlyList<string> MissingCurrencies,
    decimal TotalSpent,
    decimal PreviousYearSpent,
    decimal? DeltaPercent,
    decimal AverageMonthlySpend,
    string? HeaviestPastMonth,
    decimal HeaviestPastMonthAmount,
    int PaymentCount,
    int ActiveSubscriptionCount,
    IReadOnlyList<WrappedMonthLoadItem> MonthlySpendSeries,
    IReadOnlyList<WrappedCategoryItem> CategoryBreakdown,
    IReadOnlyList<WrappedPriceIncreaseItem> TopPriceIncreases,
    decimal CancelledSavingsInYear,
    decimal CancelledAnnualizedSavings,
    IReadOnlyList<WrappedCancelledServiceItem> CancelledServices,
    int UpcomingYear,
    string? HeaviestUpcomingMonth,
    decimal HeaviestUpcomingMonthAmount,
    IReadOnlyList<WrappedMonthLoadItem> UpcomingYearHeatmap,
    int UnderReviewCount,
    decimal UnderReviewYearlyPotential);

public enum WrappedPeriodKind
{
    Monthly,
    Yearly,
}

public sealed record SendWrappedRequest(
    WrappedPeriodKind Kind,
    int Year,
    int? Month = null);

public sealed record SendWrappedResponse(
    int SentCount,
    int FailedCount);

public sealed class WhatIfRequestValidator : AbstractValidator<WhatIfRequest>
{
    public WhatIfRequestValidator()
    {
        RuleFor(x => x.SubscriptionIds)
            .NotNull()
            .Must(ids => ids.Count <= 500)
            .WithMessage("At most 500 subscriptions can be simulated at once.");
    }
}

public sealed class SendWrappedRequestValidator : AbstractValidator<SendWrappedRequest>
{
    public SendWrappedRequestValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Year).InclusiveBetween(2000, 2100);
        RuleFor(x => x.Month)
            .NotNull()
            .InclusiveBetween(1, 12)
            .When(x => x.Kind == WrappedPeriodKind.Monthly);
    }
}
