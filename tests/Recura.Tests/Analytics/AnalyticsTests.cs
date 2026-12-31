using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Recura.Application.Analytics;
using Recura.Application.Auth;
using Recura.Application.Dashboard;
using Recura.Application.Notifications;
using Recura.Application.Subscriptions;
using Recura.Domain.Billing;
using Recura.Domain.ExchangeRates;
using Recura.Domain.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Analytics;

public sealed class AnalyticsTests
{
    [Fact]
    public void WhatIfCalculatorComputesExactDecimalSavingsAndMultiCurrencyConversion()
    {
        Subscription s1 = new()
        {
            Name = "Netflix",
            Status = SubscriptionStatus.Active,
            Amount = 60.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 10),
            NextBillingDate = new DateOnly(2026, 12, 10),
        };
        Subscription s2 = new()
        {
            Name = "Cloud",
            Status = SubscriptionStatus.Active,
            Amount = 120.00m,
            Currency = "EUR",
            IntervalUnit = BillingIntervalUnit.Year,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 1),
            NextBillingDate = new DateOnly(2027, 1, 1),
        };

        Dictionary<string, decimal> rates = new() { ["PLN"] = 4.00m };
        WhatIfResponse result = AnalyticsCalculator.ComputeWhatIf(
            "PLN",
            new DateOnly(2026, 12, 15),
            new DateOnly(2026, 12, 15),
            rates,
            "EUR",
            [s1, s2],
            [s2.Id]);

        Assert.Equal(100.00m, result.CurrentMonthlyTotal);
        Assert.Equal(1200.00m, result.CurrentYearlyTotal);
        Assert.Equal(40.00m, result.SavingsMonthly);
        Assert.Equal(480.00m, result.SavingsYearly);
        Assert.Equal(40.0m, result.SavingsPercent);
        Assert.Equal(60.00m, result.ProjectedMonthlyTotal);
        Assert.Equal(720.00m, result.ProjectedYearlyTotal);
        Assert.Equal(1, result.SelectedActiveCount);
        Assert.Single(result.SelectedItems);
    }

    [Fact]
    public void YearlyWrappedComputesPriceHikesCancelledSavingsAndUpcomingHeaviestMonth()
    {
        Category entertainment = new() { Name = "Entertainment", ColorHex = "#047857" };
        Subscription activeAnnual = new()
        {
            Name = "Domain & Hosting",
            CategoryId = entertainment.Id,
            Category = entertainment,
            Status = SubscriptionStatus.Active,
            Amount = 300.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Year,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2025, 11, 15),
            NextBillingDate = new DateOnly(2027, 11, 15),
            IsUnderReview = true,
        };
        Subscription activeMonthly = new()
        {
            Name = "Spotify",
            CategoryId = entertainment.Id,
            Category = entertainment,
            Status = SubscriptionStatus.Active,
            Amount = 30.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 5),
            NextBillingDate = new DateOnly(2027, 1, 5),
        };
        Subscription cancelledMonthly = new()
        {
            Name = "Old Streaming",
            Status = SubscriptionStatus.Cancelled,
            Amount = 50.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 10),
            NextBillingDate = new DateOnly(2026, 7, 10),
            CancelledAt = new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero),
        };

        PaymentRecord[] payments =
        [
            new()
            {
                SubscriptionId = activeMonthly.Id,
                Subscription = activeMonthly,
                BillingDate = new DateOnly(2026, 1, 5),
                AmountOriginal = 20.00m,
                CurrencyOriginal = "PLN",
                AmountBase = 20.00m,
                CurrencyBase = "PLN",
                ExchangeRateUsed = 1m,
            },
            new()
            {
                SubscriptionId = activeMonthly.Id,
                Subscription = activeMonthly,
                BillingDate = new DateOnly(2026, 2, 5),
                AmountOriginal = 30.00m,
                CurrencyOriginal = "PLN",
                AmountBase = 30.00m,
                CurrencyBase = "PLN",
                ExchangeRateUsed = 1m,
            },
        ];

        YearlyWrappedResponse report = AnalyticsCalculator.ComputeYearlyWrapped(
            2026,
            "PLN",
            "UTC",
            new DateOnly(2026, 12, 31),
            new DateOnly(2026, 12, 31),
            new Dictionary<string, decimal>(),
            "EUR",
            [activeAnnual, activeMonthly, cancelledMonthly],
            payments);

        Assert.Equal(50.00m, report.TotalSpent);
        Assert.Single(report.TopPriceIncreases);
        Assert.Equal(50.0m, report.TopPriceIncreases[0].PercentChange);
        Assert.Equal("Spotify", report.TopPriceIncreases[0].SubscriptionName);

        // Cancelled June 15 -> avoided Jul, Aug, Sep, Oct, Nov, Dec (6 * 50 = 300 PLN) in 2026, 600 PLN/yr run-rate.
        Assert.Equal(300.00m, report.CancelledSavingsInYear);
        Assert.Equal(600.00m, report.CancelledAnnualizedSavings);

        // Upcoming 2027 heaviest month must be 2027-11 (300 annual + 30 monthly = 330 PLN).
        Assert.Equal(2027, report.UpcomingYear);
        Assert.Equal("2027-11", report.HeaviestUpcomingMonth);
        Assert.Equal(330.00m, report.HeaviestUpcomingMonthAmount);
        Assert.Equal(1, report.UnderReviewCount);
        Assert.Equal(300.00m, report.UnderReviewYearlyPotential);
    }

    [Fact]
    public void CrossCurrencyRefundUsesProportionalRatioAndWrappedUsesOwnerShare()
    {
        Subscription shared = new()
        {
            Name = "Family Cloud",
            Status = SubscriptionStatus.Active,
            Amount = 10.00m,
            Currency = "USD",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 12, 1),
            NextBillingDate = new DateOnly(2027, 1, 1),
            IsUnderReview = true,
            Shares =
            {
                new SubscriptionShare { ParticipantName = "Friend", SplitType = ShareSplitType.Equal, IsActive = true },
            },
        };
        PaymentRecord usdHalfRefunded = new()
        {
            SubscriptionId = shared.Id,
            Subscription = shared,
            BillingDate = new DateOnly(2026, 12, 1),
            AmountOriginal = 10.00m,
            CurrencyOriginal = "USD",
            ExchangeRateUsed = 1m,
            AmountBase = 10.00m,
            CurrencyBase = "USD",
            IsRefunded = true,
            RefundedAmountBase = 5.00m,
        };

        // USD=1, PLN=4 -> 10 USD converts to 40 PLN; 50% refunded -> net 20 PLN (not 40 - 5 = 35 PLN).
        Dictionary<string, decimal> rates = new() { ["USD"] = 1.00m, ["PLN"] = 4.00m };
        MonthlyWrappedResponse monthly = AnalyticsCalculator.ComputeMonthlyWrapped(
            2026, 12, "PLN", "UTC", new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15),
            rates, "EUR", [shared], [usdHalfRefunded]);
        DashboardResponse dashboard = DashboardCalculator.Compute(
            "PLN", new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15),
            rates, "EUR", [shared], [usdHalfRefunded]);

        Assert.Equal(20.00m, monthly.TotalSpent);
        Assert.Equal(20.00m, dashboard.CurrentMonthSpent);
        // Under-review potential reflects owner share (5 USD = 20 PLN), not gross 40 PLN.
        Assert.Equal(20.00m, monthly.UnderReviewMonthlyPotential);
        Assert.Equal(20.00m, dashboard.UnderReviewMonthlyTotal);
    }

    [Fact]
    public async Task EndToEndAuditsWhatIfWrappedAndSummaryPreferencesWork()
    {
        DateTimeOffset now = new(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
        RecordingProvider emailProvider = new(NotificationChannelType.Email);

        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(now))
            .WithWebHostBuilder(builder =>
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<INotificationProvider>();
                    services.AddScoped<INotificationProvider>(_ => emailProvider);
                }));

        using HttpClient anon = factory.CreateClient();
        AuthResponse user = await TestAppFactory.RegisterUserAsync(anon, "analyst@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, user.AccessToken);

        // Create two active subscriptions, one with a 3-month audit cycle.
        SubscriptionResponse sub1 = await CreateSubAsync(client, "Netflix", 60m, auditIntervalMonths: 3, isUnderReview: true);
        SubscriptionResponse sub2 = await CreateSubAsync(client, "Spotify", 40m, auditIntervalMonths: 6, isUnderReview: false);

        Assert.True(sub1.IsUnderReview);
        Assert.Equal(3, sub1.AuditIntervalMonths);
        Assert.Equal(new DateOnly(2027, 3, 31), sub1.NextAuditDate);

        // Dashboard reports under-review count & monthly potential.
        DashboardResponse dashboard = (await client.GetFromJsonAsync<DashboardResponse>("/api/v1/dashboard", TestAppFactory.JsonOptions))!;
        Assert.Equal(1, dashboard.UnderReviewCount);
        Assert.Equal(60m, dashboard.UnderReviewMonthlyTotal);

        // Filter underReview=true returns only sub1.
        SubscriptionResponse[] underReviewList = (await client.GetFromJsonAsync<SubscriptionResponse[]>(
            "/api/v1/subscriptions?underReview=true",
            TestAppFactory.JsonOptions))!;
        Assert.Single(underReviewList, s => s.Id == sub1.Id);

        // Confirm audit clears flag and sets LastAuditedAt.
        HttpResponseMessage confirmResp = await client.PostAsync($"/api/v1/subscriptions/{sub1.Id}/audit-confirm", null);
        confirmResp.EnsureSuccessStatusCode();
        SubscriptionResponse confirmed = (await confirmResp.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions))!;
        Assert.False(confirmed.IsUnderReview);
        Assert.NotNull(confirmed.LastAuditedAt);
        Assert.Equal(new DateOnly(2027, 3, 31), confirmed.NextAuditDate);

        // What-if simulator for sub2.
        HttpResponseMessage whatIfResp = await client.PostAsJsonAsync(
            "/api/v1/analytics/what-if",
            new WhatIfRequest([sub2.Id]),
            TestAppFactory.JsonOptions);
        whatIfResp.EnsureSuccessStatusCode();
        WhatIfResponse whatIf = (await whatIfResp.Content.ReadFromJsonAsync<WhatIfResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(100m, whatIf.CurrentMonthlyTotal);
        Assert.Equal(40m, whatIf.SavingsMonthly);
        Assert.Equal(480m, whatIf.SavingsYearly);
        Assert.Equal(60m, whatIf.ProjectedMonthlyTotal);

        // Bulk review + bulk cancel.
        HttpResponseMessage bulkReviewResp = await client.PostAsJsonAsync(
            "/api/v1/subscriptions/bulk-review",
            new BulkSubscriptionReviewRequest([sub1.Id, sub2.Id], true),
            TestAppFactory.JsonOptions);
        bulkReviewResp.EnsureSuccessStatusCode();
        BulkSubscriptionActionResponse bulkReview = (await bulkReviewResp.Content.ReadFromJsonAsync<BulkSubscriptionActionResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(2, bulkReview.AffectedCount);

        HttpResponseMessage bulkCancelResp = await client.PostAsJsonAsync(
            "/api/v1/subscriptions/bulk-cancel",
            new BulkSubscriptionCancelRequest([sub2.Id]),
            TestAppFactory.JsonOptions);
        bulkCancelResp.EnsureSuccessStatusCode();
        BulkSubscriptionActionResponse bulkCancel = (await bulkCancelResp.Content.ReadFromJsonAsync<BulkSubscriptionActionResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(1, bulkCancel.AffectedCount);

        // Summary preferences default to true and can be updated.
        NotificationSummaryPreferencesResponse prefs = (await client.GetFromJsonAsync<NotificationSummaryPreferencesResponse>(
            "/api/v1/notifications/summary-preferences",
            TestAppFactory.JsonOptions))!;
        Assert.True(prefs.MonthlySummaryEnabled);
        Assert.True(prefs.YearlySummaryEnabled);

        HttpResponseMessage updatePrefs = await client.PutAsJsonAsync(
            "/api/v1/notifications/summary-preferences",
            new UpdateNotificationSummaryPreferencesRequest(true, false),
            TestAppFactory.JsonOptions);
        updatePrefs.EnsureSuccessStatusCode();
        NotificationSummaryPreferencesResponse updatedPrefs = (await updatePrefs.Content.ReadFromJsonAsync<NotificationSummaryPreferencesResponse>(TestAppFactory.JsonOptions))!;
        Assert.False(updatedPrefs.YearlySummaryEnabled);

        // Enable an email channel directly in DB and send Wrapped manually.
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.NotificationChannels.Add(new NotificationChannel
            {
                UserId = user.User.Id,
                Type = NotificationChannelType.Email,
                IsEnabled = true,
                ConfigJson = "{}",
                CreatedAt = now,
                UpdatedAt = now,
            });
            await db.SaveChangesAsync();
        }

        HttpResponseMessage sendResp = await client.PostAsJsonAsync(
            "/api/v1/analytics/wrapped/send",
            new SendWrappedRequest(WrappedPeriodKind.Yearly, 2026),
            TestAppFactory.JsonOptions);
        sendResp.EnsureSuccessStatusCode();
        SendWrappedResponse sendResult = (await sendResp.Content.ReadFromJsonAsync<SendWrappedResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(1, sendResult.SentCount);
        Assert.Single(emailProvider.Delivered, p => p.Kind == NotificationKind.YearlySummary);
    }

    [Fact]
    public async Task NotificationProcessorAutoFlagsUsageAuditsAndSendsIdempotentWrappedSummariesOnJan1()
    {
        DateTimeOffset jan1 = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
        DbContextOptions<RecuraDbContext> options = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseInMemoryDatabase($"analytics-notif-{Guid.NewGuid():N}")
            .Options;

        await using RecuraDbContext db = new(options);
        User user = new()
        {
            Email = "wrapped@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            Locale = "pl",
            NotifyTimeLocal = new TimeOnly(9, 0),
            MonthlySummaryEnabled = true,
            YearlySummaryEnabled = true,
            CreatedAt = jan1.AddYears(-1),
            UpdatedAt = jan1.AddYears(-1),
        };
        db.Users.Add(user);

        Subscription auditDueSub = new()
        {
            UserId = user.Id,
            Name = "Gym Pass",
            Status = SubscriptionStatus.Active,
            Amount = 150m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 20),
            NextBillingDate = new DateOnly(2027, 1, 20),
            NotifyDaysBefore = 3,
            AuditIntervalMonths = 3,
            NextAuditDate = new DateOnly(2027, 1, 1),
            IsUnderReview = false,
            CreatedAt = jan1.AddMonths(-3),
            UpdatedAt = jan1.AddMonths(-3),
        };
        db.Subscriptions.Add(auditDueSub);
        db.NotificationChannels.Add(new NotificationChannel
        {
            UserId = user.Id,
            Type = NotificationChannelType.Email,
            IsEnabled = true,
            ConfigJson = "{}",
            CreatedAt = jan1.AddMonths(-3),
            UpdatedAt = jan1.AddMonths(-3),
        });
        db.ExchangeRates.Add(new ExchangeRate
        {
            BaseCurrency = "EUR",
            TargetCurrency = "PLN",
            RateDate = new DateOnly(2027, 1, 1),
            Rate = 4.25m,
            FetchedAt = jan1,
        });
        await db.SaveChangesAsync();

        RecordingProvider provider = new(NotificationChannelType.Email);
        NotificationProcessor processor = new(
            db,
            [provider],
            new FixedTimeProvider(jan1),
            NullLogger<NotificationProcessor>.Instance);

        NotificationRunResult first = await processor.ProcessDueNotificationsAsync(CancellationToken.None);
        Assert.Equal(3, first.SentCount); // UsageAudit + MonthlySummary (2026-12) + YearlySummary (2026)
        Assert.Contains(provider.Delivered, p => p.Kind == NotificationKind.UsageAudit);
        Assert.Contains(provider.Delivered, p => p.Kind == NotificationKind.MonthlySummary);
        Assert.Contains(provider.Delivered, p => p.Kind == NotificationKind.YearlySummary);

        // Subscription was auto-flagged as IsUnderReview = true.
        Subscription reloaded = await db.Subscriptions.AsNoTracking().SingleAsync(s => s.Id == auditDueSub.Id);
        Assert.True(reloaded.IsUnderReview);

        // Second run on the same day must be 100% idempotent (0 new deliveries).
        NotificationRunResult second = await processor.ProcessDueNotificationsAsync(CancellationToken.None);
        Assert.Equal(0, second.SentCount);
        Assert.Equal(3, second.SkippedDuplicateCount);
    }

    private static async Task<SubscriptionResponse> CreateSubAsync(
        HttpClient client,
        string name,
        decimal amount,
        int? auditIntervalMonths,
        bool isUnderReview)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest(
                name,
                Notes: null,
                Icon: null,
                CatalogSlug: null,
                CategoryId: null,
                PaymentMethodId: null,
                Status: SubscriptionStatus.Active,
                Amount: amount,
                Currency: "PLN",
                IntervalUnit: BillingIntervalUnit.Month,
                IntervalCount: 1,
                BillingAnchorDate: new DateOnly(2026, 12, 15),
                TrialEndDate: null,
                NotifyDaysBefore: 3,
                CancelUrl: null,
                PromoAmount: null,
                PromoEndsOn: null,
                IsUnderReview: isUnderReview,
                AuditIntervalMonths: auditIntervalMonths),
            TestAppFactory.JsonOptions);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions))!;
    }

    private sealed class RecordingProvider(NotificationChannelType channelType) : INotificationProvider
    {
        public NotificationChannelType ChannelType { get; } = channelType;
        public List<NotificationPayload> Delivered { get; } = [];

        public Task<NotificationDeliveryResult> SendAsync(
            User user,
            NotificationChannel channel,
            NotificationPayload payload,
            CancellationToken cancellationToken)
        {
            Delivered.Add(payload);
            return Task.FromResult(new NotificationDeliveryResult(true, null));
        }
    }
}
