using Recura.Domain.Users;

namespace Recura.Domain.Workers;

public static class WorkerNames
{
    public const string ExchangeRateSync = "exchange-rate-sync";
    public const string BillingCycle = "billing-cycle";
    public const string Notification = "notification";

    public static readonly IReadOnlyList<string> All =
    [
        ExchangeRateSync,
        BillingCycle,
        Notification,
    ];

    public static bool IsKnown(string? name) =>
        name is ExchangeRateSync or BillingCycle or Notification;
}

public enum WorkerTriggerSource
{
    Scheduled,
    Manual,
}

public enum WorkerRunStatus
{
    Running,
    Succeeded,
    Failed,
}

public sealed class WorkerRun
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public string WorkerName { get; init; } = string.Empty;
    public WorkerTriggerSource TriggerSource { get; init; }
    public WorkerRunStatus Status { get; set; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; set; }
    public long? DurationMs { get; set; }
    public string? SummaryJson { get; set; }
    public string? ErrorMessage { get; set; }
    public Guid? TriggeredByUserId { get; init; }
    public User? TriggeredByUser { get; init; }
}
