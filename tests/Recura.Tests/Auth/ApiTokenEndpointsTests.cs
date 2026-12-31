using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Recura.Application.Auth;
using Recura.Application.Categories;
using Recura.Domain.Users;

namespace Recura.Tests.Auth;

public sealed class ApiTokenEndpointsTests
{
    [Fact]
    public async Task ReadOnlyPatAllowsReadsDeniesWritesAndCannotManageTokens()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anon = factory.CreateClient();
        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anon, "pat-ro@example.com");
        using HttpClient jwtClient = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        HttpResponseMessage created = await jwtClient.PostAsJsonAsync(
            "/api/v1/auth/tokens",
            new CreateApiTokenRequest("Home Assistant", ApiTokenScope.ReadOnly, ExpiresInDays: 30),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        CreateApiTokenResponse? tokenRes = await created.Content.ReadFromJsonAsync<CreateApiTokenResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(tokenRes);
        Assert.StartsWith("rec_", tokenRes.PlaintextToken, StringComparison.Ordinal);

        using HttpClient patClient = factory.CreateClient();
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenRes.PlaintextToken);

        Assert.Equal(HttpStatusCode.OK, (await patClient.GetAsync("/api/v1/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patClient.GetAsync("/api/v1/categories")).StatusCode);

        // ReadOnly PAT must not mutate data or manage tokens.
        HttpResponseMessage writeAttempt = await patClient.PostAsJsonAsync(
            "/api/v1/categories",
            new CategoryRequest("Blocked", "#112233", "tag"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, writeAttempt.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patClient.GetAsync("/api/v1/auth/tokens")).StatusCode);

        // Verify LastUsedAt was updated and revocation immediately invalidates the token.
        ApiTokenResponse[]? listed = await jwtClient.GetFromJsonAsync<ApiTokenResponse[]>("/api/v1/auth/tokens", TestAppFactory.JsonOptions);
        ApiTokenResponse listedToken = Assert.Single(listed!);
        Assert.NotNull(listedToken.LastUsedAt);

        Assert.Equal(HttpStatusCode.NoContent, (await jwtClient.DeleteAsync($"/api/v1/auth/tokens/{listedToken.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await patClient.GetAsync("/api/v1/dashboard")).StatusCode);
    }

    [Fact]
    public async Task ReadWritePatAllowsWritesAndExpiredPatIsRejected()
    {
        MutableTimeProvider time = new(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(time);
        using HttpClient anon = factory.CreateClient();
        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anon, "pat-rw@example.com");
        using HttpClient jwtClient = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        HttpResponseMessage created = await jwtClient.PostAsJsonAsync(
            "/api/v1/auth/tokens",
            new CreateApiTokenRequest("Automation", ApiTokenScope.ReadWrite, ExpiresInDays: 1),
            TestAppFactory.JsonOptions);
        CreateApiTokenResponse? tokenRes = await created.Content.ReadFromJsonAsync<CreateApiTokenResponse>(TestAppFactory.JsonOptions);

        using HttpClient patClient = factory.CreateClient();
        patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenRes!.PlaintextToken);

        HttpResponseMessage writeAttempt = await patClient.PostAsJsonAsync(
            "/api/v1/categories",
            new CategoryRequest("From Script", "#112233", "tag"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, writeAttempt.StatusCode);

        // Still cannot manage PATs, edit profile settings, or import backups.
        Assert.Equal(HttpStatusCode.Forbidden, (await patClient.GetAsync("/api/v1/auth/tokens")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await patClient.PutAsJsonAsync(
                "/api/v1/auth/me",
                new UpdateProfileRequest("EUR", "UTC", "en", new TimeOnly(9, 0)),
                TestAppFactory.JsonOptions)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await patClient.PostAsJsonAsync("/api/v1/data/import", new { }, TestAppFactory.JsonOptions)).StatusCode);

        // After expiry -> 401.
        time.Advance(TimeSpan.FromDays(2));
        Assert.Equal(HttpStatusCode.Unauthorized, (await patClient.GetAsync("/api/v1/dashboard")).StatusCode);

        // Re-authenticate (original 15m JWT also expired) and verify the expired PAT does not consume the 50-token cap.
        HttpResponseMessage relogin = await anon.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("pat-rw@example.com", "StrongPass123!"),
            TestAppFactory.JsonOptions);
        relogin.EnsureSuccessStatusCode();
        AuthResponse freshAuth = (await relogin.Content.ReadFromJsonAsync<AuthResponse>(TestAppFactory.JsonOptions))!;
        using HttpClient freshJwtClient = TestAppFactory.CreateAuthenticatedClient(factory, freshAuth.AccessToken);

        for (int i = 0; i < 50; i++)
        {
            HttpResponseMessage resp = await freshJwtClient.PostAsJsonAsync(
                "/api/v1/auth/tokens",
                new CreateApiTokenRequest($"Tok-{i}", ApiTokenScope.ReadOnly, ExpiresInDays: 10),
                TestAppFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        }

        HttpResponseMessage overLimit = await freshJwtClient.PostAsJsonAsync(
            "/api/v1/auth/tokens",
            new CreateApiTokenRequest("Tok-51", ApiTokenScope.ReadOnly, ExpiresInDays: 10),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, overLimit.StatusCode);
    }

    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now += delta;
    }
}
