using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Recura.Application.ExchangeRates;
using Recura.Domain.Billing;
using Recura.Domain.ExchangeRates;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Billing;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Billing;

public sealed class BillingCycleProcessorTests
{
    private static RecuraDbContext CreateDbContext()
    {
        DbContextOptions<RecuraDbContext> options = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseInMemoryDatabase($"billing-cycle-{Guid.NewGuid():N}")
            .Options;
        return new RecuraDbContext(options);
    }

    private static BillingCycleProcessor CreateProcessor(RecuraDbContext db, DateTimeOffset utcNow)
    {
        ExchangeRateOptions options = new() { BaseCurrency = "EUR", Enabled = false };
        ExchangeRateSyncService syncService = new(
            new NoOpExchangeRateClient(),
            db,
            new FixedTimeProvider(utcNow),
            NullLogger<ExchangeRateSyncService>.Instance);

        return new BillingCycleProcessor(
            db,
            syncService,
            Options.Create(options),
            new FixedTimeProvider(utcNow),
            NullLogger<BillingCycleProcessor>.Instance);
    }

    [Fact]
    public async Task ProcessDueCyclesRecordsImmutableSnapshotsBackfillsAnchorAndIsIdempotent()
    {
        DateTimeOffset nowUtc = new(2026, 4, 2, 10, 0, 0, TimeSpan.Zero);
        await using RecuraDbContext db = CreateDbContext();

        User user = new()
        {
            Email = "billing@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            Locale = "en",
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Users.Add(user);

        db.ExchangeRates.Add(new ExchangeRate
        {
            BaseCurrency = "EUR",
            TargetCurrency = "PLN",
            RateDate = new DateOnly(2026, 4, 1),
            Rate = 4.25m,
            FetchedAt = nowUtc,
        });

        // Anchored on Jan 31 with NextBillingDate = Jan 31 -> missed Jan 31, Feb 28, Mar 31 -> next Apr 30.
        Subscription eurSub = new()
        {
            UserId = user.Id,
            Name = "Hetzner",
            Status = SubscriptionStatus.Active,
            Amount = 10.00m,
            Currency = "EUR",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 1, 31),
            NextBillingDate = new DateOnly(2026, 1, 31),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };

        // Missing FX currency should be skipped without fabricating rate 1.0.
        Subscription jpySub = new()
        {
            UserId = user.Id,
            Name = "Japan Service",
            Status = SubscriptionStatus.Active,
            Amount = 500m,
            Currency = "JPY",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 3, 1),
            NextBillingDate = new DateOnly(2026, 3, 1),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };

        db.Subscriptions.AddRange(eurSub, jpySub);
        await db.SaveChangesAsync();

        BillingCycleProcessor processor = CreateProcessor(db, nowUtc);
        BillingCycleRunResult firstRun = await processor.ProcessDueCyclesAsync(CancellationToken.None);

        Assert.Equal(3, firstRun.PaymentsRecorded);
        Assert.Equal(0, firstRun.TrialsConverted);
        Assert.Equal(1, firstRun.SubscriptionsSkippedForMissingRate);

        List<PaymentRecord> records = await db.PaymentRecords
            .OrderBy(r => r.BillingDate)
            .ToListAsync();

