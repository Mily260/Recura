using Recura.Domain.Subscriptions;
using Recura.Domain.Users;

namespace Recura.Domain.Notifications;

public enum NotificationKind
{
    Renewal,
    TrialEnding,
    CardExpiring,
    UsageAudit,
    MonthlySummary,
    YearlySummary,
    BudgetExceeded,
    ContractNotice,
}

public enum NotificationDeliveryStatus
{
    Pending,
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
    public DateTimeOffset SentAt { get; set; }
    public NotificationDeliveryStatus Status { get; set; }
    public string? ErrorMessage { get; set; }
    public User User { get; init; } = null!;
    public Subscription? Subscription { get; init; }
    public PaymentMethod? PaymentMethod { get; init; }
}
