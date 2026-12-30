using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Recura.Domain.Workers;
using Recura.Infrastructure.Workers;

namespace Recura.Infrastructure.Notifications;

public sealed class NotificationWorker(
    WorkerExecutionCoordinator coordinator,
    IOptions<NotificationOptions> optionsAccessor) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        NotificationOptions options = optionsAccessor.Value;
        if (!options.Enabled)
        {
            return;
        }

        int intervalMinutes = Math.Max(1, options.CheckIntervalMinutes);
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
            await coordinator.RunAsync(WorkerNames.Notification, WorkerTriggerSource.Scheduled, null, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }
}