        Assert.Equal(
            [new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31)],
            records.Select(r => r.BillingDate).ToArray());
        Assert.All(records, r =>
        {
            Assert.Equal(10.00m, r.AmountOriginal);
            Assert.Equal("EUR", r.CurrencyOriginal);
            Assert.Equal(4.25m, r.ExchangeRateUsed);
            Assert.Equal(42.50m, r.AmountBase);
            Assert.Equal("PLN", r.CurrencyBase);
        });

        Assert.Equal(new DateOnly(2026, 4, 30), eurSub.NextBillingDate);
        Assert.Equal(new DateOnly(2026, 3, 1), jpySub.NextBillingDate);

        // Changing price afterwards must not rewrite historical PaymentRecords.
        eurSub.Amount = 25.00m;
        await db.SaveChangesAsync();

        // Re-running must be idempotent.
        BillingCycleRunResult secondRun = await processor.ProcessDueCyclesAsync(CancellationToken.None);
        Assert.Equal(0, secondRun.PaymentsRecorded);
        Assert.All(await db.PaymentRecords.ToListAsync(), r => Assert.Equal(10.00m, r.AmountOriginal));
    }

    [Fact]
    public async Task ExpiredTrialTransitionsToActiveWithoutRecordingPayment()
    {
        DateTimeOffset nowUtc = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        await using RecuraDbContext db = CreateDbContext();

        User user = new()
        {
            Email = "trial@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            Locale = "en",
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Users.Add(user);

        Subscription trialSub = new()
        {
            UserId = user.Id,
            Name = "Trial App",
            Status = SubscriptionStatus.Trial,
            Amount = 49.99m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 12, 1),
            NextBillingDate = new DateOnly(2026, 12, 15),
            TrialEndDate = new DateOnly(2026, 12, 15),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Subscriptions.Add(trialSub);
        await db.SaveChangesAsync();

        BillingCycleProcessor processor = CreateProcessor(db, nowUtc);
        BillingCycleRunResult result = await processor.ProcessDueCyclesAsync(CancellationToken.None);

        Assert.Equal(0, result.PaymentsRecorded);
        Assert.Equal(1, result.TrialsConverted);
        Assert.Empty(await db.PaymentRecords.ToListAsync());
        Assert.Equal(SubscriptionStatus.Active, trialSub.Status);
        Assert.Equal(new DateOnly(2026, 12, 15), trialSub.BillingAnchorDate);
        Assert.Equal(new DateOnly(2027, 1, 15), trialSub.NextBillingDate);
    }

    [Fact]
    public async Task OverflowingSubscriptionIsIsolatedAndSubsequentValidSubscriptionStillProcesses()
    {
        DateTimeOffset nowUtc = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        await using RecuraDbContext db = CreateDbContext();

        User user = new()
        {
            Email = "isolate@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            Locale = "en",
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Users.Add(user);

        Subscription poisonedTrial = new()
        {
            UserId = user.Id,
            Name = "Poisoned Trial",
            Status = SubscriptionStatus.Trial,
            Amount = 10.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Week,
            IntervalCount = int.MaxValue,
            BillingAnchorDate = new DateOnly(2026, 12, 20),
            NextBillingDate = new DateOnly(2026, 12, 20),
            TrialEndDate = new DateOnly(2026, 12, 19),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };

        Subscription validSub = new()
        {
            UserId = user.Id,
            Name = "Valid Sub",
            Status = SubscriptionStatus.Active,
            Amount = 25.00m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 12, 18),
            NextBillingDate = new DateOnly(2026, 12, 18),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };

        db.Subscriptions.AddRange(poisonedTrial, validSub);
        await db.SaveChangesAsync();

        BillingCycleProcessor processor = CreateProcessor(db, nowUtc);
        BillingCycleRunResult result = await processor.ProcessDueCyclesAsync(CancellationToken.None);

        Assert.Equal(0, result.TrialsConverted);
        Assert.Equal(1, result.PaymentsRecorded);
        Assert.Equal(SubscriptionStatus.Trial, poisonedTrial.Status);
        Assert.Single(await db.PaymentRecords.ToListAsync());
        Assert.Equal(new DateOnly(2027, 1, 18), validSub.NextBillingDate);
    }

    [Fact]
    public async Task NumericOverflowSubscriptionIsSkippedWithoutBlockingBatch()
    {
        DateTimeOffset nowUtc = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        await using RecuraDbContext db = CreateDbContext();

        User user = new()
        {
            Email = "overflow@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            Locale = "en",
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Users.Add(user);
        db.ExchangeRates.Add(new ExchangeRate
        {
            BaseCurrency = "EUR",
            TargetCurrency = "PLN",
            RateDate = new DateOnly(2026, 12, 20),
            Rate = 10.0m,
            FetchedAt = nowUtc,
        });

        Subscription overflowSub = new()
        {
            UserId = user.Id,
            Name = "Overflow Sub",
            Status = SubscriptionStatus.Active,
            Amount = 1_000_000_000m,
            Currency = "EUR",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 12, 18),
            NextBillingDate = new DateOnly(2026, 12, 18),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        Subscription validSub = new()
        {
            UserId = user.Id,
            Name = "Normal Sub",
            Status = SubscriptionStatus.Active,
            Amount = 10.00m,
            Currency = "EUR",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 12, 18),
            NextBillingDate = new DateOnly(2026, 12, 18),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Subscriptions.AddRange(overflowSub, validSub);
        await db.SaveChangesAsync();

        BillingCycleProcessor processor = CreateProcessor(db, nowUtc);
        BillingCycleRunResult result = await processor.ProcessDueCyclesAsync(CancellationToken.None);

        Assert.Equal(1, result.PaymentsRecorded);
        PaymentRecord recorded = await db.PaymentRecords.SingleAsync();
        Assert.Equal(validSub.Id, recorded.SubscriptionId);
        Assert.Equal(new DateOnly(2026, 12, 18), overflowSub.NextBillingDate);
        Assert.Equal(new DateOnly(2027, 1, 18), validSub.NextBillingDate);
    }

    private sealed class NoOpExchangeRateClient : IExchangeRateClient
    {
        public Task<ExchangeRateSnapshot?> FetchLatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ExchangeRateSnapshot?>(null);
    }
}
