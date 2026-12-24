using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Recura.Application.Common;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Persistence;

namespace Recura.Infrastructure.Notifications;

public sealed record NotificationRunResult(
    int SentCount,
    int FailedCount,
    int SkippedDuplicateCount);

public sealed partial class NotificationProcessor(
    RecuraDbContext dbContext,
    IEnumerable<INotificationProvider> providers,
    TimeProvider timeProvider,
    ILogger<NotificationProcessor> logger)
{
    private const int CardExpiryWarningDays = 30;
    private const int MaxErrorLength = 1000;

    private readonly Dictionary<NotificationChannelType, INotificationProvider> _providers =
        providers.ToDictionary(p => p.ChannelType);

    public async Task<NotificationRunResult> ProcessDueNotificationsAsync(CancellationToken cancellationToken)
    {
        List<User> users = await dbContext.Users
            .AsNoTracking()
            .Include(u => u.NotificationChannels.Where(c => c.IsEnabled))
            .Include(u => u.Subscriptions.Where(s => s.DeletedAt == null &&
                (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial)))
            .Include(u => u.PaymentMethods.Where(pm => pm.DeletedAt == null))
            .Where(u => u.NotificationChannels.Any(c => c.IsEnabled))
            .ToListAsync(cancellationToken);

        if (users.Count == 0)
        {
            return new NotificationRunResult(0, 0, 0);
        }

        List<Guid> userIds = users.Select(u => u.Id).ToList();
        List<NotificationLog> existingClaimedLogs = await dbContext.NotificationLogs
            .AsNoTracking()
            .Where(l => userIds.Contains(l.UserId) &&
                        (l.Status == NotificationDeliveryStatus.Sent || l.Status == NotificationDeliveryStatus.Pending))
            .ToListAsync(cancellationToken);

        HashSet<(Guid, DateOnly, NotificationKind, NotificationChannelType)> sentSubKeys = [];
        HashSet<(Guid, DateOnly, NotificationKind, NotificationChannelType)> sentCardKeys = [];

        foreach (NotificationLog log in existingClaimedLogs)
        {
            if (log.SubscriptionId is Guid subId)
            {
                sentSubKeys.Add((subId, log.TargetDate, log.NotificationKind, log.ChannelType));
            }

            if (log.PaymentMethodId is Guid pmId)
            {
                sentCardKeys.Add((pmId, log.TargetDate, log.NotificationKind, log.ChannelType));
            }
        }

        int sent = 0;
        int failed = 0;
        int skipped = 0;

        foreach (User user in users)
        {
            DateTimeOffset localNow = UserTimeHelper.GetLocalDateTime(timeProvider, user.Timezone);
            TimeOnly localTime = TimeOnly.FromDateTime(localNow.DateTime);
            if (localTime < user.NotifyTimeLocal)
            {
                continue;
            }

            DateOnly localToday = DateOnly.FromDateTime(localNow.DateTime);
            List<PendingAlert> alerts = BuildDueAlerts(user, localToday);

            foreach (PendingAlert alert in alerts)
            {
                foreach (NotificationChannel channel in user.NotificationChannels)
                {
                    if (alert.SubscriptionId is Guid subId)
                    {
                        var key = (subId, alert.Payload.TargetDate, alert.Payload.Kind, channel.Type);
                        if (sentSubKeys.Contains(key))
                        {
                            skipped++;
                            continue;
                        }

                        NotificationLog? claim = await TryClaimDeliveryAsync(
                            user.Id,
                            subId,
                            null,
                            channel.Type,
                            alert.Payload.TargetDate,
                            alert.Payload.Kind,
                            cancellationToken);

                        if (claim is null)
                        {
                            sentSubKeys.Add(key);
                            skipped++;
                            continue;
                        }

                        NotificationPayload payload = alert.Payload with
                        {
                            IdempotencyKey = $"recura-{subId:D}-{alert.Payload.TargetDate:yyyy-MM-dd}-{alert.Payload.Kind}-{channel.Type}",
                        };

                        NotificationDeliveryResult result = await DeliverAsync(user, channel, payload, cancellationToken);
                        await CompleteClaimAsync(claim, result, cancellationToken);

                        if (result.Success)
                        {
                            sentSubKeys.Add(key);
                            sent++;
                        }
                        else
                        {
                            failed++;
                        }
                    }
                    else if (alert.PaymentMethodId is Guid pmId)
                    {
                        var key = (pmId, alert.Payload.TargetDate, alert.Payload.Kind, channel.Type);
                        if (sentCardKeys.Contains(key))
                        {
                            skipped++;
                            continue;
                        }

                        NotificationLog? claim = await TryClaimDeliveryAsync(
                            user.Id,
                            null,
                            pmId,
                            channel.Type,
                            alert.Payload.TargetDate,
                            alert.Payload.Kind,
                            cancellationToken);

                        if (claim is null)
                        {
                            sentCardKeys.Add(key);
                            skipped++;
                            continue;
                        }

                        NotificationPayload payload = alert.Payload with
                        {
                            IdempotencyKey = $"recura-{pmId:D}-{alert.Payload.TargetDate:yyyy-MM-dd}-{alert.Payload.Kind}-{channel.Type}",
                        };

                        NotificationDeliveryResult result = await DeliverAsync(user, channel, payload, cancellationToken);
                        await CompleteClaimAsync(claim, result, cancellationToken);

                        if (result.Success)
                        {
                            sentCardKeys.Add(key);
                            sent++;
                        }
                        else
                        {
                            failed++;
                        }
                    }
                }
            }
        }

        if (sent > 0 || failed > 0)
        {
            LogNotificationSummary(logger, sent, failed, skipped);
        }

        return new NotificationRunResult(sent, failed, skipped);
    }

    public async Task<NotificationDeliveryResult> SendTestAsync(
        User user,
        NotificationChannel channel,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(channel);

        DateOnly localToday = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);
        NotificationPayload payload = new(
            NotificationKind.Renewal,
            "Recura test notification",
            $"Test notification sent to your {channel.Type} channel.",
            localToday);

        return await DeliverAsync(user, channel, payload, cancellationToken);
    }

    private async Task<NotificationLog?> TryClaimDeliveryAsync(
        Guid userId,
        Guid? subscriptionId,
        Guid? paymentMethodId,
        NotificationChannelType channelType,
        DateOnly targetDate,
        NotificationKind kind,
        CancellationToken cancellationToken)
    {
        NotificationLog claim = new()
        {
            UserId = userId,
            SubscriptionId = subscriptionId,
            PaymentMethodId = paymentMethodId,
            ChannelType = channelType,
            TargetDate = targetDate,
            NotificationKind = kind,
            SentAt = timeProvider.GetUtcNow(),
            Status = NotificationDeliveryStatus.Pending,
        };

        dbContext.NotificationLogs.Add(claim);
        try
        {
            // Persist Pending before calling external providers so crashes/concurrent workers never double-send.
            await dbContext.SaveChangesAsync(cancellationToken);
            return claim;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            dbContext.Entry(claim).State = EntityState.Detached;
            return null;
        }
    }

    private async Task CompleteClaimAsync(
        NotificationLog claim,
        NotificationDeliveryResult result,
        CancellationToken cancellationToken)
    {
        claim.SentAt = timeProvider.GetUtcNow();
        claim.Status = result.Success ? NotificationDeliveryStatus.Sent : NotificationDeliveryStatus.Failed;
        claim.ErrorMessage = Truncate(result.ErrorMessage);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<NotificationDeliveryResult> DeliverAsync(
        User user,
        NotificationChannel channel,
        NotificationPayload payload,
        CancellationToken cancellationToken)
    {
        if (!_providers.TryGetValue(channel.Type, out INotificationProvider? provider))
        {
            return NotificationDeliveryResult.Failed($"No provider registered for channel '{channel.Type}'.");
        }

        return await provider.SendAsync(user, channel, payload, cancellationToken);
    }

    private static List<PendingAlert> BuildDueAlerts(User user, DateOnly localToday)
    {
        List<PendingAlert> alerts = [];
        HashSet<Guid> activePaymentMethodIds = [];

        foreach (Subscription sub in user.Subscriptions)
        {
            if (sub.PaymentMethodId is Guid pmId)
            {
                activePaymentMethodIds.Add(pmId);
            }

            if (sub.Status == SubscriptionStatus.Active)
            {
                int daysUntil = sub.NextBillingDate.DayNumber - localToday.DayNumber;
                if (daysUntil >= 0 && daysUntil <= sub.NotifyDaysBefore)
                {
                    decimal effectiveAmount = sub.GetEffectiveAmount(sub.NextBillingDate);
                    string amountFormatted = effectiveAmount.ToString("0.00", CultureInfo.InvariantCulture);
                    alerts.Add(new PendingAlert(
                        sub.Id,
                        null,
                        new NotificationPayload(
                            NotificationKind.Renewal,
                            $"Upcoming renewal: {sub.Name}",
                            $"{sub.Name} ({amountFormatted} {sub.Currency}) renews on {sub.NextBillingDate:yyyy-MM-dd}.",
                            sub.NextBillingDate,
                            SubscriptionName: sub.Name,
                            Amount: effectiveAmount,
                            Currency: sub.Currency)));
                }
            }
            else if (sub.Status == SubscriptionStatus.Trial && sub.TrialEndDate is DateOnly trialEnd)
            {
                int daysUntil = trialEnd.DayNumber - localToday.DayNumber;
                if (daysUntil >= 0 && daysUntil <= sub.NotifyDaysBefore)
                {
                    decimal effectiveAmount = sub.GetEffectiveAmount(trialEnd);
                    alerts.Add(new PendingAlert(
                        sub.Id,
                        null,
                        new NotificationPayload(
                            NotificationKind.TrialEnding,
                            $"Trial ending soon: {sub.Name}",
                            $"Free trial for {sub.Name} ends on {trialEnd:yyyy-MM-dd}.",
                            trialEnd,
                            SubscriptionName: sub.Name,
                            Amount: effectiveAmount,
                            Currency: sub.Currency)));
                }
            }
        }

        foreach (PaymentMethod pm in user.PaymentMethods)
        {
            if (!activePaymentMethodIds.Contains(pm.Id) ||
                pm.ExpiryMonth is not short month ||
                pm.ExpiryYear is not short year)
            {
                continue;
            }

            int lastDay = DateTime.DaysInMonth(year, month);
            DateOnly expiryDate = new(year, month, lastDay);
            int daysUntil = expiryDate.DayNumber - localToday.DayNumber;

            if (daysUntil is >= 0 and <= CardExpiryWarningDays)
            {
                alerts.Add(new PendingAlert(
                    null,
                    pm.Id,
                    new NotificationPayload(
                        NotificationKind.CardExpiring,
                        $"Payment card expiring: {pm.Name}",
                        $"Payment method '{pm.Name}' expires on {expiryDate:yyyy-MM-dd} and has active subscriptions.",
                        expiryDate,
                        PaymentMethodName: pm.Name)));
            }
        }

        return alerts;
    }

    private static string? Truncate(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return value.Length <= MaxErrorLength ? value : value[..MaxErrorLength];
    }

    private sealed record PendingAlert(Guid? SubscriptionId, Guid? PaymentMethodId, NotificationPayload Payload);

    [LoggerMessage(Level = LogLevel.Information, Message = "Notifications processed: {Sent} sent, {Failed} failed, {Skipped} duplicates skipped.")]
    private static partial void LogNotificationSummary(ILogger logger, int sent, int failed, int skipped);
}
