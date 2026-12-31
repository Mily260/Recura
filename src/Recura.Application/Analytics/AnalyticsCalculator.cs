using System.Globalization;
using System.Text;
using Recura.Application.Calendar;
using Recura.Application.Common;
using Recura.Application.Dashboard;
using Recura.Application.Notifications;
using Recura.Domain.Billing;
using Recura.Domain.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;

namespace Recura.Application.Analytics;

public static class AnalyticsCalculator
{
    private const string UncategorizedName = "Uncategorized";
    private const string UncategorizedColorHex = "#64748B";

    public static WhatIfResponse ComputeWhatIf(
        string baseCurrency,
        DateOnly asOfDate,
        DateOnly? exchangeRateDate,
        IReadOnlyDictionary<string, decimal> ratesPerPivot,
        string pivotCurrency,
        IEnumerable<Subscription> subscriptions,
        IEnumerable<Guid> selectedIds)
    {
        ArgumentNullException.ThrowIfNull(ratesPerPivot);
        ArgumentNullException.ThrowIfNull(subscriptions);
        ArgumentNullException.ThrowIfNull(selectedIds);

        string normalizedBase = baseCurrency.Trim().ToUpperInvariant();
        string normalizedPivot = pivotCurrency.Trim().ToUpperInvariant();
        Dictionary<string, decimal> rates = NormalizeRates(ratesPerPivot);
        HashSet<Guid> selectedSet = [.. selectedIds];
        SortedSet<string> missingCurrencies = new(StringComparer.Ordinal);

        decimal currentMonthly = 0m;
        decimal currentYearly = 0m;
        decimal savingsMonthly = 0m;
        decimal savingsYearly = 0m;
        int selectedActiveCount = 0;
        List<WhatIfSelectedItem> selectedItems = [];

        foreach (Subscription sub in subscriptions)
        {
            if (sub.DeletedAt is not null || sub.Status != SubscriptionStatus.Active)
            {
                continue;
            }

            string currency = sub.Currency.Trim().ToUpperInvariant();
            decimal effectiveAmount = sub.GetEffectiveAmount(asOfDate);
            decimal? amountBase = DashboardCalculator.TryConvertToBase(
                effectiveAmount, currency, normalizedBase, rates, normalizedPivot);

            bool isSelected = selectedSet.Contains(sub.Id);
            if (amountBase is null)
            {
                missingCurrencies.Add(currency);
                if (isSelected)
                {
                    selectedActiveCount++;
                    selectedItems.Add(new WhatIfSelectedItem(sub.Id, sub.Name, 0m, 0m, MissingRate: true));
                }

                continue;
            }

            CostSplitBreakdown split = CostSplitCalculator.Compute(effectiveAmount, amountBase.Value, sub.Shares);
            decimal monthly = CostNormalizer.ToMonthly(split.OwnerAmountBase, sub.IntervalUnit, sub.IntervalCount);
            decimal yearly = CostNormalizer.ToYearly(split.OwnerAmountBase, sub.IntervalUnit, sub.IntervalCount);
            currentMonthly += monthly;
            currentYearly += yearly;

            if (isSelected)
            {
                selectedActiveCount++;
                savingsMonthly += monthly;
                savingsYearly += yearly;
                selectedItems.Add(new WhatIfSelectedItem(sub.Id, sub.Name, monthly, yearly, MissingRate: false));
            }
        }

        selectedItems.Sort(static (a, b) =>
        {
            int byMonthly = b.MonthlyAmountBase.CompareTo(a.MonthlyAmountBase);
            return byMonthly != 0 ? byMonthly : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        });

        decimal projectedMonthly = Math.Max(0m, currentMonthly - savingsMonthly);
        decimal projectedYearly = Math.Max(0m, currentYearly - savingsYearly);
        decimal savingsPercent = currentMonthly > 0m
            ? decimal.Round(savingsMonthly * 100m / currentMonthly, 1, MidpointRounding.AwayFromZero)
            : 0m;

        return new WhatIfResponse(
            normalizedBase,
            asOfDate,
            exchangeRateDate,
            [.. missingCurrencies],
            currentMonthly,
            currentYearly,
            savingsMonthly,
            savingsYearly,
            savingsPercent,
            projectedMonthly,
            projectedYearly,
            selectedActiveCount,
            selectedItems);
    }

