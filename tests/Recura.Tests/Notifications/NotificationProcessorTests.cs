using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recura.Application.Notifications;
using Recura.Domain.Billing;
using Recura.Domain.Notifications;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Notifications;

public sealed class NotificationProcessorTests
{
    private static RecuraDbContext CreateDbContext()
    {
        DbContextOptions<RecuraDbContext> options = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseInMemoryDatabase($"notifications-{Guid.NewGuid():N}")
            .Options;
        return new RecuraDbContext(options);
    }

    [Fact]
    public async Task RespectsLocalNotifyTimeSendsAllAlertKindsAndIsIdempotent()
    {
        // User is in Europe/Warsaw (UTC+1 in Dec). NotifyTimeLocal = 09:00.
        // At 07:30 UTC it is 08:30 local -> must skip.
        DateTimeOffset beforeNotifyUtc = new(2026, 12, 20, 7, 30, 0, TimeSpan.Zero);
        // At 08:05 UTC it is 09:05 local -> must send.
        DateTimeOffset atNotifyUtc = new(2026, 12, 20, 8, 5, 0, TimeSpan.Zero);

        await using RecuraDbContext db = CreateDbContext();
        User user = new()
        {
            Email = "alerts@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "Europe/Warsaw",
            Locale = "pl",
            NotifyTimeLocal = new TimeOnly(9, 0),
            CreatedAt = beforeNotifyUtc,
            UpdatedAt = beforeNotifyUtc,
        };
        db.Users.Add(user);

        PaymentMethod expiringCard = new()
        {
            UserId = user.Id,
            Name = "Revolut Visa",
            Type = PaymentMethodType.Card,
            ExpiryMonth = 12,
            ExpiryYear = 2026,
            UpdatedAt = beforeNotifyUtc,
        };
        PaymentMethod unusedExpiringCard = new()
        {
            UserId = user.Id,
            Name = "Unused Card",
            Type = PaymentMethodType.Card,
            ExpiryMonth = 12,
            ExpiryYear = 2026,
            UpdatedAt = beforeNotifyUtc,
        };
        db.PaymentMethods.AddRange(expiringCard, unusedExpiringCard);

        db.Subscriptions.AddRange(
            new Subscription
            {
                UserId = user.Id,
                PaymentMethodId = expiringCard.Id,
                Name = "Spotify",
                Status = SubscriptionStatus.Active,
                Amount = 23.99m,
                Currency = "PLN",
                IntervalUnit = BillingIntervalUnit.Month,
                IntervalCount = 1,
                BillingAnchorDate = new DateOnly(2026, 11, 22),
                NextBillingDate = new DateOnly(2026, 12, 22),
                NotifyDaysBefore = 3,
                CreatedAt = beforeNotifyUtc,
                UpdatedAt = beforeNotifyUtc,
            },
            new Subscription
            {
                UserId = user.Id,
                Name = "Free Trial App",
                Status = SubscriptionStatus.Trial,
                Amount = 49.00m,
                Currency = "PLN",
                IntervalUnit = BillingIntervalUnit.Month,
                IntervalCount = 1,
                BillingAnchorDate = new DateOnly(2026, 12, 1),
                NextBillingDate = new DateOnly(2026, 12, 21),
                TrialEndDate = new DateOnly(2026, 12, 21),
                NotifyDaysBefore = 2,
                CreatedAt = beforeNotifyUtc,
                UpdatedAt = beforeNotifyUtc,
            });

        db.NotificationChannels.Add(new NotificationChannel
        {
            UserId = user.Id,
            Type = NotificationChannelType.Email,
            IsEnabled = true,
            ConfigJson = "{}",
            CreatedAt = beforeNotifyUtc,
            UpdatedAt = beforeNotifyUtc,
        });
        await db.SaveChangesAsync();

        RecordingProvider provider = new(NotificationChannelType.Email, succeed: true);

        // 1. Before local notify time -> nothing sent
        NotificationProcessor earlyProcessor = new(db, [provider], new FixedTimeProvider(beforeNotifyUtc), NullLogger<NotificationProcessor>.Instance);
        NotificationRunResult earlyResult = await earlyProcessor.ProcessDueNotificationsAsync(CancellationToken.None);
        Assert.Equal(0, earlyResult.SentCount);
        Assert.Empty(provider.SentPayloads);

        // 2. At local notify time -> Renewal + TrialEnding + CardExpiring (NOT Unused Card) = 3 sent
        NotificationProcessor dueProcessor = new(db, [provider], new FixedTimeProvider(atNotifyUtc), NullLogger<NotificationProcessor>.Instance);
        NotificationRunResult firstRun = await dueProcessor.ProcessDueNotificationsAsync(CancellationToken.None);
        Assert.Equal(3, firstRun.SentCount);
        Assert.Equal(0, firstRun.FailedCount);
        Assert.Equal(3, provider.SentPayloads.Count);
        Assert.Contains(provider.SentPayloads, p => p.Kind == NotificationKind.Renewal && p.SubscriptionName == "Spotify");
        Assert.Contains(provider.SentPayloads, p => p.Kind == NotificationKind.TrialEnding && p.SubscriptionName == "Free Trial App");
        Assert.Contains(provider.SentPayloads, p => p.Kind == NotificationKind.CardExpiring && p.PaymentMethodName == "Revolut Visa");

        // 3. Second run -> idempotent, all 3 skipped
        NotificationRunResult secondRun = await dueProcessor.ProcessDueNotificationsAsync(CancellationToken.None);
        Assert.Equal(0, secondRun.SentCount);
        Assert.Equal(3, secondRun.SkippedDuplicateCount);
        Assert.Equal(3, provider.SentPayloads.Count);
    }

