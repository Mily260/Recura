using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Recura.Application.Auth;
using Recura.Application.Notifications;
using Recura.Application.Payments;
using Recura.Domain.Billing;
using Recura.Domain.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Auth;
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

    [Fact]
    public async Task WebPushValidatesEndpointRedactsSecretsAndRateLimitsTests()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(
            extraConfig: new()
            {
                ["RateLimiting:Enabled"] = "true",
                ["RateLimiting:NotificationTestPermitLimit"] = "1",
                ["RateLimiting:WindowSeconds"] = "60",
            });
        using HttpClient anon = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anon, "webpush-sec@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        // Private and plain HTTP Web Push endpoints must be rejected.
        HttpResponseMessage badLocal = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.WebPush,
                true,
                "{\"endpoint\":\"https://127.0.0.1/push\",\"p256dh\":\"secret-p256\",\"auth\":\"secret-auth\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badLocal.StatusCode);

        HttpResponseMessage badHttp = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.WebPush,
                true,
                "{\"endpoint\":\"http://fcm.googleapis.com/fcm/send/abc\",\"p256dh\":\"secret-p256\",\"auth\":\"secret-auth\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badHttp.StatusCode);

        // Valid public HTTPS Web Push channel is accepted, but p256dh/auth must be redacted in responses.
        HttpResponseMessage createdResp = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.WebPush,
                true,
                "{\"endpoint\":\"https://fcm.googleapis.com/fcm/send/abc\",\"p256dh\":\"secret-p256\",\"auth\":\"secret-auth\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createdResp.StatusCode);
        string createdRaw = await createdResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-p256", createdRaw, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-auth", createdRaw, StringComparison.Ordinal);
        NotificationChannelResponse? created = await createdResp.Content.ReadFromJsonAsync<NotificationChannelResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(created);

        string listRaw = await client.GetStringAsync(new Uri("/api/v1/notifications/channels", UriKind.Relative));
        Assert.DoesNotContain("secret-p256", listRaw, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-auth", listRaw, StringComparison.Ordinal);
        Assert.Contains("fcm.googleapis.com", listRaw, StringComparison.Ordinal);

        // Rate limiting on /test returns 429 on second call.
        HttpResponseMessage firstTest = await client.PostAsync(
            new Uri($"/api/v1/notifications/channels/{created.Id}/test", UriKind.Relative),
            content: null);
        Assert.Equal(HttpStatusCode.OK, firstTest.StatusCode);

        HttpResponseMessage secondTest = await client.PostAsync(
            new Uri($"/api/v1/notifications/channels/{created.Id}/test", UriKind.Relative),
            content: null);
        Assert.Equal(HttpStatusCode.TooManyRequests, secondTest.StatusCode);
    }

    [Fact]
    public async Task UpdateWebhookChannelPreservesStoredTokenWhenOmitted()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anon = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anon, "webhook-token@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        HttpResponseMessage createResp = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.Webhook,
                true,
                "{\"url\":\"https://ntfy.sh/recura-topic\",\"preset\":\"Ntfy\",\"token\":\"tk_keep_me\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        NotificationChannelResponse? created = await createResp.Content.ReadFromJsonAsync<NotificationChannelResponse>(
            TestAppFactory.JsonOptions);
        Assert.NotNull(created);
        Assert.Contains("\"hasToken\":true", created.ConfigJson, StringComparison.Ordinal);

        // Update URL/state without re-sending the token -> stored token must remain intact.
        HttpResponseMessage updateResp = await client.PutAsJsonAsync(
            $"/api/v1/notifications/channels/{created.Id}",
            new UpdateNotificationChannelRequest(
                true,
                "{\"url\":\"https://ntfy.sh/recura-topic-2\",\"preset\":\"Ntfy\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        NotificationChannelResponse? updated = await updateResp.Content.ReadFromJsonAsync<NotificationChannelResponse>(
            TestAppFactory.JsonOptions);
        Assert.NotNull(updated);
        Assert.Contains("\"hasToken\":true", updated.ConfigJson, StringComparison.Ordinal);
        Assert.DoesNotContain("tk_keep_me", updated.ConfigJson, StringComparison.Ordinal);

        using IServiceScope scope = factory.Services.CreateScope();
        RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
        ISecretProtector protector = scope.ServiceProvider.GetRequiredService<ISecretProtector>();
        NotificationChannel stored = await db.NotificationChannels.SingleAsync(c => c.Id == created.Id);
        Assert.DoesNotContain("tk_keep_me", stored.ConfigJson, StringComparison.Ordinal);
        WebhookChannelConfig? storedWebhook = NotificationChannelConfigParser.Deserialize<WebhookChannelConfig>(stored.ConfigJson);
        Assert.NotNull(storedWebhook?.Token);
        Assert.StartsWith("v1:", storedWebhook.Token, StringComparison.Ordinal);
        Assert.Equal("tk_keep_me", protector.Decrypt(storedWebhook.Token));

        // Changing origin (host) while omitting token must clear the stored secret so it never leaks to another host.
        HttpResponseMessage hostChangeResp = await client.PutAsJsonAsync(
            $"/api/v1/notifications/channels/{created.Id}",
            new UpdateNotificationChannelRequest(
                true,
                "{\"url\":\"https://evil.example.com/hook\",\"preset\":\"Ntfy\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, hostChangeResp.StatusCode);
        NotificationChannelResponse? hostChanged = await hostChangeResp.Content.ReadFromJsonAsync<NotificationChannelResponse>(
            TestAppFactory.JsonOptions);
        Assert.Contains("\"hasToken\":false", hostChanged!.ConfigJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebhookPreservesTokenForAllPresetsEncryptsWebPushBlocksRelayPatAndEnforcesCap()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anon = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anon, "hardened-notif@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        // HomeAssistant & Generic preserve token when origin stays the same.
        foreach (string preset in new[] { "HomeAssistant", "Generic" })
        {
            HttpResponseMessage createdResp = await client.PostAsJsonAsync(
                "/api/v1/notifications/channels",
                new UpsertNotificationChannelRequest(
                    NotificationChannelType.Webhook,
                    true,
                    $$"""{"url":"https://ha-{{preset.ToLowerInvariant()}}.example.com/hook/1","preset":"{{preset}}","token":"tok_{{preset}}"}"""),
                TestAppFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.Created, createdResp.StatusCode);
            NotificationChannelResponse? ch = await createdResp.Content.ReadFromJsonAsync<NotificationChannelResponse>(TestAppFactory.JsonOptions);

            HttpResponseMessage updatedResp = await client.PutAsJsonAsync(
                $"/api/v1/notifications/channels/{ch!.Id}",
                new UpdateNotificationChannelRequest(
                    true,
                    $$"""{"url":"https://ha-{{preset.ToLowerInvariant()}}.example.com/hook/2","preset":"{{preset}}"}"""),
                TestAppFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.OK, updatedResp.StatusCode);
            NotificationChannelResponse? updated = await updatedResp.Content.ReadFromJsonAsync<NotificationChannelResponse>(TestAppFactory.JsonOptions);
            Assert.Contains("\"hasToken\":true", updated!.ConfigJson, StringComparison.Ordinal);
        }

        // WebPush keys are encrypted at rest in DB.
        HttpResponseMessage pushResp = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.WebPush,
                true,
                "{\"endpoint\":\"https://fcm.googleapis.com/fcm/send/enc\",\"p256dh\":\"plain-p256dh\",\"auth\":\"plain-auth\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, pushResp.StatusCode);
        NotificationChannelResponse? pushCh = await pushResp.Content.ReadFromJsonAsync<NotificationChannelResponse>(TestAppFactory.JsonOptions);
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            ISecretProtector protector = scope.ServiceProvider.GetRequiredService<ISecretProtector>();
            NotificationChannel storedPush = await db.NotificationChannels.SingleAsync(c => c.Id == pushCh!.Id);
            Assert.DoesNotContain("plain-p256dh", storedPush.ConfigJson, StringComparison.Ordinal);
            Assert.DoesNotContain("plain-auth", storedPush.ConfigJson, StringComparison.Ordinal);
            WebPushChannelConfig? cfg = NotificationChannelConfigParser.Deserialize<WebPushChannelConfig>(storedPush.ConfigJson);
            Assert.Equal("plain-p256dh", protector.Decrypt(cfg!.P256dh));
            Assert.Equal("plain-auth", protector.Decrypt(cfg.Auth));
        }

        // Email channel rejects mismatched override address.
        HttpResponseMessage badEmail = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.Email,
                true,
                "{\"email\":\"someone-else@example.com\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badEmail.StatusCode);

        // ReadWrite PAT cannot mutate notification channels (JwtOnly).
        HttpResponseMessage patResp = await client.PostAsJsonAsync(
            "/api/v1/auth/tokens",
            new CreateApiTokenRequest("Bot", ApiTokenScope.ReadWrite, ExpiresInDays: 7),
            TestAppFactory.JsonOptions);
        CreateApiTokenResponse? pat = await patResp.Content.ReadFromJsonAsync<CreateApiTokenResponse>(TestAppFactory.JsonOptions);
        using HttpClient patClient = factory.CreateClient();
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pat!.PlaintextToken);
        HttpResponseMessage patWrite = await patClient.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(NotificationChannelType.Webhook, true, "{\"url\":\"https://hooks.example.com/pat\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, patWrite.StatusCode);

        // Channel cap (20 total) blocks creating a 21st channel.
        for (int i = 3; i < 20; i++)
        {
            HttpResponseMessage extra = await client.PostAsJsonAsync(
                "/api/v1/notifications/channels",
                new UpsertNotificationChannelRequest(NotificationChannelType.Webhook, true, $"{{\"url\":\"https://hooks-{i}.example.com/h\"}}"),
                TestAppFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.Created, extra.StatusCode);
        }

        HttpResponseMessage overCap = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(NotificationChannelType.Webhook, true, "{\"url\":\"https://hooks-over.example.com/h\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, overCap.StatusCode);
    }
}
