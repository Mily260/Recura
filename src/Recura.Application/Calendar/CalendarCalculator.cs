using Recura.Application.Dashboard;
using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;

namespace Recura.Application.Calendar;

public static class CalendarCalculator
{
    /// <summary>
    /// Builds calendar items for <paramref name="from"/>..<paramref name="to"/>: recorded payments (immutable history)
    /// plus projected occurrences from <paramref name="asOfDate"/> onwards. Payments must have <c>Subscription</c> loaded.
    /// </summary>
    public static (IReadOnlyList<CalendarItem> Items, IReadOnlyList<string> MissingCurrencies) Compute(
        string baseCurrency,
        DateOnly asOfDate,
        IReadOnlyDictionary<string, decimal> ratesPerPivot,
        string pivotCurrency,
        IEnumerable<Subscription> subscriptions,
        IEnumerable<PaymentRecord> payments,
        DateOnly from,
        DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(ratesPerPivot);
        ArgumentNullException.ThrowIfNull(subscriptions);
        ArgumentNullException.ThrowIfNull(payments);

        string normalizedBase = baseCurrency.Trim().ToUpperInvariant();
        string normalizedPivot = pivotCurrency.Trim().ToUpperInvariant();
        Dictionary<string, decimal> rates = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, decimal> entry in ratesPerPivot)
        {
            if (entry.Value > 0m)
            {
                rates[entry.Key.Trim().ToUpperInvariant()] = entry.Value;
            }
        }

        SortedSet<string> missing = new(StringComparer.Ordinal);
        List<CalendarItem> items = [];
        HashSet<(Guid, DateOnly)> recorded = [];

        foreach (PaymentRecord payment in payments)
        {
            if (payment.BillingDate < from || payment.BillingDate > to)
            {
                continue;
            }

            recorded.Add((payment.SubscriptionId, payment.BillingDate));
            string currency = payment.CurrencyOriginal.Trim().ToUpperInvariant();
            decimal? amountBase = string.Equals(payment.CurrencyBase.Trim(), normalizedBase, StringComparison.OrdinalIgnoreCase)
                ? payment.GetNetAmountBase()
                : DashboardCalculator.TryConvertToBase(payment.AmountOriginal, currency, normalizedBase, rates, normalizedPivot);
            AddItem(items, missing, payment.SubscriptionId, payment.Subscription.Name, payment.Subscription.Icon,
                payment.BillingDate, payment.AmountOriginal, currency, amountBase, CalendarItemKind.Paid);
        }

        DateOnly projectedFrom = from > asOfDate ? from : asOfDate;
        foreach (Subscription sub in subscriptions)
        {
            if (sub.DeletedAt is not null)
            {
                continue;
            }

            string currency = sub.Currency.Trim().ToUpperInvariant();

            if (sub.Status == SubscriptionStatus.Active && projectedFrom <= to)
            {
                foreach (DateOnly date in BillingDateCalculator.GetOccurrencesInRange(
                    sub.BillingAnchorDate, sub.IntervalUnit, sub.IntervalCount, projectedFrom, to))
                {
                    if (!recorded.Contains((sub.Id, date)))
                    {
                        decimal effectiveAmount = sub.GetEffectiveAmount(date);
                        decimal? amountBase = DashboardCalculator.TryConvertToBase(effectiveAmount, currency, normalizedBase, rates, normalizedPivot);
                        AddItem(items, missing, sub.Id, sub.Name, sub.Icon, date, effectiveAmount, currency, amountBase, CalendarItemKind.Upcoming);
                    }
                }
            }
            else if (sub.Status == SubscriptionStatus.Trial)
            {
                // shortcut: a trial yields one charge on TrialEndDate; later cycles appear once the worker converts it to Active.
                DateOnly? trialDue = sub.TrialEndDate;
                if (trialDue is DateOnly due && due >= projectedFrom && due <= to && !recorded.Contains((sub.Id, due)))
                {
                    decimal effectiveAmount = sub.GetEffectiveAmount(due);
                    decimal? amountBase = DashboardCalculator.TryConvertToBase(effectiveAmount, currency, normalizedBase, rates, normalizedPivot);
                    AddItem(items, missing, sub.Id, sub.Name, sub.Icon, due, effectiveAmount, currency, amountBase, CalendarItemKind.TrialEnd);
                }
            }
        }

        items.Sort(static (a, b) =>
        {
            int byDate = a.Date.CompareTo(b.Date);
            return byDate != 0 ? byDate : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        });
        return (items, [.. missing]);
    }

    public static IReadOnlyList<ForecastMonth> GroupByMonth(IEnumerable<CalendarItem> items, DateOnly firstMonth, int months)
    {
        ArgumentNullException.ThrowIfNull(items);

        decimal[] totals = new decimal[months];
        foreach (CalendarItem item in items)
        {
            int index = ((item.Date.Year - firstMonth.Year) * 12) + item.Date.Month - firstMonth.Month;
            if (index >= 0 && index < months && item.AmountBase is decimal amount)
            {
                totals[index] += amount;
            }
        }

        return [.. Enumerable.Range(0, months).Select(i =>
        {
            DateOnly month = firstMonth.AddMonths(i);
            return new ForecastMonth($"{month.Year:D4}-{month.Month:D2}", totals[i]);
        })];
    }

    private static void AddItem(
        List<CalendarItem> items,
        SortedSet<string> missing,
        Guid subscriptionId,
        string name,
        string? icon,
        DateOnly date,
        decimal amountOriginal,
        string currency,
        decimal? amountBase,
        CalendarItemKind kind)
    {
        if (amountBase is null)
        {
            missing.Add(currency);
        }

        items.Add(new CalendarItem(subscriptionId, name, icon, date, amountOriginal, currency, amountBase, kind));
    }
}
