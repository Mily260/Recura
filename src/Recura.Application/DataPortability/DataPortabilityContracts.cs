using Recura.Domain.Billing;
using Recura.Domain.Subscriptions;

namespace Recura.Application.DataPortability;

public enum ImportMode
{
    Merge,
    Replace,
}

public enum CsvDataset
{
    Subscriptions,
    Payments,
}

public sealed record ExportProfile(
    string BaseCurrency,
    string Timezone,
    string Locale,
    TimeOnly NotifyTimeLocal,
    decimal? MonthlyBudgetLimit = null,
    bool? MonthlySummaryEnabled = null,
    bool? YearlySummaryEnabled = null);

public sealed record ExportCategory(
    Guid Id,
    string Name,
    string ColorHex,
    string? Icon,
    decimal? MonthlyBudgetLimit = null);

public sealed record ExportPaymentMethod(
    Guid Id,
    string Name,
    PaymentMethodType Type,
    short? ExpiryMonth,
    short? ExpiryYear);

public sealed record ExportSubscription(
    Guid Id,
    Guid? CategoryId,
    Guid? PaymentMethodId,
    string? CatalogSlug,
    string Name,
    string? Notes,
    string? Icon,
    SubscriptionStatus Status,
    decimal Amount,
    string Currency,
    BillingIntervalUnit IntervalUnit,
    int IntervalCount,
    DateOnly BillingAnchorDate,
    DateOnly NextBillingDate,
    DateOnly? TrialEndDate,
    int NotifyDaysBefore,
    string? CancelUrl,
    decimal? PromoAmount = null,
    DateOnly? PromoEndsOn = null,
    bool IsUnderReview = false,
    int? AuditIntervalMonths = null,
    DateTimeOffset? LastAuditedAt = null,
    DateOnly? NextAuditDate = null,
    DateTimeOffset? CancelledAt = null,
    DateOnly? ContractEndDate = null,
    int? NoticePeriodDays = null,
    int? AutoRenewMonths = null);

public sealed record ExportSubscriptionShare(
    Guid Id,
    Guid SubscriptionId,
    string ParticipantName,
    string? ParticipantEmail,
    ShareSplitType SplitType,
    decimal SplitValue,
    bool IsActive,
    DateTimeOffset CreatedAt);

public sealed record ExportPaymentRecord(
    Guid SubscriptionId,
    DateOnly BillingDate,
    decimal AmountOriginal,
    string CurrencyOriginal,
    decimal ExchangeRateUsed,
    decimal AmountBase,
    string CurrencyBase,
    DateTimeOffset CreatedAt,
    Guid? Id = null,
    bool IsManualOverride = false,
    bool IsManualEntry = false,
    bool IsRefunded = false,
    decimal? RefundedAmountBase = null,
    string? Notes = null);

public sealed record ExportShareSettlement(
    Guid PaymentRecordId,
    Guid? SubscriptionShareId,
    string ParticipantName,
    decimal AmountOriginal,
    string CurrencyOriginal,
    decimal AmountBase,
    string CurrencyBase,
    bool IsPaid,
    DateTimeOffset? PaidAt,
    DateTimeOffset CreatedAt);

public sealed record RecuraExportDocument(
    int Version,
    DateTimeOffset ExportedAtUtc,
    ExportProfile Profile,
    IReadOnlyList<ExportCategory> Categories,
    IReadOnlyList<ExportPaymentMethod> PaymentMethods,
    IReadOnlyList<ExportSubscription> Subscriptions,
    IReadOnlyList<ExportPaymentRecord> PaymentRecords,
    IReadOnlyList<ExportSubscriptionShare>? SubscriptionShares = null,
    IReadOnlyList<ExportShareSettlement>? ShareSettlements = null);

public sealed record ImportDataRequest(
    ImportMode Mode,
    RecuraExportDocument Data);

public sealed record ImportDataResponse(
    ImportMode Mode,
    int CategoriesImported,
    int PaymentMethodsImported,
    int SubscriptionsImported,
    int PaymentRecordsImported,
    int PaymentRecordsSkipped);

public sealed record SubscriptionCsvRow(
    string Name,
    SubscriptionStatus Status,
    decimal Amount,
    string Currency,
    BillingIntervalUnit IntervalUnit,
    int IntervalCount,
    DateOnly BillingAnchorDate,
    DateOnly NextBillingDate,
    DateOnly? TrialEndDate,
    string? Category,
    string? PaymentMethod,
    string? CancelUrl,
    string? Notes);

public sealed record PaymentCsvRow(
    string SubscriptionName,
    DateOnly BillingDate,
    decimal AmountOriginal,
    string CurrencyOriginal,
    decimal ExchangeRateUsed,
    decimal AmountBase,
    string CurrencyBase,
    DateTimeOffset RecordedAtUtc);
