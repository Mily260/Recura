using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Recura.Api.Auth;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;
using Recura.Infrastructure.Auth;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Endpoints;

public static class NotificationEndpoints
{
    private const int MaxChannelsPerUser = 20;

    private static readonly JsonSerializerOptions ConfigJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static RouteGroupBuilder MapNotificationEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/notifications")
            .RequireAuthorization()
            .WithTags("Notifications");

        group.MapGet("/config", GetConfig)
            .WithName("GetNotificationConfig")
            .WithSummary("Returns server notification provider capabilities.")
            .Produces<NotificationConfigResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/channels", ListChannelsAsync)
            .WithName("GetNotificationChannels")
            .WithSummary("Lists configured notification channels for the authenticated user.")
            .Produces<NotificationChannelResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/channels", UpsertChannelAsync)
            .RequireAuthorization("JwtOnly")
            .WithName("UpsertNotificationChannel")
            .WithSummary("Creates or updates a notification channel.")
            .Produces<NotificationChannelResponse>(StatusCodes.Status201Created)
            .Produces<NotificationChannelResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPut("/channels/{id:guid}", UpdateChannelAsync)
            .RequireAuthorization("JwtOnly")
            .WithName("UpdateNotificationChannel")
            .WithSummary("Updates an existing notification channel.")
            .Produces<NotificationChannelResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/channels/{id:guid}", DeleteChannelAsync)
            .RequireAuthorization("JwtOnly")
            .WithName("DeleteNotificationChannel")
            .WithSummary("Deletes a notification channel.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/channels/{id:guid}/test", TestChannelAsync)
            .RequireAuthorization("JwtOnly")
            .RequireRateLimiting("notification-test")
            .WithName("TestNotificationChannel")
            .WithSummary("Sends a test notification through the specified channel.")
            .Produces<NotificationTestResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/logs", ListLogsAsync)
            .WithName("GetNotificationLogs")
            .WithSummary("Returns the latest 50 notification delivery logs.")
            .Produces<NotificationLogResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/summary-preferences", GetSummaryPreferencesAsync)
            .WithName("GetNotificationSummaryPreferences")
            .WithSummary("Returns automatic monthly and yearly Recura Wrapped delivery preferences.")
            .Produces<NotificationSummaryPreferencesResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPut("/summary-preferences", UpdateSummaryPreferencesAsync)
            .RequireAuthorization("JwtOnly")
            .WithName("UpdateNotificationSummaryPreferences")
            .WithSummary("Updates automatic monthly and yearly Recura Wrapped delivery preferences.")
            .Produces<NotificationSummaryPreferencesResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return apiV1;
    }

    private static async Task<IResult> GetSummaryPreferencesAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        User? user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        return TypedResults.Ok(new NotificationSummaryPreferencesResponse(
            user.MonthlySummaryEnabled,
            user.YearlySummaryEnabled));
    }

    private static async Task<IResult> UpdateSummaryPreferencesAsync(
        UpdateNotificationSummaryPreferencesRequest request,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        User? user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        user.MonthlySummaryEnabled = request.MonthlySummaryEnabled;
        user.YearlySummaryEnabled = request.YearlySummaryEnabled;
        user.UpdatedAt = timeProvider.GetUtcNow();
        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(new NotificationSummaryPreferencesResponse(
            user.MonthlySummaryEnabled,
            user.YearlySummaryEnabled));
    }

    private static Microsoft.AspNetCore.Http.HttpResults.Ok<NotificationConfigResponse> GetConfig(
        IOptions<SmtpOptions> smtpOptions,
        IOptions<WebPushOptions> webPushOptions,
        IOptions<NotificationOptions> notificationOptions)
    {
        WebPushOptions webPush = webPushOptions.Value;
        return TypedResults.Ok(new NotificationConfigResponse(
            smtpOptions.Value.IsConfigured,
            webPush.IsConfigured,
            webPush.IsConfigured ? webPush.PublicKey.Trim() : null,
            notificationOptions.Value.AllowLanHttpWebhooks));
    }

    private static async Task<IResult> ListChannelsAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        List<NotificationChannel> channels = await dbContext.NotificationChannels
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderBy(c => c.Type)
            .ThenBy(c => c.CreatedAt)
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(channels.Select(ToResponse).ToList());
    }

    private static async Task<IResult> UpsertChannelAsync(
        UpsertNotificationChannelRequest request,
        IValidator<UpsertNotificationChannelRequest> validator,
        WebhookUrlValidator webhookUrlValidator,
        ISecretProtector secretProtector,
        IOptions<NotificationOptions> notificationOptions,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        string? userEmail = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Email)
            .FirstOrDefaultAsync(cancellationToken);
        if (userEmail is null)
        {
            return Results.Unauthorized();
        }

        string normalizedJson = NotificationChannelConfigParser.NormalizeConfigJson(request.Type, request.ConfigJson);

        List<NotificationChannel> existingForUser = await dbContext.NotificationChannels
            .Where(c => c.UserId == userId)
            .ToListAsync(cancellationToken);

        List<NotificationChannel> existingOfType = existingForUser
            .Where(c => c.Type == request.Type)
            .ToList();

        NotificationChannel? match = FindMatchingChannel(request.Type, normalizedJson, existingOfType);
        if (match is null && existingForUser.Count >= MaxChannelsPerUser)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["type"] = [$"You can configure at most {MaxChannelsPerUser} notification channels."],
            });
        }

        (string? protectedJson, string? configError) = await ValidateAndProtectConfigJsonAsync(
            request.Type,
            normalizedJson,
            match?.ConfigJson,
            userEmail,
            webhookUrlValidator,
            secretProtector,
            notificationOptions.Value.AllowLanHttpWebhooks,
            cancellationToken);

        if (configError is not null || protectedJson is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["configJson"] = [configError ?? "Invalid notification channel configuration."],
            });
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        if (match is not null)
        {
            match.IsEnabled = request.IsEnabled;
            match.ConfigJson = protectedJson;
            match.UpdatedAt = utcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
            return TypedResults.Ok(ToResponse(match));
        }

        NotificationChannel channel = new()
        {
            UserId = userId,
            Type = request.Type,
            IsEnabled = request.IsEnabled,
            ConfigJson = protectedJson,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        };

        dbContext.NotificationChannels.Add(channel);
        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Created($"/api/v1/notifications/channels/{channel.Id}", ToResponse(channel));
    }

    private static async Task<IResult> UpdateChannelAsync(
        Guid id,
        UpdateNotificationChannelRequest request,
        IValidator<UpdateNotificationChannelRequest> validator,
        WebhookUrlValidator webhookUrlValidator,
        ISecretProtector secretProtector,
        IOptions<NotificationOptions> notificationOptions,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        NotificationChannel? channel = await dbContext.NotificationChannels
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);

        if (channel is null)
        {
            return Results.NotFound();
        }

        if (request.ConfigJson is not null)
        {
            string? configError = NotificationChannelConfigParser.ValidateConfigJson(channel.Type, request.ConfigJson);
            if (configError is not null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["configJson"] = [configError],
                });
            }

            string? userEmail = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.Email)
                .FirstOrDefaultAsync(cancellationToken);
            if (userEmail is null)
            {
                return Results.Unauthorized();
            }

            string normalizedJson = NotificationChannelConfigParser.NormalizeConfigJson(channel.Type, request.ConfigJson);
            (string? protectedJson, string? error) = await ValidateAndProtectConfigJsonAsync(
                channel.Type,
                normalizedJson,
                channel.ConfigJson,
                userEmail,
                webhookUrlValidator,
                secretProtector,
                notificationOptions.Value.AllowLanHttpWebhooks,
                cancellationToken);

            if (error is not null || protectedJson is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["configJson"] = [error ?? "Invalid notification channel configuration."],
                });
            }

            channel.ConfigJson = protectedJson;
        }

        channel.IsEnabled = request.IsEnabled;
        channel.UpdatedAt = timeProvider.GetUtcNow();
        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(ToResponse(channel));
    }

    private static async Task<(string? ProtectedJson, string? ErrorMessage)> ValidateAndProtectConfigJsonAsync(
        NotificationChannelType type,
        string normalizedJson,
        string? existingConfigJson,
        string accountEmail,
        WebhookUrlValidator webhookUrlValidator,
        ISecretProtector secretProtector,
        bool allowLanHttpWebhooks,
        CancellationToken cancellationToken)
    {
        if (type == NotificationChannelType.Email)
        {
            EmailChannelConfig? emailConfig = NotificationChannelConfigParser.Deserialize<EmailChannelConfig>(normalizedJson);
            if (!string.IsNullOrWhiteSpace(emailConfig?.Email) &&
                !string.Equals(emailConfig.Email.Trim(), accountEmail.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return (null, "Email override must match your account email address.");
            }

            return (normalizedJson, null);
        }

        if (type == NotificationChannelType.Webhook)
        {
            WebhookChannelConfig? webhookConfig = NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(normalizedJson);
            if (webhookConfig is null || string.IsNullOrWhiteSpace(webhookConfig.Url))
            {
                return (null, "Webhook channel config must include a non-empty 'url'.");
            }

            WebhookUrlValidationResult urlResult = await webhookUrlValidator.ValidateAsync(
                webhookConfig.Url,
                allowLanHttpWebhooks,
                cancellationToken);

            if (!urlResult.IsValid)
            {
                return (null, urlResult.ErrorMessage ?? "Invalid webhook URL.");
            }

            string? storedToken;
            if (!string.IsNullOrWhiteSpace(webhookConfig.Token))
            {
                storedToken = NotificationSecretHelper.EncryptIfPresent(webhookConfig.Token, secretProtector);
            }
            else
            {
                // Preserve existing stored token across all presets only when scheme+host+port remain unchanged.
                WebhookChannelConfig? existingWebhook =
                    NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(existingConfigJson);
                storedToken = existingWebhook is not null &&
                              !string.IsNullOrWhiteSpace(existingWebhook.Token) &&
                              SameOrigin(existingWebhook.Url, webhookConfig.Url)
                    ? NotificationSecretHelper.ProtectStoredIfPlaintext(existingWebhook.Token, secretProtector)
                    : null;
            }

            WebhookChannelConfig protectedConfig = webhookConfig with { Token = storedToken };
            return (JsonSerializer.Serialize(protectedConfig, ConfigJsonOptions), null);
        }

        if (type == NotificationChannelType.WebPush)
        {
            WebPushChannelConfig? webPushConfig = NotificationChannelConfigParser.Deserialize<WebPushChannelConfig>(normalizedJson);
            if (webPushConfig is null ||
                string.IsNullOrWhiteSpace(webPushConfig.Endpoint) ||
                string.IsNullOrWhiteSpace(webPushConfig.P256dh) ||
                string.IsNullOrWhiteSpace(webPushConfig.Auth))
            {
                return (null, "WebPush channel config must include 'endpoint', 'p256dh', and 'auth'.");
            }

            WebhookUrlValidationResult urlResult = await webhookUrlValidator.ValidateAsync(
                webPushConfig.Endpoint,
                allowLanHttp: false,
                cancellationToken,
                allowPrivateHttps: false);

            if (!urlResult.IsValid)
            {
                return (null, urlResult.ErrorMessage ?? "Invalid Web Push endpoint URL.");
            }

            WebPushChannelConfig protectedConfig = new(
                webPushConfig.Endpoint.Trim(),
                secretProtector.Encrypt(webPushConfig.P256dh.Trim()),
                secretProtector.Encrypt(webPushConfig.Auth.Trim()));
            return (JsonSerializer.Serialize(protectedConfig, ConfigJsonOptions), null);
        }

        return (null, "Unsupported notification channel type.");
    }

    private static bool SameOrigin(string? leftUrl, string? rightUrl)
    {
        if (!Uri.TryCreate(leftUrl?.Trim(), UriKind.Absolute, out Uri? left) ||
            !Uri.TryCreate(rightUrl?.Trim(), UriKind.Absolute, out Uri? right))
        {
            return false;
        }

        return string.Equals(left.Scheme, right.Scheme, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(left.DnsSafeHost, right.DnsSafeHost, StringComparison.OrdinalIgnoreCase) &&
               left.Port == right.Port;
    }

    private static async Task<IResult> DeleteChannelAsync(
        Guid id,
        RecuraDbContext dbContext,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        NotificationChannel? channel = await dbContext.NotificationChannels
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);

        if (channel is null)
        {
            return Results.NotFound();
        }

        dbContext.NotificationChannels.Remove(channel);
        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> TestChannelAsync(
        Guid id,
        RecuraDbContext dbContext,
        NotificationProcessor processor,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        NotificationChannel? channel = await dbContext.NotificationChannels
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);

        if (channel is null)
        {
            return Results.NotFound();
        }

        User? user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return Results.Unauthorized();
        }

        NotificationDeliveryResult result = await processor.SendTestAsync(user, channel, cancellationToken);
        return TypedResults.Ok(new NotificationTestResponse(result.Success, result.ErrorMessage));
    }

    private static async Task<IResult> ListLogsAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        List<NotificationLogResponse> logs = await dbContext.NotificationLogs
            .AsNoTracking()
            .Where(l => l.UserId == userId)
            .OrderByDescending(l => l.SentAt)
            .Take(50)
            .Select(l => new NotificationLogResponse(
                l.Id,
                l.SubscriptionId,
                l.PaymentMethodId,
                l.ChannelType,
                l.TargetDate,
                l.NotificationKind,
                l.SentAt,
                l.Status,
                l.ErrorMessage))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(logs);
    }

    private static NotificationChannel? FindMatchingChannel(
        NotificationChannelType type,
        string normalizedJson,
        List<NotificationChannel> existingOfType)
    {
        if (type == NotificationChannelType.Email)
        {
            return existingOfType.FirstOrDefault();
        }

        if (type == NotificationChannelType.Webhook)
        {
            WebhookChannelConfig? incoming = NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(normalizedJson);
            string? targetUrl = incoming?.Url.Trim();
            if (string.IsNullOrEmpty(targetUrl))
            {
                return null;
            }

            return existingOfType.FirstOrDefault(c =>
            {
                WebhookChannelConfig? current = NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(c.ConfigJson);
                return string.Equals(current?.Url.Trim(), targetUrl, StringComparison.OrdinalIgnoreCase);
            });
        }

        if (type == NotificationChannelType.WebPush)
        {
            WebPushChannelConfig? incoming = NotificationChannelConfigParser.Deserialize<WebPushChannelConfig>(normalizedJson);
            string? targetEndpoint = incoming?.Endpoint.Trim();
            if (string.IsNullOrEmpty(targetEndpoint))
            {
                return null;
            }

            return existingOfType.FirstOrDefault(c =>
            {
                WebPushChannelConfig? current = NotificationChannelConfigParser.Deserialize<WebPushChannelConfig>(c.ConfigJson);
                return string.Equals(current?.Endpoint.Trim(), targetEndpoint, StringComparison.Ordinal);
            });
        }

        return null;
    }

    private static NotificationChannelResponse ToResponse(NotificationChannel c) =>
        new(c.Id, c.Type, c.IsEnabled, RedactConfigJson(c.Type, c.ConfigJson), c.CreatedAt, c.UpdatedAt);

    private static string RedactConfigJson(NotificationChannelType type, string configJson)
    {
        if (type == NotificationChannelType.Webhook)
        {
            WebhookChannelConfig? webhook = NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(configJson);
            return webhook is null
                ? "{}"
                : System.Text.Json.JsonSerializer.Serialize(new
                {
                    url = webhook.Url,
                    preset = webhook.Preset.ToString(),
                    chatId = webhook.ChatId,
                    hasToken = !string.IsNullOrWhiteSpace(webhook.Token),
                });
        }

        if (type != NotificationChannelType.WebPush)
        {
            return configJson;
        }

        WebPushChannelConfig? config = NotificationChannelConfigParser.Deserialize<WebPushChannelConfig>(configJson);
        return config is null
            ? "{}"
            : System.Text.Json.JsonSerializer.Serialize(new { endpoint = config.Endpoint });
    }
}
