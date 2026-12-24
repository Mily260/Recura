using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Recura.Application.Auth;
using Recura.Application.Payments;
using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Payments;

public sealed class PriceHistoryEndpointsTests
{
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ReturnsPriceHistoryAndLatestChangesAndEnforcesOwnership()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(NowUtc));
        using HttpClient anon = factory.CreateClient();
        AuthResponse alice = await TestAppFactory.RegisterUserAsync(anon, "alice-ph@example.com");
        AuthResponse bob = await TestAppFactory.RegisterUserAsync(anon, "bob-ph@example.com");

        Subscription activeSub = new()
        {
            UserId = alice.User.Id,
            Name = "Streaming",
            Amount = 50m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 10, 1),
            NextBillingDate = new DateOnly(2027, 1, 1),
            CreatedAt = NowUtc,
            UpdatedAt = NowUtc,
        };
        Subscription deletedSub = new()
        {
            UserId = alice.User.Id,
            Name = "Old Service",
            Amount = 30m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 10, 1),
            NextBillingDate = new DateOnly(2027, 1, 1),
            CreatedAt = NowUtc,
            UpdatedAt = NowUtc,
            DeletedAt = NowUtc,
        };

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.Subscriptions.AddRange(activeSub, deletedSub);
            db.PaymentRecords.AddRange(
                new PaymentRecord
                {
                    SubscriptionId = activeSub.Id,
                    UserId = alice.User.Id,
                    BillingDate = new DateOnly(2026, 11, 1),
                    AmountOriginal = 40m,
                    CurrencyOriginal = "PLN",
                    ExchangeRateUsed = 1m,
                    AmountBase = 40m,
                    CurrencyBase = "PLN",
                    CreatedAt = NowUtc.AddMonths(-1),
                },
                new PaymentRecord
                {
                    SubscriptionId = activeSub.Id,
                    UserId = alice.User.Id,
                    BillingDate = new DateOnly(2026, 12, 1),
                    AmountOriginal = 50m,
                    CurrencyOriginal = "PLN",
                    ExchangeRateUsed = 1m,
                    AmountBase = 50m,
                    CurrencyBase = "PLN",
                    CreatedAt = NowUtc,
                },
                new PaymentRecord
                {
                    SubscriptionId = deletedSub.Id,
                    UserId = alice.User.Id,
                    BillingDate = new DateOnly(2026, 11, 1),
                    AmountOriginal = 20m,
                    CurrencyOriginal = "PLN",
                    ExchangeRateUsed = 1m,
                    AmountBase = 20m,
                    CurrencyBase = "PLN",
                    CreatedAt = NowUtc.AddMonths(-1),
                },
                new PaymentRecord
                {
                    SubscriptionId = deletedSub.Id,
                    UserId = alice.User.Id,
                    BillingDate = new DateOnly(2026, 12, 1),
                    AmountOriginal = 30m,
                    CurrencyOriginal = "PLN",
                    ExchangeRateUsed = 1m,
                    AmountBase = 30m,
                    CurrencyBase = "PLN",
                    CreatedAt = NowUtc,
                });
            await db.SaveChangesAsync();
        }

        using HttpClient aliceClient = TestAppFactory.CreateAuthenticatedClient(factory, alice.AccessToken);
        using HttpClient bobClient = TestAppFactory.CreateAuthenticatedClient(factory, bob.AccessToken);

        SubscriptionPriceHistoryResponse? history = await aliceClient.GetFromJsonAsync<SubscriptionPriceHistoryResponse>(
            $"/api/v1/subscriptions/{activeSub.Id}/price-history",
            TestAppFactory.JsonOptions);

        Assert.NotNull(history);
        Assert.Equal(90m, history.LifetimeSpendBase);
        Assert.Equal(2, history.Points.Count);
        Assert.NotNull(history.LatestChange);
        Assert.Equal(25.0m, history.LatestChange.PercentChange);

        PriceChangeSummary[]? changes = await aliceClient.GetFromJsonAsync<PriceChangeSummary[]>(
            "/api/v1/price-changes",
            TestAppFactory.JsonOptions);
        PriceChangeSummary onlyActive = Assert.Single(changes!);
        Assert.Equal(activeSub.Id, onlyActive.SubscriptionId);

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await bobClient.GetAsync($"/api/v1/subscriptions/{activeSub.Id}/price-history")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await aliceClient.GetAsync($"/api/v1/subscriptions/{deletedSub.Id}/price-history")).StatusCode);
    }
}
