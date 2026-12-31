using Microsoft.Extensions.Logging;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;

namespace Recura.Infrastructure.Notifications;

public sealed partial class SmtpNotificationProvider(
    IEmailSender emailSender,
    ILogger<SmtpNotificationProvider> logger) : INotificationProvider
{
    public NotificationChannelType ChannelType => NotificationChannelType.Email;

    public async Task<NotificationDeliveryResult> SendAsync(
        User user,
        NotificationChannel channel,
        NotificationPayload payload,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(payload);

        if (!emailSender.IsConfigured)
        {
            return NotificationDeliveryResult.Failed("SMTP is not configured on this server.");
        }

        EmailChannelConfig? config = NotificationChannelConfigParser.Deserialize<EmailChannelConfig>(channel.ConfigJson);
        if (!string.IsNullOrWhiteSpace(config?.Email) &&
            !string.Equals(config.Email.Trim(), user.Email.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return NotificationDeliveryResult.Failed("Email override must match the account email address.");
        }

        string recipient = user.Email.Trim();

        try
        {
            await emailSender.SendAsync(recipient, payload.Title, payload.Message, cancellationToken);
            return NotificationDeliveryResult.Succeeded;
        }
#pragma warning disable CA1031 // Provider captures delivery failures into notification_logs.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogDeliveryFailed(logger, channel.Id, ex);
            return NotificationDeliveryResult.Failed("SMTP delivery failed.");
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SMTP delivery failed for channel {ChannelId}.")]
    private static partial void LogDeliveryFailed(ILogger logger, Guid channelId, Exception exception);
}
