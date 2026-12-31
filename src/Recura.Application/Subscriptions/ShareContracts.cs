using FluentValidation;
using Recura.Domain.Subscriptions;

namespace Recura.Application.Subscriptions;

public sealed record SubscriptionShareInput(
    string ParticipantName,
    string? ParticipantEmail,
    ShareSplitType SplitType,
    decimal SplitValue,
    bool IsActive = true);

public sealed record UpsertSubscriptionSharesRequest(
    IReadOnlyList<SubscriptionShareInput> Shares);

public sealed record SubscriptionShareResponse(
    Guid Id,
    string ParticipantName,
    string? ParticipantEmail,
    Guid? LinkedUserId,
    ShareSplitType SplitType,
    decimal SplitValue,
    bool IsActive,
    decimal CalculatedAmountOriginal);

public sealed record SubscriptionSharesResponse(
    Guid SubscriptionId,
    decimal FullAmountOriginal,
    decimal OwnerAmountOriginal,
    string Currency,
    IReadOnlyList<SubscriptionShareResponse> Shares);

public sealed record ShareSettlementResponse(
    Guid Id,
    Guid PaymentRecordId,
    Guid SubscriptionId,
    string SubscriptionName,
    DateOnly BillingDate,
    string ParticipantName,
    decimal AmountOriginal,
    string CurrencyOriginal,
    decimal AmountBase,
    string CurrencyBase,
    bool IsPaid,
    DateTimeOffset? PaidAt);

public sealed record SettlementsListResponse(
    string BaseCurrency,
    decimal PendingTotalBase,
    int PendingCount,
    IReadOnlyList<ShareSettlementResponse> Items);

public sealed record UpdateSettlementRequest(bool IsPaid);

public sealed class UpsertSubscriptionSharesRequestValidator : AbstractValidator<UpsertSubscriptionSharesRequest>
{
    public UpsertSubscriptionSharesRequestValidator()
    {
        RuleFor(x => x.Shares)
            .NotNull()
            .Must(s => s.Count <= 50)
            .WithMessage("At most 50 participants can share a single subscription.");

        RuleForEach(x => x.Shares).ChildRules(item =>
        {
            item.RuleFor(s => s.ParticipantName)
                .NotEmpty()
                .MaximumLength(100);

            item.RuleFor(s => s.ParticipantEmail)
                .EmailAddress()
                .MaximumLength(255)
                .When(s => !string.IsNullOrWhiteSpace(s.ParticipantEmail));

            item.RuleFor(s => s.SplitType)
                .IsInEnum();

            item.RuleFor(s => s.SplitValue)
                .GreaterThanOrEqualTo(0m)
                .PrecisionScale(12, 2, ignoreTrailingZeros: true);

            item.RuleFor(s => s.SplitValue)
                .GreaterThan(0m)
                .LessThanOrEqualTo(100m)
                .When(s => s.SplitType == ShareSplitType.Percentage && s.IsActive);

            item.RuleFor(s => s.SplitValue)
                .GreaterThan(0m)
                .When(s => s.SplitType == ShareSplitType.FixedAmount && s.IsActive);
        });
    }
}
