using Recura.Application.Calendar;
using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;

namespace Recura.Tests.Calendar;

public sealed class CalendarCalculatorTests
{
    private static readonly Dictionary<string, decimal> Rates = new() { ["PLN"] = 4m, ["USD"] = 1m };

    private static Subscription Sub(
        string name,
        decimal amount,
        string currency,
        DateOnly anchor,
        SubscriptionStatus status = SubscriptionStatus.Active,
        BillingIntervalUnit unit = BillingIntervalUnit.Month,
        DateOnly? trialEnd = null) =>
        new()
        {
            Name = name,
            Amount = amount,
            Currency = currency,
            BillingAnchorDate = anchor,
            NextBillingDate = anchor,
            IntervalUnit = unit,
            IntervalCount = 1,
            Status = status,
            TrialEndDate = trialEnd,
        };

    private static (IReadOnlyList<CalendarItem> Items, IReadOnlyList<string> Missing) Run(
        IEnumerable<Subscription> subs,
        IEnumerable<PaymentRecord>? payments,
        DateOnly asOf,
        DateOnly from,
        DateOnly to) =>
        CalendarCalculator.Compute("PLN", asOf, Rates, "EUR", subs, payments ?? [], from, to);

    [Fact]
    public void ThirtyFirstAnchorClampsToLastDayOfShortMonths()
    {
        Subscription sub = Sub("Rent", 10m, "PLN", new DateOnly(2026, 1, 31));

        (IReadOnlyList<CalendarItem> items, _) = Run([sub], null, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 31));

        Assert.Equal([new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 31)], items.Select(i => i.Date));
    }

    [Fact]
    public void RecordedPaymentsAppearAsPaidAndSuppressTheProjectedDuplicate()
    {
        Subscription sub = Sub("Music", 20m, "PLN", new DateOnly(2026, 10, 5));
        PaymentRecord paid = new()
        {
            SubscriptionId = sub.Id,
            Subscription = sub,
            BillingDate = new DateOnly(2026, 12, 5),
            AmountOriginal = 18m,
            CurrencyOriginal = "PLN",
            ExchangeRateUsed = 1m,
            AmountBase = 18m,
            CurrencyBase = "PLN",
        };

        (IReadOnlyList<CalendarItem> items, _) = Run(
            [sub], [paid], new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31));

        Assert.Equal(CalendarItemKind.Paid, items[0].Kind);
        Assert.Equal(18m, items[0].AmountBase);
        Assert.Equal(new DateOnly(2027, 1, 5), Assert.Single(items, i => i.Kind == CalendarItemKind.Upcoming).Date);
    }

    [Fact]
    public void PastDatesWithoutRecordsAreNotProjected()
    {
        Subscription sub = Sub("Music", 20m, "PLN", new DateOnly(2026, 10, 5));

        (IReadOnlyList<CalendarItem> items, _) = Run([sub], null, new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

        Assert.Empty(items);
    }

    [Fact]
    public void TrialProducesSingleTrialEndItemAndPausedIsSkipped()
    {
        Subscription trial = Sub("Trial", 99m, "PLN", new DateOnly(2026, 12, 4), SubscriptionStatus.Trial, trialEnd: new DateOnly(2026, 12, 18));
        Subscription paused = Sub("Paused", 5m, "PLN", new DateOnly(2026, 12, 16), SubscriptionStatus.Paused);

        (IReadOnlyList<CalendarItem> items, _) = Run([trial, paused], null, new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 1), new DateOnly(2027, 2, 28));

        CalendarItem item = Assert.Single(items);
        Assert.Equal(CalendarItemKind.TrialEnd, item.Kind);
        Assert.Equal(new DateOnly(2026, 12, 18), item.Date);
    }

    [Fact]
    public void MissingRateIsReportedAndExcludedFromForecast()
    {
        Subscription usd = Sub("US", 10m, "USD", new DateOnly(2026, 12, 20));
        Subscription jpy = Sub("JP", 500m, "JPY", new DateOnly(2026, 12, 21));

        (IReadOnlyList<CalendarItem> items, IReadOnlyList<string> missing) =
            Run([usd, jpy], null, new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31));
        IReadOnlyList<ForecastMonth> months = CalendarCalculator.GroupByMonth(items, new DateOnly(2026, 12, 1), 2);

        Assert.Equal(["JPY"], missing);
        Assert.Equal(new ForecastMonth("2026-12", 40m), months[0]);
        Assert.Equal(new ForecastMonth("2027-01", 40m), months[1]);
    }
}
