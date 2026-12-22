namespace Recura.Application.Payments;

public sealed record PaymentRecordResponse(
    Guid Id,
    Guid SubscriptionId,
    string SubscriptionName,
    DateOnly BillingDate,
    decimal AmountOriginal,
    string CurrencyOriginal,
    decimal ExchangeRateUsed,
    decimal AmountBase,
    string CurrencyBase,
    DateTimeOffset CreatedAt);
