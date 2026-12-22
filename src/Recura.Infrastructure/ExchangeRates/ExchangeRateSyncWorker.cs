using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Recura.Infrastructure.ExchangeRates;

public sealed partial class ExchangeRateSyncWorker(
    IServiceScopeFactory scopeFactory,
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
            using IServiceScope scope = scopeFactory.CreateScope();
            ExchangeRateSyncService syncService = scope.ServiceProvider.GetRequiredService<ExchangeRateSyncService>();
            await syncService.SyncAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Graceful host shutdown.
        }
        catch (Exception ex)
        {
            LogWorkerSyncFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Exchange rate sync worker is disabled via configuration.")]
    private static partial void LogWorkerDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Exchange rate sync iteration failed; keeping previously stored rates.")]
    private static partial void LogWorkerSyncFailed(ILogger logger, Exception exception);
}
