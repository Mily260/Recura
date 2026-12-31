using System.Text.Json;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;
using Recura.Infrastructure.Auth;

namespace Recura.Infrastructure.Notifications;

public sealed partial class WebPushNotificationProvider(
    HttpClient httpClient,
    WebhookUrlValidator urlValidator,
    IOptions<WebPushOptions> optionsAccessor,
    ILogger<WebPushNotificationProvider> logger,
    ISecretProtector? secretProtector = null) : INotificationProvider
{
    private static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(15);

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

        WebhookUrlValidationResult urlValidation = await urlValidator.ValidateAsync(
            config.Endpoint,
            allowLanHttp: false,
            cancellationToken,
            requireDnsResolution: true,
            allowPrivateHttps: false);

        if (!urlValidation.IsValid)
        {
            return NotificationDeliveryResult.Failed(urlValidation.ErrorMessage ?? "Web Push endpoint is not allowed.");
        }

        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(DeliveryTimeout);

        try
        {
            string? p256dh = NotificationSecretHelper.DecryptOrPlaintext(config.P256dh, secretProtector);
            string? auth = NotificationSecretHelper.DecryptOrPlaintext(config.Auth, secretProtector);
            if (string.IsNullOrWhiteSpace(p256dh) || string.IsNullOrWhiteSpace(auth))
            {
                return NotificationDeliveryResult.Failed("Web Push subscription config is incomplete.");
            }

            PushSubscription subscription = new()
            {
                Endpoint = config.Endpoint.Trim(),
            };
            subscription.SetKey(PushEncryptionKeyName.P256DH, p256dh.Trim());
            subscription.SetKey(PushEncryptionKeyName.Auth, auth.Trim());

            string content = JsonSerializer.Serialize(new
            {
                title = payload.Title,
                body = payload.Message,
                url = "/",
                tag = $"recura-{payload.Kind}-{payload.TargetDate:yyyy-MM-dd}",
            });

            PushServiceClient pushClient = new(httpClient)
            {
                AutoRetryAfter = false,
                DefaultAuthentication = new VapidAuthentication(options.PublicKey.Trim(), options.PrivateKey.Trim())
                {
                    Subject = options.Subject.Trim(),
                },
            };

            await pushClient.RequestPushMessageDeliveryAsync(
                subscription,
                new PushMessage(content),
                timeoutCts.Token);

            return NotificationDeliveryResult.Succeeded;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogDeliveryTimeout(logger, channel.Id);
            return NotificationDeliveryResult.Failed("Web Push delivery timed out.");
        }
#pragma warning disable CA1031 // Provider captures delivery failures into notification_logs.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogDeliveryFailed(logger, channel.Id, ex);
            return NotificationDeliveryResult.Failed("Web Push delivery failed.");
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Web Push delivery timed out for channel {ChannelId}.")]
    private static partial void LogDeliveryTimeout(ILogger logger, Guid channelId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Web Push delivery failed for channel {ChannelId}.")]
    private static partial void LogDeliveryFailed(ILogger logger, Guid channelId, Exception exception);
}
