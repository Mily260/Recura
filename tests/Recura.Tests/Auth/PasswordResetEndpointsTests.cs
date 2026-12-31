using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Recura.Application.Auth;
using Recura.Infrastructure.Notifications;

namespace Recura.Tests.Auth;

public sealed partial class PasswordResetEndpointsTests
{
    private static readonly Dictionary<string, string?> ResetConfig = new() { ["PUBLIC_BASE_URL"] = "https://recura.example" };

    [Fact]
    public async Task ResetIsDisabledWithoutSmtpAndPublicBaseUrl()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient client = factory.CreateClient();

        AuthConfigResponse? config = await client.GetFromJsonAsync<AuthConfigResponse>(
            "/api/v1/auth/config",
            TestAppFactory.JsonOptions);
        Assert.False(config!.PasswordResetEnabled);

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/v1/auth/forgot-password",
            new ForgotPasswordRequest("a@example.com"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UnknownEmailGetsAcceptedWithoutSendingMail()
    {
        using FakeEmailSender sender = new();
        using WebApplicationFactory<Program> factory = CreateFactory(sender);
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/v1/auth/forgot-password",
            new ForgotPasswordRequest("nobody@example.com"));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task ResetTokenWorksOnceUsesFragmentAndRevokesRefreshAndApiTokens()
    {
        using FakeEmailSender sender = new();
        using WebApplicationFactory<Program> factory = CreateFactory(sender);
        using HttpClient client = factory.CreateClient();
        AuthResponse auth = await TestAppFactory.RegisterUserAsync(client, "reset@example.com", "OldPassword123!");

        using HttpClient jwtClient = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);
        HttpResponseMessage patResp = await jwtClient.PostAsJsonAsync(
            "/api/v1/auth/tokens",
            new CreateApiTokenRequest("SurvivingPat", Recura.Domain.Users.ApiTokenScope.ReadWrite, null),
            TestAppFactory.JsonOptions);
        patResp.EnsureSuccessStatusCode();
        CreateApiTokenResponse pat = (await patResp.Content.ReadFromJsonAsync<CreateApiTokenResponse>(TestAppFactory.JsonOptions))!;

        HttpResponseMessage forgot = await client.PostAsJsonAsync(
            "/api/v1/auth/forgot-password",
            new ForgotPasswordRequest("RESET@example.com"));
        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);

        string message = await sender.WaitForMessageAsync(0);
        Assert.Contains("/#reset_token=", message, StringComparison.Ordinal);
        string token = TokenRegex().Match(message).Groups[1].Value;
        Assert.NotEmpty(token);

        HttpResponseMessage reset = await client.PostAsJsonAsync(
            "/api/v1/auth/reset-password",
            new ResetPasswordRequest(token, "NewPassword123!"));
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        HttpResponseMessage reuse = await client.PostAsJsonAsync(
            "/api/v1/auth/reset-password",
            new ResetPasswordRequest(token, "AnotherPassword123!"));
        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);

        HttpResponseMessage oldLogin = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("reset@example.com", "OldPassword123!"));
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        HttpResponseMessage newLogin = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("reset@example.com", "NewPassword123!"));
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);

        HttpResponseMessage oldRefresh = await client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, oldRefresh.StatusCode);

        using HttpClient patClient = TestAppFactory.CreateAuthenticatedClient(factory, pat.PlaintextToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await patClient.GetAsync("/api/v1/dashboard")).StatusCode);
    }

    [Fact]
    public async Task ExpiredCooldownAndSupersededTokensAreHandled()
    {
        using FakeEmailSender sender = new();
        FakeTimeProvider time = new(DateTimeOffset.Parse("2026-12-24T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        using WebApplicationFactory<Program> factory = CreateFactory(sender, time);
        using HttpClient client = factory.CreateClient();
        await TestAppFactory.RegisterUserAsync(client, "expire@example.com");

        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest("expire@example.com"));
        string firstMsg = await sender.WaitForMessageAsync(0);

        // Immediate repeat inside 60s cooldown returns 202 without sending another email.
        HttpResponseMessage cooldown = await client.PostAsJsonAsync(
            "/api/v1/auth/forgot-password",
            new ForgotPasswordRequest("expire@example.com"));
        Assert.Equal(HttpStatusCode.Accepted, cooldown.StatusCode);
        await Task.Delay(50);
        Assert.Single(sender.Messages);

        time.Advance(TimeSpan.FromMinutes(2));
        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest("expire@example.com"));
        string secondMsg = await sender.WaitForMessageAsync(1);

        string first = TokenRegex().Match(firstMsg).Groups[1].Value;
        string second = TokenRegex().Match(secondMsg).Groups[1].Value;

        HttpResponseMessage superseded = await client.PostAsJsonAsync(
            "/api/v1/auth/reset-password",
            new ResetPasswordRequest(first, "NewPassword123!"));
        Assert.Equal(HttpStatusCode.BadRequest, superseded.StatusCode);

        time.Advance(TimeSpan.FromHours(2));
        HttpResponseMessage expired = await client.PostAsJsonAsync(
            "/api/v1/auth/reset-password",
            new ResetPasswordRequest(second, "NewPassword123!"));
        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);
    }

    private static WebApplicationFactory<Program> CreateFactory(FakeEmailSender sender, TimeProvider? time = null) =>
        TestAppFactory.Create(time, ResetConfig).WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(sender);
            }));

    [GeneratedRegex(@"#reset_token=([A-Za-z0-9_\-]+)")]
    private static partial Regex TokenRegex();

    private sealed class FakeEmailSender : IEmailSender, IDisposable
    {
        private readonly List<string> _messages = [];
        private readonly Lock _gate = new();
        private readonly SemaphoreSlim _signal = new(0);

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_gate)
                {
                    return [.. _messages];
                }
            }
        }

        public bool IsConfigured => true;

        public Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _messages.Add(body);
            }

            _signal.Release();
            return Task.CompletedTask;
        }

        public async Task<string> WaitForMessageAsync(int index)
        {
            using CancellationTokenSource cts = new(TimeSpan.FromSeconds(5));
            while (true)
            {
                lock (_gate)
                {
                    if (_messages.Count > index)
                    {
                        return _messages[index];
                    }
                }

                await _signal.WaitAsync(cts.Token);
            }
        }

        public void Dispose() => _signal.Dispose();
    }

    private sealed class FakeTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