    public static MonthlyWrappedResponse ComputeMonthlyWrapped(
        int year,
        int month,
        string baseCurrency,
        string? timezone,
        DateOnly asOfDate,
        DateOnly? exchangeRateDate,
        IReadOnlyDictionary<string, decimal> ratesPerPivot,
        string pivotCurrency,
        IEnumerable<Subscription> subscriptions,
        IEnumerable<PaymentRecord> paymentRecords)
    {
        ArgumentNullException.ThrowIfNull(ratesPerPivot);
        ArgumentNullException.ThrowIfNull(subscriptions);
        ArgumentNullException.ThrowIfNull(paymentRecords);

        string normalizedBase = baseCurrency.Trim().ToUpperInvariant();
        string normalizedPivot = pivotCurrency.Trim().ToUpperInvariant();
        Dictionary<string, decimal> rates = NormalizeRates(ratesPerPivot);
        SortedSet<string> missingCurrencies = new(StringComparer.Ordinal);

        DateOnly firstOfMonth = new(year, month, 1);
        DateOnly lastOfMonth = new(year, month, DateTime.DaysInMonth(year, month));
        DateOnly prevMonthStart = firstOfMonth.AddMonths(-1);
        DateOnly prevMonthEnd = new(prevMonthStart.Year, prevMonthStart.Month, DateTime.DaysInMonth(prevMonthStart.Year, prevMonthStart.Month));

        List<Subscription> subList = [.. subscriptions.Where(s => s.DeletedAt == null)];
        Dictionary<Guid, Subscription> subById = subList.ToDictionary(s => s.Id);
        List<PaymentRecord> allPayments = [.. paymentRecords];

        decimal totalSpent = 0m;
        decimal previousMonthSpent = 0m;
        int paymentCount = 0;
        HashSet<(Guid, DateOnly)> recordedKeys = [];
        Dictionary<Guid, CategorySpendBucket> categoryBuckets = [];
        CategorySpendBucket? uncategorized = null;

        foreach (PaymentRecord record in allPayments)
        {
            if (record.BillingDate >= firstOfMonth && record.BillingDate <= lastOfMonth)
            {
                recordedKeys.Add((record.SubscriptionId, record.BillingDate));
                paymentCount++;
                decimal? converted = ConvertPaymentToBase(record, normalizedBase, rates, normalizedPivot, missingCurrencies);
                if (converted is decimal amount)
                {
                    totalSpent += amount;
                    AddCategorySpend(record, subById, amount, categoryBuckets, ref uncategorized);
                }
            }
            else if (record.BillingDate >= prevMonthStart && record.BillingDate <= prevMonthEnd)
            {
                decimal? converted = ConvertPaymentToBase(record, normalizedBase, rates, normalizedPivot, missingCurrencies);
                if (converted is decimal amount)
                {
                    previousMonthSpent += amount;
                }
            }
        }

        decimal projectedRemaining = 0m;
        if (year == asOfDate.Year && month == asOfDate.Month && asOfDate <= lastOfMonth)
        {
            foreach (Subscription sub in subList.Where(s => s.Status == SubscriptionStatus.Active))
            {
                string currency = sub.Currency.Trim().ToUpperInvariant();
                foreach (DateOnly occurrence in BillingDateCalculator.GetOccurrencesInRange(
                    sub.BillingAnchorDate, sub.IntervalUnit, sub.IntervalCount, asOfDate, lastOfMonth))
                {
                    if (recordedKeys.Contains((sub.Id, occurrence)))
                    {
                        continue;
                    }

                    decimal? converted = DashboardCalculator.TryConvertToBase(
                        sub.GetEffectiveAmount(occurrence), currency, normalizedBase, rates, normalizedPivot);
                    if (converted is decimal amount)
                    {
                        projectedRemaining += amount;
                    }
                    else
                    {
                        missingCurrencies.Add(currency);
                    }
                }
            }
        }

        decimal? deltaPercent = ComputeDeltaPercent(totalSpent, previousMonthSpent);
        List<WrappedCategoryItem> categories = BuildCategoryItems(categoryBuckets, uncategorized, totalSpent);
        List<WrappedPriceIncreaseItem> priceIncreases = ComputePriceIncreasesInRange(allPayments, subById, firstOfMonth, lastOfMonth);

        // Cancelled savings in this month from services cancelled in this year up through this month.
        decimal cancelledSavings = 0m;
        List<WrappedCancelledServiceItem> cancelledServices = [];
        TimeZoneInfo tz = ResolveTimeZone(timezone);

        foreach (Subscription sub in subList.Where(s => s.Status == SubscriptionStatus.Cancelled))
        {
            DateOnly cancelledOn = ToLocalDate(sub.CancelledAt ?? sub.UpdatedAt, tz);
            if (cancelledOn.Year != year || cancelledOn > lastOfMonth)
            {
                continue;
            }

            string currency = sub.Currency.Trim().ToUpperInvariant();
            decimal? amountBase = DashboardCalculator.TryConvertToBase(
                sub.GetEffectiveAmount(cancelledOn), currency, normalizedBase, rates, normalizedPivot);
            if (amountBase is null)
            {
                missingCurrencies.Add(currency);
                continue;
            }

            decimal monthly = CostNormalizer.ToMonthly(amountBase.Value, sub.IntervalUnit, sub.IntervalCount);
            decimal yearly = CostNormalizer.ToYearly(amountBase.Value, sub.IntervalUnit, sub.IntervalCount);
            cancelledSavings += monthly;
            cancelledServices.Add(new WrappedCancelledServiceItem(sub.Id, sub.Name, monthly, yearly, cancelledOn));
        }

        cancelledServices.Sort(static (a, b) => b.SavedAmountInPeriod.CompareTo(a.SavedAmountInPeriod));

        (int underReviewCount, decimal underReviewMonthly, _) = ComputeUnderReviewStats(
            subList, asOfDate, normalizedBase, rates, normalizedPivot, missingCurrencies);

        int activeCount = subList.Count(s => s.Status == SubscriptionStatus.Active);

        return new MonthlyWrappedResponse(
            year,
            month,
            normalizedBase,
            exchangeRateDate,
            [.. missingCurrencies],
            totalSpent,
            projectedRemaining,
            previousMonthSpent,
            deltaPercent,
            paymentCount,
            activeCount,
            categories,
            priceIncreases,
            cancelledSavings,
            cancelledServices,
            underReviewCount,
            underReviewMonthly);
    }

