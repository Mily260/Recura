using Recura.Domain.Billing;

namespace Recura.Tests.Billing;

public sealed class BillingDateCalculatorTests
{
    [Fact]
    public void GetOccurrenceHandlesEndOfMonthTrapInNonLeapYear()
    {
        DateOnly anchor = new(2025, 1, 31);

        Assert.Equal(new DateOnly(2025, 1, 31), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, 0));
        Assert.Equal(new DateOnly(2025, 2, 28), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, 1));
        Assert.Equal(new DateOnly(2025, 3, 31), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, 2));
        Assert.Equal(new DateOnly(2025, 4, 30), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, 3));
        Assert.Equal(new DateOnly(2025, 5, 31), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, 4));
        Assert.Equal(new DateOnly(2025, 6, 30), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, 5));
        Assert.Equal(new DateOnly(2025, 7, 31), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, 6));
    }

    [Fact]
    public void GetOccurrenceHandlesEndOfMonthTrapInLeapYear()
    {
        DateOnly anchor = new(2024, 1, 31);

        Assert.Equal(new DateOnly(2024, 2, 29), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, 1));
        Assert.Equal(new DateOnly(2024, 3, 31), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, 2));
    }

    [Fact]
    public void GetOccurrenceHandlesLeapDayForYearlyBilling()
    {
        DateOnly anchor = new(2024, 2, 29);

        Assert.Equal(new DateOnly(2025, 2, 28), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Year, 1, 1));
        Assert.Equal(new DateOnly(2026, 2, 28), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Year, 1, 2));
        Assert.Equal(new DateOnly(2027, 2, 28), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Year, 1, 3));
        Assert.Equal(new DateOnly(2028, 2, 29), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Year, 1, 4));
    }

    [Fact]
    public void GetOccurrenceHandlesFourYearIntervalFromLeapDay()
    {
        DateOnly anchor = new(2024, 2, 29);

        Assert.Equal(new DateOnly(2028, 2, 29), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Year, 4, 1));
    }

    [Fact]
    public void GetOccurrenceHandlesQuarterlyAnchoredOnJanuary31()
    {
        DateOnly anchor = new(2025, 1, 31);

        Assert.Equal(new DateOnly(2025, 4, 30), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 3, 1));
        Assert.Equal(new DateOnly(2025, 7, 31), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 3, 2));
        Assert.Equal(new DateOnly(2025, 10, 31), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 3, 3));
        Assert.Equal(new DateOnly(2026, 1, 31), BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 3, 4));
    }

    [Theory]
    [InlineData(BillingIntervalUnit.Day, 1, 3, "2025-01-04")]
    [InlineData(BillingIntervalUnit.Day, 14, 2, "2025-01-29")]
    [InlineData(BillingIntervalUnit.Week, 1, 2, "2025-01-15")]
    [InlineData(BillingIntervalUnit.Week, 2, 3, "2025-02-12")]
    public void GetOccurrenceHandlesDayAndWeekIntervals(
        BillingIntervalUnit unit,
        int intervalCount,
        int cycleNumber,
        string expectedIso)
    {
        DateOnly anchor = new(2025, 1, 1);

        DateOnly actual = BillingDateCalculator.GetOccurrence(anchor, unit, intervalCount, cycleNumber);

        Assert.Equal(DateOnly.Parse(expectedIso, System.Globalization.CultureInfo.InvariantCulture), actual);
    }

    [Theory]
    [InlineData("2025-01-31", BillingIntervalUnit.Month, 1, "2025-01-01", "2025-01-31")]
    [InlineData("2025-01-31", BillingIntervalUnit.Month, 1, "2025-01-31", "2025-01-31")]
    [InlineData("2025-01-31", BillingIntervalUnit.Month, 1, "2025-02-15", "2025-02-28")]
    [InlineData("2025-01-31", BillingIntervalUnit.Month, 1, "2025-02-28", "2025-02-28")]
    [InlineData("2025-01-31", BillingIntervalUnit.Month, 1, "2025-03-01", "2025-03-31")]
    [InlineData("2024-02-29", BillingIntervalUnit.Year, 1, "2025-03-01", "2026-02-28")]
    [InlineData("2024-02-29", BillingIntervalUnit.Year, 1, "2028-02-29", "2028-02-29")]
    [InlineData("2020-01-01", BillingIntervalUnit.Day, 10, "2026-01-01", "2026-01-09")]
    [InlineData("2020-01-01", BillingIntervalUnit.Week, 2, "2026-01-01", "2026-01-07")]
    [InlineData("2020-01-31", BillingIntervalUnit.Month, 1, "2026-02-01", "2026-02-28")]
    [InlineData("2020-01-31", BillingIntervalUnit.Month, 1, "2026-03-01", "2026-03-31")]
    [InlineData("2020-02-29", BillingIntervalUnit.Year, 1, "2026-01-01", "2026-02-28")]
    public void GetNextBillingDateReturnsExpectedDate(
        string anchorIso,
        BillingIntervalUnit unit,
        int intervalCount,
        string onOrAfterIso,
        string expectedIso)
    {
        DateOnly anchor = DateOnly.Parse(anchorIso, System.Globalization.CultureInfo.InvariantCulture);
        DateOnly onOrAfter = DateOnly.Parse(onOrAfterIso, System.Globalization.CultureInfo.InvariantCulture);
        DateOnly expected = DateOnly.Parse(expectedIso, System.Globalization.CultureInfo.InvariantCulture);

        DateOnly actual = BillingDateCalculator.GetNextBillingDate(anchor, unit, intervalCount, onOrAfter);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void GetOccurrenceThrowsForNonPositiveIntervalCount(int intervalCount)
    {
        DateOnly anchor = new(2025, 1, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, intervalCount, 1));
    }

    [Fact]
    public void GetOccurrenceThrowsForNegativeCycleNumber()
    {
        DateOnly anchor = new(2025, 1, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BillingDateCalculator.GetOccurrence(anchor, BillingIntervalUnit.Month, 1, -1));
    }

    [Fact]
    public void GetOccurrenceThrowsForInvalidUnit()
    {
        DateOnly anchor = new(2025, 1, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BillingDateCalculator.GetOccurrence(anchor, (BillingIntervalUnit)99, 1, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void GetNextBillingDateThrowsForNonPositiveIntervalCount(int intervalCount)
    {
        DateOnly anchor = new(2025, 1, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BillingDateCalculator.GetNextBillingDate(anchor, BillingIntervalUnit.Month, intervalCount, anchor));
    }

    [Fact]
    public void GetNextBillingDateThrowsForInvalidUnitEvenWhenOnOrAfterPrecedesAnchor()
    {
        DateOnly anchor = new(2025, 6, 1);
        DateOnly earlier = new(2025, 1, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BillingDateCalculator.GetNextBillingDate(anchor, (BillingIntervalUnit)99, 1, earlier));
    }

    [Fact]
    public void GetOccurrencesInRangeTerminatesCleanlyAtDateOnlyMaxValue()
    {
        IReadOnlyList<DateOnly> dates = BillingDateCalculator.GetOccurrencesInRange(
            new DateOnly(9999, 12, 30),
            BillingIntervalUnit.Day,
            1,
            new DateOnly(9999, 12, 30),
            DateOnly.MaxValue);

        Assert.Equal([new DateOnly(9999, 12, 30), DateOnly.MaxValue], dates);
    }
}
