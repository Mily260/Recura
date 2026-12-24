using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Recura.Application.Auth;
using Recura.Application.Calendar;
using Recura.Application.Dashboard;
using Recura.Application.ExchangeRates;
using Recura.Application.Subscriptions;
using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Billing;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Billing;

public sealed class PromoPricingTests
{
    [Fact]
    public void GetEffectiveAmountAppliesPromoInclusivelyUntilPromoEndsOn()
    {
        Subscription sub = new()
        {
            Amount = 29.99m,
            PromoAmount = 9.99m,
            PromoEndsOn = new DateOnly(2027, 2, 15),
        };

        Assert.Equal(9.99m, sub.GetEffectiveAmount(new DateOnly(2027, 1, 15)));
        Assert.Equal(9.99m, sub.GetEffectiveAmount(new DateOnly(2027, 2, 15)));
        Assert.Equal(29.99m, sub.GetEffectiveAmount(new DateOnly(2027, 2, 16)));
    }

    [Fact]
    public void CalendarForecastAndDashboardReflectPromoThenStepUpToRegularPrice()
    {
        Subscription sub = new()
        {
            Name = "Streaming",
            Amount = 30m,
            PromoAmount = 10m,
            PromoEndsOn = new DateOnly(2027, 1, 31),
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 12, 20),
            NextBillingDate = new DateOnly(2026, 12, 20),
            Status = SubscriptionStatus.Active,
        };

        DateOnly asOf = new(2026, 12, 15);
        Dictionary<string, decimal> rates = new() { ["PLN"] = 4m };

        DashboardResponse dash = DashboardCalculator.Compute("PLN", asOf, asOf, rates, "EUR", [sub]);
        Assert.Equal(10m, dash.NormalizedMonthlyTotal);
        Assert.Equal(10m, dash.CurrentMonthRemaining);
        Assert.Equal(10m, Assert.Single(dash.Upcoming7Days).AmountOriginal);

        (IReadOnlyList<CalendarItem> items, _) = CalendarCalculator.Compute(
            "PLN", asOf, rates, "EUR", [sub], [], new DateOnly(2026, 12, 1), new DateOnly(2027, 2, 28));
        IReadOnlyList<ForecastMonth> months = CalendarCalculator.GroupByMonth(items, new DateOnly(2026, 12, 1), 3);

        Assert.Equal([10m, 10m, 30m], months.Select(m => m.TotalBase));
    }

    [Fact]
    public async Task BillingCycleProcessorRecordsPromoBeforeAndRegularAfterPromoEnds()
    {
        DbContextOptions<RecuraDbContext> options = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseInMemoryDatabase($"promo-worker-{Guid.NewGuid():N}")
            .Options;

        await using RecuraDbContext db = new(options);
        DateTimeOffset now = new(2027, 2, 20, 10, 0, 0, TimeSpan.Zero);
        User user = new()
        {
            Email = "promo@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            CreatedAt = now,
            UpdatedAt = now,
        };
        Subscription sub = new()
        {
            UserId = user.Id,
            User = user,
            Name = "Music",
            Amount = 30m,
            PromoAmount = 10m,
            PromoEndsOn = new DateOnly(2027, 1, 31),
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2027, 1, 15),
            NextBillingDate = new DateOnly(2027, 1, 15),
            Status = SubscriptionStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Users.Add(user);
        db.Subscriptions.Add(sub);
        await db.SaveChangesAsync();

        ExchangeRateSyncService rateService = new(
            new StubRateClient(),
            db,
            new FixedTimeProvider(now),
            NullLogger<ExchangeRateSyncService>.Instance);

        BillingCycleProcessor processor = new(
            db,
            rateService,
            Options.Create(new ExchangeRateOptions { BaseCurrency = "EUR" }),
            new FixedTimeProvider(now),
            NullLogger<BillingCycleProcessor>.Instance);

        BillingCycleRunResult run = await processor.ProcessDueCyclesAsync(CancellationToken.None);
        Assert.Equal(2, run.PaymentsRecorded);

        List<PaymentRecord> records = await db.PaymentRecords.OrderBy(r => r.BillingDate).ToListAsync();
        Assert.Equal([10m, 30m], records.Select(r => r.AmountOriginal));
    }

    [Fact]
    public async Task SubscriptionEndpointsValidateAndPersistPromoFields()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anon = factory.CreateClient();
        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anon, "promo-api@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        // Missing PromoEndsOn when PromoAmount is set -> 400
        HttpResponseMessage invalid = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest(
                "Bad Promo", null, null, null, null, null, SubscriptionStatus.Active,
                29.99m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 12, 1), null, 3, null,
                PromoAmount: 9.99m, PromoEndsOn: null),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        // Valid promo -> 201 and round-tripped
        HttpResponseMessage created = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest(
                "Good Promo", null, null, null, null, null, SubscriptionStatus.Active,
                29.99m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 12, 1), null, 3, null,
                PromoAmount: 9.99m, PromoEndsOn: new DateOnly(2027, 3, 1)),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        SubscriptionResponse? body = await created.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions);
        Assert.Equal(9.99m, body!.PromoAmount);
        Assert.Equal(new DateOnly(2027, 3, 1), body.PromoEndsOn);
    }

    private sealed class StubRateClient : IExchangeRateClient
    {
        public Task<ExchangeRateSnapshot?> FetchLatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ExchangeRateSnapshot?>(
                new ExchangeRateSnapshot("EUR", new DateOnly(2027, 2, 20), new Dictionary<string, decimal> { ["PLN"] = 4m }));
    }
}
