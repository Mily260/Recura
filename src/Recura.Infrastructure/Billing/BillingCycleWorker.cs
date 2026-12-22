using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Recura.Infrastructure.Billing;

public sealed partial class BillingCycleWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<BillingWorkerOptions> optionsAccessor,
    ILogger<BillingCycleWorker> logger) : BackgroundService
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
            using IServiceScope scope = scopeFactory.CreateScope();
            BillingCycleProcessor processor = scope.ServiceProvider.GetRequiredService<BillingCycleProcessor>();
            await processor.ProcessDueCyclesAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
#pragma warning disable CA1031 // Background worker must log and continue instead of crashing the host.
        catch (Exception ex)
        {
            LogWorkerFailure(logger, ex);
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Billing cycle processing failed.")]
    private static partial void LogWorkerFailure(ILogger logger, Exception exception);
}
