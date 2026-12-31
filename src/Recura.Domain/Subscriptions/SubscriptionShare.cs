using Recura.Domain.Users;

namespace Recura.Domain.Subscriptions;

public enum ShareSplitType
{
    Equal,
    FixedAmount,
    Percentage,
}

public sealed class SubscriptionShare
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid SubscriptionId { get; init; }
    public string ParticipantName { get; set; } = string.Empty;
    public string? ParticipantEmail { get; set; }
    public Guid? LinkedUserId { get; set; }
    public ShareSplitType SplitType { get; set; } = ShareSplitType.Equal;
    public decimal SplitValue { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Subscription Subscription { get; init; } = null!;
    public User? LinkedUser { get; set; }
}
