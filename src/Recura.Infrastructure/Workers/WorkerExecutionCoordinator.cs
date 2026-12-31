using System.Data.Common;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Recura.Domain.Workers;
using Recura.Infrastructure.Billing;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Infrastructure.Workers;

public sealed record WorkerDescriptor(
    string Name,
    bool IsEnabled,
    int IntervalMinutes,
    bool IsRunning);

public enum WorkerExecutionResultKind
{
    Completed,
    AlreadyRunning,
    UnknownWorker,
}

public sealed record WorkerExecutionOutcome(
    WorkerExecutionResultKind Kind,
    WorkerRun? Run);

public sealed partial class WorkerExecutionCoordinator(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<ExchangeRateOptions> exchangeRateOptions,
    IOptions<BillingWorkerOptions> billingWorkerOptions,
    IOptions<NotificationOptions> notificationOptions,
    ILogger<WorkerExecutionCoordinator> logger) : IDisposable
{
    private const int MaxRunsPerWorker = 50;
    private const int MaxErrorLength = 1000;

    private static readonly JsonSerializerOptions SummaryJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal)
    {
        [WorkerNames.ExchangeRateSync] = new SemaphoreSlim(1, 1),
        [WorkerNames.BillingCycle] = new SemaphoreSlim(1, 1),
        [WorkerNames.Notification] = new SemaphoreSlim(1, 1),
    };

    public IReadOnlyList<WorkerDescriptor> GetDescriptors() =>
    [
        new(
            WorkerNames.ExchangeRateSync,
            exchangeRateOptions.Value.Enabled,
            Math.Max(1, exchangeRateOptions.Value.SyncIntervalHours) * 60,
            IsRunning(WorkerNames.ExchangeRateSync)),
        new(
            WorkerNames.BillingCycle,
            billingWorkerOptions.Value.Enabled,
            Math.Max(1, billingWorkerOptions.Value.IntervalMinutes),
            IsRunning(WorkerNames.BillingCycle)),
        new(
            WorkerNames.Notification,
            notificationOptions.Value.Enabled,
            Math.Max(1, notificationOptions.Value.CheckIntervalMinutes),
            IsRunning(WorkerNames.Notification)),
    ];

    public bool IsRunning(string workerName) =>
        _locks.TryGetValue(workerName, out SemaphoreSlim? gate) && gate.CurrentCount == 0;

    public async Task<WorkerExecutionOutcome> RunAsync(
        string workerName,
        WorkerTriggerSource triggerSource,
        Guid? triggeredByUserId,
        CancellationToken cancellationToken)
    {
        if (!_locks.TryGetValue(workerName, out SemaphoreSlim? gate))
        {
            return new WorkerExecutionOutcome(WorkerExecutionResultKind.UnknownWorker, null);
        }

        if (!gate.Wait(0, CancellationToken.None))
        {
            LogWorkerAlreadyRunning(logger, workerName, triggerSource);
            return new WorkerExecutionOutcome(WorkerExecutionResultKind.AlreadyRunning, null);
        }

        AdvisoryLockLease? advisoryLock = null;
        try
        {
            advisoryLock = await TryAcquireAdvisoryLockAsync(workerName, cancellationToken);
            if (advisoryLock is null)
            {
                LogWorkerAlreadyRunning(logger, workerName, triggerSource);
                return new WorkerExecutionOutcome(WorkerExecutionResultKind.AlreadyRunning, null);
            }

            DateTimeOffset startedAt = timeProvider.GetUtcNow();
            long startTimestamp = Stopwatch.GetTimestamp();

            WorkerRun run = new()
            {
                WorkerName = workerName,
                TriggerSource = triggerSource,
                Status = WorkerRunStatus.Running,
                StartedAt = startedAt,
                TriggeredByUserId = triggeredByUserId,
            };

            using (IServiceScope startScope = scopeFactory.CreateScope())
            {
                RecuraDbContext startDb = startScope.ServiceProvider.GetRequiredService<RecuraDbContext>();
                startDb.WorkerRuns.Add(run);
                await startDb.SaveChangesAsync(cancellationToken);
            }

            string? summaryJson = null;
            string? errorMessage = null;
            WorkerRunStatus finalStatus = WorkerRunStatus.Succeeded;

            try
            {
                using IServiceScope workScope = scopeFactory.CreateScope();
                summaryJson = await ExecuteWorkAsync(workerName, workScope.ServiceProvider, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                finalStatus = WorkerRunStatus.Failed;
                errorMessage = "Execution cancelled.";
                await PersistCompletionAsync(run.Id, workerName, finalStatus, null, errorMessage, startTimestamp, CancellationToken.None);
                throw;
            }
#pragma warning disable CA1031 // Worker execution must record failure cleanly without crashing the host or admin request.
            catch (Exception ex)
            {
                finalStatus = WorkerRunStatus.Failed;
                errorMessage = Truncate(ex.Message);
                LogWorkerExecutionFailed(logger, workerName, triggerSource, ex);
            }
#pragma warning restore CA1031

            WorkerRun completedRun = await PersistCompletionAsync(
                run.Id,
                workerName,
                finalStatus,
                summaryJson,
                errorMessage,
                startTimestamp,
                CancellationToken.None);

            return new WorkerExecutionOutcome(WorkerExecutionResultKind.Completed, completedRun);
        }
        finally
        {
            if (advisoryLock is not null)
            {
                await advisoryLock.DisposeAsync();
            }

            gate.Release();
        }
    }

    public async Task RecoverStaleRunsAsync(CancellationToken cancellationToken)
    {
        try
        {
            DateTimeOffset utcNow = timeProvider.GetUtcNow();
            int recoveredCount = 0;

            foreach (string workerName in WorkerNames.All)
            {
                await using AdvisoryLockLease? advisoryLock = await TryAcquireAdvisoryLockAsync(workerName, cancellationToken);
                if (advisoryLock is null)
                {
                    // Another replica currently holds the advisory lock and is actively executing this worker.
                    continue;
                }

                using IServiceScope scope = scopeFactory.CreateScope();
                RecuraDbContext dbContext = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
                List<WorkerRun> staleRuns = await dbContext.WorkerRuns
                    .Where(r => r.WorkerName == workerName && r.Status == WorkerRunStatus.Running)
                    .ToListAsync(cancellationToken);

                if (staleRuns.Count == 0)
                {
                    continue;
                }

                foreach (WorkerRun run in staleRuns)
                {
                    run.Status = WorkerRunStatus.Failed;
                    run.CompletedAt = utcNow;
                    run.DurationMs = Math.Max(0, (long)(utcNow - run.StartedAt).TotalMilliseconds);
                    run.ErrorMessage = "Interrupted by server restart.";
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                recoveredCount += staleRuns.Count;
            }

            if (recoveredCount > 0)
            {
                LogRecoveredStaleRuns(logger, recoveredCount);
            }
        }
#pragma warning disable CA1031 // Startup recovery should never crash the host if migrations have not been applied yet.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogStaleRecoveryFailed(logger, ex);
        }
#pragma warning restore CA1031
    }

    private static async Task<string> ExecuteWorkAsync(
        string workerName,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        switch (workerName)
        {
            case WorkerNames.ExchangeRateSync:
                {
                    ExchangeRateSyncService service = serviceProvider.GetRequiredService<ExchangeRateSyncService>();
                    int syncedCount = await service.SyncAsync(cancellationToken);
                    return JsonSerializer.Serialize(new { ratesSynced = syncedCount }, SummaryJsonOptions);
                }
            case WorkerNames.BillingCycle:
                {
                    BillingCycleProcessor processor = serviceProvider.GetRequiredService<BillingCycleProcessor>();
                    BillingCycleRunResult result = await processor.ProcessDueCyclesAsync(cancellationToken);
                    return JsonSerializer.Serialize(result, SummaryJsonOptions);
                }
            case WorkerNames.Notification:
                {
                    NotificationProcessor processor = serviceProvider.GetRequiredService<NotificationProcessor>();
                    NotificationRunResult result = await processor.ProcessDueNotificationsAsync(cancellationToken);
                    return JsonSerializer.Serialize(result, SummaryJsonOptions);
                }
            default:
                throw new InvalidOperationException($"Unknown worker '{workerName}'.");
        }
    }

    private async Task<WorkerRun> PersistCompletionAsync(
        Guid runId,
        string workerName,
        WorkerRunStatus status,
        string? summaryJson,
        string? errorMessage,
        long startTimestamp,
        CancellationToken cancellationToken)
    {
        // Use a fresh scope so a failed DbContext inside the worker never prevents recording the outcome.
        using IServiceScope finishScope = scopeFactory.CreateScope();
        RecuraDbContext dbContext = finishScope.ServiceProvider.GetRequiredService<RecuraDbContext>();
        DateTimeOffset completedAt = timeProvider.GetUtcNow();
        long durationMs = Math.Max(0, (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);

        WorkerRun tracked = await dbContext.WorkerRuns.SingleAsync(r => r.Id == runId, cancellationToken);
        tracked.Status = status;
        tracked.CompletedAt = completedAt;
        tracked.DurationMs = durationMs;
        tracked.SummaryJson = summaryJson;
        tracked.ErrorMessage = errorMessage;

        await dbContext.SaveChangesAsync(cancellationToken);

        List<Guid> staleIds = await dbContext.WorkerRuns
            .AsNoTracking()
            .Where(r => r.WorkerName == workerName)
            .OrderByDescending(r => r.StartedAt)
            .Skip(MaxRunsPerWorker)
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);

        if (staleIds.Count > 0)
        {
            if (dbContext.Database.IsRelational())
            {
                await dbContext.WorkerRuns
                    .Where(r => staleIds.Contains(r.Id))
                    .ExecuteDeleteAsync(cancellationToken);
            }
            else
            {
                List<WorkerRun> staleHistory = await dbContext.WorkerRuns
                    .Where(r => staleIds.Contains(r.Id))
                    .ToListAsync(cancellationToken);
                dbContext.WorkerRuns.RemoveRange(staleHistory);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        return tracked;
    }

    private async Task<AdvisoryLockLease?> TryAcquireAdvisoryLockAsync(string workerName, CancellationToken cancellationToken)
    {
        long? lockKey = GetAdvisoryLockKey(workerName);
        if (lockKey is null)
        {
            return null;
        }

        IServiceScope scope = scopeFactory.CreateScope();
        try
        {
            RecuraDbContext lockDb = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            if (!lockDb.Database.IsNpgsql())
            {
                // Non-PostgreSQL providers (e.g. InMemory tests) rely on the in-process SemaphoreSlim only.
                return new AdvisoryLockLease(scope, null, 0);
            }

            DbConnection connection = lockDb.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync(cancellationToken);
            }

            await using DbCommand cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT pg_try_advisory_lock(@key)";
            DbParameter param = cmd.CreateParameter();
            param.ParameterName = "key";
            param.Value = lockKey.Value;
            cmd.Parameters.Add(param);

            object? result = await cmd.ExecuteScalarAsync(cancellationToken);
            if (result is true)
            {
                return new AdvisoryLockLease(scope, connection, lockKey.Value);
            }

            scope.Dispose();
            return null;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    private static long? GetAdvisoryLockKey(string workerName) => workerName switch
    {
        WorkerNames.ExchangeRateSync => 0x52454355_00000001L,
        WorkerNames.BillingCycle => 0x52454355_00000002L,
        WorkerNames.Notification => 0x52454355_00000003L,
        _ => null,
    };

    private sealed class AdvisoryLockLease(IServiceScope scope, DbConnection? connection, long lockKey) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                if (connection is not null && connection.State == System.Data.ConnectionState.Open)
                {
                    await using DbCommand cmd = connection.CreateCommand();
                    cmd.CommandText = "SELECT pg_advisory_unlock(@key)";
                    DbParameter param = cmd.CreateParameter();
                    param.ParameterName = "key";
                    param.Value = lockKey;
                    cmd.Parameters.Add(param);
                    await cmd.ExecuteScalarAsync(CancellationToken.None);
                }
            }
#pragma warning disable CA1031 // Best-effort unlock; closing the connection releases session-level advisory locks automatically.
            catch (Exception)
            {
                // Ignored: connection disposal below releases the PostgreSQL session advisory lock.
            }
#pragma warning restore CA1031
            finally
            {
                scope.Dispose();
            }
        }
    }

    private static string? Truncate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Length <= MaxErrorLength ? value : value[..MaxErrorLength];
    }

    public void Dispose()
    {
        foreach (SemaphoreSlim gate in _locks.Values)
        {
            gate.Dispose();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Skipping worker '{WorkerName}' ({TriggerSource}) because an execution is already in progress.")]
    private static partial void LogWorkerAlreadyRunning(ILogger logger, string workerName, WorkerTriggerSource triggerSource);

    [LoggerMessage(Level = LogLevel.Error, Message = "Worker '{WorkerName}' ({TriggerSource}) failed.")]
    private static partial void LogWorkerExecutionFailed(ILogger logger, string workerName, WorkerTriggerSource triggerSource, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Marked {Count} interrupted worker run(s) as failed after restart.")]
    private static partial void LogRecoveredStaleRuns(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not recover stale worker runs on startup.")]
    private static partial void LogStaleRecoveryFailed(ILogger logger, Exception exception);
}

public sealed class WorkerRunRecoveryHostedService(WorkerExecutionCoordinator coordinator) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) =>
        coordinator.RecoverStaleRunsAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
