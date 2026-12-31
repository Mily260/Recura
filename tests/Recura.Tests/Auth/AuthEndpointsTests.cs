using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Recura.Application.Auth;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Auth;

public sealed class AuthEndpointsTests
{
    private const string TestJwtSecret = "recura-integration-test-signing-key-at-least-32-bytes!";

    private static WebApplicationFactory<Program> CreateFactory(
        bool allowRegistration = true,
        Dictionary<string, string?>? extraConfig = null)
    {
        string databaseName = $"recura-auth-tests-{Guid.NewGuid():N}";

        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                Dictionary<string, string?> config = new()
                {
                    ["ALLOW_REGISTRATION"] = allowRegistration ? "true" : "false",
                    ["AUTO_MIGRATE"] = "false",
                    ["ExchangeRates:Enabled"] = "false",
                    ["BillingWorker:Enabled"] = "false",
                    ["Notifications:Enabled"] = "false",
                    ["Jwt:Secret"] = TestJwtSecret,
                    ["Jwt:Issuer"] = "recura-test",
                    ["Jwt:Audience"] = "recura-test",
                };

                if (extraConfig is not null)
                {
                    foreach (KeyValuePair<string, string?> entry in extraConfig)
                    {
                        config[entry.Key] = entry.Value;
                    }
                }

                configBuilder.AddInMemoryCollection(config);
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<RecuraDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<RecuraDbContext>>();
                services.AddDbContext<RecuraDbContext>(options =>
                    options.UseInMemoryDatabase(databaseName));
            });
        });
    }

    [Fact]
    public async Task RegisterThenGetMeSucceedsAndRejectsUnauthorizedAndDuplicate()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage unauthResponse = await client.GetAsync(new Uri("/api/v1/auth/me", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        HttpResponseMessage registerResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("Alice@Example.com", "StrongPass123!", "Chrome"));
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

        AuthResponse? auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        Assert.Equal("alice@example.com", auth.User.Email);
        Assert.Equal("PLN", auth.User.BaseCurrency);
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        HttpResponseMessage meResponse = await client.GetAsync(new Uri("/api/v1/auth/me", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        UserProfileResponse? me = await meResponse.Content.ReadFromJsonAsync<UserProfileResponse>();
        Assert.NotNull(me);
        Assert.Equal(auth.User.Id, me.Id);

        HttpResponseMessage duplicateResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("alice@example.com", "AnotherPass123!"));
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);
    }

    [Fact]
    public async Task RegisterReturnsBadRequestForInvalidPayload()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("not-an-email", "short"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AllowRegistrationFalseDisablesRegistrationEndpoint()
    {
        using WebApplicationFactory<Program> factory = CreateFactory(allowRegistration: false);
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage configResponse = await client.GetAsync(new Uri("/api/v1/auth/config", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, configResponse.StatusCode);
        AuthConfigResponse? config = await configResponse.Content.ReadFromJsonAsync<AuthConfigResponse>();
        Assert.NotNull(config);
        Assert.False(config.AllowRegistration);

        HttpResponseMessage registerResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("bob@example.com", "StrongPass123!"));
        Assert.Equal(HttpStatusCode.Forbidden, registerResponse.StatusCode);
    }

    [Fact]
    public async Task LoginValidatesCredentialsProperly()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("user@example.com", "CorrectPass123!"));

        HttpResponseMessage wrongPassword = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("user@example.com", "WrongPass123!"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);

        HttpResponseMessage unknownUser = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("nobody@example.com", "CorrectPass123!"));
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);

        HttpResponseMessage validLogin = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("USER@example.com", "CorrectPass123!"));
        Assert.Equal(HttpStatusCode.OK, validLogin.StatusCode);
    }

    [Fact]
    public async Task RefreshRotatesTokenAndRevokesSessionFamilyOnReuse()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage registerResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("rotate@example.com", "StrongPass123!"));
        AuthResponse? initial = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(initial);

        HttpResponseMessage refreshResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(initial.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);

        AuthResponse? rotated = await refreshResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(rotated);
        Assert.NotEqual(initial.RefreshToken, rotated.RefreshToken);

        HttpResponseMessage reuseResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(initial.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, reuseResponse.StatusCode);

        // After reuse detection, the rotated child token must also be revoked.
        HttpResponseMessage childAfterReuse = await client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(rotated.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, childAfterReuse.StatusCode);
    }

    [Fact]
    public async Task LogoutRevokesRefreshToken()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage registerResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("logout@example.com", "StrongPass123!"));
        AuthResponse? auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);

        HttpResponseMessage logoutResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/logout",
            new LogoutRequest(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);

        HttpResponseMessage refreshAfterLogout = await client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogout.StatusCode);
    }

    [Fact]
    public async Task UpdateMePersistsProfileChangesAndValidatesInput()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage registerResponse = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest("profile@example.com", "StrongPass123!"));
        AuthResponse? auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        HttpResponseMessage invalidUpdate = await client.PutAsJsonAsync(
            "/api/v1/auth/me",
            new UpdateProfileRequest("US", "Invalid/Zone", "de", new TimeOnly(8, 30)));
        Assert.Equal(HttpStatusCode.BadRequest, invalidUpdate.StatusCode);

        HttpResponseMessage updateResponse = await client.PutAsJsonAsync(
            "/api/v1/auth/me",
            new UpdateProfileRequest("eur", "Europe/Warsaw", "PL", new TimeOnly(8, 30)));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        UserProfileResponse? updated = await updateResponse.Content.ReadFromJsonAsync<UserProfileResponse>();
        Assert.NotNull(updated);
        Assert.Equal("EUR", updated.BaseCurrency);
        Assert.Equal("Europe/Warsaw", updated.Timezone);
        Assert.Equal("pl", updated.Locale);
        Assert.Equal(new TimeOnly(8, 30), updated.NotifyTimeLocal);
        Assert.True(updated.UpdatedAt >= auth.User.UpdatedAt);
    }

    [Fact]
    public async Task OpenApiDocumentIncludesAuthEndpoints()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/api/v1/auth/config", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/register", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/login", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/refresh", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/logout", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/me", out _));
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("too-short-secret", false, false)]
    [InlineData(Recura.Api.Auth.JwtOptions.PlaceholderSecret, false, false)]
    [InlineData(Recura.Api.Auth.JwtOptions.PlaceholderSecret, true, false)]
    [InlineData(Recura.Api.Auth.JwtOptions.DevelopmentSecret, false, false)]
    [InlineData(Recura.Api.Auth.JwtOptions.DevelopmentSecret, true, true)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef", false, true)]
    public void JwtSecretValidationRejectsWeakAndPlaceholderValues(string secret, bool allowDev, bool expected)
    {
        Assert.Equal(expected, Recura.Api.Auth.JwtOptions.IsValidSecret(secret, allowDev));
    }

    [Fact]
    public async Task AuthEndpointsEnforceRateLimitingAndFieldLengthLimits()
    {
        using WebApplicationFactory<Program> factory = CreateFactory(extraConfig: new()
        {
            ["RateLimiting:Enabled"] = "true",
            ["RateLimiting:AuthPermitLimit"] = "2",
            ["RateLimiting:WindowSeconds"] = "60",
        });
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage oversizedLogin = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("a@example.com", new string('x', 129)));
        Assert.Equal(HttpStatusCode.BadRequest, oversizedLogin.StatusCode);

        HttpResponseMessage oversizedRefresh = await client.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(new string('r', 257)));
        Assert.Equal(HttpStatusCode.BadRequest, oversizedRefresh.StatusCode);

        HttpResponseMessage thirdRequest = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("a@example.com", "WrongPass123!"));
        Assert.Equal(HttpStatusCode.TooManyRequests, thirdRequest.StatusCode);
        Assert.True(thirdRequest.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task LoginEnforcesPerAccountFailedAttemptThrottleAndEncryptionKeyValidation()
    {
        using WebApplicationFactory<Program> factory = CreateFactory(extraConfig: new()
        {
            ["RateLimiting:AuthPermitLimit"] = "100",
        });
        using HttpClient client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("locked@example.com", "CorrectPass123!"));

        for (int i = 0; i < 10; i++)
        {
            HttpResponseMessage fail = await client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new LoginRequest("locked@example.com", "WrongPass123!"));
            Assert.Equal(HttpStatusCode.Unauthorized, fail.StatusCode);
        }

        HttpResponseMessage throttled = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("locked@example.com", "CorrectPass123!"));
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        Assert.True(throttled.Headers.Contains("Retry-After"));

        using WebApplicationFactory<Program> badKeyFactory = CreateFactory(extraConfig: new()
        {
            ["ENCRYPTION_KEY"] = "too-short",
        });
        Assert.Throws<OptionsValidationException>(() => badKeyFactory.CreateClient());
    }
}
