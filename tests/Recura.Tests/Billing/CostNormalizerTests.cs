using Recura.Domain.Billing;

namespace Recura.Tests.Billing;

public sealed class CostNormalizerTests
{
    [Theory]
    [InlineData(23.99, BillingIntervalUnit.Month, 1, 23.99, 287.88)]
    [InlineData(60.00, BillingIntervalUnit.Month, 3, 20.00, 240.00)]
    [InlineData(120.00, BillingIntervalUnit.Year, 1, 10.00, 120.00)]
    [InlineData(240.00, BillingIntervalUnit.Year, 2, 10.00, 120.00)]
    [InlineData(10.00, BillingIntervalUnit.Week, 1, 43.33, 520.00)]
    [InlineData(10.00, BillingIntervalUnit.Week, 2, 21.67, 260.00)]
    [InlineData(1.00, BillingIntervalUnit.Day, 1, 30.42, 365.00)]
    [InlineData(14.00, BillingIntervalUnit.Day, 14, 30.42, 365.00)]
    [InlineData(0.00, BillingIntervalUnit.Month, 1, 0.00, 0.00)]
    public void NormalizesAllBillingCyclesToMonthlyAndYearly(
        decimal amount,
        BillingIntervalUnit unit,
        int intervalCount,
        decimal expectedMonthly,
        decimal expectedYearly)
    {
        Assert.Equal(expectedMonthly, CostNormalizer.ToMonthly(amount, unit, intervalCount));
        Assert.Equal(expectedYearly, CostNormalizer.ToYearly(amount, unit, intervalCount));
    }

    [Theory]
    [InlineData(0.06, BillingIntervalUnit.Year, 1, 0.01)]
    [InlineData(100.00, BillingIntervalUnit.Year, 1, 8.33)]
    [InlineData(200.00, BillingIntervalUnit.Year, 1, 16.67)]
    public void ToMonthlyRoundsMidpointAwayFromZero(
        decimal amount,
        BillingIntervalUnit unit,
        int intervalCount,
        decimal expectedMonthly)
    {
        Assert.Equal(expectedMonthly, CostNormalizer.ToMonthly(amount, unit, intervalCount));
    }

    [Fact]
    public void ThrowsForNegativeAmount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CostNormalizer.ToMonthly(-1m, BillingIntervalUnit.Month, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CostNormalizer.ToYearly(-1m, BillingIntervalUnit.Month, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void ThrowsForNonPositiveIntervalCount(int intervalCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CostNormalizer.ToMonthly(10m, BillingIntervalUnit.Month, intervalCount));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CostNormalizer.ToYearly(10m, BillingIntervalUnit.Month, intervalCount));
    }

    [Fact]
    public void ThrowsForInvalidUnit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CostNormalizer.ToMonthly(10m, (BillingIntervalUnit)99, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CostNormalizer.ToYearly(10m, (BillingIntervalUnit)99, 1));
    }
}
