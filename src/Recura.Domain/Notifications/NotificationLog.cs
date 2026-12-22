using Recura.Domain.Subscriptions;
using Recura.Domain.Users;

namespace Recura.Domain.Notifications;

public enum NotificationKind
{
    Renewal,
    TrialEnding,
    CardExpiring,
}

public enum NotificationDeliveryStatus
{
    Sent,
    Failed,
}

public sealed class NotificationLog
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid? SubscriptionId { get; init; }
    public Guid? PaymentMethodId { get; init; }
    public NotificationChannelType ChannelType { get; init; }
    public DateOnly TargetDate { get; init; }
    public NotificationKind NotificationKind { get; init; }
    public DateTimeOffset SentAt { get; init; }
    public NotificationDeliveryStatus Status { get; init; }
    public string? ErrorMessage { get; init; }
    public User User { get; init; } = null!;
    public Subscription? Subscription { get; init; }
    public PaymentMethod? PaymentMethod { get; init; }
}
