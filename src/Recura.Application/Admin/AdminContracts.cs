using FluentValidation;
using Recura.Domain.Notifications;
using Recura.Domain.Workers;

namespace Recura.Application.Admin;

public sealed record AdminUserSummaryResponse(
    Guid Id,
    string Email,
    bool IsAdmin,
    bool IsConfiguredAdmin,
    bool HasPassword,
    IReadOnlyList<string> OidcProviders,
    string BaseCurrency,
    string Timezone,
    string Locale,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int ActiveSubscriptionCount,
    int EnabledNotificationChannelCount,
    int ActiveSessionCount,
    int ActiveApiTokenCount);

public sealed record AdminUsersListResponse(
    IReadOnlyList<AdminUserSummaryResponse> Users,
    bool EmailInviteAvailable);

public sealed record AdminCreateUserRequest(
    string Email,
    string? Password = null,
    bool SendInviteEmail = false,
    bool IsAdmin = false,
    string BaseCurrency = "PLN",
    string Locale = "en",
    string Timezone = "UTC");

public sealed record AdminCreateUserResponse(
    AdminUserSummaryResponse User,
    bool InviteEmailSent);

public sealed record AdminUpdateUserRoleRequest(bool IsAdmin);

public sealed record AdminRevokeSessionsRequest(bool IncludeApiTokens = false);

public sealed record AdminRevokeSessionsResponse(
    int RevokedRefreshTokens,
    int RevokedApiTokens);

public sealed record AdminWorkerRunResponse(
    Guid Id,
    string WorkerName,
    WorkerTriggerSource TriggerSource,
    WorkerRunStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    long? DurationMs,
    IReadOnlyDictionary<string, int>? Summary,
    string? ErrorMessage,
    string? TriggeredByEmail);

public sealed record AdminWorkerStatusResponse(
    string Name,
    bool IsEnabled,
    int IntervalMinutes,
    bool IsRunning,
    AdminWorkerRunResponse? LastRun,
    IReadOnlyList<AdminWorkerRunResponse> RecentRuns);

public sealed record AdminWorkersResponse(
    IReadOnlyList<AdminWorkerStatusResponse> Workers);

public sealed record AdminNotificationLogItemResponse(
    Guid Id,
    Guid UserId,
    string UserEmail,
    Guid? SubscriptionId,
    string? SubscriptionName,
    Guid? PaymentMethodId,
    string? PaymentMethodName,
    NotificationChannelType ChannelType,
    NotificationKind NotificationKind,
    DateOnly TargetDate,
    DateTimeOffset SentAt,
    NotificationDeliveryStatus Status,
    string? ErrorMessage);

public sealed record AdminNotificationLogsResponse(
    IReadOnlyList<AdminNotificationLogItemResponse> Items,
    int TotalCount,
    int FailedCount,
    int Page,
    int PageSize);

public sealed record AdminPurgeNotificationLogsResponse(
    int DeletedCount,
    int OlderThanDays);

public sealed class AdminCreateUserRequestValidator : AbstractValidator<AdminCreateUserRequest>
{
    private static readonly string[] AllowedLocales = ["en", "pl"];

    public AdminCreateUserRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(255);

        RuleFor(x => x.Password)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(128)
            .When(x => !x.SendInviteEmail);

        RuleFor(x => x.BaseCurrency)
            .NotEmpty()
            .Must(IsValidCurrencyCode)
            .WithMessage("Base currency must be a 3-letter ISO 4217 code.");

        RuleFor(x => x.Locale)
            .NotEmpty()
            .Must(IsSupportedLocale)
            .WithMessage("Locale must be one of: en, pl.");

        RuleFor(x => x.Timezone)
            .NotEmpty()
            .MaximumLength(64)
            .Must(IsValidTimezone)
            .WithMessage("Timezone must be a valid IANA or system timezone identifier.");
    }

    private static bool IsValidCurrencyCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string trimmed = value.Trim();
        return trimmed.Length == 3 && trimmed.All(char.IsAsciiLetter);
    }

    private static bool IsSupportedLocale(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        AllowedLocales.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);

    private static bool IsValidTimezone(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        TimeZoneInfo.TryFindSystemTimeZoneById(value.Trim(), out _);
}
