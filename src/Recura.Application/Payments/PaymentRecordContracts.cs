using FluentValidation;
using Recura.Application.Common;
using Recura.Application.Subscriptions;

namespace Recura.Application.Payments;

public sealed record PaymentRecordResponse(
    Guid Id,
    Guid SubscriptionId,
    string SubscriptionName,
    DateOnly BillingDate,
    decimal AmountOriginal,
    string CurrencyOriginal,
    decimal ExchangeRateUsed,
    decimal AmountBase,
    string CurrencyBase,
    DateTimeOffset CreatedAt,
    bool IsManualOverride = false,
    bool IsManualEntry = false,
    bool IsRefunded = false,
    decimal? RefundedAmountBase = null,
    decimal NetAmountBase = 0m,
    string? Notes = null,
    IReadOnlyList<ShareSettlementResponse>? Settlements = null);

public sealed record CreateManualPaymentRecordRequest(
    Guid SubscriptionId,
    DateOnly BillingDate,
    decimal AmountOriginal,
    string CurrencyOriginal,
    decimal? ExchangeRateUsed = null,
    decimal? AmountBase = null,
    string? Notes = null);

public sealed record UpdatePaymentRecordRequest(
    decimal? AmountOriginal = null,
    decimal? ExchangeRateUsed = null,
    decimal? AmountBase = null,
    bool IsRefunded = false,
    decimal? RefundedAmountBase = null,
    string? Notes = null);

public sealed class CreateManualPaymentRecordRequestValidator : AbstractValidator<CreateManualPaymentRecordRequest>
{
    public CreateManualPaymentRecordRequestValidator()
    {
        RuleFor(x => x.SubscriptionId).NotEmpty();

        RuleFor(x => x.BillingDate)
            .Must(SubscriptionRequestValidator.IsAllowedDate)
            .WithMessage("BillingDate is out of the supported date range.");

        RuleFor(x => x.AmountOriginal)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true);

        RuleFor(x => x.CurrencyOriginal)
            .NotEmpty()
            .Must(UserTimeHelper.IsValidCurrencyCode)
            .WithMessage("CurrencyOriginal must be a 3-letter ISO 4217 code.");

        RuleFor(x => x.ExchangeRateUsed)
            .GreaterThan(0m)
            .PrecisionScale(12, 6, ignoreTrailingZeros: true)
            .When(x => x.ExchangeRateUsed.HasValue);

        RuleFor(x => x.AmountBase)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.AmountBase.HasValue);

        RuleFor(x => x.Notes)
            .MaximumLength(500)
            .When(x => x.Notes is not null);
    }
}

public sealed class UpdatePaymentRecordRequestValidator : AbstractValidator<UpdatePaymentRecordRequest>
{
    public UpdatePaymentRecordRequestValidator()
    {
        RuleFor(x => x.AmountOriginal)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.AmountOriginal.HasValue);

        RuleFor(x => x.ExchangeRateUsed)
            .GreaterThan(0m)
            .PrecisionScale(12, 6, ignoreTrailingZeros: true)
            .When(x => x.ExchangeRateUsed.HasValue);

        RuleFor(x => x.AmountBase)
            .GreaterThanOrEqualTo(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.AmountBase.HasValue);

        RuleFor(x => x.RefundedAmountBase)
            .GreaterThan(0m)
            .PrecisionScale(12, 2, ignoreTrailingZeros: true)
            .When(x => x.RefundedAmountBase.HasValue);

        RuleFor(x => x.Notes)
            .MaximumLength(500)
            .When(x => x.Notes is not null);
    }
}
