using Recura.Domain.Users;

namespace Recura.Domain.Subscriptions;

public sealed class PaymentMethod
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public string Name { get; set; } = string.Empty;
    public PaymentMethodType Type { get; set; } = PaymentMethodType.Card;
    public short? ExpiryMonth { get; set; }
    public short? ExpiryYear { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public User User { get; init; } = null!;
    public ICollection<Subscription> Subscriptions { get; } = [];
}
