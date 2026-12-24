using FluentValidation;
using Recura.Application.Common;
using Recura.Application.Subscriptions;
using Recura.Domain.Subscriptions;

namespace Recura.Application.DataPortability;

public sealed class ImportDataRequestValidator : AbstractValidator<ImportDataRequest>
{
    public ImportDataRequestValidator()
    {
        RuleFor(x => x.Mode)
            .IsInEnum();

        RuleFor(x => x.Data)
            .NotNull()
            .SetValidator(new RecuraExportDocumentValidator());
    }
}

public sealed class RecuraExportDocumentValidator : AbstractValidator<RecuraExportDocument>
{
    public const int CurrentVersion = 1;
    public const int MaxCategories = 1000;
    public const int MaxPaymentMethods = 500;
    public const int MaxSubscriptions = 2000;
    public const int MaxPaymentRecords = 20000;

    public RecuraExportDocumentValidator()
    {
        RuleFor(x => x.Version)
            .Equal(CurrentVersion)
            .WithMessage("Backup version must be 1.");

        RuleFor(x => x.Profile)
            .NotNull()
            .SetValidator(new ExportProfileValidator());

        RuleFor(x => x.Categories)
            .NotNull()
            .Must(c => c is null || c.Count <= MaxCategories)
            .WithMessage($"Categories collection cannot exceed {MaxCategories} items.");

        RuleForEach(x => x.Categories)
            .NotNull()
            .SetValidator(new ExportCategoryValidator())
            .When(x => x.Categories is not null);

        RuleFor(x => x.PaymentMethods)
            .NotNull()
            .Must(pm => pm is null || pm.Count <= MaxPaymentMethods)
            .WithMessage($"PaymentMethods collection cannot exceed {MaxPaymentMethods} items.");

        RuleForEach(x => x.PaymentMethods)
            .NotNull()
            .SetValidator(new ExportPaymentMethodValidator())
            .When(x => x.PaymentMethods is not null);

        RuleFor(x => x.Subscriptions)
            .NotNull()
            .Must(s => s is null || s.Count <= MaxSubscriptions)
            .WithMessage($"Subscriptions collection cannot exceed {MaxSubscriptions} items.");

        RuleForEach(x => x.Subscriptions)
            .NotNull()
            .SetValidator(new ExportSubscriptionValidator())
            .When(x => x.Subscriptions is not null);

        RuleFor(x => x.PaymentRecords)
            .NotNull()
            .Must(pr => pr is null || pr.Count <= MaxPaymentRecords)
            .WithMessage($"PaymentRecords collection cannot exceed {MaxPaymentRecords} items.");

        RuleForEach(x => x.PaymentRecords)
            .NotNull()
            .SetValidator(new ExportPaymentRecordValidator())
            .When(x => x.PaymentRecords is not null);
    }
}

public sealed class ExportProfileValidator : AbstractValidator<ExportProfile>
{
    private static readonly string[] AllowedLocales = ["en", "pl"];

    public ExportProfileValidator()
    {
        RuleFor(x => x.BaseCurrency)
            .NotEmpty()
            .Must(UserTimeHelper.IsValidCurrencyCode)
            .WithMessage("BaseCurrency must be a 3-letter ISO 4217 code.");

        RuleFor(x => x.Timezone)
            .NotEmpty()
            .MaximumLength(64)
            .Must(IsValidTimezone)
            .WithMessage("Timezone must be a valid IANA or system timezone identifier.");

        RuleFor(x => x.Locale)
            .NotEmpty()
            .Must(IsSupportedLocale)
            .WithMessage("Locale must be one of: en, pl.");
    }

    private static bool IsValidTimezone(string? value) =>
        !string.IsNullOrWhiteSpace(value) && TimeZoneInfo.TryFindSystemTimeZoneById(value.Trim(), out _);

    private static bool IsSupportedLocale(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && AllowedLocales.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);
}

public sealed class ExportCategoryValidator : AbstractValidator<ExportCategory>
{
    public ExportCategoryValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.ColorHex)
            .NotEmpty()
            .Matches("^#[0-9A-Fa-f]{6}$")
            .WithMessage("ColorHex must be a valid 6-digit hex color code (for example, #00D2FF).");

        RuleFor(x => x.Icon)
            .MaximumLength(50)
            .When(x => x.Icon is not null);
    }
}

