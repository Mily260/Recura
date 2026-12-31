using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;

namespace Recura.Infrastructure.Notifications;

public static class WebhookPayloadFormatter
{
    public static HttpRequestMessage BuildRequest(WebhookChannelConfig config, NotificationPayload payload)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(payload);

        HttpRequestMessage request = new(HttpMethod.Post, new Uri(config.Url.Trim()));

        switch (config.Preset)
        {
            case WebhookPreset.Discord:
                request.Content = JsonContent.Create(new
                {
                    content = $"**{payload.Title}**\n{payload.Message}",
                });
                break;

            case WebhookPreset.Ntfy:
                request.Content = new StringContent(payload.Message, Encoding.UTF8, "text/plain");
                request.Headers.TryAddWithoutValidation("Title", SanitizeHeader(payload.Title));
                request.Headers.TryAddWithoutValidation(
                    "Priority",
                    payload.Kind is NotificationKind.TrialEnding or NotificationKind.CardExpiring or NotificationKind.ContractNotice ? "high" : "default");
                request.Headers.TryAddWithoutValidation(
                    "Tags",
                    payload.Kind switch
                    {
                        NotificationKind.CardExpiring => "credit_card",
                        NotificationKind.ContractNotice => "warning",
                        NotificationKind.BudgetExceeded => "chart_with_upwards_trend",
                        _ => "bell",
                    });
                if (!string.IsNullOrWhiteSpace(config.Token))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.Token.Trim());
                }

                break;

            case WebhookPreset.Gotify:
                request.Content = JsonContent.Create(new
                {
                    title = payload.Title,
                    message = payload.Message,
                    priority = payload.Kind is NotificationKind.TrialEnding or NotificationKind.CardExpiring or NotificationKind.ContractNotice ? 8 : 5,
                });
                if (!string.IsNullOrWhiteSpace(config.Token))
                {
                    request.Headers.TryAddWithoutValidation("X-Gotify-Key", config.Token.Trim());
                }

                break;

            case WebhookPreset.Telegram:
                request.Content = JsonContent.Create(new
                {
                    chat_id = config.ChatId?.Trim(),
                    text = $"{payload.Title}\n{payload.Message}",
                });
                break;

            case WebhookPreset.HomeAssistant:
            case WebhookPreset.Generic:
            default:
                request.Content = JsonContent.Create(new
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
                });
                if (!string.IsNullOrWhiteSpace(config.Token))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.Token.Trim());
                }

                break;
        }

        if (!string.IsNullOrWhiteSpace(payload.IdempotencyKey))
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", payload.IdempotencyKey);
        }

        return request;
    }

    private static string SanitizeHeader(string value) =>
        value.Replace('\r', ' ').Replace('\n', ' ').Trim();
}
