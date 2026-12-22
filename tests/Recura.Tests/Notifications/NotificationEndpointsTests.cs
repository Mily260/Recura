using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Recura.Application.Auth;
using Recura.Application.Notifications;
using Recura.Application.Payments;
using Recura.Domain.Billing;
using Recura.Domain.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Notifications;

public sealed class NotificationEndpointsTests
{
    [Fact]
    public async Task NotificationChannelCrudWebhookPolicyAndIsolationWorkProperly()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(
            extraConfig: new() { ["Notifications:AllowLanHttpWebhooks"] = "false" });
        using HttpClient anon = factory.CreateClient();

        AuthResponse alice = await TestAppFactory.RegisterUserAsync(anon, "alice-notif@example.com");
        AuthResponse bob = await TestAppFactory.RegisterUserAsync(anon, "bob-notif@example.com");

        using HttpClient aliceClient = TestAppFactory.CreateAuthenticatedClient(factory, alice.AccessToken);
        using HttpClient bobClient = TestAppFactory.CreateAuthenticatedClient(factory, bob.AccessToken);

        NotificationConfigResponse? config = await aliceClient.GetFromJsonAsync<NotificationConfigResponse>(
            "/api/v1/notifications/config",
            TestAppFactory.JsonOptions);
        Assert.NotNull(config);
        Assert.False(config.AllowLanHttpWebhooks);

        // Plain HTTP LAN webhook must be rejected when AllowLanHttpWebhooks == false.
        HttpResponseMessage rejectedHttp = await aliceClient.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.Webhook,
                true,
                "{\"url\":\"http://192.168.1.20:8080/hook\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, rejectedHttp.StatusCode);

        // HTTPS webhook succeeds.
        HttpResponseMessage createdResp = await aliceClient.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.Webhook,
                true,
                "{\"url\":\"https://hooks.example.com/alice\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createdResp.StatusCode);
        NotificationChannelResponse? created = await createdResp.Content.ReadFromJsonAsync<NotificationChannelResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(created);

        // Cross-user isolation: Bob cannot modify or delete Alice's channel.
        HttpResponseMessage bobUpdate = await bobClient.PutAsJsonAsync(
            $"/api/v1/notifications/channels/{created.Id}",
            new UpdateNotificationChannelRequest(false, null),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, bobUpdate.StatusCode);

        HttpResponseMessage bobDelete = await bobClient.DeleteAsync(new Uri($"/api/v1/notifications/channels/{created.Id}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, bobDelete.StatusCode);

        // Alice can toggle and delete her own channel.
        HttpResponseMessage aliceUpdate = await aliceClient.PutAsJsonAsync(
            $"/api/v1/notifications/channels/{created.Id}",
            new UpdateNotificationChannelRequest(false, null),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, aliceUpdate.StatusCode);

        HttpResponseMessage aliceDelete = await aliceClient.DeleteAsync(new Uri($"/api/v1/notifications/channels/{created.Id}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NoContent, aliceDelete.StatusCode);
    }

    [Fact]
    public async Task LanHttpWebhookAllowedWhenConfigured()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(
            extraConfig: new() { ["Notifications:AllowLanHttpWebhooks"] = "true" });
        using HttpClient anon = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anon, "lan@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.Webhook,
                true,
                "{\"url\":\"http://192.168.1.20:8080/ntfy\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task PaymentRecordsEndpointFiltersAndIsolatesByUser()
    {
        DateTimeOffset nowUtc = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anon = factory.CreateClient();

        AuthResponse alice = await TestAppFactory.RegisterUserAsync(anon, "alice-pay@example.com");
        AuthResponse bob = await TestAppFactory.RegisterUserAsync(anon, "bob-pay@example.com");

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            Subscription aliceSub = new()
            {
                UserId = alice.User.Id,
                Name = "Spotify",
                Status = SubscriptionStatus.Active,
                Amount = 23.99m,
                Currency = "PLN",
                IntervalUnit = BillingIntervalUnit.Month,
                IntervalCount = 1,
                BillingAnchorDate = new DateOnly(2026, 11, 1),
                NextBillingDate = new DateOnly(2027, 1, 1),
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
            };
            db.Subscriptions.Add(aliceSub);
            db.PaymentRecords.AddRange(
                new PaymentRecord
                {
                    SubscriptionId = aliceSub.Id,
                    UserId = alice.User.Id,
                    BillingDate = new DateOnly(2026, 11, 1),
                    AmountOriginal = 23.99m,
                    CurrencyOriginal = "PLN",
                    ExchangeRateUsed = 1m,
                    AmountBase = 23.99m,
                    CurrencyBase = "PLN",
                    CreatedAt = nowUtc,
                },
                new PaymentRecord
                {
                    SubscriptionId = aliceSub.Id,
                    UserId = alice.User.Id,
                    BillingDate = new DateOnly(2026, 12, 1),
                    AmountOriginal = 23.99m,
                    CurrencyOriginal = "PLN",
                    ExchangeRateUsed = 1m,
                    AmountBase = 23.99m,
                    CurrencyBase = "PLN",
                    CreatedAt = nowUtc,
                });
            await db.SaveChangesAsync();
        }

        using HttpClient aliceClient = TestAppFactory.CreateAuthenticatedClient(factory, alice.AccessToken);
        using HttpClient bobClient = TestAppFactory.CreateAuthenticatedClient(factory, bob.AccessToken);

        PaymentRecordResponse[]? aliceAll = await aliceClient.GetFromJsonAsync<PaymentRecordResponse[]>(
            "/api/v1/payment-records",
            TestAppFactory.JsonOptions);
        Assert.NotNull(aliceAll);
        Assert.Equal(2, aliceAll.Length);

        PaymentRecordResponse[]? aliceDec = await aliceClient.GetFromJsonAsync<PaymentRecordResponse[]>(
            "/api/v1/payment-records?from=2026-12-01&to=2026-12-31",
            TestAppFactory.JsonOptions);
        Assert.NotNull(aliceDec);
        Assert.Single(aliceDec);
        Assert.Equal(new DateOnly(2026, 12, 1), aliceDec[0].BillingDate);

        PaymentRecordResponse[]? bobAll = await bobClient.GetFromJsonAsync<PaymentRecordResponse[]>(
            "/api/v1/payment-records",
            TestAppFactory.JsonOptions);
        Assert.NotNull(bobAll);
        Assert.Empty(bobAll);
    }
}
