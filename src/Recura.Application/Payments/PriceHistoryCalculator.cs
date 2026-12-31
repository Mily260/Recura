using Recura.Domain.Payments;

namespace Recura.Application.Payments;

public static class PriceHistoryCalculator
{
    public static SubscriptionPriceHistoryResponse ComputeForSubscription(
        Guid subscriptionId,
        string subscriptionName,
        string baseCurrency,
        IEnumerable<PaymentRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);

        string normalizedBase = baseCurrency.Trim().ToUpperInvariant();
        List<PaymentRecord> ordered = [.. records
            .OrderBy(r => r.BillingDate)
            .ThenBy(r => r.CreatedAt)];

        List<PricePoint> points = new(ordered.Count);
        decimal lifetimeSpend = 0m;
        int skippedOtherBase = 0;

        foreach (PaymentRecord record in ordered)
        {
            decimal netBase = record.GetNetAmountBase();
            points.Add(new PricePoint(
                record.BillingDate,
                record.AmountOriginal,
                record.CurrencyOriginal.Trim().ToUpperInvariant(),
                record.Id,
                record.AmountBase,
                netBase,
                record.IsManualOverride,
                record.IsManualEntry,
                record.IsRefunded,
                record.RefundedAmountBase,
                record.Notes));

            if (string.Equals(record.CurrencyBase.Trim(), normalizedBase, StringComparison.OrdinalIgnoreCase))
            {
                lifetimeSpend += netBase;
            }
            else
            {
                // shortcut: records snapshotted under an older base currency are skipped rather than re-converted;
                // re-evaluate if historical FX lookup per payment date is added.
                skippedOtherBase++;
            }
        }

        PriceChangeSummary? latestChange = FindLatestChange(subscriptionId, subscriptionName, ordered);

        return new SubscriptionPriceHistoryResponse(
            subscriptionId,
            subscriptionName,
            normalizedBase,
            lifetimeSpend,
            ordered.Count,
            skippedOtherBase,
            points,
            latestChange);
    }

    public static IReadOnlyList<PriceChangeSummary> ComputeLatestChanges(IEnumerable<PaymentRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);

        List<PriceChangeSummary> changes = [];
        foreach (IGrouping<Guid, PaymentRecord> group in records.GroupBy(r => r.SubscriptionId))
        {
            List<PaymentRecord> ordered = [.. group
                .OrderBy(r => r.BillingDate)
                .ThenBy(r => r.CreatedAt)];

            string subscriptionName = ordered[0].Subscription?.Name ?? string.Empty;
            PriceChangeSummary? latest = FindLatestChange(group.Key, subscriptionName, ordered);
            if (latest is not null)
            {
                changes.Add(latest);
            }
        }

        return [.. changes
            .OrderByDescending(c => c.ChangedOn)
            .ThenBy(c => c.SubscriptionName, StringComparer.OrdinalIgnoreCase)];
    }

    private static PriceChangeSummary? FindLatestChange(
        Guid subscriptionId,
        string subscriptionName,
        List<PaymentRecord> ordered)
    {
        PriceChangeSummary? latest = null;
        for (int i = 1; i < ordered.Count; i++)
        {
            PaymentRecord prev = ordered[i - 1];
            PaymentRecord curr = ordered[i];
            string prevCurrency = prev.CurrencyOriginal.Trim().ToUpperInvariant();
            string currCurrency = curr.CurrencyOriginal.Trim().ToUpperInvariant();

            if (!string.Equals(prevCurrency, currCurrency, StringComparison.Ordinal) ||
                prev.AmountOriginal <= 0m ||
                curr.AmountOriginal == prev.AmountOriginal)
            {
                continue;
            }

            decimal percent = decimal.Round(
                (curr.AmountOriginal - prev.AmountOriginal) * 100m / prev.AmountOriginal,
                1,
                MidpointRounding.AwayFromZero);

            latest = new PriceChangeSummary(
                subscriptionId,
                subscriptionName,
                prev.AmountOriginal,
                curr.AmountOriginal,
                currCurrency,
                percent,
                curr.BillingDate);
        }

        return latest;
    }
}
