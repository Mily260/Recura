using Recura.Application.Budgets;
using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;

namespace Recura.Application.Dashboard;

public static class DashboardCalculator
{
    private const string UncategorizedName = "Uncategorized";
    private const string UncategorizedColorHex = "#64748B";

    public static DashboardResponse Compute(
        string baseCurrency,
        DateOnly asOfDate,
        DateOnly? exchangeRateDate,
        IReadOnlyDictionary<string, decimal> ratesPerPivot,
        string pivotCurrency,
        IEnumerable<Subscription> subscriptions,
        IEnumerable<PaymentRecord>? currentMonthPayments = null,
        decimal? overallMonthlyBudgetLimit = null,
        IEnumerable<Category>? categories = null,
        decimal pendingSettlementsTotal = 0m,
        int pendingSettlementsCount = 0)
    {
        ArgumentNullException.ThrowIfNull(ratesPerPivot);
        ArgumentNullException.ThrowIfNull(subscriptions);

        string normalizedBase = baseCurrency.Trim().ToUpperInvariant();
        string normalizedPivot = pivotCurrency.Trim().ToUpperInvariant();

        Dictionary<string, decimal> rates = NormalizeRates(ratesPerPivot);

        DateOnly firstOfMonth = new(asOfDate.Year, asOfDate.Month, 1);
        DateOnly lastOfMonth = new(asOfDate.Year, asOfDate.Month, DateTime.DaysInMonth(asOfDate.Year, asOfDate.Month));

        SortedSet<string> missingCurrencies = new(StringComparer.Ordinal);
        HashSet<(Guid SubscriptionId, DateOnly BillingDate)> recordedPayments = [];
        decimal currentMonthSpent = 0m;
        if (currentMonthPayments is not null)
        {
            foreach (PaymentRecord payment in currentMonthPayments)
            {
                if (payment.BillingDate >= firstOfMonth && payment.BillingDate <= lastOfMonth)
                {
                    recordedPayments.Add((payment.SubscriptionId, payment.BillingDate));
                    if (string.Equals(payment.CurrencyBase.Trim(), normalizedBase, StringComparison.OrdinalIgnoreCase))
                    {
                        currentMonthSpent += payment.GetNetAmountBase();
                    }
                    else
                    {
                        string originalCurrency = payment.CurrencyOriginal.Trim().ToUpperInvariant();
                        decimal? converted = TryConvertToBase(payment.AmountOriginal, originalCurrency, normalizedBase, rates, normalizedPivot);
                        if (converted is not null)
                        {
                            currentMonthSpent += ComputeProportionalNetBase(payment, converted.Value);
                        }
                        else
                        {
                            missingCurrencies.Add(originalCurrency);
                        }
                    }
                }
            }
        }

        Dictionary<Guid, CategoryAccumulator> categoryBuckets = [];
        CategoryAccumulator? uncategorizedBucket = null;
        List<UpcomingPaymentItem> upcoming7Days = [];
        List<UpcomingPaymentItem> upcoming30Days = [];
        List<UpcomingContractDeadlineItem> upcomingContracts = [];

        decimal normalizedMonthlyTotal = 0m;
        decimal normalizedYearlyTotal = 0m;
        decimal ownerNormalizedMonthlyTotal = 0m;
        decimal ownerNormalizedYearlyTotal = 0m;
        bool hasSharedSubscriptions = false;
        decimal currentMonthRemaining = 0m;
        int activeCount = 0;
        int trialCount = 0;
        int underReviewCount = 0;
        decimal underReviewMonthlyTotal = 0m;

        List<Subscription> subscriptionList = [.. subscriptions];

        foreach (Subscription sub in subscriptionList)
        {
            if (sub.DeletedAt is not null ||
                (sub.Status != SubscriptionStatus.Active && sub.Status != SubscriptionStatus.Trial))
            {
                continue;
            }

            string currency = sub.Currency.Trim().ToUpperInvariant();
            DateOnly nextBillingDate = BillingDateCalculator.GetNextBillingDate(
                sub.BillingAnchorDate,
                sub.IntervalUnit,
                sub.IntervalCount,
                asOfDate);

            decimal currentAmount = sub.GetEffectiveAmount(asOfDate);
            decimal? amountBase = TryConvertToBase(currentAmount, currency, normalizedBase, rates, normalizedPivot);
            bool isShared = sub.Shares.Any(sh => sh.IsActive);
            if (isShared)
            {
                hasSharedSubscriptions = true;
            }

            CostSplitBreakdown? split = amountBase is decimal baseVal
                ? CostSplitCalculator.Compute(currentAmount, baseVal, sub.Shares)
                : null;

            if (sub.IsUnderReview)
            {
                underReviewCount++;
                if (split is not null)
                {
                    underReviewMonthlyTotal += CostNormalizer.ToMonthly(split.OwnerAmountBase, sub.IntervalUnit, sub.IntervalCount);
                }
            }

            if (sub.Status == SubscriptionStatus.Active)
            {
                activeCount++;

                if (sub.GetCancellationDeadline() is DateOnly deadline && sub.ContractEndDate is DateOnly contractEnd)
                {
                    int daysUntilDeadline = deadline.DayNumber - asOfDate.DayNumber;
                    if (daysUntilDeadline is >= 0 and <= 60)
                    {
                        upcomingContracts.Add(new UpcomingContractDeadlineItem(
                            sub.Id,
                            sub.Name,
                            sub.Icon,
                            contractEnd,
                            deadline,
                            daysUntilDeadline,
                            sub.NoticePeriodDays ?? 0,
                            sub.AutoRenewMonths));
                    }
                }

                if (amountBase is null || split is null)
                {
                    missingCurrencies.Add(currency);
                }
                else
                {
                    decimal monthly = CostNormalizer.ToMonthly(amountBase.Value, sub.IntervalUnit, sub.IntervalCount);
                    decimal yearly = CostNormalizer.ToYearly(amountBase.Value, sub.IntervalUnit, sub.IntervalCount);
                    decimal ownerMonthly = CostNormalizer.ToMonthly(split.OwnerAmountBase, sub.IntervalUnit, sub.IntervalCount);
                    decimal ownerYearly = CostNormalizer.ToYearly(split.OwnerAmountBase, sub.IntervalUnit, sub.IntervalCount);
                    normalizedMonthlyTotal += monthly;
                    normalizedYearlyTotal += yearly;
                    ownerNormalizedMonthlyTotal += ownerMonthly;
                    ownerNormalizedYearlyTotal += ownerYearly;

                    if (asOfDate <= lastOfMonth)
                    {
                        IReadOnlyList<DateOnly> remainingOccurrences = BillingDateCalculator.GetOccurrencesInRange(
                            sub.BillingAnchorDate,
                            sub.IntervalUnit,
                            sub.IntervalCount,
                            asOfDate,
                            lastOfMonth);

                        foreach (DateOnly occurrence in remainingOccurrences)
                        {
                            if (!recordedPayments.Contains((sub.Id, occurrence)))
                            {
                                decimal occurrenceAmount = sub.GetEffectiveAmount(occurrence);
                                decimal? occurrenceBase = TryConvertToBase(occurrenceAmount, currency, normalizedBase, rates, normalizedPivot);
                                if (occurrenceBase is not null)
                                {
                                    currentMonthRemaining += occurrenceBase.Value;
                                }
                            }
                        }
                    }

                    Category? activeCategory = sub.Category is { DeletedAt: null } ? sub.Category : null;
                    if (activeCategory is null)
                    {
                        uncategorizedBucket ??= new CategoryAccumulator(null, UncategorizedName, UncategorizedColorHex);
                        uncategorizedBucket.Add(monthly, yearly);
                    }
                    else
                    {
                        if (!categoryBuckets.TryGetValue(activeCategory.Id, out CategoryAccumulator? bucket))
                        {
                            bucket = new CategoryAccumulator(activeCategory.Id, activeCategory.Name, activeCategory.ColorHex);
                            categoryBuckets[activeCategory.Id] = bucket;
                        }

                        bucket.Add(monthly, yearly);
                    }
                }

                decimal upcomingAmount = sub.GetEffectiveAmount(nextBillingDate);
                decimal? upcomingBase = TryConvertToBase(upcomingAmount, currency, normalizedBase, rates, normalizedPivot);
                AddUpcomingIfInWindow(sub, nextBillingDate, upcomingAmount, currency, upcomingBase, isTrialEnding: false, asOfDate, upcoming7Days, upcoming30Days);
            }
            else if (sub.Status == SubscriptionStatus.Trial)
            {
                trialCount++;
                DateOnly trialDueDate = sub.TrialEndDate ?? nextBillingDate;
                int daysUntilDue = trialDueDate.DayNumber - asOfDate.DayNumber;
                if (daysUntilDue is >= 0 and <= 30)
                {
                    decimal trialAmount = sub.GetEffectiveAmount(trialDueDate);
                    decimal? trialBase = TryConvertToBase(trialAmount, currency, normalizedBase, rates, normalizedPivot);
                    if (trialBase is null)
                    {
                        missingCurrencies.Add(currency);
                    }

                    AddUpcomingItem(sub, trialDueDate, daysUntilDue, trialAmount, currency, trialBase, isTrialEnding: true, upcoming7Days, upcoming30Days);
                }
            }
        }

        List<CategoryAccumulator> allBuckets = [.. categoryBuckets.Values];
        if (uncategorizedBucket is not null)
        {
            allBuckets.Add(uncategorizedBucket);
        }

        List<CategoryBreakdownItem> categoryBreakdown = allBuckets
            .Select(bucket => new CategoryBreakdownItem(
                bucket.CategoryId,
                bucket.CategoryName,
                bucket.ColorHex,
                bucket.MonthlyAmount,
                bucket.YearlyAmount,
                normalizedMonthlyTotal > 0m
                    ? decimal.Round(bucket.MonthlyAmount * 100m / normalizedMonthlyTotal, 2, MidpointRounding.AwayFromZero)
                    : 0m,
                bucket.SubscriptionCount))
            .OrderByDescending(item => item.MonthlyAmount)
            .ThenBy(item => item.CategoryName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        upcoming7Days.Sort(CompareUpcomingItems);
        upcoming30Days.Sort(CompareUpcomingItems);
        upcomingContracts.Sort(static (a, b) =>
        {
            int byDays = a.DaysUntilDeadline.CompareTo(b.DaysUntilDeadline);
            return byDays != 0 ? byDays : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        });

        BudgetSummaryResponse? budgetSummary = categories is not null || overallMonthlyBudgetLimit.HasValue
            ? BudgetCalculator.Compute(
                normalizedBase,
                asOfDate,
                rates,
                normalizedPivot,
                overallMonthlyBudgetLimit,
                categories ?? [],
                subscriptionList)
            : null;

        return new DashboardResponse(
            normalizedBase,
            asOfDate,
            exchangeRateDate,
            [.. missingCurrencies],
            normalizedMonthlyTotal,
            normalizedYearlyTotal,
            currentMonthSpent,
            currentMonthRemaining,
            activeCount,
            trialCount,
            categoryBreakdown,
            upcoming7Days,
            upcoming30Days,
            underReviewCount,
            underReviewMonthlyTotal,
            ownerNormalizedMonthlyTotal,
            ownerNormalizedYearlyTotal,
            hasSharedSubscriptions,
            pendingSettlementsTotal,
            pendingSettlementsCount,
            budgetSummary,
            upcomingContracts);
    }

    internal static Dictionary<string, decimal> NormalizeRates(IReadOnlyDictionary<string, decimal> ratesPerPivot)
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

    internal static decimal ComputeProportionalNetBase(PaymentRecord payment, decimal convertedBase)
    {
        if (!payment.IsRefunded)
        {
            return convertedBase;
        }

        if (payment.RefundedAmountBase is not decimal refunded)
        {
            return 0m;
        }

        if (payment.AmountBase <= 0m)
        {
            return convertedBase;
        }

        decimal refundRatio = Math.Clamp(refunded / payment.AmountBase, 0m, 1m);
        return decimal.Round(convertedBase * (1m - refundRatio), 2, MidpointRounding.AwayFromZero);
    }

    internal static decimal? TryConvertToBase(
        decimal amount,
        string fromCurrency,
        string toCurrency,
        Dictionary<string, decimal> rates,
        string pivotCurrency)
    {
        if (string.Equals(fromCurrency, toCurrency, StringComparison.Ordinal))
        {
            return decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        }

        bool hasFrom = string.Equals(fromCurrency, pivotCurrency, StringComparison.Ordinal) || rates.ContainsKey(fromCurrency);
        bool hasTo = string.Equals(toCurrency, pivotCurrency, StringComparison.Ordinal) || rates.ContainsKey(toCurrency);
        if (!hasFrom || !hasTo)
        {
            return null;
        }

        return CurrencyConverter.Convert(amount, fromCurrency, toCurrency, rates, pivotCurrency);
    }

    private static void AddUpcomingIfInWindow(
        Subscription sub,
        DateOnly dueDate,
        decimal amountOriginal,
        string currency,
        decimal? amountBase,
        bool isTrialEnding,
        DateOnly asOfDate,
        List<UpcomingPaymentItem> upcoming7Days,
        List<UpcomingPaymentItem> upcoming30Days)
    {
        int daysUntilDue = dueDate.DayNumber - asOfDate.DayNumber;
        if (daysUntilDue is >= 0 and <= 30)
        {
            AddUpcomingItem(sub, dueDate, daysUntilDue, amountOriginal, currency, amountBase, isTrialEnding, upcoming7Days, upcoming30Days);
        }
    }

    private static void AddUpcomingItem(
        Subscription sub,
        DateOnly dueDate,
        int daysUntilDue,
        decimal amountOriginal,
        string currency,
        decimal? amountBase,
        bool isTrialEnding,
        List<UpcomingPaymentItem> upcoming7Days,
        List<UpcomingPaymentItem> upcoming30Days)
    {
        UpcomingPaymentItem item = new(
            sub.Id,
            sub.Name,
            sub.Icon,
            sub.Status,
            dueDate,
            daysUntilDue,
            amountOriginal,
            currency,
            amountBase,
            isTrialEnding);

        upcoming30Days.Add(item);
        if (daysUntilDue <= 7)
        {
            upcoming7Days.Add(item);
        }
    }

    private static int CompareUpcomingItems(UpcomingPaymentItem left, UpcomingPaymentItem right)
    {
        int dateComparison = left.DueDate.CompareTo(right.DueDate);
        return dateComparison != 0
            ? dateComparison
            : StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
    }

    private sealed class CategoryAccumulator(Guid? categoryId, string categoryName, string colorHex)
    {
        public Guid? CategoryId { get; } = categoryId;
        public string CategoryName { get; } = categoryName;
        public string ColorHex { get; } = colorHex;
        public decimal MonthlyAmount { get; private set; }
        public decimal YearlyAmount { get; private set; }
        public int SubscriptionCount { get; private set; }

        public void Add(decimal monthly, decimal yearly)
        {
            MonthlyAmount += monthly;
            YearlyAmount += yearly;
            SubscriptionCount++;
        }
    }
}
