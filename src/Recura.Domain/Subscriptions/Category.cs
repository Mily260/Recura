using Recura.Domain.Users;

namespace Recura.Domain.Subscriptions;

public sealed class Category
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#64748B";
    public string? Icon { get; set; }
    public decimal? MonthlyBudgetLimit { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public User User { get; init; } = null!;
    public ICollection<Subscription> Subscriptions { get; } = [];
}
