using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Recura.Application.Analytics;
using Recura.Application.Auth;
using Recura.Application.Budgets;
using Recura.Application.Categories;
using Recura.Application.Dashboard;
using Recura.Application.ExchangeRates;
using Recura.Application.Notifications;
using Recura.Application.Payments;
using Recura.Application.Subscriptions;
using Recura.Domain.Billing;
using Recura.Domain.ExchangeRates;
using Recura.Domain.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Billing;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Finance;

public sealed class FinanceSection1Tests
{
    [Fact]
    public void CostSplitCalculatorHandlesEqualFixedPercentageMixedAndValidation()
    {
        // Equal split across owner + 2 participants on 100.00 -> 33.33 + 33.33 + owner 33.34 = 100.00 exact.
        SubscriptionShare s1 = new() { ParticipantName = "Anna", SplitType = ShareSplitType.Equal, SplitValue = 0m, IsActive = true };
        SubscriptionShare s2 = new() { ParticipantName = "Jan", SplitType = ShareSplitType.Equal, SplitValue = 0m, IsActive = true };
        SubscriptionShare inactive = new() { ParticipantName = "Old", SplitType = ShareSplitType.Equal, SplitValue = 0m, IsActive = false };

        CostSplitBreakdown equalSplit = CostSplitCalculator.Compute(100.00m, 400.00m, [s1, s2, inactive]);
        Assert.Equal(2, equalSplit.ParticipantShares.Count);
        Assert.Equal(33.33m, equalSplit.ParticipantShares[0].AmountOriginal);
        Assert.Equal(33.33m, equalSplit.ParticipantShares[1].AmountOriginal);
        Assert.Equal(33.34m, equalSplit.OwnerAmountOriginal);
        Assert.Equal(100.00m, equalSplit.OwnerAmountOriginal + equalSplit.ParticipantShares.Sum(p => p.AmountOriginal));
        Assert.Equal(400.00m, equalSplit.OwnerAmountBase + equalSplit.ParticipantShares.Sum(p => p.AmountBase));

        // Mixed: Fixed 20 + Percentage 25% of 100 (25) + Equal on remaining 55 (owner + 1 = 27.50 each).
        SubscriptionShare fixedShare = new() { ParticipantName = "Fixed", SplitType = ShareSplitType.FixedAmount, SplitValue = 20.00m, IsActive = true };
        SubscriptionShare pctShare = new() { ParticipantName = "Pct", SplitType = ShareSplitType.Percentage, SplitValue = 25m, IsActive = true };
        SubscriptionShare remShare = new() { ParticipantName = "Rem", SplitType = ShareSplitType.Equal, SplitValue = 0m, IsActive = true };

        CostSplitBreakdown mixed = CostSplitCalculator.Compute(100.00m, 100.00m, [fixedShare, pctShare, remShare]);
        Assert.Equal(20.00m, mixed.ParticipantShares[0].AmountOriginal);
        Assert.Equal(25.00m, mixed.ParticipantShares[1].AmountOriginal);
        Assert.Equal(27.50m, mixed.ParticipantShares[2].AmountOriginal);
        Assert.Equal(27.50m, mixed.OwnerAmountOriginal);

        // Validation catches >100% and fixed+pct > total.
        Assert.NotNull(CostSplitCalculator.ValidateShares(100m,
        [
            (ShareSplitType.Percentage, 60m, true),
            (ShareSplitType.Percentage, 50m, true),
        ]));
        Assert.NotNull(CostSplitCalculator.ValidateShares(50m,
        [
            (ShareSplitType.FixedAmount, 30m, true),
            (ShareSplitType.Percentage, 50m, true),
        ]));
        Assert.Null(CostSplitCalculator.ValidateShares(50m,
        [
            (ShareSplitType.FixedAmount, 20m, true),
            (ShareSplitType.Percentage, 50m, true),
        ]));
        Assert.NotNull(CostSplitCalculator.ValidateShares(0m,
        [
            (ShareSplitType.FixedAmount, 10m, true),
        ]));
    }

