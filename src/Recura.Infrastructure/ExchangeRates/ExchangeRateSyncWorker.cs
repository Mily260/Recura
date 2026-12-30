using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Recura.Domain.Workers;
using Recura.Infrastructure.Workers;

namespace Recura.Infrastructure.ExchangeRates;

public sealed partial class ExchangeRateSyncWorker(
    WorkerExecutionCoordinator coordinator,
    IOptions<ExchangeRateOptions> options,
    ILogger<ExchangeRateSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        ExchangeRateOptions settings = options.Value;
        if (!settings.Enabled)
        {
            LogWorkerDisabled(logger);
            return;
        }

        await RunSyncOnceAsync(stoppingToken);

        TimeSpan interval = TimeSpan.FromHours(Math.Max(1, settings.SyncIntervalHours));
        using PeriodicTimer timer = new(interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunSyncOnceAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful host shutdown.
        }
    }

    private async Task RunSyncOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await coordinator.RunAsync(WorkerNames.ExchangeRateSync, WorkerTriggerSource.Scheduled, null, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Graceful host shutdown.
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Exchange rate sync worker is disabled via configuration.")]
    private static partial void LogWorkerDisabled(ILogger logger);
}
