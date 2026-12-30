using Recura.Domain.Notifications;

namespace Recura.Application.Notifications;

public sealed record NotificationConfigResponse(
    bool SmtpConfigured,
    bool WebPushConfigured,
    string? WebPushPublicKey,
    bool AllowLanHttpWebhooks);

public sealed record NotificationChannelResponse(
    Guid Id,
    NotificationChannelType Type,
    bool IsEnabled,
    string ConfigJson,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record UpsertNotificationChannelRequest(
    NotificationChannelType Type,
    bool IsEnabled,
    string? ConfigJson);

public sealed record UpdateNotificationChannelRequest(
    bool IsEnabled,
    string? ConfigJson);

public sealed record NotificationTestResponse(
    bool Success,
    string? ErrorMessage);

public sealed record NotificationLogResponse(
    Guid Id,
    Guid? SubscriptionId,
    Guid? PaymentMethodId,
    NotificationChannelType ChannelType,
    DateOnly TargetDate,
    NotificationKind NotificationKind,
    DateTimeOffset SentAt,
    NotificationDeliveryStatus Status,
    string? ErrorMessage);

public sealed record NotificationPayload(
    NotificationKind Kind,
    string Title,
    string Message,
    DateOnly TargetDate,
    string? SubscriptionName = null,
    decimal? Amount = null,
    string? Currency = null,
    string? PaymentMethodName = null,
    string? IdempotencyKey = null);

public enum WebhookPreset
{
    Generic = 0,
    Discord = 1,
    Ntfy = 2,
    Gotify = 3,
    Telegram = 4,
    HomeAssistant = 5,
}

public sealed record EmailChannelConfig(string? Email);

public sealed record WebhookChannelConfig(
    string Url,
    WebhookPreset Preset = WebhookPreset.Generic,
    string? ChatId = null,
    string? Token = null);

public sealed record WebPushChannelConfig(string Endpoint, string P256dh, string Auth);

public sealed record NotificationSummaryPreferencesResponse(
    bool MonthlySummaryEnabled,
    bool YearlySummaryEnabled);

public sealed record UpdateNotificationSummaryPreferencesRequest(
    bool MonthlySummaryEnabled,
    bool YearlySummaryEnabled);
