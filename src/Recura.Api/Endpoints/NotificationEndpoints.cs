using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Recura.Api.Auth;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Users;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Endpoints;

public static class NotificationEndpoints
{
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
            .WithName("UpsertNotificationChannel")
            .WithSummary("Creates or updates a notification channel.")
            .Produces<NotificationChannelResponse>(StatusCodes.Status201Created)
            .Produces<NotificationChannelResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPut("/channels/{id:guid}", UpdateChannelAsync)
            .WithName("UpdateNotificationChannel")
            .WithSummary("Updates an existing notification channel.")
            .Produces<NotificationChannelResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/channels/{id:guid}", DeleteChannelAsync)
            .WithName("DeleteNotificationChannel")
            .WithSummary("Deletes a notification channel.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/channels/{id:guid}/test", TestChannelAsync)
            .RequireRateLimiting("notification-test")
            .WithName("TestNotificationChannel")
            .WithSummary("Sends a test notification through the specified channel.")
            .Produces<NotificationTestResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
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
            .WithName("UpdateNotificationSummaryPreferences")
            .WithSummary("Updates automatic monthly and yearly Recura Wrapped delivery preferences.")
            .Produces<NotificationSummaryPreferencesResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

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

        string normalizedJson = NotificationChannelConfigParser.NormalizeConfigJson(request.Type, request.ConfigJson);

        if (request.Type == NotificationChannelType.Webhook)
        {
            WebhookChannelConfig? webhookConfig = NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(normalizedJson);
            WebhookUrlValidationResult urlResult = await webhookUrlValidator.ValidateAsync(
                webhookConfig?.Url,
                notificationOptions.Value.AllowLanHttpWebhooks,
                cancellationToken);

            if (!urlResult.IsValid)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["configJson"] = [urlResult.ErrorMessage ?? "Invalid webhook URL."],
                });
            }
        }
        else if (request.Type == NotificationChannelType.WebPush)
        {
            WebPushChannelConfig? webPushConfig = NotificationChannelConfigParser.Deserialize<WebPushChannelConfig>(normalizedJson);
            WebhookUrlValidationResult urlResult = await webhookUrlValidator.ValidateAsync(
                webPushConfig?.Endpoint,
                allowLanHttp: false,
                cancellationToken,
                allowPrivateHttps: false);

            if (!urlResult.IsValid)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["configJson"] = [urlResult.ErrorMessage ?? "Invalid Web Push endpoint URL."],
                });
            }
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        List<NotificationChannel> existingOfType = await dbContext.NotificationChannels
            .Where(c => c.UserId == userId && c.Type == request.Type)
            .ToListAsync(cancellationToken);

        NotificationChannel? match = FindMatchingChannel(request.Type, normalizedJson, existingOfType);
        if (match is not null)
        {
            match.IsEnabled = request.IsEnabled;
            match.ConfigJson = normalizedJson;
            match.UpdatedAt = utcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
            return TypedResults.Ok(ToResponse(match));
        }

        NotificationChannel channel = new()
        {
            UserId = userId,
            Type = request.Type,
            IsEnabled = request.IsEnabled,
            ConfigJson = normalizedJson,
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

            string normalizedJson = NotificationChannelConfigParser.NormalizeConfigJson(channel.Type, request.ConfigJson);
            if (channel.Type == NotificationChannelType.Webhook)
            {
                WebhookChannelConfig? webhookConfig = NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(normalizedJson);
                WebhookUrlValidationResult urlResult = await webhookUrlValidator.ValidateAsync(
                    webhookConfig?.Url,
                    notificationOptions.Value.AllowLanHttpWebhooks,
                    cancellationToken);

                if (!urlResult.IsValid)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["configJson"] = [urlResult.ErrorMessage ?? "Invalid webhook URL."],
                    });
                }

                // Preserve existing stored token when editing a webhook with the token field left blank.
                if (webhookConfig is not null &&
                    string.IsNullOrWhiteSpace(webhookConfig.Token) &&
                    webhookConfig.Preset is WebhookPreset.Ntfy or WebhookPreset.Gotify)
                {
                    WebhookChannelConfig? existingWebhook =
                        NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(channel.ConfigJson);
                    if (!string.IsNullOrWhiteSpace(existingWebhook?.Token))
                    {
                        normalizedJson = NotificationChannelConfigParser.NormalizeConfigJson(
                            NotificationChannelType.Webhook,
                            System.Text.Json.JsonSerializer.Serialize(
                                webhookConfig with { Token = existingWebhook.Token }));
                    }
                }
            }
            else if (channel.Type == NotificationChannelType.WebPush)
            {
                WebPushChannelConfig? webPushConfig = NotificationChannelConfigParser.Deserialize<WebPushChannelConfig>(normalizedJson);
                WebhookUrlValidationResult urlResult = await webhookUrlValidator.ValidateAsync(
                    webPushConfig?.Endpoint,
                    allowLanHttp: false,
                    cancellationToken,
                    allowPrivateHttps: false);

                if (!urlResult.IsValid)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["configJson"] = [urlResult.ErrorMessage ?? "Invalid Web Push endpoint URL."],
                    });
                }
            }

            channel.ConfigJson = normalizedJson;
        }

        channel.IsEnabled = request.IsEnabled;
        channel.UpdatedAt = timeProvider.GetUtcNow();
        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(ToResponse(channel));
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
