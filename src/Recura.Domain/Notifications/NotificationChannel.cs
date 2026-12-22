using Recura.Domain.Users;

namespace Recura.Domain.Notifications;

public enum NotificationChannelType
{
    Email,
    WebPush,
    Webhook,
}

public sealed class NotificationChannel
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public NotificationChannelType Type { get; init; }
    public bool IsEnabled { get; set; } = true;
    public string ConfigJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public User User { get; init; } = null!;
}
