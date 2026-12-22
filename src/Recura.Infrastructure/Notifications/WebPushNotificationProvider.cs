using System.Text.Json;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Options;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;

namespace Recura.Infrastructure.Notifications;

public sealed class WebPushNotificationProvider(
    HttpClient httpClient,
    IOptions<WebPushOptions> optionsAccessor) : INotificationProvider
{
    public NotificationChannelType ChannelType => NotificationChannelType.WebPush;

    public async Task<NotificationDeliveryResult> SendAsync(
        User user,
        NotificationChannel channel,
        NotificationPayload payload,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(payload);

        WebPushOptions options = optionsAccessor.Value;
        if (!options.IsConfigured)
        {
            return NotificationDeliveryResult.Failed("Web Push (VAPID) is not configured on this server.");
        }

        WebPushChannelConfig? config = NotificationChannelConfigParser.Deserialize<WebPushChannelConfig>(channel.ConfigJson);
        if (config is null ||
            string.IsNullOrWhiteSpace(config.Endpoint) ||
            string.IsNullOrWhiteSpace(config.P256dh) ||
            string.IsNullOrWhiteSpace(config.Auth))
        {
            return NotificationDeliveryResult.Failed("Web Push subscription config is incomplete.");
        }

        try
        {
            PushSubscription subscription = new()
            {
                Endpoint = config.Endpoint.Trim(),
            };
            subscription.SetKey(PushEncryptionKeyName.P256DH, config.P256dh.Trim());
            subscription.SetKey(PushEncryptionKeyName.Auth, config.Auth.Trim());

            string content = JsonSerializer.Serialize(new
            {
                title = payload.Title,
                body = payload.Message,
                url = "/",
                tag = $"recura-{payload.Kind}-{payload.TargetDate:yyyy-MM-dd}",
            });

            PushServiceClient pushClient = new(httpClient)
            {
                DefaultAuthentication = new VapidAuthentication(options.PublicKey.Trim(), options.PrivateKey.Trim())
                {
                    Subject = options.Subject.Trim(),
                },
            };

            await pushClient.RequestPushMessageDeliveryAsync(
                subscription,
                new PushMessage(content),
                cancellationToken);

            return NotificationDeliveryResult.Succeeded;
        }
#pragma warning disable CA1031 // Provider captures delivery failures into notification_logs.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return NotificationDeliveryResult.Failed($"Web Push delivery failed: {ex.Message}");
        }
#pragma warning restore CA1031
    }
}
