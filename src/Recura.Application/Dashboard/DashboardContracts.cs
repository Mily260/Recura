using Recura.Domain.Subscriptions;

namespace Recura.Application.Dashboard;

public sealed record CategoryBreakdownItem(
    Guid? CategoryId,
    string CategoryName,
    string ColorHex,
    decimal MonthlyAmount,
    decimal YearlyAmount,
    decimal Percentage,
    int SubscriptionCount);

public sealed record UpcomingPaymentItem(
    Guid SubscriptionId,
    string Name,
    string? Icon,
    SubscriptionStatus Status,
    DateOnly DueDate,
    int DaysUntilDue,
    decimal AmountOriginal,
    string CurrencyOriginal,
    decimal? AmountBase,
    bool IsTrialEnding);

public sealed record DashboardResponse(
    string BaseCurrency,
    DateOnly AsOfDate,
    DateOnly? ExchangeRateDate,
    IReadOnlyList<string> MissingCurrencies,
    decimal NormalizedMonthlyTotal,
    decimal NormalizedYearlyTotal,
    decimal CurrentMonthSpent,
    decimal CurrentMonthRemaining,
    int ActiveSubscriptionsCount,
    int TrialSubscriptionsCount,
    IReadOnlyList<CategoryBreakdownItem> CategoryBreakdown,
    IReadOnlyList<UpcomingPaymentItem> Upcoming7Days,
    IReadOnlyList<UpcomingPaymentItem> Upcoming30Days,
    int UnderReviewCount = 0,
    decimal UnderReviewMonthlyTotal = 0m);
