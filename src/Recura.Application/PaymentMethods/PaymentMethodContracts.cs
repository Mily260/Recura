using FluentValidation;
using Recura.Domain.Subscriptions;

namespace Recura.Application.PaymentMethods;

public sealed record PaymentMethodRequest(
    string Name,
    PaymentMethodType Type,
    short? ExpiryMonth = null,
    short? ExpiryYear = null);

public sealed record PaymentMethodResponse(
    Guid Id,
    string Name,
    PaymentMethodType Type,
    short? ExpiryMonth,
    short? ExpiryYear,
    DateTimeOffset UpdatedAt);

public sealed class PaymentMethodRequestValidator : AbstractValidator<PaymentMethodRequest>
{
    public PaymentMethodRequestValidator()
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
