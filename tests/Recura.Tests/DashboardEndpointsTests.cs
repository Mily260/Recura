using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Recura.Application.Auth;
using Recura.Application.Categories;
using Recura.Application.Dashboard;
using Recura.Application.Subscriptions;
using Recura.Domain.Billing;
using Recura.Domain.ExchangeRates;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests;

public sealed class DashboardEndpointsTests
{
    [Fact]
    public async Task DashboardComputesMultiCurrencyTotalsMonthSplitCategoriesUpcomingAndGracefulMissingRate()
    {
        // 2026-12-15T12:00:00Z -> 2026-12-15 in Europe/Warsaw
        DateTimeOffset nowUtc = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anonClient, "dash@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        await client.PutAsJsonAsync(
            "/api/v1/auth/me",
            new UpdateProfileRequest("PLN", "Europe/Warsaw", "en", new TimeOnly(9, 0)),
            TestAppFactory.JsonOptions);

        // Seed FX rates: EUR -> PLN = 4.00, EUR -> USD = 1.00 (so USD -> PLN = 4.00)
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.ExchangeRates.AddRange(
                new ExchangeRate
                {
                    BaseCurrency = "EUR",
                    TargetCurrency = "PLN",
                    RateDate = new DateOnly(2026, 12, 15),
                    Rate = 4.00m,
                    FetchedAt = nowUtc,
                },
                new ExchangeRate
                {
                    BaseCurrency = "EUR",
                    TargetCurrency = "USD",
                    RateDate = new DateOnly(2026, 12, 15),
                    Rate = 1.00m,
                    FetchedAt = nowUtc,
                });
            await db.SaveChangesAsync();
        }

        CategoryResponse[]? categories = await client.GetFromJsonAsync<CategoryResponse[]>("/api/v1/categories", TestAppFactory.JsonOptions);
        Assert.NotNull(categories);
        Guid streamingId = categories.First(c => c.Name == "Streaming").Id;
        Guid cloudId = categories.First(c => c.Name == "Software & Cloud").Id;

        // 1. Active PLN monthly (40.00): seed immutable PaymentRecord for Dec 5 (30.00 snapshot before a price hike to 40.00)
        SubscriptionResponse streamingSub = await CreateSubAsync(client, new SubscriptionRequest("Streaming PLN", null, null, null, streamingId, null, SubscriptionStatus.Active, 40m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 10, 5), null, 3, null));
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.PaymentRecords.Add(new PaymentRecord
            {
                SubscriptionId = streamingSub.Id,
                UserId = auth.User.Id,
                BillingDate = new DateOnly(2026, 12, 5),
                AmountOriginal = 30.00m,
                CurrencyOriginal = "PLN",
                ExchangeRateUsed = 1m,
                AmountBase = 30.00m,
                CurrencyBase = "PLN",
                CreatedAt = nowUtc,
            });
            await db.SaveChangesAsync();
        }

        // 2. Active EUR yearly (120 EUR = 480 PLN): monthly 40.00, yearly 480.00; Dec 20 (>= 15 => remaining 480), 5 days => upcoming7 & 30
        await CreateSubAsync(client, new SubscriptionRequest("Cloud EUR", null, null, null, cloudId, null, SubscriptionStatus.Active, 120m, "EUR", BillingIntervalUnit.Year, 1, new DateOnly(2025, 12, 20), null, 3, null));

        // 3. Active USD weekly uncategorized (10 USD = 40 PLN):
        //    monthly = 40 * 52 / 12 = 173.33, yearly = 40 * 52 = 2080.00
        //    Dec 15, 22, 29 (>=15 => remaining 120); next = Dec 15 (0 days => upcoming7 & 30)
        await CreateSubAsync(client, new SubscriptionRequest("Weekly USD", null, null, null, null, null, SubscriptionStatus.Active, 10m, "USD", BillingIntervalUnit.Week, 1, new DateOnly(2026, 12, 1), null, 1, null));

        // 4. Active missing currency JPY (500 JPY): counted in activeSubscriptionsCount, listed in missingCurrencies, amountBase = null in upcoming
        await CreateSubAsync(client, new SubscriptionRequest("Missing FX JPY", null, null, null, streamingId, null, SubscriptionStatus.Active, 500m, "JPY", BillingIntervalUnit.Month, 1, new DateOnly(2026, 11, 25), null, 3, null));

        // 5. Trial PLN (99 PLN): excluded from burn rate & month split & categories; included in trialSubscriptionsCount & upcoming with isTrialEnding=true
        await CreateSubAsync(client, new SubscriptionRequest("Free Trial Pro", null, null, null, cloudId, null, SubscriptionStatus.Trial, 99m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 18), 2, null));

        // 6. Paused & Cancelled: excluded completely
        await CreateSubAsync(client, new SubscriptionRequest("Paused Sub", null, null, null, streamingId, null, SubscriptionStatus.Paused, 50m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 12, 16), null, 3, null));
        await CreateSubAsync(client, new SubscriptionRequest("Cancelled Sub", null, null, null, streamingId, null, SubscriptionStatus.Cancelled, 50m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 12, 16), null, 3, null));

        DashboardResponse? dashboard = await client.GetFromJsonAsync<DashboardResponse>("/api/v1/dashboard", TestAppFactory.JsonOptions);
        Assert.NotNull(dashboard);

        Assert.Equal("PLN", dashboard.BaseCurrency);
        Assert.Equal(new DateOnly(2026, 12, 15), dashboard.AsOfDate);
        Assert.Equal(new DateOnly(2026, 12, 15), dashboard.ExchangeRateDate);
        Assert.Equal(["JPY"], dashboard.MissingCurrencies);

        Assert.Equal(4, dashboard.ActiveSubscriptionsCount);
        Assert.Equal(1, dashboard.TrialSubscriptionsCount);

        Assert.Equal(253.33m, dashboard.NormalizedMonthlyTotal);
        Assert.Equal(3040.00m, dashboard.NormalizedYearlyTotal);
        // currentMonthSpent comes strictly from immutable PaymentRecords (30.00 snapshot), not current 40.00 price.
        Assert.Equal(30.00m, dashboard.CurrentMonthSpent);
        Assert.Equal(600.00m, dashboard.CurrentMonthRemaining);

        Assert.Equal(3, dashboard.CategoryBreakdown.Count);
        Assert.Null(dashboard.CategoryBreakdown[0].CategoryId);
        Assert.Equal("Uncategorized", dashboard.CategoryBreakdown[0].CategoryName);
        Assert.Equal("#64748B", dashboard.CategoryBreakdown[0].ColorHex);
        Assert.Equal(173.33m, dashboard.CategoryBreakdown[0].MonthlyAmount);

        Assert.Equal(
            ["Weekly USD", "Free Trial Pro", "Cloud EUR"],
            dashboard.Upcoming7Days.Select(x => x.Name).ToArray());
        Assert.True(dashboard.Upcoming7Days[1].IsTrialEnding);
        Assert.Equal(99m, dashboard.Upcoming7Days[1].AmountBase);

        Assert.Equal(
            ["Weekly USD", "Free Trial Pro", "Cloud EUR", "Missing FX JPY", "Streaming PLN"],
            dashboard.Upcoming30Days.Select(x => x.Name).ToArray());
        UpcomingPaymentItem jpyItem = dashboard.Upcoming30Days.Single(x => x.Name == "Missing FX JPY");
        Assert.Null(jpyItem.AmountBase);
        Assert.Equal("JPY", jpyItem.CurrencyOriginal);
    }

    [Fact]
    public void GetOccurrencesInRangePreservesMonthEndAnchor()
    {
        IReadOnlyList<DateOnly> occurrences = BillingDateCalculator.GetOccurrencesInRange(
            new DateOnly(2026, 1, 31),
            BillingIntervalUnit.Month,
            1,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 4, 30));

        Assert.Equal(
            [
                new DateOnly(2026, 1, 31),
                new DateOnly(2026, 2, 28),
                new DateOnly(2026, 3, 31),
                new DateOnly(2026, 4, 30),
            ],
            occurrences);
    }

    [Fact]
    public async Task DashboardUsesUserTimezoneForAsOfDate()
    {
        // 2026-12-15T23:30:00Z is already 2026-12-16 in Europe/Warsaw (UTC+1)
        DateTimeOffset nowUtc = new(2026, 12, 15, 23, 30, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anonClient, "tz@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        await client.PutAsJsonAsync(
            "/api/v1/auth/me",
            new UpdateProfileRequest("PLN", "Europe/Warsaw", "pl", new TimeOnly(9, 0)),
            TestAppFactory.JsonOptions);

        DashboardResponse? dashboard = await client.GetFromJsonAsync<DashboardResponse>("/api/v1/dashboard", TestAppFactory.JsonOptions);
        Assert.NotNull(dashboard);
        Assert.Equal(new DateOnly(2026, 12, 16), dashboard.AsOfDate);
    }

    [Fact]
    public async Task DashboardConvertsHistoricalPaymentWhenBaseCurrencyChangedMidMonth()
    {
        DateTimeOffset nowUtc = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anonClient, "switch-fx@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        await client.PutAsJsonAsync(
            "/api/v1/auth/me",
            new UpdateProfileRequest("PLN", "UTC", "en", new TimeOnly(9, 0)),
            TestAppFactory.JsonOptions);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.ExchangeRates.Add(new ExchangeRate
            {
                BaseCurrency = "EUR",
                TargetCurrency = "PLN",
                RateDate = new DateOnly(2026, 12, 15),
                Rate = 4.00m,
                FetchedAt = nowUtc,
            });
            await db.SaveChangesAsync();
        }

        SubscriptionResponse sub = await CreateSubAsync(
            client,
            new SubscriptionRequest("Euro Cloud", null, null, null, null, null, SubscriptionStatus.Active, 10m, "EUR", BillingIntervalUnit.Month, 1, new DateOnly(2026, 11, 5), null, 3, null));

        // Payment was originally recorded when user's base currency was EUR (amountBase = 10 EUR).
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.PaymentRecords.Add(new PaymentRecord
            {
                SubscriptionId = sub.Id,
                UserId = auth.User.Id,
                BillingDate = new DateOnly(2026, 12, 5),
                AmountOriginal = 10.00m,
                CurrencyOriginal = "EUR",
                ExchangeRateUsed = 1.00m,
                AmountBase = 10.00m,
                CurrencyBase = "EUR",
                CreatedAt = nowUtc,
            });
            await db.SaveChangesAsync();
        }

        DashboardResponse? dashboard = await client.GetFromJsonAsync<DashboardResponse>("/api/v1/dashboard", TestAppFactory.JsonOptions);
        Assert.NotNull(dashboard);
        // Must convert 10 EUR -> 40 PLN instead of adding 10 EUR directly into PLN total.
        Assert.Equal(40.00m, dashboard.CurrentMonthSpent);
    }

    private static async Task<SubscriptionResponse> CreateSubAsync(HttpClient client, SubscriptionRequest request)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/subscriptions", request, TestAppFactory.JsonOptions);
        response.EnsureSuccessStatusCode();
        SubscriptionResponse? created = await response.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions);
        return created ?? throw new InvalidOperationException("Subscription response was empty.");
    }
}
