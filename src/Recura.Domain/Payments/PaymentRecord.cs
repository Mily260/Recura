using Recura.Domain.Subscriptions;
using Recura.Domain.Users;

namespace Recura.Domain.Payments;

public sealed class PaymentRecord
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid SubscriptionId { get; init; }
    public Guid UserId { get; init; }
    public DateOnly BillingDate { get; init; }
    public decimal AmountOriginal { get; init; }
    public string CurrencyOriginal { get; init; } = string.Empty;
    public decimal ExchangeRateUsed { get; init; }
    public decimal AmountBase { get; init; }
    public string CurrencyBase { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }
    public Subscription Subscription { get; init; } = null!;
    public User User { get; init; } = null!;
}
