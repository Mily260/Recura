using System.Net.Mail;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using Recura.Domain.Notifications;

namespace Recura.Application.Notifications;

public sealed class UpsertNotificationChannelRequestValidator : AbstractValidator<UpsertNotificationChannelRequest>
{
    public UpsertNotificationChannelRequestValidator()
    {
        RuleFor(x => x.Type)
            .IsInEnum();

        RuleFor(x => x.ConfigJson)
            .MaximumLength(4096);

        RuleFor(x => x)
            .Custom((request, context) =>
            {
                string? error = NotificationChannelConfigParser.ValidateConfigJson(request.Type, request.ConfigJson);
                if (error is not null)
                {
                    context.AddFailure(nameof(UpsertNotificationChannelRequest.ConfigJson), error);
                }
            });
    }
}

public sealed class UpdateNotificationChannelRequestValidator : AbstractValidator<UpdateNotificationChannelRequest>
{
    public UpdateNotificationChannelRequestValidator()
    {
        RuleFor(x => x.ConfigJson)
            .MaximumLength(4096);
    }
}

public static class NotificationChannelConfigParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static T? Deserialize<T>(string? configJson) where T : class
    {
        if (string.IsNullOrWhiteSpace(configJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(configJson, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string NormalizeConfigJson(NotificationChannelType type, string? configJson)
    {
        return type switch
        {
            NotificationChannelType.Email => JsonSerializer.Serialize(
                Deserialize<EmailChannelConfig>(configJson) ?? new EmailChannelConfig(null),
                JsonOptions),
            NotificationChannelType.Webhook => Deserialize<WebhookChannelConfig>(configJson) is WebhookChannelConfig webhook
                ? NormalizeWebhook(webhook)
                : "{}",
            NotificationChannelType.WebPush => Deserialize<WebPushChannelConfig>(configJson) is WebPushChannelConfig webPush
                ? JsonSerializer.Serialize(webPush, JsonOptions)
                : "{}",
            _ => "{}",
        };
    }

    public static string? ValidateConfigJson(NotificationChannelType type, string? configJson)
    {
        if (type == NotificationChannelType.Email)
        {
            if (string.IsNullOrWhiteSpace(configJson))
            {
                return null;
            }

            EmailChannelConfig? config = Deserialize<EmailChannelConfig>(configJson);
            if (config is null)
            {
                return "Email channel config must be a valid JSON object.";
            }

            if (!string.IsNullOrWhiteSpace(config.Email))
            {
                string trimmedEmail = config.Email.Trim();
                if (trimmedEmail.Length > 255 ||
                    trimmedEmail.IndexOfAny(['\r', '\n']) >= 0 ||
                    !MailAddress.TryCreate(trimmedEmail, out MailAddress? parsed) ||
                    !string.Equals(parsed.Address, trimmedEmail, StringComparison.OrdinalIgnoreCase))
                {
                    return "Email override must be a valid single email address.";
                }
            }

            return null;
        }

        if (type == NotificationChannelType.Webhook)
        {
            WebhookChannelConfig? config = Deserialize<WebhookChannelConfig>(configJson);
            if (config is null || string.IsNullOrWhiteSpace(config.Url) || config.Url.IndexOfAny(['\r', '\n']) >= 0)
            {
                return "Webhook channel config must include a non-empty 'url'.";
            }

            if (!Enum.IsDefined(config.Preset))
            {
                return "Webhook preset is not supported.";
            }

            if (config.Preset == WebhookPreset.Telegram && string.IsNullOrWhiteSpace(config.ChatId))
            {
                return "Telegram webhook requires a non-empty 'chatId'.";
            }

            if (!string.IsNullOrWhiteSpace(config.ChatId) &&
                (config.ChatId.Trim().Length > 64 || config.ChatId.IndexOfAny(['\r', '\n']) >= 0))
            {
                return "Webhook 'chatId' is invalid.";
            }

            if (!string.IsNullOrWhiteSpace(config.Token) &&
                (config.Token.Trim().Length > 512 || config.Token.IndexOfAny(['\r', '\n']) >= 0))
            {
                return "Webhook 'token' is invalid.";
            }

            return null;
        }

        if (type == NotificationChannelType.WebPush)
        {
            WebPushChannelConfig? config = Deserialize<WebPushChannelConfig>(configJson);
            if (config is null ||
                string.IsNullOrWhiteSpace(config.Endpoint) ||
                config.Endpoint.IndexOfAny(['\r', '\n']) >= 0 ||
                string.IsNullOrWhiteSpace(config.P256dh) ||
                string.IsNullOrWhiteSpace(config.Auth))
            {
                return "WebPush channel config must include 'endpoint', 'p256dh', and 'auth'.";
            }

            return null;
        }

        return "Unsupported notification channel type.";
    }

    private static string NormalizeWebhook(WebhookChannelConfig config) =>
        JsonSerializer.Serialize(
            new WebhookChannelConfig(
                config.Url.Trim(),
                config.Preset,
                string.IsNullOrWhiteSpace(config.ChatId) ? null : config.ChatId.Trim(),
                string.IsNullOrWhiteSpace(config.Token) ? null : config.Token.Trim()),
            JsonOptions);
}
