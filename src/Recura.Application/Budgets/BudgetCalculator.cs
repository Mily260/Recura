using Recura.Application.Dashboard;
using Recura.Domain.Billing;
using Recura.Domain.Subscriptions;

namespace Recura.Application.Budgets;

public static class BudgetCalculator
{
    private const decimal WarningThresholdPercent = 80m;

    public static BudgetSummaryResponse Compute(
        string baseCurrency,
        DateOnly asOfDate,
        IReadOnlyDictionary<string, decimal> ratesPerPivot,
        string pivotCurrency,
        decimal? overallMonthlyLimit,
        IEnumerable<Category> categories,
        IEnumerable<Subscription> subscriptions)
    {
        ArgumentNullException.ThrowIfNull(ratesPerPivot);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(subscriptions);

        string normalizedBase = baseCurrency.Trim().ToUpperInvariant();
        string normalizedPivot = pivotCurrency.Trim().ToUpperInvariant();

        Dictionary<string, decimal> rates = new(ratesPerPivot.Count, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, decimal> entry in ratesPerPivot)
        {
            if (entry.Value > 0m)
            {
                rates[entry.Key.Trim().ToUpperInvariant()] = entry.Value;
            }
        }

        Dictionary<Guid, decimal> spendByCategory = [];
        decimal overallSpend = 0m;

        foreach (Subscription sub in subscriptions)
        {
            if (sub.DeletedAt is not null || sub.Status != SubscriptionStatus.Active)
            {
                continue;
            }

            string currency = sub.Currency.Trim().ToUpperInvariant();
            decimal effectiveAmount = sub.GetEffectiveAmount(asOfDate);
            decimal? fullBase = DashboardCalculator.TryConvertToBase(
                effectiveAmount, currency, normalizedBase, rates, normalizedPivot);
            if (fullBase is null)
            {
                continue;
            }

            // Budgets evaluate against the owner's real share after cost splitting.
            CostSplitBreakdown split = CostSplitCalculator.Compute(effectiveAmount, fullBase.Value, sub.Shares);
            decimal ownerMonthly = CostNormalizer.ToMonthly(split.OwnerAmountBase, sub.IntervalUnit, sub.IntervalCount);
            overallSpend += ownerMonthly;

            if (sub.CategoryId is Guid catId)
            {
                spendByCategory[catId] = spendByCategory.GetValueOrDefault(catId) + ownerMonthly;
            }
        }

        List<CategoryBudgetItemResponse> categoryItems = categories
            .Where(c => c.DeletedAt == null)
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(cat =>
            {
                decimal currentSpend = spendByCategory.GetValueOrDefault(cat.Id);
                decimal? limit = cat.MonthlyBudgetLimit;
                decimal? util = limit is decimal lim && lim > 0m
                    ? decimal.Round(currentSpend * 100m / lim, 1, MidpointRounding.AwayFromZero)
                    : null;
                bool isExceeded = util is decimal u && u > 100m;
                bool isWarning = util is decimal w && w >= WarningThresholdPercent && w <= 100m;

                return new CategoryBudgetItemResponse(
                    cat.Id,
                    cat.Name,
                    cat.ColorHex,
                    limit,
                    currentSpend,
                    util,
                    isWarning,
                    isExceeded);
            })
            .ToList();

        decimal? overallUtil = overallMonthlyLimit is decimal ovLimit && ovLimit > 0m
            ? decimal.Round(overallSpend * 100m / ovLimit, 1, MidpointRounding.AwayFromZero)
            : null;
        bool isOverallExceeded = overallUtil is decimal ou && ou > 100m;
        bool isOverallWarning = overallUtil is decimal ow && ow >= WarningThresholdPercent && ow <= 100m;

        return new BudgetSummaryResponse(
            normalizedBase,
            overallMonthlyLimit,
            overallSpend,
            overallUtil,
            isOverallWarning,
            isOverallExceeded,
            categoryItems);
    }
}
