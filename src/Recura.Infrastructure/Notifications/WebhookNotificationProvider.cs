using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;

namespace Recura.Infrastructure.Notifications;

public sealed class WebhookNotificationProvider(
    HttpClient httpClient,
    WebhookUrlValidator urlValidator,
    IOptions<NotificationOptions> optionsAccessor) : INotificationProvider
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

        // Re-validate right before sending to protect against DNS rebinding and config changes.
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
            using HttpResponseMessage response = await httpClient.PostAsJsonAsync(
                new Uri(config.Url.Trim()),
                body,
                cancellationToken);

            return response.IsSuccessStatusCode
                ? NotificationDeliveryResult.Succeeded
                : NotificationDeliveryResult.Failed($"Webhook returned HTTP {(int)response.StatusCode}.");
        }
#pragma warning disable CA1031 // Provider captures delivery failures into notification_logs.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return NotificationDeliveryResult.Failed($"Webhook delivery failed: {ex.Message}");
        }
#pragma warning restore CA1031
    }
}