    public static YearlyWrappedResponse ComputeYearlyWrapped(
        int year,
        string baseCurrency,
        string? timezone,
        DateOnly asOfDate,
        DateOnly? exchangeRateDate,
        IReadOnlyDictionary<string, decimal> ratesPerPivot,
        string pivotCurrency,
        IEnumerable<Subscription> subscriptions,
        IEnumerable<PaymentRecord> paymentRecords)
    {
        ArgumentNullException.ThrowIfNull(ratesPerPivot);
        ArgumentNullException.ThrowIfNull(subscriptions);
        ArgumentNullException.ThrowIfNull(paymentRecords);

        string normalizedBase = baseCurrency.Trim().ToUpperInvariant();
        string normalizedPivot = pivotCurrency.Trim().ToUpperInvariant();
        Dictionary<string, decimal> rates = NormalizeRates(ratesPerPivot);
        SortedSet<string> missingCurrencies = new(StringComparer.Ordinal);

        DateOnly yearStart = new(year, 1, 1);
        DateOnly yearEnd = new(year, 12, 31);
        DateOnly prevYearStart = new(year - 1, 1, 1);
        DateOnly prevYearEnd = new(year - 1, 12, 31);

        List<Subscription> subList = [.. subscriptions.Where(s => s.DeletedAt == null)];
        Dictionary<Guid, Subscription> subById = subList.ToDictionary(s => s.Id);
        List<PaymentRecord> allPayments = [.. paymentRecords];

        decimal totalSpent = 0m;
        decimal previousYearSpent = 0m;
        int paymentCount = 0;
        decimal[] monthlyTotals = new decimal[12];
        int[] monthlyCounts = new int[12];
        Dictionary<Guid, CategorySpendBucket> categoryBuckets = [];
        CategorySpendBucket? uncategorized = null;

        foreach (PaymentRecord record in allPayments)
        {
            if (record.BillingDate >= yearStart && record.BillingDate <= yearEnd)
            {
                paymentCount++;
                int monthIdx = record.BillingDate.Month - 1;
                monthlyCounts[monthIdx]++;
                decimal? converted = ConvertPaymentToBase(record, normalizedBase, rates, normalizedPivot, missingCurrencies);
                if (converted is decimal amount)
                {
                    totalSpent += amount;
                    monthlyTotals[monthIdx] += amount;
                    AddCategorySpend(record, subById, amount, categoryBuckets, ref uncategorized);
                }
            }
            else if (record.BillingDate >= prevYearStart && record.BillingDate <= prevYearEnd)
            {
                decimal? converted = ConvertPaymentToBase(record, normalizedBase, rates, normalizedPivot, missingCurrencies);
                if (converted is decimal amount)
                {
                    previousYearSpent += amount;
                }
            }
        }

        decimal maxPastMonth = monthlyTotals.Length > 0 ? monthlyTotals.Max() : 0m;
        string? heaviestPastMonth = null;
        List<WrappedMonthLoadItem> monthlySeries = new(12);
        for (int i = 0; i < 12; i++)
        {
            string label = $"{year:D4}-{i + 1:D2}";
            bool isHeaviest = maxPastMonth > 0m && monthlyTotals[i] == maxPastMonth;
            if (isHeaviest && heaviestPastMonth is null)
            {
                heaviestPastMonth = label;
            }

            monthlySeries.Add(new WrappedMonthLoadItem(label, monthlyTotals[i], monthlyCounts[i], isHeaviest));
        }

        int divisorMonths = year == asOfDate.Year ? Math.Clamp(asOfDate.Month, 1, 12) : 12;
        decimal averageMonthly = decimal.Round(totalSpent / divisorMonths, 2, MidpointRounding.AwayFromZero);
        decimal? deltaPercent = ComputeDeltaPercent(totalSpent, previousYearSpent);

        List<WrappedCategoryItem> categories = BuildCategoryItems(categoryBuckets, uncategorized, totalSpent);
        List<WrappedPriceIncreaseItem> priceIncreases = ComputePriceIncreasesInRange(allPayments, subById, yearStart, yearEnd);

        // Cancelled savings in year: count exact avoided occurrences from day after cancellation through Dec 31.
        decimal cancelledSavingsInYear = 0m;
        decimal cancelledAnnualizedSavings = 0m;
        List<WrappedCancelledServiceItem> cancelledServices = [];
        TimeZoneInfo tz = ResolveTimeZone(timezone);

        foreach (Subscription sub in subList.Where(s => s.Status == SubscriptionStatus.Cancelled))
        {
            DateOnly cancelledOn = ToLocalDate(sub.CancelledAt ?? sub.UpdatedAt, tz);
            if (cancelledOn.Year != year)
            {
                continue;
            }

            string currency = sub.Currency.Trim().ToUpperInvariant();
            decimal? amountBase = DashboardCalculator.TryConvertToBase(
                sub.GetEffectiveAmount(cancelledOn), currency, normalizedBase, rates, normalizedPivot);
            if (amountBase is null)
            {
                missingCurrencies.Add(currency);
                continue;
            }

            decimal annualized = CostNormalizer.ToYearly(amountBase.Value, sub.IntervalUnit, sub.IntervalCount);
            decimal savedInYear = 0m;
            if (cancelledOn < yearEnd)
            {
                IReadOnlyList<DateOnly> avoidedDates = BillingDateCalculator.GetOccurrencesInRange(
                    sub.BillingAnchorDate,
                    sub.IntervalUnit,
                    sub.IntervalCount,
                    cancelledOn.AddDays(1),
                    yearEnd);
                foreach (DateOnly avoided in avoidedDates)
                {
                    decimal? occBase = DashboardCalculator.TryConvertToBase(
                        sub.GetEffectiveAmount(avoided), currency, normalizedBase, rates, normalizedPivot);
                    if (occBase is decimal occAmount)
                    {
                        savedInYear += occAmount;
                    }
                }
            }

            cancelledSavingsInYear += savedInYear;
            cancelledAnnualizedSavings += annualized;
            cancelledServices.Add(new WrappedCancelledServiceItem(sub.Id, sub.Name, savedInYear, annualized, cancelledOn));
        }

        cancelledServices.Sort(static (a, b) =>
        {
            int bySaved = b.SavedAmountInPeriod.CompareTo(a.SavedAmountInPeriod);
            return bySaved != 0 ? bySaved : b.AnnualizedSavings.CompareTo(a.AnnualizedSavings);
        });

        // Upcoming year heaviest months heatmap (year + 1) using CalendarCalculator projection.
        int upcomingYear = year + 1;
        DateOnly upcomingStart = new(upcomingYear, 1, 1);
        DateOnly upcomingEnd = new(upcomingYear, 12, 31);
        (IReadOnlyList<CalendarItem> upcomingItems, IReadOnlyList<string> upcomingMissing) = CalendarCalculator.Compute(
            normalizedBase,
            upcomingStart,
            rates,
            normalizedPivot,
            subList,
            [],
            upcomingStart,
            upcomingEnd);

        foreach (string missing in upcomingMissing)
        {
            missingCurrencies.Add(missing);
        }

        decimal[] upcomingTotals = new decimal[12];
        int[] upcomingCounts = new int[12];
        foreach (CalendarItem item in upcomingItems)
        {
            int monthIdx = item.Date.Month - 1;
            upcomingCounts[monthIdx]++;
            if (item.AmountBase is decimal amt)
            {
                upcomingTotals[monthIdx] += amt;
            }
        }

        decimal maxUpcoming = upcomingTotals.Length > 0 ? upcomingTotals.Max() : 0m;
        string? heaviestUpcomingMonth = null;
        List<WrappedMonthLoadItem> upcomingHeatmap = new(12);
        for (int i = 0; i < 12; i++)
        {
            string label = $"{upcomingYear:D4}-{i + 1:D2}";
            bool isHeaviest = maxUpcoming > 0m && upcomingTotals[i] == maxUpcoming;
            if (isHeaviest && heaviestUpcomingMonth is null)
            {
                heaviestUpcomingMonth = label;
            }

            upcomingHeatmap.Add(new WrappedMonthLoadItem(label, upcomingTotals[i], upcomingCounts[i], isHeaviest));
        }

        (int underReviewCount, _, decimal underReviewYearly) = ComputeUnderReviewStats(
            subList, asOfDate, normalizedBase, rates, normalizedPivot, missingCurrencies);

        int activeCount = subList.Count(s => s.Status == SubscriptionStatus.Active);

        return new YearlyWrappedResponse(
            year,
            normalizedBase,
            exchangeRateDate,
            [.. missingCurrencies],
            totalSpent,
            previousYearSpent,
            deltaPercent,
            averageMonthly,
            heaviestPastMonth,
            maxPastMonth,
            paymentCount,
            activeCount,
            monthlySeries,
            categories,
            priceIncreases,
            cancelledSavingsInYear,
            cancelledAnnualizedSavings,
            cancelledServices,
            upcomingYear,
            heaviestUpcomingMonth,
            maxUpcoming,
            upcomingHeatmap,
            underReviewCount,
            underReviewYearly);
    }

