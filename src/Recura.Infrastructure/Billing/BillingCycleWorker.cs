using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Recura.Domain.Workers;
using Recura.Infrastructure.Workers;

namespace Recura.Infrastructure.Billing;

public sealed class BillingCycleWorker(
    WorkerExecutionCoordinator coordinator,
    IOptions<BillingWorkerOptions> optionsAccessor) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        BillingWorkerOptions options = optionsAccessor.Value;
        if (!options.Enabled)
        {
            return;
        }

        int intervalMinutes = Math.Max(1, options.IntervalMinutes);
        await RunOnceSafelyAsync(stoppingToken);

        using PeriodicTimer timer = new(TimeSpan.FromMinutes(intervalMinutes));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunOnceSafelyAsync(stoppingToken);
        }
    }

    private async Task RunOnceSafelyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await coordinator.RunAsync(WorkerNames.BillingCycle, WorkerTriggerSource.Scheduled, null, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }
}
