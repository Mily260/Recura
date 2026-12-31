using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Recura.Application.Analytics;
using Recura.Application.Budgets;
using Recura.Application.Common;
using Recura.Application.Notifications;
using Recura.Domain.ExchangeRates;
using Recura.Domain.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.ExchangeRates;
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
    ILogger<NotificationProcessor> logger,
    IOptions<ExchangeRateOptions>? exchangeRateOptions = null)
{
    private const int CardExpiryWarningDays = 30;
    private const int ContractNoticeWarningDays = 14;
    private const int MaxErrorLength = 1000;

    private readonly Dictionary<NotificationChannelType, INotificationProvider> _providers =
        providers.ToDictionary(p => p.ChannelType);

    public async Task<NotificationRunResult> ProcessDueNotificationsAsync(CancellationToken cancellationToken)
    {
        List<User> users = await dbContext.Users
            .AsNoTracking()
            .Include(u => u.NotificationChannels.Where(c => c.IsEnabled))
            .Include(u => u.Categories.Where(c => c.DeletedAt == null))
            .Include(u => u.Subscriptions.Where(s => s.DeletedAt == null &&
                (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial)))
                .ThenInclude(s => s.Shares)
            .Include(u => u.PaymentMethods.Where(pm => pm.DeletedAt == null))
            .Where(u => u.NotificationChannels.Any(c => c.IsEnabled))
            .ToListAsync(cancellationToken);

        // Also flag due usage audits for users even if they have no enabled notification channels.
        await FlagDueUsageAuditsAsync(cancellationToken);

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
        HashSet<(Guid, DateOnly, NotificationKind, NotificationChannelType)> sentUserSummaryKeys = [];

        foreach (NotificationLog log in existingClaimedLogs)
        {
            if (log.SubscriptionId is Guid subId)
            {
                sentSubKeys.Add((subId, log.TargetDate, log.NotificationKind, log.ChannelType));
            }
            else if (log.PaymentMethodId is Guid pmId)
            {
                sentCardKeys.Add((pmId, log.TargetDate, log.NotificationKind, log.ChannelType));
            }
            else
            {
                sentUserSummaryKeys.Add((log.UserId, log.TargetDate, log.NotificationKind, log.ChannelType));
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
            await AppendSummaryAlertsAsync(user, localToday, alerts, cancellationToken);
            await AppendBudgetAlertAsync(user, localToday, alerts, cancellationToken);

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
                    else
                    {
                        var key = (user.Id, alert.Payload.TargetDate, alert.Payload.Kind, channel.Type);
                        if (sentUserSummaryKeys.Contains(key))
                        {
                            skipped++;
                            continue;
                        }

                        NotificationLog? claim = await TryClaimDeliveryAsync(
                            user.Id,
                            null,
                            null,
                            channel.Type,
                            alert.Payload.TargetDate,
                            alert.Payload.Kind,
                            cancellationToken);

                        if (claim is null)
                        {
                            sentUserSummaryKeys.Add(key);
                            skipped++;
                            continue;
                        }

                        NotificationPayload payload = alert.Payload with
                        {
                            IdempotencyKey = $"recura-summary-{user.Id:D}-{alert.Payload.TargetDate:yyyy-MM-dd}-{alert.Payload.Kind}-{channel.Type}",
                        };

                        NotificationDeliveryResult result = await DeliverAsync(user, channel, payload, cancellationToken);
                        await CompleteClaimAsync(claim, result, cancellationToken);

                        if (result.Success)
                        {
                            sentUserSummaryKeys.Add(key);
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

    public async Task<(int SentCount, int FailedCount)> SendSummaryNowAsync(
        User user,
        NotificationPayload payload,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(payload);

        int sent = 0;
        int failed = 0;
        foreach (NotificationChannel channel in user.NotificationChannels.Where(c => c.IsEnabled))
        {
            NotificationDeliveryResult result = await DeliverAsync(user, channel, payload, cancellationToken);
            if (result.Success)
            {
                sent++;
            }
            else
            {
                failed++;
            }
        }

        return (sent, failed);
    }

    private async Task FlagDueUsageAuditsAsync(CancellationToken cancellationToken)
    {
        List<Subscription> candidates = await dbContext.Subscriptions
            .Include(s => s.User)
            .Where(s => s.DeletedAt == null &&
                        s.Status == SubscriptionStatus.Active &&
                        !s.IsUnderReview &&
                        s.NextAuditDate != null)
            .ToListAsync(cancellationToken);

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        bool anyUpdated = false;
        foreach (Subscription sub in candidates)
        {
            DateOnly localToday = UserTimeHelper.GetLocalToday(timeProvider, sub.User.Timezone);
            if (sub.NextAuditDate is DateOnly due && due <= localToday)
            {
                sub.IsUnderReview = true;
                sub.UpdatedAt = utcNow;
                anyUpdated = true;
            }
        }

        if (anyUpdated)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task AppendSummaryAlertsAsync(
        User user,
        DateOnly localToday,
        List<PendingAlert> alerts,
        CancellationToken cancellationToken)
    {
        bool sendMonthly = user.MonthlySummaryEnabled && localToday.Day == 1;
        bool sendYearly = user.YearlySummaryEnabled && localToday is { Month: 1, Day: 1 };
        if (!sendMonthly && !sendYearly)
        {
            return;
        }

        string pivotCurrency = (exchangeRateOptions?.Value.BaseCurrency ?? "EUR").Trim().ToUpperInvariant();
        (DateOnly? rateDate, Dictionary<string, decimal> rates) = await LoadLatestRatesAsync(pivotCurrency, cancellationToken);

        List<Subscription> allSubscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.Category)
            .Where(s => s.UserId == user.Id && s.DeletedAt == null)
            .ToListAsync(cancellationToken);

        List<PaymentRecord> allPayments = await dbContext.PaymentRecords
            .AsNoTracking()
            .Include(p => p.Subscription)
            .Where(p => p.UserId == user.Id && p.BillingDate <= localToday)
            .ToListAsync(cancellationToken);

        if (sendMonthly)
        {
            DateOnly prevMonth = localToday.AddMonths(-1);
            MonthlyWrappedResponse monthly = AnalyticsCalculator.ComputeMonthlyWrapped(
                prevMonth.Year,
                prevMonth.Month,
                user.BaseCurrency,
                user.Timezone,
                localToday,
                rateDate,
                rates,
                pivotCurrency,
                allSubscriptions,
                allPayments);

            alerts.Add(new PendingAlert(
                null,
                null,
                AnalyticsCalculator.BuildMonthlyWrappedNotification(monthly, user.Locale)));
        }

        if (sendYearly)
        {
            int completedYear = localToday.Year - 1;
            YearlyWrappedResponse yearly = AnalyticsCalculator.ComputeYearlyWrapped(
                completedYear,
                user.BaseCurrency,
                user.Timezone,
                localToday,
                rateDate,
                rates,
                pivotCurrency,
                allSubscriptions,
                allPayments);

            alerts.Add(new PendingAlert(
                null,
                null,
                AnalyticsCalculator.BuildYearlyWrappedNotification(yearly, user.Locale)));
        }
    }

    private async Task AppendBudgetAlertAsync(
        User user,
        DateOnly localToday,
        List<PendingAlert> alerts,
        CancellationToken cancellationToken)
    {
        bool hasAnyBudget = user.MonthlyBudgetLimit.HasValue ||
                            user.Categories.Any(c => c.MonthlyBudgetLimit.HasValue);
        if (!hasAnyBudget)
        {
            return;
        }

        string pivotCurrency = (exchangeRateOptions?.Value.BaseCurrency ?? "EUR").Trim().ToUpperInvariant();
        (_, Dictionary<string, decimal> rates) = await LoadLatestRatesAsync(pivotCurrency, cancellationToken);

        BudgetSummaryResponse summary = BudgetCalculator.Compute(
            user.BaseCurrency,
            localToday,
            rates,
            pivotCurrency,
            user.MonthlyBudgetLimit,
            user.Categories,
            user.Subscriptions);

        List<CategoryBudgetItemResponse> exceededCategories = summary.Categories
            .Where(c => c.IsExceeded)
            .ToList();

        if (!summary.IsOverallExceeded && exceededCategories.Count == 0)
        {
            return;
        }

        bool polish = string.Equals(user.Locale, "pl", StringComparison.OrdinalIgnoreCase);
        List<string> lines = [];
        if (summary.IsOverallExceeded && summary.OverallMonthlyLimit is decimal overallLimit)
        {
            lines.Add(polish
                ? $"Budżet łączny: {summary.OverallMonthlySpend:0.00} / {overallLimit:0.00} {summary.BaseCurrency}."
                : $"Overall monthly budget: {summary.OverallMonthlySpend:0.00} / {overallLimit:0.00} {summary.BaseCurrency}.");
        }

        foreach (CategoryBudgetItemResponse cat in exceededCategories)
        {
            lines.Add(polish
                ? $"{cat.CategoryName}: {cat.CurrentMonthlySpend:0.00} / {cat.MonthlyLimit:0.00} {summary.BaseCurrency}."
                : $"{cat.CategoryName}: {cat.CurrentMonthlySpend:0.00} / {cat.MonthlyLimit:0.00} {summary.BaseCurrency}.");
        }

        string title = polish
            ? "Recura — przekroczony budżet miesięczny"
            : "Recura — monthly budget exceeded";

        alerts.Add(new PendingAlert(
            null,
            null,
            new NotificationPayload(
                NotificationKind.BudgetExceeded,
                title,
                string.Join('\n', lines),
                new DateOnly(localToday.Year, localToday.Month, 1),
                Amount: summary.OverallMonthlySpend,
                Currency: summary.BaseCurrency)));
    }

    private async Task<(DateOnly? RateDate, Dictionary<string, decimal> Rates)> LoadLatestRatesAsync(
        string pivotCurrency,
        CancellationToken cancellationToken)
    {
        DateOnly? latestDate = await dbContext.ExchangeRates
            .AsNoTracking()
            .Where(r => r.BaseCurrency == pivotCurrency)
            .Select(r => (DateOnly?)r.RateDate)
            .OrderByDescending(d => d)
            .FirstOrDefaultAsync(cancellationToken);

        if (latestDate is null)
        {
            return (null, new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase));
        }

        List<ExchangeRate> rows = await dbContext.ExchangeRates
            .AsNoTracking()
            .Where(r => r.BaseCurrency == pivotCurrency && r.RateDate == latestDate.Value)
            .ToListAsync(cancellationToken);

        Dictionary<string, decimal> rates = new(rows.Count, StringComparer.OrdinalIgnoreCase);
        foreach (ExchangeRate row in rows)
        {
            rates[row.TargetCurrency.Trim().ToUpperInvariant()] = row.Rate;
        }

        return (latestDate, rates);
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
        bool polish = string.Equals(user.Locale, "pl", StringComparison.OrdinalIgnoreCase);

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

                if (sub.NextAuditDate is DateOnly auditDue && auditDue <= localToday)
                {
                    decimal effectiveAmount = sub.GetEffectiveAmount(localToday);
                    string amountFormatted = effectiveAmount.ToString("0.00", CultureInfo.InvariantCulture);
                    string auditTitle = polish
                        ? $"Czy nadal używasz {sub.Name}?"
                        : $"Still using {sub.Name}?";
                    string auditBody = polish
                        ? $"Nadszedł cykliczny przegląd dla {sub.Name} ({amountFormatted} {sub.Currency}). Oznacz usługę jako nadal używaną lub rozważ jej anulowanie."
                        : $"Time for your periodic audit of {sub.Name} ({amountFormatted} {sub.Currency}). Confirm you still use it or consider cancelling.";

                    alerts.Add(new PendingAlert(
                        sub.Id,
                        null,
                        new NotificationPayload(
                            NotificationKind.UsageAudit,
                            auditTitle,
                            auditBody,
                            auditDue,
                            SubscriptionName: sub.Name,
                            Amount: effectiveAmount,
                            Currency: sub.Currency)));
                }

                if (sub.GetCancellationDeadline() is DateOnly cancelDeadline && sub.ContractEndDate is DateOnly contractEnd)
                {
                    int daysToDeadline = cancelDeadline.DayNumber - localToday.DayNumber;
                    int noticeWindow = Math.Max(ContractNoticeWarningDays, sub.NotifyDaysBefore);
                    if (daysToDeadline >= 0 && daysToDeadline <= noticeWindow)
                    {
                        string title = polish
                            ? $"Pilne: termin wypowiedzenia umowy — {sub.Name}"
                            : $"Urgent: contract notice deadline — {sub.Name}";
                        string body = polish
                            ? $"Ostateczny termin wypowiedzenia dla {sub.Name} mija {cancelDeadline:yyyy-MM-dd} (koniec umowy {contractEnd:yyyy-MM-dd})."
                            : $"Final notice deadline for {sub.Name} is {cancelDeadline:yyyy-MM-dd} (contract ends {contractEnd:yyyy-MM-dd}).";

                        alerts.Add(new PendingAlert(
                            sub.Id,
                            null,
                            new NotificationPayload(
                                NotificationKind.ContractNotice,
                                title,
                                body,
                                cancelDeadline,
                                SubscriptionName: sub.Name,
                                Amount: sub.GetEffectiveAmount(localToday),
                                Currency: sub.Currency)));
                    }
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
