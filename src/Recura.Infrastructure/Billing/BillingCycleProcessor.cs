using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Recura.Application.Common;
using Recura.Application.ExchangeRates;
using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Persistence;

namespace Recura.Infrastructure.Billing;

public sealed record BillingCycleRunResult(
    int PaymentsRecorded,
    int TrialsConverted,
    int SubscriptionsSkippedForMissingRate);

public sealed partial class BillingCycleProcessor(
    RecuraDbContext dbContext,
    ExchangeRateSyncService exchangeRateSyncService,
    IOptions<ExchangeRateOptions> exchangeRateOptions,
    TimeProvider timeProvider,
    ILogger<BillingCycleProcessor> logger)
{
    public async Task<BillingCycleRunResult> ProcessDueCyclesAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        string pivotCurrency = exchangeRateOptions.Value.BaseCurrency.Trim().ToUpperInvariant();
        ExchangeRateLookupResult latestRates = await exchangeRateSyncService.GetLatestRatesAsync(
            pivotCurrency,
            cancellationToken);

        List<Subscription> subscriptions = await dbContext.Subscriptions
            .Include(s => s.User)
            .Include(s => s.Shares)
            .Where(s => s.DeletedAt == null &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .ToListAsync(cancellationToken);

        if (subscriptions.Count == 0)
        {
            return new BillingCycleRunResult(0, 0, 0);
        }

        List<Guid> subIds = subscriptions.Select(s => s.Id).ToList();
        List<(Guid SubscriptionId, DateOnly BillingDate)> existingRows = await dbContext.PaymentRecords
            .AsNoTracking()
            .Where(pr => subIds.Contains(pr.SubscriptionId))
            .Select(pr => new ValueTuple<Guid, DateOnly>(pr.SubscriptionId, pr.BillingDate))
            .ToListAsync(cancellationToken);

        HashSet<(Guid SubscriptionId, DateOnly BillingDate)> existingKeys = [.. existingRows];

        int paymentsRecorded = 0;
        int trialsConverted = 0;
        int skippedMissingRate = 0;
        int contractsRenewed = 0;

        foreach (Subscription sub in subscriptions)
        {
            try
            {
                DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, sub.User.Timezone);

                if (sub.Status == SubscriptionStatus.Active &&
                    sub.ContractEndDate is DateOnly contractEnd &&
                    contractEnd < userToday &&
                    sub.AutoRenewMonths is int renewMonths &&
                    renewMonths > 0)
                {
                    sub.ContractEndDate = BillingDateCalculator.GetNextBillingDate(
                        contractEnd,
                        BillingIntervalUnit.Month,
                        renewMonths,
                        userToday);
                    sub.UpdatedAt = utcNow;
                    contractsRenewed++;
                }

                if (sub.Status == SubscriptionStatus.Trial)
                {
                    if (sub.TrialEndDate is DateOnly trialEnd && trialEnd < userToday)
                    {
                        sub.NextBillingDate = BillingDateCalculator.GetNextBillingDate(
                            trialEnd,
                            sub.IntervalUnit,
                            sub.IntervalCount,
                            userToday);
                        sub.Status = SubscriptionStatus.Active;
                        sub.BillingAnchorDate = trialEnd;
                        sub.UpdatedAt = utcNow;
                        trialsConverted++;
                    }

                    continue;
                }

                if (sub.NextBillingDate >= userToday)
                {
                    continue;
                }

                string fromCurrency = sub.Currency.Trim().ToUpperInvariant();
                string toCurrency = sub.User.BaseCurrency.Trim().ToUpperInvariant();
                decimal? rate = TryResolveRate(fromCurrency, toCurrency, latestRates.Rates, pivotCurrency);

                if (rate is null)
                {
                    skippedMissingRate++;
                    LogMissingRate(logger, sub.Id, fromCurrency, toCurrency);
                    continue;
                }

                DateOnly yesterday = userToday.AddDays(-1);
                IReadOnlyList<DateOnly> dueDates = BillingDateCalculator.GetOccurrencesInRange(
                    sub.BillingAnchorDate,
                    sub.IntervalUnit,
                    sub.IntervalCount,
                    sub.NextBillingDate,
                    yesterday);

                DateOnly nextBillingDate = BillingDateCalculator.GetNextBillingDate(
                    sub.BillingAnchorDate,
                    sub.IntervalUnit,
                    sub.IntervalCount,
                    userToday);

                foreach (DateOnly billingDate in dueDates)
                {
                    if (!existingKeys.Add((sub.Id, billingDate)))
                    {
                        continue;
                    }

                    decimal effectiveAmount = sub.GetEffectiveAmount(billingDate);
                    decimal amountBase = CurrencyConverter.Convert(effectiveAmount, rate.Value);
                    PaymentRecord record = new()
                    {
                        SubscriptionId = sub.Id,
                        UserId = sub.UserId,
                        BillingDate = billingDate,
                        AmountOriginal = effectiveAmount,
                        CurrencyOriginal = fromCurrency,
                        ExchangeRateUsed = rate.Value,
                        AmountBase = amountBase,
                        CurrencyBase = toCurrency,
                        CreatedAt = utcNow,
                        UpdatedAt = utcNow,
                    };
                    dbContext.PaymentRecords.Add(record);

                    CostSplitBreakdown split = CostSplitCalculator.Compute(effectiveAmount, amountBase, sub.Shares);
                    foreach (ShareAllocation share in split.ParticipantShares)
                    {
                        dbContext.ShareSettlements.Add(new ShareSettlement
                        {
                            PaymentRecordId = record.Id,
                            SubscriptionShareId = share.ShareId,
                            UserId = sub.UserId,
                            ParticipantName = share.ParticipantName,
                            AmountOriginal = share.AmountOriginal,
                            CurrencyOriginal = fromCurrency,
                            AmountBase = share.AmountBase,
                            CurrencyBase = toCurrency,
                            IsPaid = false,
                            CreatedAt = utcNow,
                            UpdatedAt = utcNow,
                        });
                    }

                    paymentsRecorded++;
                }

                sub.NextBillingDate = nextBillingDate;
                sub.UpdatedAt = utcNow;
            }
            catch (Exception ex) when (ex is OverflowException or ArgumentOutOfRangeException)
            {
                // Isolate malformed/overflowing records so remaining subscriptions continue processing.
                LogSubscriptionProcessingError(logger, sub.Id, ex);
            }
        }

        if (paymentsRecorded > 0 || trialsConverted > 0 || contractsRenewed > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            LogCycleSummary(logger, paymentsRecorded, trialsConverted, skippedMissingRate);
        }

        return new BillingCycleRunResult(paymentsRecorded, trialsConverted, skippedMissingRate);
    }

    private static decimal? TryResolveRate(
        string fromCurrency,
        string toCurrency,
        IReadOnlyDictionary<string, decimal> ratesPerPivot,
        string pivotCurrency)
    {
        if (string.Equals(fromCurrency, toCurrency, StringComparison.Ordinal))
        {
            return 1m;
        }

        bool hasFrom = string.Equals(fromCurrency, pivotCurrency, StringComparison.Ordinal) ||
                       ratesPerPivot.ContainsKey(fromCurrency);
        bool hasTo = string.Equals(toCurrency, pivotCurrency, StringComparison.Ordinal) ||
                     ratesPerPivot.ContainsKey(toCurrency);

        if (!hasFrom || !hasTo)
        {
            return null;
        }

        return CurrencyConverter.ResolveExchangeRate(fromCurrency, toCurrency, ratesPerPivot, pivotCurrency);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping billing cycle for subscription {SubscriptionId}: missing exchange rate {FromCurrency}->{ToCurrency}.")]
    private static partial void LogMissingRate(ILogger logger, Guid subscriptionId, string fromCurrency, string toCurrency);

    [LoggerMessage(Level = LogLevel.Error, Message = "Skipping subscription {SubscriptionId} due to invalid billing interval or date range.")]
    private static partial void LogSubscriptionProcessingError(ILogger logger, Guid subscriptionId, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Billing cycle processed: {PaymentsRecorded} payments recorded, {TrialsConverted} trials converted, {Skipped} skipped for missing rate.")]
    private static partial void LogCycleSummary(ILogger logger, int paymentsRecorded, int trialsConverted, int skipped);
}
