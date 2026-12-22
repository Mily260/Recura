using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;

namespace Recura.Infrastructure.Notifications;

public sealed record NotificationDeliveryResult(bool Success, string? ErrorMessage = null)
{
    public static NotificationDeliveryResult Succeeded { get; } = new(true);

    public static NotificationDeliveryResult Failed(string errorMessage) => new(false, errorMessage);
}

public interface INotificationProvider
{
    NotificationChannelType ChannelType { get; }

    Task<NotificationDeliveryResult> SendAsync(
        User user,
        NotificationChannel channel,
        NotificationPayload payload,
        CancellationToken cancellationToken);
}
