namespace Recura.Domain.Billing;

public static class CostNormalizer
{
    private const decimal MonthsPerYear = 12m;
    private const decimal WeeksPerYear = 52m;
    private const decimal DaysPerYear = 365m;

    public static decimal ToMonthly(decimal amount, BillingIntervalUnit unit, int intervalCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(intervalCount, 0);

        decimal monthly = unit switch
        {
            BillingIntervalUnit.Day => amount * DaysPerYear / (intervalCount * MonthsPerYear),
            BillingIntervalUnit.Week => amount * WeeksPerYear / (intervalCount * MonthsPerYear),
            BillingIntervalUnit.Month => amount / intervalCount,
            BillingIntervalUnit.Year => amount / (intervalCount * MonthsPerYear),
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
        };

        return decimal.Round(monthly, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal ToYearly(decimal amount, BillingIntervalUnit unit, int intervalCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(intervalCount, 0);

        decimal yearly = unit switch
        {
            BillingIntervalUnit.Day => amount * DaysPerYear / intervalCount,
            BillingIntervalUnit.Week => amount * WeeksPerYear / intervalCount,
            BillingIntervalUnit.Month => amount * MonthsPerYear / intervalCount,
            BillingIntervalUnit.Year => amount / intervalCount,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
        };

        return decimal.Round(yearly, 2, MidpointRounding.AwayFromZero);
    }
}
