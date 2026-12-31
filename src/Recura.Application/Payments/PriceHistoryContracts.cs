namespace Recura.Application.Payments;

public sealed record PricePoint(
    DateOnly BillingDate,
    decimal AmountOriginal,
    string CurrencyOriginal,
    Guid? PaymentRecordId = null,
    decimal? AmountBase = null,
    decimal? NetAmountBase = null,
    bool IsManualOverride = false,
    bool IsManualEntry = false,
    bool IsRefunded = false,
    decimal? RefundedAmountBase = null,
    string? Notes = null);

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
