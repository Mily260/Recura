using Recura.Domain.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;

namespace Recura.Domain.Users;

public sealed class User
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public string Email { get; set; } = string.Empty;
    public string? PasswordHash { get; set; }
    public bool IsAdmin { get; set; }
    public string BaseCurrency { get; set; } = "PLN";
    public string Timezone { get; set; } = "UTC";
    public string Locale { get; set; } = "en";
    public TimeOnly NotifyTimeLocal { get; set; } = new(9, 0);
    public bool MonthlySummaryEnabled { get; set; } = true;
    public bool YearlySummaryEnabled { get; set; } = true;
    public decimal? MonthlyBudgetLimit { get; set; }
    // SHA-256 hash of the secret iCal feed token; the raw token is shown to the user only once.
    public string? CalendarFeedTokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public ICollection<RefreshToken> RefreshTokens { get; } = [];
    public ICollection<Category> Categories { get; } = [];
    public ICollection<PaymentMethod> PaymentMethods { get; } = [];
    public ICollection<Subscription> Subscriptions { get; } = [];
    public ICollection<PaymentRecord> PaymentRecords { get; } = [];
    public ICollection<NotificationChannel> NotificationChannels { get; } = [];
}
