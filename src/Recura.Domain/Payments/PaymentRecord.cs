using Recura.Domain.Subscriptions;
using Recura.Domain.Users;

namespace Recura.Domain.Payments;

public sealed class PaymentRecord
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid SubscriptionId { get; init; }
    public Guid UserId { get; init; }
    public DateOnly BillingDate { get; init; }
    public decimal AmountOriginal { get; set; }
    public string CurrencyOriginal { get; set; } = string.Empty;
    public decimal ExchangeRateUsed { get; set; }
    public decimal AmountBase { get; set; }
    public string CurrencyBase { get; set; } = string.Empty;
    public bool IsManualOverride { get; set; }
    public bool IsManualEntry { get; set; }
    public bool IsRefunded { get; set; }
    public decimal? RefundedAmountBase { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Subscription Subscription { get; init; } = null!;
    public User User { get; init; } = null!;
    public ICollection<ShareSettlement> Settlements { get; } = [];

    public decimal GetNetAmountBase()
    {
        if (!IsRefunded)
        {
            return AmountBase;
        }

        decimal refunded = RefundedAmountBase ?? AmountBase;
        return Math.Max(0m, AmountBase - refunded);
    }
}