    public static NotificationPayload BuildMonthlyWrappedNotification(
        MonthlyWrappedResponse report,
        string locale)
    {
        ArgumentNullException.ThrowIfNull(report);

        bool polish = string.Equals(locale, "pl", StringComparison.OrdinalIgnoreCase);
        string period = $"{report.Year:D4}-{report.Month:D2}";
        string title = polish
            ? $"Recura Wrapped — podsumowanie {period}"
            : $"Recura Wrapped — {period} summary";

        StringBuilder sb = new();
        if (polish)
        {
            sb.Append(CultureInfo.InvariantCulture, $"Wydatki: {report.TotalSpent:0.00} {report.BaseCurrency} ({report.PaymentCount} płatności).");
            if (report.CancelledSavingsThisMonth > 0m)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\nZaoszczędzono na anulowanych: {report.CancelledSavingsThisMonth:0.00} {report.BaseCurrency}.");
            }

            if (report.PriceIncreases.Count > 0)
            {
                WrappedPriceIncreaseItem top = report.PriceIncreases[0];
                sb.Append(CultureInfo.InvariantCulture, $"\nPodwyżka: {top.SubscriptionName} (+{top.PercentChange:0.0}%).");
            }

            if (report.UnderReviewCount > 0)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\nDo rozważenia: {report.UnderReviewCount} usług ({report.UnderReviewMonthlyPotential:0.00} {report.BaseCurrency}/mies.).");
            }
        }
        else
        {
            sb.Append(CultureInfo.InvariantCulture, $"Total spent: {report.TotalSpent:0.00} {report.BaseCurrency} ({report.PaymentCount} payments).");
            if (report.CancelledSavingsThisMonth > 0m)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\nSaved from cancellations: {report.CancelledSavingsThisMonth:0.00} {report.BaseCurrency}.");
            }

            if (report.PriceIncreases.Count > 0)
            {
                WrappedPriceIncreaseItem top = report.PriceIncreases[0];
                sb.Append(CultureInfo.InvariantCulture, $"\nPrice increase: {top.SubscriptionName} (+{top.PercentChange:0.0}%).");
            }

            if (report.UnderReviewCount > 0)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\nUnder review: {report.UnderReviewCount} service(s) ({report.UnderReviewMonthlyPotential:0.00} {report.BaseCurrency}/mo).");
            }
        }

        return new NotificationPayload(
            NotificationKind.MonthlySummary,
            title,
            sb.ToString(),
            new DateOnly(report.Year, report.Month, 1),
            Amount: report.TotalSpent,
            Currency: report.BaseCurrency);
    }

    public static NotificationPayload BuildYearlyWrappedNotification(
        YearlyWrappedResponse report,
        string locale)
    {
        ArgumentNullException.ThrowIfNull(report);

        bool polish = string.Equals(locale, "pl", StringComparison.OrdinalIgnoreCase);
        string title = polish
            ? $"Recura Wrapped {report.Year}"
            : $"Recura Wrapped {report.Year}";

        StringBuilder sb = new();
        if (polish)
        {
            sb.Append(CultureInfo.InvariantCulture, $"Łączne wydatki w {report.Year}: {report.TotalSpent:0.00} {report.BaseCurrency} (śr. {report.AverageMonthlySpend:0.00}/mies.).");
            if (report.CancelledSavingsInYear > 0m)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\nZaoszczędzono na anulowanych: {report.CancelledSavingsInYear:0.00} {report.BaseCurrency} (rocznie {report.CancelledAnnualizedSavings:0.00}).");
            }

            if (report.TopPriceIncreases.Count > 0)
            {
                WrappedPriceIncreaseItem top = report.TopPriceIncreases[0];
                sb.Append(CultureInfo.InvariantCulture, $"\nNajwiększa podwyżka: {top.SubscriptionName} (+{top.PercentChange:0.0}%).");
            }

            if (report.HeaviestUpcomingMonth is not null)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\nNajcięższy miesiąc w {report.UpcomingYear}: {report.HeaviestUpcomingMonth} ({report.HeaviestUpcomingMonthAmount:0.00} {report.BaseCurrency}).");
            }
        }
        else
        {
            sb.Append(CultureInfo.InvariantCulture, $"Total spent in {report.Year}: {report.TotalSpent:0.00} {report.BaseCurrency} (avg {report.AverageMonthlySpend:0.00}/mo).");
            if (report.CancelledSavingsInYear > 0m)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\nSaved from cancellations: {report.CancelledSavingsInYear:0.00} {report.BaseCurrency} ({report.CancelledAnnualizedSavings:0.00}/yr).");
            }

            if (report.TopPriceIncreases.Count > 0)
            {
                WrappedPriceIncreaseItem top = report.TopPriceIncreases[0];
                sb.Append(CultureInfo.InvariantCulture, $"\nBiggest price hike: {top.SubscriptionName} (+{top.PercentChange:0.0}%).");
            }

            if (report.HeaviestUpcomingMonth is not null)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\nHeaviest month in {report.UpcomingYear}: {report.HeaviestUpcomingMonth} ({report.HeaviestUpcomingMonthAmount:0.00} {report.BaseCurrency}).");
            }
        }

        return new NotificationPayload(
            NotificationKind.YearlySummary,
            title,
            sb.ToString(),
            new DateOnly(report.Year, 12, 31),
            Amount: report.TotalSpent,
            Currency: report.BaseCurrency);
    }

    private static Dictionary<string, decimal> NormalizeRates(IReadOnlyDictionary<string, decimal> ratesPerPivot)
    {
        Dictionary<string, decimal> rates = new(ratesPerPivot.Count, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, decimal> entry in ratesPerPivot)
        {
            if (entry.Value > 0m)
            {
                rates[entry.Key.Trim().ToUpperInvariant()] = entry.Value;
            }
        }

        return rates;
    }

    private static decimal? ConvertPaymentToBase(
        PaymentRecord record,
        string normalizedBase,
        Dictionary<string, decimal> rates,
        string normalizedPivot,
        SortedSet<string> missingCurrencies)
    {
        if (string.Equals(record.CurrencyBase.Trim(), normalizedBase, StringComparison.OrdinalIgnoreCase))
        {
            return record.GetNetAmountBase();
        }

        string originalCurrency = record.CurrencyOriginal.Trim().ToUpperInvariant();
        decimal? converted = DashboardCalculator.TryConvertToBase(
            record.AmountOriginal, originalCurrency, normalizedBase, rates, normalizedPivot);
        if (converted is null)
        {
            missingCurrencies.Add(originalCurrency);
            return null;
        }

        return record.IsRefunded
            ? Math.Max(0m, converted.Value - (record.RefundedAmountBase ?? converted.Value))
            : converted.Value;
    }

    private static void AddCategorySpend(
        PaymentRecord record,
        Dictionary<Guid, Subscription> subById,
        decimal amount,
        Dictionary<Guid, CategorySpendBucket> buckets,
        ref CategorySpendBucket? uncategorized)
    {
        Category? category = subById.TryGetValue(record.SubscriptionId, out Subscription? sub) && sub.Category is { DeletedAt: null } c
            ? c
            : null;

        if (category is null)
        {
            uncategorized ??= new CategorySpendBucket(null, UncategorizedName, UncategorizedColorHex);
            uncategorized.Add(amount);
            return;
        }

        if (!buckets.TryGetValue(category.Id, out CategorySpendBucket? bucket))
        {
            bucket = new CategorySpendBucket(category.Id, category.Name, category.ColorHex);
            buckets[category.Id] = bucket;
        }

        bucket.Add(amount);
    }

    private static List<WrappedCategoryItem> BuildCategoryItems(
        Dictionary<Guid, CategorySpendBucket> buckets,
        CategorySpendBucket? uncategorized,
        decimal totalSpent)
    {
        List<CategorySpendBucket> all = [.. buckets.Values];
        if (uncategorized is not null)
        {
            all.Add(uncategorized);
        }

        return [.. all
            .Select(b => new WrappedCategoryItem(
                b.CategoryId,
                b.CategoryName,
                b.ColorHex,
                b.Amount,
                totalSpent > 0m ? decimal.Round(b.Amount * 100m / totalSpent, 1, MidpointRounding.AwayFromZero) : 0m,
                b.PaymentCount))
            .OrderByDescending(i => i.Amount)
            .ThenBy(i => i.CategoryName, StringComparer.OrdinalIgnoreCase)];
    }

    private static List<WrappedPriceIncreaseItem> ComputePriceIncreasesInRange(
        List<PaymentRecord> allPayments,
        Dictionary<Guid, Subscription> subById,
        DateOnly startInclusive,
        DateOnly endInclusive)
    {
        List<WrappedPriceIncreaseItem> increases = [];

        foreach (IGrouping<Guid, PaymentRecord> group in allPayments.GroupBy(p => p.SubscriptionId))
        {
            List<PaymentRecord> ordered = [.. group
                .OrderBy(p => p.BillingDate)
                .ThenBy(p => p.CreatedAt)];

            string subName = subById.TryGetValue(group.Key, out Subscription? sub)
                ? sub.Name
                : ordered[0].Subscription?.Name ?? string.Empty;

            for (int i = 1; i < ordered.Count; i++)
            {
                PaymentRecord prev = ordered[i - 1];
                PaymentRecord curr = ordered[i];
                if (curr.BillingDate < startInclusive || curr.BillingDate > endInclusive)
                {
                    continue;
                }

                string prevCur = prev.CurrencyOriginal.Trim().ToUpperInvariant();
                string currCur = curr.CurrencyOriginal.Trim().ToUpperInvariant();
                if (!string.Equals(prevCur, currCur, StringComparison.Ordinal) ||
                    prev.AmountOriginal <= 0m ||
                    curr.AmountOriginal <= prev.AmountOriginal)
                {
                    continue;
                }

                decimal pct = decimal.Round(
                    (curr.AmountOriginal - prev.AmountOriginal) * 100m / prev.AmountOriginal,
                    1,
                    MidpointRounding.AwayFromZero);

                increases.Add(new WrappedPriceIncreaseItem(
                    group.Key,
                    subName,
                    prev.AmountOriginal,
                    curr.AmountOriginal,
                    currCur,
                    pct,
                    curr.BillingDate));
            }
        }

        return [.. increases
            .OrderByDescending(i => i.PercentChange)
            .ThenByDescending(i => i.ChangedOn)
            .ThenBy(i => i.SubscriptionName, StringComparer.OrdinalIgnoreCase)];
    }

    private static (int Count, decimal MonthlyPotential, decimal YearlyPotential) ComputeUnderReviewStats(
        List<Subscription> subscriptions,
        DateOnly asOfDate,
        string normalizedBase,
        Dictionary<string, decimal> rates,
        string normalizedPivot,
        SortedSet<string> missingCurrencies)
    {
        int count = 0;
        decimal monthlyTotal = 0m;
        decimal yearlyTotal = 0m;

        foreach (Subscription sub in subscriptions)
        {
            if (!sub.IsUnderReview || (sub.Status != SubscriptionStatus.Active && sub.Status != SubscriptionStatus.Trial))
            {
                continue;
            }

            count++;
            string currency = sub.Currency.Trim().ToUpperInvariant();
            decimal? amountBase = DashboardCalculator.TryConvertToBase(
                sub.GetEffectiveAmount(asOfDate), currency, normalizedBase, rates, normalizedPivot);
            if (amountBase is null)
            {
                missingCurrencies.Add(currency);
                continue;
            }

            monthlyTotal += CostNormalizer.ToMonthly(amountBase.Value, sub.IntervalUnit, sub.IntervalCount);
            yearlyTotal += CostNormalizer.ToYearly(amountBase.Value, sub.IntervalUnit, sub.IntervalCount);
        }

        return (count, monthlyTotal, yearlyTotal);
    }

    private static decimal? ComputeDeltaPercent(decimal current, decimal previous)
    {
        if (previous <= 0m)
        {
            return null;
        }

        return decimal.Round((current - previous) * 100m / previous, 1, MidpointRounding.AwayFromZero);
    }

    private static TimeZoneInfo ResolveTimeZone(string? timezoneId)
    {
        if (!string.IsNullOrWhiteSpace(timezoneId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(timezoneId.Trim(), out TimeZoneInfo? tz))
        {
            return tz;
        }

        return TimeZoneInfo.Utc;
    }

    private static DateOnly ToLocalDate(DateTimeOffset utcTimestamp, TimeZoneInfo tz) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcTimestamp, tz).DateTime);

    private sealed class CategorySpendBucket(Guid? categoryId, string categoryName, string colorHex)
    {
        public Guid? CategoryId { get; } = categoryId;
        public string CategoryName { get; } = categoryName;
        public string ColorHex { get; } = colorHex;
        public decimal Amount { get; private set; }
        public int PaymentCount { get; private set; }

        public void Add(decimal amount)
        {
            Amount += amount;
            PaymentCount++;
        }
    }
}
