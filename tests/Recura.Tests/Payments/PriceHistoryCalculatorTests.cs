using Recura.Application.Payments;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;

namespace Recura.Tests.Payments;

public sealed class PriceHistoryCalculatorTests
{
    private static PaymentRecord Record(
        Guid subId,
        string subName,
        DateOnly date,
        decimal amountOriginal,
        string currencyOriginal = "PLN",
        decimal? amountBase = null,
        string currencyBase = "PLN") =>
        new()
        {
            SubscriptionId = subId,
            Subscription = new Subscription { Id = subId, Name = subName },
            BillingDate = date,
            AmountOriginal = amountOriginal,
            CurrencyOriginal = currencyOriginal,
            ExchangeRateUsed = 1m,
            AmountBase = amountBase ?? amountOriginal,
            CurrencyBase = currencyBase,
            CreatedAt = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
        };

    [Fact]
    public void ConstantPriceHasNoLatestChangeAndSumsLifetimeSpend()
    {
        Guid subId = Guid.NewGuid();
        PaymentRecord[] records =
        [
            Record(subId, "Spotify", new DateOnly(2026, 10, 1), 23.99m),
            Record(subId, "Spotify", new DateOnly(2026, 11, 1), 23.99m),
        ];

        SubscriptionPriceHistoryResponse result = PriceHistoryCalculator.ComputeForSubscription(subId, "Spotify", "PLN", records);

        Assert.Null(result.LatestChange);
        Assert.Equal(47.98m, result.LifetimeSpendBase);
        Assert.Equal(2, result.Points.Count);
        Assert.Equal(0, result.SkippedOtherBaseCurrencyCount);
    }

    [Fact]
    public void DetectsPriceIncreaseAndDecreaseAndKeepsLatest()
    {
        Guid subId = Guid.NewGuid();
        // Passed intentionally out of order to verify chronological sorting.
        PaymentRecord[] records =
        [
            Record(subId, "Netflix", new DateOnly(2026, 12, 1), 40.00m),
            Record(subId, "Netflix", new DateOnly(2026, 10, 1), 40.00m),
            Record(subId, "Netflix", new DateOnly(2026, 11, 1), 50.00m),
        ];

        SubscriptionPriceHistoryResponse result = PriceHistoryCalculator.ComputeForSubscription(subId, "Netflix", "PLN", records);

        Assert.NotNull(result.LatestChange);
        Assert.Equal(50.00m, result.LatestChange.PreviousAmount);
        Assert.Equal(40.00m, result.LatestChange.CurrentAmount);
        Assert.Equal(-20.0m, result.LatestChange.PercentChange);
        Assert.Equal(new DateOnly(2026, 12, 1), result.LatestChange.ChangedOn);
    }

    [Fact]
    public void IgnoresCurrencySwitchAndSkipsForeignBaseRecordsInLifetimeSpend()
    {
        Guid subId = Guid.NewGuid();
        PaymentRecord[] records =
        [
            Record(subId, "Cloud", new DateOnly(2026, 10, 1), 10.00m, "EUR", amountBase: 10.00m, currencyBase: "EUR"),
            Record(subId, "Cloud", new DateOnly(2026, 11, 1), 45.00m, "PLN", amountBase: 45.00m, currencyBase: "PLN"),
            Record(subId, "Cloud", new DateOnly(2026, 12, 1), 54.00m, "PLN", amountBase: 54.00m, currencyBase: "PLN"),
        ];

        SubscriptionPriceHistoryResponse result = PriceHistoryCalculator.ComputeForSubscription(subId, "Cloud", "PLN", records);

        Assert.Equal(99.00m, result.LifetimeSpendBase);
        Assert.Equal(1, result.SkippedOtherBaseCurrencyCount);
        Assert.NotNull(result.LatestChange);
        Assert.Equal(45.00m, result.LatestChange.PreviousAmount);
        Assert.Equal(54.00m, result.LatestChange.CurrentAmount);
        Assert.Equal(20.0m, result.LatestChange.PercentChange);
    }

    [Fact]
    public void SingleRecordProducesNoChange()
    {
        Guid subId = Guid.NewGuid();
        SubscriptionPriceHistoryResponse result = PriceHistoryCalculator.ComputeForSubscription(
            subId, "Solo", "PLN", [Record(subId, "Solo", new DateOnly(2026, 12, 1), 15m)]);

        Assert.Null(result.LatestChange);
        Assert.Equal(15m, result.LifetimeSpendBase);
    }

    [Fact]
    public void ComputeLatestChangesFiltersOutUnchangedSubscriptions()
    {
        Guid changedId = Guid.NewGuid();
        Guid unchangedId = Guid.NewGuid();
        PaymentRecord[] records =
        [
            Record(changedId, "Netflix", new DateOnly(2026, 10, 1), 40m),
            Record(changedId, "Netflix", new DateOnly(2026, 11, 1), 46m),
            Record(unchangedId, "Spotify", new DateOnly(2026, 10, 1), 20m),
            Record(unchangedId, "Spotify", new DateOnly(2026, 11, 1), 20m),
        ];

        IReadOnlyList<PriceChangeSummary> changes = PriceHistoryCalculator.ComputeLatestChanges(records);

        PriceChangeSummary single = Assert.Single(changes);
        Assert.Equal(changedId, single.SubscriptionId);
        Assert.Equal(15.0m, single.PercentChange);
    }
}
