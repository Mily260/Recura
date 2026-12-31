using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Users;

namespace Recura.Domain.Subscriptions;

public sealed class Subscription
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid? CategoryId { get; set; }
    public Guid? PaymentMethodId { get; set; }
    public string? CatalogSlug { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string? Icon { get; set; }
    public SubscriptionStatus Status { get; set; } = SubscriptionStatus.Active;
    public decimal Amount { get; set; }
    public decimal? PromoAmount { get; set; }
    public DateOnly? PromoEndsOn { get; set; }
    public string Currency { get; set; } = "PLN";
    public BillingIntervalUnit IntervalUnit { get; set; } = BillingIntervalUnit.Month;
    public int IntervalCount { get; set; } = 1;
    public DateOnly BillingAnchorDate { get; set; }
    public DateOnly NextBillingDate { get; set; }
    public DateOnly? TrialEndDate { get; set; }
    public int NotifyDaysBefore { get; set; } = 3;
    public string? CancelUrl { get; set; }
    public bool IsUnderReview { get; set; }
    public int? AuditIntervalMonths { get; set; }
    public DateTimeOffset? LastAuditedAt { get; set; }
    public DateOnly? NextAuditDate { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public DateOnly? ContractEndDate { get; set; }
    public int? NoticePeriodDays { get; set; }
    public int? AutoRenewMonths { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public User User { get; init; } = null!;
    public Category? Category { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    public ICollection<PaymentRecord> PaymentRecords { get; } = [];
    public ICollection<SubscriptionShare> Shares { get; } = [];

    public decimal GetEffectiveAmount(DateOnly onDate) =>
        PromoAmount is decimal promo && PromoEndsOn is DateOnly endsOn && onDate <= endsOn
            ? promo
            : Amount;

    public DateOnly? GetCancellationDeadline() =>
        ContractEndDate is DateOnly end && NoticePeriodDays is int days
            ? end.AddDays(-days)
            : null;
}
