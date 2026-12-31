using Recura.Domain.Subscriptions;
using Recura.Domain.Users;

namespace Recura.Domain.Payments;

public sealed class ShareSettlement
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid PaymentRecordId { get; init; }
    public Guid? SubscriptionShareId { get; set; }
    public Guid UserId { get; init; }
    public string ParticipantName { get; set; } = string.Empty;
    public decimal AmountOriginal { get; set; }
    public string CurrencyOriginal { get; set; } = string.Empty;
    public decimal AmountBase { get; set; }
    public string CurrencyBase { get; set; } = string.Empty;
    public bool IsPaid { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public PaymentRecord PaymentRecord { get; init; } = null!;
    public SubscriptionShare? SubscriptionShare { get; set; }
    public User User { get; init; } = null!;
}
