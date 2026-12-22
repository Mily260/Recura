using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Recura.Infrastructure.Notifications;

public sealed partial class NotificationWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificationOptions> optionsAccessor,
    ILogger<NotificationWorker> logger) : BackgroundService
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
            using IServiceScope scope = scopeFactory.CreateScope();
            NotificationProcessor processor = scope.ServiceProvider.GetRequiredService<NotificationProcessor>();
            await processor.ProcessDueNotificationsAsync(cancellationToken);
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

    [LoggerMessage(Level = LogLevel.Error, Message = "Notification worker processing failed.")]
    private static partial void LogWorkerFailure(ILogger logger, Exception exception);
}