public sealed class ExportPaymentMethodValidator : AbstractValidator<ExportPaymentMethod>
{
    public ExportPaymentMethodValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Type)
            .IsInEnum();

        RuleFor(x => x)
            .Must(x => x.ExpiryMonth.HasValue == x.ExpiryYear.HasValue)
            .WithMessage("ExpiryMonth and ExpiryYear must both be provided or both be omitted.");

        RuleFor(x => x.ExpiryMonth)
            .InclusiveBetween((short)1, (short)12)
            .When(x => x.ExpiryMonth.HasValue);

        RuleFor(x => x.ExpiryYear)
            .InclusiveBetween((short)2000, (short)2100)
            .When(x => x.ExpiryYear.HasValue);
    }
}

public sealed class ExportSubscriptionValidator : AbstractValidator<ExportSubscription>
{
    public ExportSubscriptionValidator()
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
            .Must(d => !d.HasValue || SubscriptionRequestValidator.IsAllowedDate(d.Value))
            .WithMessage($"PromoEndsOn must be between {SubscriptionRequestValidator.MinAllowedDate:yyyy-MM-dd} and {SubscriptionRequestValidator.MaxAllowedDate:yyyy-MM-dd}.");

        RuleFor(x => x.Currency)
            .NotEmpty()
            .Must(UserTimeHelper.IsValidCurrencyCode)
            .WithMessage("Currency must be a 3-letter ISO 4217 code.");

        RuleFor(x => x.IntervalUnit)
            .IsInEnum();

        RuleFor(x => x.IntervalCount)
            .GreaterThan(0)
            .Must((sub, count) => SubscriptionRequestValidator.IsAllowedIntervalCount(sub.IntervalUnit, count))
            .WithMessage("IntervalCount exceeds the allowed maximum for the selected billing unit.");

        RuleFor(x => x.BillingAnchorDate)
            .Must(SubscriptionRequestValidator.IsAllowedDate)
            .WithMessage($"BillingAnchorDate must be between {SubscriptionRequestValidator.MinAllowedDate:yyyy-MM-dd} and {SubscriptionRequestValidator.MaxAllowedDate:yyyy-MM-dd}.");

        RuleFor(x => x.TrialEndDate)
            .NotNull()
            .When(x => x.Status == SubscriptionStatus.Trial)
            .WithMessage("TrialEndDate is required when Status is Trial.");

        RuleFor(x => x.TrialEndDate)
            .Must(d => !d.HasValue || SubscriptionRequestValidator.IsAllowedDate(d.Value))
            .WithMessage($"TrialEndDate must be between {SubscriptionRequestValidator.MinAllowedDate:yyyy-MM-dd} and {SubscriptionRequestValidator.MaxAllowedDate:yyyy-MM-dd}.");

        RuleFor(x => x.NotifyDaysBefore)
            .InclusiveBetween(0, 365);

        RuleFor(x => x.CancelUrl)
            .MaximumLength(500)
            .Must(IsValidHttpUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.CancelUrl))
            .WithMessage("CancelUrl must be a valid HTTP or HTTPS URL.");
    }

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

public sealed class ExportPaymentRecordValidator : AbstractValidator<ExportPaymentRecord>
{
    public ExportPaymentRecordValidator()
    {
        RuleFor(x => x.SubscriptionId)
            .NotEmpty();

        RuleFor(x => x.AmountOriginal)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true);

        RuleFor(x => x.CurrencyOriginal)
            .NotEmpty()
            .Must(UserTimeHelper.IsValidCurrencyCode)
            .WithMessage("CurrencyOriginal must be a 3-letter ISO 4217 code.");

        RuleFor(x => x.ExchangeRateUsed)
            .GreaterThan(0m)
            .PrecisionScale(12, 6, ignoreTrailingZeros: true);

        RuleFor(x => x.AmountBase)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true);

        RuleFor(x => x.CurrencyBase)
            .NotEmpty()
            .Must(UserTimeHelper.IsValidCurrencyCode)
            .WithMessage("CurrencyBase must be a 3-letter ISO 4217 code.");
    }
}