    [Fact]
    public void BudgetCalculatorEvaluatesOwnerShareAndWarningExceededThresholds()
    {
        Category streaming = new() { Name = "Streaming", ColorHex = "#10B981", MonthlyBudgetLimit = 50.00m };
        Category cloud = new() { Name = "Cloud", ColorHex = "#3B82F6", MonthlyBudgetLimit = 100.00m };

        // Netflix 90 PLN split equally with 2 friends -> owner pays 30 PLN (60% of 50 PLN limit -> ok).
        Subscription netflix = new()
        {
            Name = "Netflix",
            CategoryId = streaming.Id,
            Category = streaming,
            Status = SubscriptionStatus.Active,
            Amount = 90.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 1),
            NextBillingDate = new DateOnly(2026, 2, 1),
            Shares =
            {
                new SubscriptionShare { ParticipantName = "A", SplitType = ShareSplitType.Equal, IsActive = true },
                new SubscriptionShare { ParticipantName = "B", SplitType = ShareSplitType.Equal, IsActive = true },
            },
        };

        // Cloud 85 PLN -> 85% of 100 PLN limit -> warning.
        Subscription storage = new()
        {
            Name = "iCloud",
            CategoryId = cloud.Id,
            Category = cloud,
            Status = SubscriptionStatus.Active,
            Amount = 85.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 1),
            NextBillingDate = new DateOnly(2026, 2, 1),
        };

        // Overall limit 100 PLN -> owner spend 30 + 85 = 115 PLN (115% -> exceeded).
        BudgetSummaryResponse summary = BudgetCalculator.Compute(
            "PLN",
            new DateOnly(2026, 1, 15),
            new Dictionary<string, decimal>(),
            "EUR",
            100.00m,
            [streaming, cloud],
            [netflix, storage]);

        Assert.Equal(115.00m, summary.OverallMonthlySpend);
        Assert.Equal(115.0m, summary.OverallUtilizationPercent);
        Assert.True(summary.IsOverallExceeded);
        Assert.False(summary.IsOverallWarning);

        CategoryBudgetItemResponse cloudItem = Assert.Single(summary.Categories, c => c.CategoryId == cloud.Id);
        Assert.Equal(85.00m, cloudItem.CurrentMonthlySpend);
        Assert.Equal(85.0m, cloudItem.UtilizationPercent);
        Assert.True(cloudItem.IsWarning);
        Assert.False(cloudItem.IsExceeded);

        CategoryBudgetItemResponse streamItem = Assert.Single(summary.Categories, c => c.CategoryId == streaming.Id);
        Assert.Equal(30.00m, streamItem.CurrentMonthlySpend);
        Assert.Equal(60.0m, streamItem.UtilizationPercent);
        Assert.False(streamItem.IsWarning);
        Assert.False(streamItem.IsExceeded);
    }

    [Fact]
    public async Task BillingCycleProcessorCreatesShareSettlementsAndAutoRenewsContractEndDateSafely()
    {
        DateTimeOffset nowUtc = new(2026, 2, 2, 10, 0, 0, TimeSpan.Zero);
        DbContextOptions<RecuraDbContext> options = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseInMemoryDatabase($"finance-billing-{Guid.NewGuid():N}")
            .Options;
        await using RecuraDbContext db = new(options);

        User user = new()
        {
            Email = "family@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            Locale = "en",
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Users.Add(user);

        Subscription familySub = new()
        {
            UserId = user.Id,
            Name = "Spotify Family",
            Status = SubscriptionStatus.Active,
            Amount = 60.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 31),
            NextBillingDate = new DateOnly(2026, 1, 31),
            ContractEndDate = new DateOnly(2026, 1, 31),
            NoticePeriodDays = 14,
            AutoRenewMonths = 1,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
            Shares =
            {
                new SubscriptionShare { ParticipantName = "Kasia", SplitType = ShareSplitType.Equal, IsActive = true },
                new SubscriptionShare { ParticipantName = "Tomek", SplitType = ShareSplitType.Equal, IsActive = true },
            },
        };
        db.Subscriptions.Add(familySub);
        await db.SaveChangesAsync();

        ExchangeRateSyncService syncService = new(
            new NoOpExchangeRateClient(),
            db,
            new FixedTimeProvider(nowUtc),
            NullLogger<ExchangeRateSyncService>.Instance);

        BillingCycleProcessor processor = new(
            db,
            syncService,
            Options.Create(new ExchangeRateOptions { BaseCurrency = "EUR", Enabled = false }),
            new FixedTimeProvider(nowUtc),
            NullLogger<BillingCycleProcessor>.Instance);

        BillingCycleRunResult runResult = await processor.ProcessDueCyclesAsync(CancellationToken.None);
        Assert.Equal(1, runResult.PaymentsRecorded);

        PaymentRecord payment = await db.PaymentRecords
            .Include(p => p.Settlements)
            .SingleAsync();
        Assert.Equal(60.00m, payment.AmountBase);
        Assert.Equal(2, payment.Settlements.Count);
        Assert.All(payment.Settlements, s =>
        {
            Assert.Equal(20.00m, s.AmountBase);
            Assert.False(s.IsPaid);
        });

        // Jan 31 contract + 1 month auto-renew must clamp safely to Feb 28 (2026 is non-leap).
        Subscription reloaded = await db.Subscriptions.SingleAsync();
        Assert.Equal(new DateOnly(2026, 2, 28), reloaded.ContractEndDate);
    }

    [Fact]
    public async Task NotificationProcessorEmitsContractNoticeAndIdempotentBudgetExceededAlerts()
    {
        DateTimeOffset nowUtc = new(2026, 5, 10, 10, 0, 0, TimeSpan.Zero);
        DbContextOptions<RecuraDbContext> options = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseInMemoryDatabase($"finance-notif-{Guid.NewGuid():N}")
            .Options;
        await using RecuraDbContext db = new(options);

        User user = new()
        {
            Email = "budget-alert@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            Locale = "en",
            NotifyTimeLocal = new TimeOnly(9, 0),
            MonthlyBudgetLimit = 100.00m,
            MonthlySummaryEnabled = false,
            YearlySummaryEnabled = false,
            CreatedAt = nowUtc.AddMonths(-2),
            UpdatedAt = nowUtc.AddMonths(-2),
        };
        db.Users.Add(user);

        // Contract ends May 30 with 15 days notice -> cancellation deadline is May 15 (5 days away -> within 14d window).
        Subscription gym = new()
        {
            UserId = user.Id,
            Name = "Gym Membership",
            Status = SubscriptionStatus.Active,
            Amount = 150.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 25),
            NextBillingDate = new DateOnly(2026, 5, 25),
            NotifyDaysBefore = 3,
            ContractEndDate = new DateOnly(2026, 5, 30),
            NoticePeriodDays = 15,
            AutoRenewMonths = 12,
            CreatedAt = nowUtc.AddMonths(-2),
            UpdatedAt = nowUtc.AddMonths(-2),
        };
        db.Subscriptions.Add(gym);

        db.NotificationChannels.Add(new NotificationChannel
        {
            UserId = user.Id,
            Type = NotificationChannelType.Email,
            IsEnabled = true,
            ConfigJson = "{}",
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        });
        await db.SaveChangesAsync();

        RecordingEmailProvider email = new();
        NotificationProcessor processor = new(
            db,
            [email],
            new FixedTimeProvider(nowUtc),
            NullLogger<NotificationProcessor>.Instance);

        NotificationRunResult firstSent = await processor.ProcessDueNotificationsAsync(CancellationToken.None);
        Assert.Equal(2, firstSent.SentCount);
        Assert.Contains(email.Delivered, p => p.Kind == NotificationKind.ContractNotice && p.SubscriptionName == "Gym Membership");
        Assert.Contains(email.Delivered, p => p.Kind == NotificationKind.BudgetExceeded);

        // Second run on the same day must be idempotent (0 duplicates).
        NotificationRunResult secondSent = await processor.ProcessDueNotificationsAsync(CancellationToken.None);
        Assert.Equal(0, secondSent.SentCount);

        // Verify high-priority formatting on Ntfy and Gotify for ContractNotice.
        NotificationPayload contractPayload = email.Delivered.Single(p => p.Kind == NotificationKind.ContractNotice);
        using HttpRequestMessage ntfy = WebhookPayloadFormatter.BuildRequest(
            new WebhookChannelConfig("https://ntfy.sh/test", WebhookPreset.Ntfy, null),
            contractPayload);
        Assert.Equal("high", ntfy.Headers.GetValues("Priority").Single());
        using HttpRequestMessage gotify = WebhookPayloadFormatter.BuildRequest(
            new WebhookChannelConfig("https://gotify.example/message", WebhookPreset.Gotify, null),
            contractPayload);
        string gotifyBody = await gotify.Content!.ReadAsStringAsync();
        Assert.Contains("\"priority\":8", gotifyBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EndToEndFinanceEndpointsWorkAcrossBudgetsSharesSettlementsContractsAndPaymentOverrides()
    {
        DateTimeOffset now = new(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(now));
        using HttpClient anon = factory.CreateClient();

        // Register a second user to verify share setup never leaks LinkedUserId by email.
        _ = await TestAppFactory.RegisterUserAsync(anon, "friend@example.com");
        AuthResponse ownerAuth = await TestAppFactory.RegisterUserAsync(anon, "owner@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, ownerAuth.AccessToken);

        // Create category with budget limit.
        HttpResponseMessage catResp = await client.PostAsJsonAsync(
            "/api/v1/categories",
            new CategoryRequest("Entertainment", "#10B981", null, 50.00m),
            TestAppFactory.JsonOptions);
        catResp.EnsureSuccessStatusCode();
        CategoryResponse category = (await catResp.Content.ReadFromJsonAsync<CategoryResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(50.00m, category.MonthlyBudgetLimit);

        // Create subscription with contract lock-in & notice period.
        HttpResponseMessage subResp = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest(
                Name: "Netflix Family",
                Notes: null,
                Icon: null,
                CatalogSlug: null,
                CategoryId: category.Id,
                PaymentMethodId: null,
                Status: SubscriptionStatus.Active,
                Amount: 80.00m,
                Currency: "PLN",
                IntervalUnit: BillingIntervalUnit.Month,
                IntervalCount: 1,
                BillingAnchorDate: new DateOnly(2026, 6, 1),
                TrialEndDate: null,
                NotifyDaysBefore: 3,
                CancelUrl: null,
                ContractEndDate: new DateOnly(2026, 7, 15),
                NoticePeriodDays: 14,
                AutoRenewMonths: 12),
            TestAppFactory.JsonOptions);
        subResp.EnsureSuccessStatusCode();
        SubscriptionResponse sub = (await subResp.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(new DateOnly(2026, 7, 1), sub.CancellationDeadline);
        Assert.Equal(12, sub.AutoRenewMonths);

        // Configure cost splitting (Equal with 1 linked friend -> owner pays 40 PLN, friend pays 40 PLN).
        HttpResponseMessage sharesResp = await client.PutAsJsonAsync(
            $"/api/v1/subscriptions/{sub.Id}/shares",
            new UpsertSubscriptionSharesRequest(
            [
                new SubscriptionShareInput("Best Friend", "FRIEND@example.com", ShareSplitType.Equal, 0m, true),
            ]),
            TestAppFactory.JsonOptions);
        sharesResp.EnsureSuccessStatusCode();
        SubscriptionSharesResponse shares = (await sharesResp.Content.ReadFromJsonAsync<SubscriptionSharesResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(40.00m, shares.OwnerAmountOriginal);
        Assert.Single(shares.Shares);
        Assert.Null(shares.Shares[0].LinkedUserId);
        Assert.Equal(40.00m, shares.Shares[0].CalculatedAmountOriginal);

        // Bulk endpoints must reject > 500 IDs instead of silently truncating.
        List<Guid> tooManyIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToList();
        HttpResponseMessage bulkReviewTooMany = await client.PostAsJsonAsync(
            "/api/v1/subscriptions/bulk-review",
            new BulkSubscriptionReviewRequest(tooManyIds, true),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, bulkReviewTooMany.StatusCode);

        HttpResponseMessage bulkCancelTooMany = await client.PostAsJsonAsync(
            "/api/v1/subscriptions/bulk-cancel",
            new BulkSubscriptionCancelRequest(tooManyIds),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, bulkCancelTooMany.StatusCode);

        // Update overall monthly budget to 35 PLN -> owner share 40 PLN exceeds overall (114.3%), category limit 50 PLN is 80% warning!
        HttpResponseMessage budgetResp = await client.PutAsJsonAsync(
            "/api/v1/budgets",
            new UpdateBudgetsRequest(35.00m, [new CategoryBudgetLimitInput(category.Id, 50.00m)]),
            TestAppFactory.JsonOptions);
        budgetResp.EnsureSuccessStatusCode();
        BudgetSummaryResponse budget = (await budgetResp.Content.ReadFromJsonAsync<BudgetSummaryResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(40.00m, budget.OverallMonthlySpend);
        Assert.True(budget.IsOverallExceeded);
        CategoryBudgetItemResponse catBudget = Assert.Single(budget.Categories, c => c.CategoryId == category.Id);
        Assert.True(catBudget.IsWarning);
        Assert.False(catBudget.IsExceeded);

        // What-if simulator uses owner's real share (40 PLN, not 80 PLN).
        HttpResponseMessage whatIfResp = await client.PostAsJsonAsync(
            "/api/v1/analytics/what-if",
            new WhatIfRequest([sub.Id]),
            TestAppFactory.JsonOptions);
        whatIfResp.EnsureSuccessStatusCode();
        WhatIfResponse whatIf = (await whatIfResp.Content.ReadFromJsonAsync<WhatIfResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(40.00m, whatIf.SavingsMonthly);

        // Manually add historical payment on June 1 -> creates ShareSettlement for friend (40 PLN unpaid).
        HttpResponseMessage manualPayResp = await client.PostAsJsonAsync(
            "/api/v1/payment-records",
            new CreateManualPaymentRecordRequest(sub.Id, new DateOnly(2026, 6, 1), 80.00m, "PLN", Notes: "Bank debit"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, manualPayResp.StatusCode);
        PaymentRecordResponse manualPayment = (await manualPayResp.Content.ReadFromJsonAsync<PaymentRecordResponse>(TestAppFactory.JsonOptions))!;
        Assert.True(manualPayment.IsManualEntry);
        Assert.Equal(80.00m, manualPayment.NetAmountBase);
        Assert.NotNull(manualPayment.Settlements);
        ShareSettlementResponse settlement = Assert.Single(manualPayment.Settlements!);
        Assert.Equal(40.00m, settlement.AmountBase);
        Assert.False(settlement.IsPaid);

        // Duplicate date returns 409 Conflict.
        HttpResponseMessage dupResp = await client.PostAsJsonAsync(
            "/api/v1/payment-records",
            new CreateManualPaymentRecordRequest(sub.Id, new DateOnly(2026, 6, 1), 80.00m, "PLN"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // Dashboard reflects shared flag, owner totals, pending settlement, budget summary, and upcoming contract deadline.
        DashboardResponse dashBefore = (await client.GetFromJsonAsync<DashboardResponse>("/api/v1/dashboard", TestAppFactory.JsonOptions))!;
        Assert.True(dashBefore.HasSharedSubscriptions);
        Assert.Equal(80.00m, dashBefore.NormalizedMonthlyTotal);
        Assert.Equal(40.00m, dashBefore.OwnerNormalizedMonthlyTotal);
        Assert.Equal(40.00m, dashBefore.PendingSettlementsTotal);
        Assert.Equal(1, dashBefore.PendingSettlementsCount);
        Assert.NotNull(dashBefore.BudgetSummary);
        Assert.NotNull(dashBefore.UpcomingContractDeadlines);
        Assert.Single(dashBefore.UpcomingContractDeadlines!);
        Assert.Equal(new DateOnly(2026, 7, 1), dashBefore.UpcomingContractDeadlines![0].CancellationDeadline);

        // Mark settlement paid -> pending drops to 0.
        HttpResponseMessage patchSett = await client.PatchAsJsonAsync(
            $"/api/v1/settlements/{settlement.Id}",
            new UpdateSettlementRequest(true),
            TestAppFactory.JsonOptions);
        patchSett.EnsureSuccessStatusCode();
        ShareSettlementResponse paidSett = (await patchSett.Content.ReadFromJsonAsync<ShareSettlementResponse>(TestAppFactory.JsonOptions))!;
        Assert.True(paidSett.IsPaid);
        Assert.NotNull(paidSett.PaidAt);

        SettlementsListResponse listSett = (await client.GetFromJsonAsync<SettlementsListResponse>("/api/v1/settlements?unpaidOnly=true", TestAppFactory.JsonOptions))!;
        Assert.Equal(0, listSett.PendingCount);
        Assert.Empty(listSett.Items);

        // Override amount to 85 PLN and apply a 25 PLN partial refund -> net 60 PLN.
        HttpResponseMessage putPay = await client.PutAsJsonAsync(
            $"/api/v1/payment-records/{manualPayment.Id}",
            new UpdatePaymentRecordRequest(
                AmountBase: 85.00m,
                IsRefunded: true,
                RefundedAmountBase: 25.00m,
                Notes: "Bank fee + partial credit"),
            TestAppFactory.JsonOptions);
        putPay.EnsureSuccessStatusCode();
        PaymentRecordResponse updatedPay = (await putPay.Content.ReadFromJsonAsync<PaymentRecordResponse>(TestAppFactory.JsonOptions))!;
        Assert.True(updatedPay.IsManualOverride);
        Assert.True(updatedPay.IsRefunded);
        Assert.Equal(25.00m, updatedPay.RefundedAmountBase);
        Assert.Equal(60.00m, updatedPay.NetAmountBase);

        // Price history LifetimeSpend and Dashboard CurrentMonthSpent reflect net 60 PLN (not 85 PLN).
        SubscriptionPriceHistoryResponse priceHist = (await client.GetFromJsonAsync<SubscriptionPriceHistoryResponse>(
            $"/api/v1/subscriptions/{sub.Id}/price-history", TestAppFactory.JsonOptions))!;
        Assert.Equal(60.00m, priceHist.LifetimeSpendBase);

        DashboardResponse dashAfter = (await client.GetFromJsonAsync<DashboardResponse>("/api/v1/dashboard", TestAppFactory.JsonOptions))!;
        Assert.Equal(60.00m, dashAfter.CurrentMonthSpent);

        // Yearly Wrapped also reflects net 60 PLN.
        YearlyWrappedResponse wrapped = (await client.GetFromJsonAsync<YearlyWrappedResponse>(
            "/api/v1/analytics/wrapped/yearly?year=2026", TestAppFactory.JsonOptions))!;
        Assert.Equal(60.00m, wrapped.TotalSpent);

        // Delete manual payment succeeds (204).
        HttpResponseMessage delManual = await client.DeleteAsync($"/api/v1/payment-records/{manualPayment.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delManual.StatusCode);

        // Insert an automatic payment directly and verify DELETE is rejected with 400 BadRequest.
        Guid autoId;
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            PaymentRecord autoRec = new()
            {
                SubscriptionId = sub.Id,
                UserId = ownerAuth.User.Id,
                BillingDate = new DateOnly(2026, 5, 1),
                AmountOriginal = 80.00m,
                CurrencyOriginal = "PLN",
                ExchangeRateUsed = 1m,
                AmountBase = 80.00m,
                CurrencyBase = "PLN",
                IsManualEntry = false,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.PaymentRecords.Add(autoRec);
            await db.SaveChangesAsync();
            autoId = autoRec.Id;
        }

        HttpResponseMessage delAuto = await client.DeleteAsync($"/api/v1/payment-records/{autoId}");
        Assert.Equal(HttpStatusCode.BadRequest, delAuto.StatusCode);
    }

    private sealed class NoOpExchangeRateClient : IExchangeRateClient
    {
        public Task<ExchangeRateSnapshot?> FetchLatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ExchangeRateSnapshot?>(null);
    }

    private sealed class RecordingEmailProvider : INotificationProvider
    {
        public NotificationChannelType ChannelType => NotificationChannelType.Email;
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