    [Fact]
    public async Task FailedDeliveryIsLoggedAndRetriedOnNextRun()
    {
        DateTimeOffset nowUtc = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        await using RecuraDbContext db = CreateDbContext();

        User user = new()
        {
            Email = "retry@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            Locale = "en",
            NotifyTimeLocal = new TimeOnly(9, 0),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Users.Add(user);

        db.Subscriptions.Add(new Subscription
        {
            UserId = user.Id,
            Name = "Retry Sub",
            Status = SubscriptionStatus.Active,
            Amount = 19.99m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 11, 21),
            NextBillingDate = new DateOnly(2026, 12, 21),
            NotifyDaysBefore = 3,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        });

        db.NotificationChannels.Add(new NotificationChannel
        {
            UserId = user.Id,
            Type = NotificationChannelType.Webhook,
            IsEnabled = true,
            ConfigJson = "{\"url\":\"https://hooks.example.com/test\"}",
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        });
        await db.SaveChangesAsync();

        RecordingProvider failing = new(NotificationChannelType.Webhook, succeed: false);
        NotificationProcessor failProcessor = new(db, [failing], new FixedTimeProvider(nowUtc), NullLogger<NotificationProcessor>.Instance);
        NotificationRunResult failRun = await failProcessor.ProcessDueNotificationsAsync(CancellationToken.None);
        Assert.Equal(0, failRun.SentCount);
        Assert.Equal(1, failRun.FailedCount);

        RecordingProvider succeeding = new(NotificationChannelType.Webhook, succeed: true);
        NotificationProcessor okProcessor = new(db, [succeeding], new FixedTimeProvider(nowUtc), NullLogger<NotificationProcessor>.Instance);
        NotificationRunResult okRun = await okProcessor.ProcessDueNotificationsAsync(CancellationToken.None);
        Assert.Equal(1, okRun.SentCount);
        Assert.Equal(0, okRun.FailedCount);
    }

    [Fact]
    public async Task PendingClaimIsPersistedBeforeSendPreventsDuplicateAfterCrashAndSetsIdempotencyKey()
    {
        DateTimeOffset nowUtc = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        await using RecuraDbContext db = CreateDbContext();

        User user = new()
        {
            Email = "claim@example.com",
            PasswordHash = "hash",
            BaseCurrency = "PLN",
            Timezone = "UTC",
            Locale = "en",
            NotifyTimeLocal = new TimeOnly(9, 0),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Users.Add(user);

        Subscription sub = new()
        {
            UserId = user.Id,
            Name = "Claim Sub",
            Status = SubscriptionStatus.Active,
            Amount = 19.99m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 11, 21),
            NextBillingDate = new DateOnly(2026, 12, 21),
            NotifyDaysBefore = 3,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        };
        db.Subscriptions.Add(sub);

        db.NotificationChannels.Add(new NotificationChannel
        {
            UserId = user.Id,
            Type = NotificationChannelType.Webhook,
            IsEnabled = true,
            ConfigJson = "{\"url\":\"https://hooks.example.com/test\"}",
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
        });
        await db.SaveChangesAsync();

        bool sawPendingDuringSend = false;
        string? capturedIdempotencyKey = null;
        CrashingProbeProvider probe = new(
            NotificationChannelType.Webhook,
            onSend: payload =>
            {
                capturedIdempotencyKey = payload.IdempotencyKey;
                sawPendingDuringSend = db.NotificationLogs
                    .AsNoTracking()
                    .Any(l => l.SubscriptionId == sub.Id && l.Status == NotificationDeliveryStatus.Pending);
                throw new InvalidOperationException("Simulated crash after external send.");
            });

        NotificationProcessor crashProcessor = new(db, [probe], new FixedTimeProvider(nowUtc), NullLogger<NotificationProcessor>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() => crashProcessor.ProcessDueNotificationsAsync(CancellationToken.None));

        Assert.True(sawPendingDuringSend);
        Assert.False(string.IsNullOrWhiteSpace(capturedIdempotencyKey));

        // Next worker run must see the orphaned Pending row and skip re-sending.
        RecordingProvider nextProvider = new(NotificationChannelType.Webhook, succeed: true);
        NotificationProcessor nextProcessor = new(db, [nextProvider], new FixedTimeProvider(nowUtc), NullLogger<NotificationProcessor>.Instance);
        NotificationRunResult secondRun = await nextProcessor.ProcessDueNotificationsAsync(CancellationToken.None);

        Assert.Equal(0, secondRun.SentCount);
        Assert.Equal(1, secondRun.SkippedDuplicateCount);
        Assert.Empty(nextProvider.SentPayloads);
    }

    private sealed class CrashingProbeProvider(
        NotificationChannelType channelType,
        Action<NotificationPayload> onSend) : INotificationProvider
    {
        public NotificationChannelType ChannelType { get; } = channelType;

        public Task<NotificationDeliveryResult> SendAsync(
            User user,
            NotificationChannel channel,
            NotificationPayload payload,
            CancellationToken cancellationToken)
        {
            onSend(payload);
            return Task.FromResult(NotificationDeliveryResult.Succeeded);
        }
    }

    private sealed class RecordingProvider(NotificationChannelType channelType, bool succeed) : INotificationProvider
    {
        public NotificationChannelType ChannelType { get; } = channelType;
        public List<NotificationPayload> SentPayloads { get; } = [];

        public Task<NotificationDeliveryResult> SendAsync(
            User user,
            NotificationChannel channel,
            NotificationPayload payload,
            CancellationToken cancellationToken)
        {
            if (!succeed)
            {
                return Task.FromResult(NotificationDeliveryResult.Failed("Temporary outage"));
            }

            SentPayloads.Add(payload);
            return Task.FromResult(NotificationDeliveryResult.Succeeded);
        }
    }
}
