using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;

namespace Recura.Infrastructure.Notifications;

public sealed partial class WebhookNotificationProvider(
    HttpClient httpClient,
    WebhookUrlValidator urlValidator,
    IOptions<NotificationOptions> optionsAccessor,
    ILogger<WebhookNotificationProvider> logger) : INotificationProvider
{
    public NotificationChannelType ChannelType => NotificationChannelType.Webhook;

    public async Task<NotificationDeliveryResult> SendAsync(
        User user,
        NotificationChannel channel,
        NotificationPayload payload,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(payload);

        WebhookChannelConfig? config = NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(channel.ConfigJson);
        if (config is null || string.IsNullOrWhiteSpace(config.Url))
        {
            return NotificationDeliveryResult.Failed("Webhook URL is missing.");
        }

        // Re-validate right before sending (and ConnectCallback re-validates + pins IP at connect time).
        WebhookUrlValidationResult validation = await urlValidator.ValidateAsync(
            config.Url,
            optionsAccessor.Value.AllowLanHttpWebhooks,
            cancellationToken,
            requireDnsResolution: true);

        if (!validation.IsValid)
        {
            return NotificationDeliveryResult.Failed(validation.ErrorMessage ?? "Webhook URL is not allowed.");
        }

        var body = new
        {
            source = "recura",
            kind = payload.Kind.ToString(),
            title = payload.Title,
            message = payload.Message,
            targetDate = payload.TargetDate,
            subscriptionName = payload.SubscriptionName,
            amount = payload.Amount,
            currency = payload.Currency,
            paymentMethodName = payload.PaymentMethodName,
        };

        try
        {
            using HttpRequestMessage request = new(HttpMethod.Post, new Uri(config.Url.Trim()))
            {
                Content = JsonContent.Create(body),
            };

            if (!string.IsNullOrWhiteSpace(payload.IdempotencyKey))
            {
                request.Headers.TryAddWithoutValidation("Idempotency-Key", payload.IdempotencyKey);
            }

            using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken);

            return response.IsSuccessStatusCode
                ? NotificationDeliveryResult.Succeeded
                : NotificationDeliveryResult.Failed($"Webhook returned HTTP {(int)response.StatusCode}.");
        }
#pragma warning disable CA1031 // Provider captures delivery failures into notification_logs.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogDeliveryFailed(logger, channel.Id, ex);
            return NotificationDeliveryResult.Failed("Webhook delivery failed.");
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook delivery failed for channel {ChannelId}.")]
    private static partial void LogDeliveryFailed(ILogger logger, Guid channelId, Exception exception);
}
