namespace Recura.Domain.Billing;

public static class BillingDateCalculator
{
    public static DateOnly GetOccurrence(
        DateOnly anchorDate,
        BillingIntervalUnit unit,
        int intervalCount,
        int cycleNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(intervalCount, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(cycleNumber);

        return unit switch
        {
            BillingIntervalUnit.Day => anchorDate.AddDays(checked(intervalCount * cycleNumber)),
            BillingIntervalUnit.Week => anchorDate.AddDays(checked(intervalCount * 7 * cycleNumber)),
            // Always offset from anchorDate so 31st-of-month and Feb 29th recover in longer months/leap years.
            BillingIntervalUnit.Month => anchorDate.AddMonths(checked(intervalCount * cycleNumber)),
            BillingIntervalUnit.Year => anchorDate.AddYears(checked(intervalCount * cycleNumber)),
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
        };
    }

    public static DateOnly GetNextBillingDate(
        DateOnly anchorDate,
        BillingIntervalUnit unit,
        int intervalCount,
        DateOnly onOrAfter) =>
        GetNextCycleAndDate(anchorDate, unit, intervalCount, onOrAfter).Date;

    public static IReadOnlyList<DateOnly> GetOccurrencesInRange(
        DateOnly anchorDate,
        BillingIntervalUnit unit,
        int intervalCount,
        DateOnly startInclusive,
        DateOnly endInclusive)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(intervalCount, 0);

        if (!Enum.IsDefined(unit))
        {
            throw new ArgumentOutOfRangeException(nameof(unit), unit, null);
        }

        if (endInclusive < startInclusive || endInclusive < anchorDate)
        {
            return [];
        }

        (int cycle, DateOnly candidate) = GetNextCycleAndDate(anchorDate, unit, intervalCount, startInclusive);
        if (candidate > endInclusive)
        {
            return [];
        }

        List<DateOnly> occurrences = [];
        while (candidate <= endInclusive)
        {
            occurrences.Add(candidate);
            if (candidate == DateOnly.MaxValue)
            {
                break;
            }

            cycle = checked(cycle + 1);
            candidate = GetOccurrence(anchorDate, unit, intervalCount, cycle);
        }

        return occurrences;
    }

    private static (int Cycle, DateOnly Date) GetNextCycleAndDate(
        DateOnly anchorDate,
        BillingIntervalUnit unit,
        int intervalCount,
        DateOnly onOrAfter)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(intervalCount, 0);

        if (!Enum.IsDefined(unit))
        {
            throw new ArgumentOutOfRangeException(nameof(unit), unit, null);
        }

        if (onOrAfter <= anchorDate)
        {
            return (0, anchorDate);
        }

        int cycle = unit switch
        {
            BillingIntervalUnit.Day => ((onOrAfter.DayNumber - anchorDate.DayNumber - 1) / intervalCount) + 1,
            BillingIntervalUnit.Week => ((onOrAfter.DayNumber - anchorDate.DayNumber - 1) / checked(intervalCount * 7)) + 1,
            BillingIntervalUnit.Month => (((onOrAfter.Year - anchorDate.Year) * 12) + (onOrAfter.Month - anchorDate.Month)) / intervalCount,
            BillingIntervalUnit.Year => (onOrAfter.Year - anchorDate.Year) / intervalCount,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
        };

        DateOnly candidate = GetOccurrence(anchorDate, unit, intervalCount, cycle);
        while (candidate < onOrAfter)
        {
            cycle = checked(cycle + 1);
            candidate = GetOccurrence(anchorDate, unit, intervalCount, cycle);
        }

        return (cycle, candidate);
    }
}
