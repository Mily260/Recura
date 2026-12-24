namespace Recura.Application.Payments;

public sealed record PricePoint(
    DateOnly BillingDate,
    decimal AmountOriginal,
    string CurrencyOriginal);

public sealed record PriceChangeSummary(
    Guid SubscriptionId,
    string SubscriptionName,
    decimal PreviousAmount,
    decimal CurrentAmount,
    string Currency,
    decimal PercentChange,
    DateOnly ChangedOn);

public sealed record SubscriptionPriceHistoryResponse(
    Guid SubscriptionId,
    string SubscriptionName,
    string BaseCurrency,
    decimal LifetimeSpendBase,
    int PaymentCount,
    int SkippedOtherBaseCurrencyCount,
    IReadOnlyList<PricePoint> Points,
    PriceChangeSummary? LatestChange);
