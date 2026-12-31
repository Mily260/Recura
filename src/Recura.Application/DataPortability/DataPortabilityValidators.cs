using FluentValidation;
using FluentValidation.Results;
using Recura.Application.Common;
using Recura.Application.PaymentMethods;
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
    public const int MaxSubscriptionShares = 10000;
    public const int MaxShareSettlements = 50000;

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

        RuleFor(x => x.SubscriptionShares)
            .Must(s => s is null || s.Count <= MaxSubscriptionShares)
            .WithMessage($"SubscriptionShares collection cannot exceed {MaxSubscriptionShares} items.");

        RuleForEach(x => x.SubscriptionShares)
            .NotNull()
            .SetValidator(new ExportSubscriptionShareValidator())
            .When(x => x.SubscriptionShares is not null);

        RuleFor(x => x.ShareSettlements)
            .Must(s => s is null || s.Count <= MaxShareSettlements)
            .WithMessage($"ShareSettlements collection cannot exceed {MaxShareSettlements} items.");

        RuleForEach(x => x.ShareSettlements)
            .NotNull()
            .SetValidator(new ExportShareSettlementValidator())
            .When(x => x.ShareSettlements is not null);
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

        RuleFor(x => x.MonthlyBudgetLimit)
            .GreaterThan(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.MonthlyBudgetLimit.HasValue);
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

        RuleFor(x => x.MonthlyBudgetLimit)
            .GreaterThan(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.MonthlyBudgetLimit.HasValue);
    }
}

public sealed class ExportPaymentMethodValidator : AbstractValidator<ExportPaymentMethod>
{
    private static readonly PaymentMethodRequestValidator SharedValidator = new();

    public ExportPaymentMethodValidator()
    {
        RuleFor(x => x).Custom((pm, context) =>
        {
            ValidationResult result = SharedValidator.Validate(
                new PaymentMethodRequest(pm.Name, pm.Type, pm.ExpiryMonth, pm.ExpiryYear));
            foreach (ValidationFailure failure in result.Errors)
            {
                context.AddFailure(failure.PropertyName, failure.ErrorMessage);
            }
        });
    }
}

public sealed class ExportSubscriptionValidator : AbstractValidator<ExportSubscription>
{
    private static readonly SubscriptionRequestValidator SharedValidator = new();

    public ExportSubscriptionValidator()
    {
        RuleFor(x => x).Custom((sub, context) =>
        {
            ValidationResult result = SharedValidator.Validate(new SubscriptionRequest(
                sub.Name,
                sub.Notes,
                sub.Icon,
                sub.CatalogSlug,
                sub.CategoryId,
                sub.PaymentMethodId,
                sub.Status,
                sub.Amount,
                sub.Currency,
                sub.IntervalUnit,
                sub.IntervalCount,
                sub.BillingAnchorDate,
                sub.TrialEndDate,
                sub.NotifyDaysBefore,
                sub.CancelUrl,
                sub.PromoAmount,
                sub.PromoEndsOn,
                sub.IsUnderReview,
                sub.AuditIntervalMonths,
                sub.ContractEndDate,
                sub.NoticePeriodDays,
                sub.AutoRenewMonths));

            foreach (ValidationFailure failure in result.Errors)
            {
                context.AddFailure(failure.PropertyName, failure.ErrorMessage);
            }
        });
    }
}

public sealed class ExportSubscriptionShareValidator : AbstractValidator<ExportSubscriptionShare>
{
    public ExportSubscriptionShareValidator()
    {
        RuleFor(x => x.SubscriptionId).NotEmpty();

        RuleFor(x => x.ParticipantName)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.ParticipantEmail)
            .EmailAddress()
            .MaximumLength(255)
            .When(x => !string.IsNullOrWhiteSpace(x.ParticipantEmail));

        RuleFor(x => x.SplitType).IsInEnum();

        RuleFor(x => x.SplitValue)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true);

        RuleFor(x => x.SplitValue)
            .GreaterThan(0m)
            .LessThanOrEqualTo(100m)
            .When(x => x.SplitType == ShareSplitType.Percentage && x.IsActive);

        RuleFor(x => x.SplitValue)
            .GreaterThan(0m)
            .When(x => x.SplitType == ShareSplitType.FixedAmount && x.IsActive);
    }
}

public sealed class ExportPaymentRecordValidator : AbstractValidator<ExportPaymentRecord>
{
    public ExportPaymentRecordValidator()
    {
        RuleFor(x => x.SubscriptionId)
            .NotEmpty();

        RuleFor(x => x.BillingDate)
            .Must(SubscriptionRequestValidator.IsAllowedDate)
            .WithMessage($"BillingDate must be between {SubscriptionRequestValidator.MinAllowedDate:yyyy-MM-dd} and {SubscriptionRequestValidator.MaxAllowedDate:yyyy-MM-dd}.");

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

        RuleFor(x => x.RefundedAmountBase)
            .GreaterThan(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.RefundedAmountBase.HasValue);

        RuleFor(x => x.Notes)
            .MaximumLength(500)
            .When(x => x.Notes is not null);
    }
}

public sealed class ExportShareSettlementValidator : AbstractValidator<ExportShareSettlement>
{
    public ExportShareSettlementValidator()
    {
        RuleFor(x => x.PaymentRecordId).NotEmpty();

        RuleFor(x => x.ParticipantName)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.AmountOriginal)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true);

        RuleFor(x => x.CurrencyOriginal)
            .NotEmpty()
            .Must(UserTimeHelper.IsValidCurrencyCode)
            .WithMessage("CurrencyOriginal must be a 3-letter ISO 4217 code.");

        RuleFor(x => x.AmountBase)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true);

        RuleFor(x => x.CurrencyBase)
            .NotEmpty()
            .Must(UserTimeHelper.IsValidCurrencyCode)
            .WithMessage("CurrencyBase must be a 3-letter ISO 4217 code.");
    }
}
