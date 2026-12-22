namespace Recura.Infrastructure.Billing;

public sealed class BillingWorkerOptions
{
    public const string SectionName = "BillingWorker";

    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 60;
}
