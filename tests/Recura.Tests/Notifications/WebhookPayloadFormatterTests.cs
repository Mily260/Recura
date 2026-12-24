using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Recura.Application.Auth;
using Recura.Application.Notifications;
using Recura.Domain.Notifications;
using Recura.Infrastructure.Notifications;

namespace Recura.Tests.Notifications;

public sealed class WebhookPayloadFormatterTests
{
    private static readonly NotificationPayload SamplePayload = new(
        NotificationKind.TrialEnding,
        "Trial ending soon: Spotify",
        "Free trial for Spotify ends on 2026-12-30.",
        new DateOnly(2026, 12, 30),
        SubscriptionName: "Spotify",
        Amount: 23.99m,
        Currency: "PLN",
        IdempotencyKey: "key-1");

    [Fact]
    public async Task FormatsAllSixPresetsWithExpectedBodiesAndHeaders()
    {
        using HttpRequestMessage generic = WebhookPayloadFormatter.BuildRequest(
            new WebhookChannelConfig("https://hooks.example/generic", WebhookPreset.Generic),
            SamplePayload);
        string genericBody = await generic.Content!.ReadAsStringAsync();
        Assert.Contains("\"source\":\"recura\"", genericBody, StringComparison.Ordinal);
        Assert.Equal("key-1", generic.Headers.GetValues("Idempotency-Key").Single());

        using HttpRequestMessage discord = WebhookPayloadFormatter.BuildRequest(
            new WebhookChannelConfig("https://discord.com/api/webhooks/1/abc", WebhookPreset.Discord),
            SamplePayload);
        using JsonDocument discordDoc = JsonDocument.Parse(await discord.Content!.ReadAsStringAsync());
        Assert.Contains("**Trial ending soon: Spotify**", discordDoc.RootElement.GetProperty("content").GetString(), StringComparison.Ordinal);

        using HttpRequestMessage ntfy = WebhookPayloadFormatter.BuildRequest(
            new WebhookChannelConfig("https://ntfy.sh/recura-alerts", WebhookPreset.Ntfy, Token: "tk_secret"),
            SamplePayload);
        Assert.Equal("text/plain", ntfy.Content!.Headers.ContentType?.MediaType);
        Assert.Equal("Trial ending soon: Spotify", ntfy.Headers.GetValues("Title").Single());
        Assert.Equal("high", ntfy.Headers.GetValues("Priority").Single());
        Assert.Equal("Bearer", ntfy.Headers.Authorization?.Scheme);
        Assert.Equal("tk_secret", ntfy.Headers.Authorization?.Parameter);

        using HttpRequestMessage gotify = WebhookPayloadFormatter.BuildRequest(
            new WebhookChannelConfig("https://gotify.example/message", WebhookPreset.Gotify, Token: "app-token"),
            SamplePayload);
        using JsonDocument gotifyDoc = JsonDocument.Parse(await gotify.Content!.ReadAsStringAsync());
        Assert.Equal(8, gotifyDoc.RootElement.GetProperty("priority").GetInt32());
        Assert.Equal("app-token", gotify.Headers.GetValues("X-Gotify-Key").Single());

        using HttpRequestMessage telegram = WebhookPayloadFormatter.BuildRequest(
            new WebhookChannelConfig("https://api.telegram.org/bot123/sendMessage", WebhookPreset.Telegram, ChatId: "998877"),
            SamplePayload);
        using JsonDocument telegramDoc = JsonDocument.Parse(await telegram.Content!.ReadAsStringAsync());
        Assert.Equal("998877", telegramDoc.RootElement.GetProperty("chat_id").GetString());
        Assert.Contains("Spotify", telegramDoc.RootElement.GetProperty("text").GetString(), StringComparison.Ordinal);

        using HttpRequestMessage ha = WebhookPayloadFormatter.BuildRequest(
            new WebhookChannelConfig("https://ha.example/api/webhook/recura", WebhookPreset.HomeAssistant, Token: "ha-tok"),
            SamplePayload);
        Assert.Equal("ha-tok", ha.Headers.Authorization?.Parameter);
        Assert.Contains("\"subscriptionName\":\"Spotify\"", await ha.Content!.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebhookEndpointValidatesTelegramChatIdAndRedactsSecretToken()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anon = factory.CreateClient();
        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anon, "preset-test@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        // Telegram without chatId -> 400
        HttpResponseMessage badTelegram = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.Webhook,
                true,
                """{"url":"https://api.telegram.org/bot123/sendMessage","preset":"Telegram"}"""),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badTelegram.StatusCode);

        // Ntfy with token -> 200 and token is NOT leaked in response
        HttpResponseMessage saved = await client.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.Webhook,
                true,
                """{"url":"https://ntfy.sh/recura-demo","preset":"Ntfy","token":"super-secret-token"}"""),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);

        NotificationChannelResponse? channel = await saved.Content.ReadFromJsonAsync<NotificationChannelResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(channel);
        Assert.DoesNotContain("super-secret-token", channel.ConfigJson, StringComparison.Ordinal);
        Assert.Contains("\"preset\":\"Ntfy\"", channel.ConfigJson, StringComparison.Ordinal);
        Assert.Contains("\"hasToken\":true", channel.ConfigJson, StringComparison.Ordinal);
    }
}
