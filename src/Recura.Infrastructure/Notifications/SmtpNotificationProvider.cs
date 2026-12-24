using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;

namespace Recura.Infrastructure.Notifications;

public sealed partial class SmtpNotificationProvider(
    IOptions<SmtpOptions> optionsAccessor,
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

        SmtpOptions options = optionsAccessor.Value;
        if (!options.IsConfigured)
        {
            return NotificationDeliveryResult.Failed("SMTP is not configured on this server.");
        }

        EmailChannelConfig? config = NotificationChannelConfigParser.Deserialize<EmailChannelConfig>(channel.ConfigJson);
        string recipient = string.IsNullOrWhiteSpace(config?.Email) ? user.Email : config.Email.Trim();

        try
        {
            using MimeMessage message = new();
            message.From.Add(MailboxAddress.Parse(options.From.Trim()));
            message.To.Add(MailboxAddress.Parse(recipient));
            message.Subject = payload.Title;
            message.Body = new TextPart("plain") { Text = payload.Message };

            using SmtpClient client = new();
            // Require TLS/STARTTLS unconditionally so credentials and messages never fall back to plaintext.
            SecureSocketOptions socketOptions = options.UseSsl
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;

            await client.ConnectAsync(options.Host.Trim(), options.Port, socketOptions, cancellationToken);

            if (!string.IsNullOrWhiteSpace(options.Username))
            {
                await client.AuthenticateAsync(options.Username, options.Password, cancellationToken);
            }

            await client.SendAsync(
                FormatOptions.Default,
                new SmtpSendRequest(message),
                cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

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
