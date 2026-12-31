using FluentValidation;
using Recura.Application.Common;
using Recura.Domain.Billing;
using Recura.Domain.Subscriptions;

namespace Recura.Application.Subscriptions;

public sealed record SubscriptionRequest(
    string Name,
    string? Notes,
    string? Icon,
    string? CatalogSlug,
    Guid? CategoryId,
    Guid? PaymentMethodId,
    SubscriptionStatus Status,
    decimal Amount,
    string Currency,
    BillingIntervalUnit IntervalUnit,
    int IntervalCount,
    DateOnly BillingAnchorDate,
    DateOnly? TrialEndDate,
    int NotifyDaysBefore,
    string? CancelUrl,
    decimal? PromoAmount = null,
    DateOnly? PromoEndsOn = null,
    bool IsUnderReview = false,
    int? AuditIntervalMonths = null,
    DateOnly? ContractEndDate = null,
    int? NoticePeriodDays = null,
    int? AutoRenewMonths = null);

public sealed record SubscriptionResponse(
    Guid Id,
    string Name,
    string? Notes,
    string? Icon,
    string? CatalogSlug,
    Guid? CategoryId,
    string? CategoryName,
    string? CategoryColorHex,
    Guid? PaymentMethodId,
    string? PaymentMethodName,
    SubscriptionStatus Status,
    decimal Amount,
    string Currency,
    BillingIntervalUnit IntervalUnit,
    int IntervalCount,
    DateOnly BillingAnchorDate,
    DateOnly NextBillingDate,
    DateOnly? TrialEndDate,
    int NotifyDaysBefore,
    string? CancelUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    decimal? PromoAmount = null,
    DateOnly? PromoEndsOn = null,
    bool IsUnderReview = false,
    int? AuditIntervalMonths = null,
    DateTimeOffset? LastAuditedAt = null,
    DateOnly? NextAuditDate = null,
    DateTimeOffset? CancelledAt = null,
    DateOnly? ContractEndDate = null,
    int? NoticePeriodDays = null,
    int? AutoRenewMonths = null,
    DateOnly? CancellationDeadline = null,
    int ActiveSharesCount = 0,
    decimal? OwnerAmountOriginal = null);

public sealed record SetSubscriptionReviewRequest(bool IsUnderReview);

public sealed record BulkSubscriptionReviewRequest(
    IReadOnlyList<Guid> SubscriptionIds,
    bool IsUnderReview);

public sealed record BulkSubscriptionCancelRequest(IReadOnlyList<Guid> SubscriptionIds);

public sealed record BulkSubscriptionActionResponse(int AffectedCount);

public sealed class SubscriptionRequestValidator : AbstractValidator<SubscriptionRequest>
{
    public static readonly DateOnly MinAllowedDate = new(1970, 1, 1);
    public static readonly DateOnly MaxAllowedDate = new(2100, 12, 31);

    public SubscriptionRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(150);

        RuleFor(x => x.Notes)
            .MaximumLength(2000)
            .When(x => x.Notes is not null);

        RuleFor(x => x.Icon)
            .MaximumLength(255)
            .When(x => x.Icon is not null);

        RuleFor(x => x.CatalogSlug)
            .MaximumLength(100)
            .When(x => x.CatalogSlug is not null);

        RuleFor(x => x.Status)
            .IsInEnum();

        RuleFor(x => x.Amount)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true);

        RuleFor(x => x.PromoAmount)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.PromoAmount.HasValue);

        RuleFor(x => x.PromoEndsOn)
            .NotNull()
            .When(x => x.PromoAmount.HasValue)
            .WithMessage("PromoEndsOn is required when PromoAmount is set.");

        RuleFor(x => x.PromoAmount)
            .NotNull()
            .When(x => x.PromoEndsOn.HasValue)
            .WithMessage("PromoAmount is required when PromoEndsOn is set.");

        RuleFor(x => x.PromoEndsOn)
            .Must(d => !d.HasValue || IsAllowedDate(d.Value))
            .WithMessage($"PromoEndsOn must be between {MinAllowedDate:yyyy-MM-dd} and {MaxAllowedDate:yyyy-MM-dd}.");

        RuleFor(x => x.Currency)
            .NotEmpty()
            .Must(UserTimeHelper.IsValidCurrencyCode)
            .WithMessage("Currency must be a 3-letter ISO 4217 code.");

        RuleFor(x => x.IntervalUnit)
            .IsInEnum();

        RuleFor(x => x.IntervalCount)
            .GreaterThan(0)
            .Must((request, count) => IsAllowedIntervalCount(request.IntervalUnit, count))
            .WithMessage("IntervalCount exceeds the allowed maximum for the selected billing unit.");

        RuleFor(x => x.BillingAnchorDate)
            .Must(IsAllowedDate)
            .WithMessage($"BillingAnchorDate must be between {MinAllowedDate:yyyy-MM-dd} and {MaxAllowedDate:yyyy-MM-dd}.");

        RuleFor(x => x.TrialEndDate)
            .NotNull()
            .When(x => x.Status == SubscriptionStatus.Trial)
            .WithMessage("TrialEndDate is required when Status is Trial.");

        RuleFor(x => x.TrialEndDate)
            .Must(d => !d.HasValue || IsAllowedDate(d.Value))
            .WithMessage($"TrialEndDate must be between {MinAllowedDate:yyyy-MM-dd} and {MaxAllowedDate:yyyy-MM-dd}.");

        RuleFor(x => x.NotifyDaysBefore)
            .InclusiveBetween(0, 365);

        RuleFor(x => x.CancelUrl)
            .MaximumLength(500)
            .Must(IsValidHttpUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.CancelUrl))
            .WithMessage("CancelUrl must be a valid HTTP or HTTPS URL.");

        RuleFor(x => x.AuditIntervalMonths)
            .InclusiveBetween(1, 24)
            .When(x => x.AuditIntervalMonths.HasValue);

        RuleFor(x => x.ContractEndDate)
            .Must(d => !d.HasValue || IsAllowedDate(d.Value))
            .WithMessage($"ContractEndDate must be between {MinAllowedDate:yyyy-MM-dd} and {MaxAllowedDate:yyyy-MM-dd}.");

        RuleFor(x => x.NoticePeriodDays)
            .InclusiveBetween(0, 365)
            .When(x => x.NoticePeriodDays.HasValue);

        RuleFor(x => x.ContractEndDate)
            .NotNull()
            .When(x => x.NoticePeriodDays.HasValue || x.AutoRenewMonths.HasValue)
            .WithMessage("ContractEndDate is required when NoticePeriodDays or AutoRenewMonths is set.");

        RuleFor(x => x.AutoRenewMonths)
            .InclusiveBetween(1, 120)
            .When(x => x.AutoRenewMonths.HasValue);
    }

    public static bool IsAllowedIntervalCount(BillingIntervalUnit unit, int count) =>
        count > 0 && count <= unit switch
        {
            BillingIntervalUnit.Day => 3650,
            BillingIntervalUnit.Week => 520,
            BillingIntervalUnit.Month => 120,
            BillingIntervalUnit.Year => 100,
            _ => 0,
        };

    public static bool IsAllowedDate(DateOnly date) =>
        date >= MinAllowedDate && date <= MaxAllowedDate;

    private static bool IsValidHttpUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out Uri? uri)
            && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));
    }
}
