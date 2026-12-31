using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Recura.Api.Auth;
using Recura.Application.Auth;

namespace Recura.Tests.Auth;

public sealed class OidcEndpointsTests
{
    [Fact]
    public async Task FirstUserIsAdminNonAdminIsForbiddenAndAdminCanCrudProvidersWithSecretRedaction()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anon = factory.CreateClient();

        AuthResponse first = await TestAppFactory.RegisterUserAsync(anon, "admin@example.com");
        AuthResponse second = await TestAppFactory.RegisterUserAsync(anon, "member@example.com");
        Assert.True(first.User.IsAdmin);
        Assert.False(second.User.IsAdmin);

        using HttpClient adminClient = TestAppFactory.CreateAuthenticatedClient(factory, first.AccessToken);
        using HttpClient memberClient = TestAppFactory.CreateAuthenticatedClient(factory, second.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await memberClient.GetAsync("/api/v1/admin/oidc/providers")).StatusCode);

        HttpResponseMessage created = await adminClient.PostAsJsonAsync(
            "/api/v1/admin/oidc/providers",
            new UpsertOidcProviderRequest(
                "authentik",
                "Authentik",
                "https://auth.example.com/application/o/recura",
                "recura-client",
                "top-secret-value"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        AdminOidcProviderResponse? provider = await created.Content.ReadFromJsonAsync<AdminOidcProviderResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(provider);
        Assert.True(provider.HasClientSecret);

        // Public list exposes only slug & displayName.
        PublicOidcProviderResponse[]? pub = await anon.GetFromJsonAsync<PublicOidcProviderResponse[]>(
            "/api/v1/auth/oidc/providers",
            TestAppFactory.JsonOptions);
        PublicOidcProviderResponse singlePub = Assert.Single(pub!);
        Assert.Equal("authentik", singlePub.Slug);
        Assert.Equal("Authentik", singlePub.DisplayName);

        // Update preserving secret when ClientSecret is omitted.
        HttpResponseMessage updated = await adminClient.PutAsJsonAsync(
            $"/api/v1/admin/oidc/providers/{provider.Id}",
            new UpsertOidcProviderRequest(
                "authentik",
                "Home Authentik",
                "https://auth.example.com/application/o/recura",
                "recura-client",
                null,
                ClearClientSecret: false,
                IsEnabled: false),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        AdminOidcProviderResponse? updatedBody = await updated.Content.ReadFromJsonAsync<AdminOidcProviderResponse>(TestAppFactory.JsonOptions);
        Assert.True(updatedBody!.HasClientSecret);
        Assert.False(updatedBody.IsEnabled);

        Assert.Empty((await anon.GetFromJsonAsync<PublicOidcProviderResponse[]>("/api/v1/auth/oidc/providers", TestAppFactory.JsonOptions))!);

        Assert.Equal(HttpStatusCode.NoContent, (await adminClient.DeleteAsync($"/api/v1/admin/oidc/providers/{provider.Id}")).StatusCode);
    }

    [Fact]
    public async Task FullPkceFlowSignsInNewUserLinksVerifiedEmailAndBlocksUnverifiedConflict()
    {
        using RSA rsa = RSA.Create(2048);
        FakeIdpHandler idp = new(rsa, "https://idp.example.test", "recura-web");

        using WebApplicationFactory<Program> factory = TestAppFactory.Create(
                extraConfig: new Dictionary<string, string?> { ["RateLimiting:AuthPermitLimit"] = "100" })
            .WithWebHostBuilder(builder =>
                builder.ConfigureServices(services =>
                {
                    services.AddHttpClient(OidcFlowService.HttpClientName)
                        .ConfigurePrimaryHttpMessageHandler(() => idp);
                }));

        using HttpClient anon = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Register an existing local user (also becomes admin).
        AuthResponse existing = await TestAppFactory.RegisterUserAsync(anon, "existing@example.com", "StrongPass123!");
        using HttpClient adminClient = TestAppFactory.CreateAuthenticatedClient(factory, existing.AccessToken);

        HttpResponseMessage created = await adminClient.PostAsJsonAsync(
            "/api/v1/admin/oidc/providers",
            new UpsertOidcProviderRequest("pocket-id", "Pocket ID", "https://idp.example.test", "recura-web", "idp-secret"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        // 1. New user via OIDC -> auto-registered with null PasswordHash.
        idp.NextSubject = "sub-new-user";
        idp.NextEmail = "oidc-only@example.com";
        idp.NextEmailVerified = true;
        AuthResponse oidcUser = await CompleteOidcLoginAsync(anon, idp, "pocket-id");
        Assert.Equal("oidc-only@example.com", oidcUser.User.Email);
        Assert.False(oidcUser.User.IsAdmin);

        // OIDC-only user cannot log in via password endpoint.
        HttpResponseMessage pwLogin = await anon.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("oidc-only@example.com", "StrongPass123!"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, pwLogin.StatusCode);

        // 2. Unverified email matching existing user -> rejected (no account takeover).
        idp.NextSubject = "sub-attacker";
        idp.NextEmail = "existing@example.com";
        idp.NextEmailVerified = false;
        string unverifiedRedirect = await StartAndCallbackAsync(anon, idp, "pocket-id");
        Assert.Contains("oidc_error=email_unverified", unverifiedRedirect, StringComparison.Ordinal);

        // 3. Verified email matching existing user -> linked cleanly.
        idp.NextSubject = "sub-existing-linked";
        idp.NextEmail = "existing@example.com";
        idp.NextEmailVerified = true;
        AuthResponse linkedAuth = await CompleteOidcLoginAsync(anon, idp, "pocket-id");
        Assert.Equal(existing.User.Id, linkedAuth.User.Id);

        // 4. Mobile client flow -> redirects to recura://auth/callback with exchange code and on error.
        idp.NextSubject = "sub-mobile-user";
        idp.NextEmail = "mobile-oidc@example.com";
        idp.NextEmailVerified = true;
        string mobileRedirect = await StartAndCallbackAsync(anon, idp, "pocket-id", client: "mobile");
        Assert.StartsWith("recura://auth/callback?oidc_code=", mobileRedirect, StringComparison.Ordinal);

        string mobileCode = QueryHelpers.ParseQuery(mobileRedirect[(mobileRedirect.IndexOf('?', StringComparison.Ordinal) + 1)..])["oidc_code"].ToString();
        HttpResponseMessage mobileExchanged = await anon.PostAsJsonAsync(
            "/api/v1/auth/oidc/exchange",
            new OidcExchangeRequest(mobileCode, "Pixel 9"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, mobileExchanged.StatusCode);
        AuthResponse? mobileAuth = await mobileExchanged.Content.ReadFromJsonAsync<AuthResponse>(TestAppFactory.JsonOptions);
        Assert.Equal("mobile-oidc@example.com", mobileAuth!.User.Email);

        // Denied error with mobile state also redirects back to mobile deep-link.
        HttpResponseMessage mobileErrStart = await anon.GetAsync("/api/v1/auth/oidc/pocket-id/login?client=mobile");
        Assert.Equal(HttpStatusCode.Redirect, mobileErrStart.StatusCode);
        string mobileErrState = QueryHelpers.ParseQuery(mobileErrStart.Headers.Location!.Query)["state"].ToString();
        HttpResponseMessage mobileErrCallback = await anon.GetAsync(
            $"/api/v1/auth/oidc/pocket-id/callback?error=access_denied&state={Uri.EscapeDataString(mobileErrState)}");
        Assert.Equal(HttpStatusCode.Redirect, mobileErrCallback.StatusCode);
        Assert.Equal("recura://auth/callback?oidc_error=denied", mobileErrCallback.Headers.Location!.ToString());

        // 5. Unverified email during auto-registration is rejected (no admin escalation / squatting).
        idp.NextSubject = "sub-unverified-new";
        idp.NextEmail = "brandnew-unverified@example.com";
        idp.NextEmailVerified = false;
        string unverifiedNewRedirect = await StartAndCallbackAsync(anon, idp, "pocket-id");
        Assert.Contains("oidc_error=email_unverified", unverifiedNewRedirect, StringComparison.Ordinal);

        // 6. Web callback without matching state cookie fails (Login CSRF) without consuming victim's state.
        using HttpClient noCookieClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
        });
        HttpResponseMessage victimStart = await anon.GetAsync("/api/v1/auth/oidc/pocket-id/login");
        Uri victimAuthorize = victimStart.Headers.Location!;
        Dictionary<string, Microsoft.Extensions.Primitives.StringValues> victimQuery = QueryHelpers.ParseQuery(victimAuthorize.Query);
        idp.LastNonce = victimQuery["nonce"].ToString();
        string victimState = victimQuery["state"].ToString();
        idp.NextSubject = "sub-csrf-check";
        idp.NextEmail = "csrf-ok@example.com";
        idp.NextEmailVerified = true;

        HttpResponseMessage csrfAttempt = await noCookieClient.GetAsync(
            $"/api/v1/auth/oidc/pocket-id/callback?code=auth-code-123&state={Uri.EscapeDataString(victimState)}");
        Assert.Contains("oidc_error=invalid_state", csrfAttempt.Headers.Location!.ToString(), StringComparison.Ordinal);

        // Victim's own session with the cookie still completes and only one concurrent exchange succeeds.
        HttpResponseMessage victimCallback = await anon.GetAsync(
            $"/api/v1/auth/oidc/pocket-id/callback?code=auth-code-123&state={Uri.EscapeDataString(victimState)}");
        string victimLoc = victimCallback.Headers.Location!.ToString();
        string exchangeCode = QueryHelpers.ParseQuery(victimLoc[(victimLoc.IndexOf('?', StringComparison.Ordinal) + 1)..])["oidc_code"].ToString();
        Task<HttpResponseMessage>[] exchangeCalls =
        [
            anon.PostAsJsonAsync("/api/v1/auth/oidc/exchange", new OidcExchangeRequest(exchangeCode), TestAppFactory.JsonOptions),
            anon.PostAsJsonAsync("/api/v1/auth/oidc/exchange", new OidcExchangeRequest(exchangeCode), TestAppFactory.JsonOptions),
        ];
        HttpResponseMessage[] exchangeResults = await Task.WhenAll(exchangeCalls);
        Assert.Single(exchangeResults, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(exchangeResults, r => r.StatusCode == HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DiscoveryValidationRejectsIssuerMismatchAndInsecureEndpointsAndValidatorBlocksMetadataIps()
    {
        UpsertOidcProviderRequestValidator validator = new();
        Assert.False((await validator.ValidateAsync(new UpsertOidcProviderRequest("bad", "Bad", "https://169.254.169.254", "c", null))).IsValid);
        Assert.False((await validator.ValidateAsync(new UpsertOidcProviderRequest("bad", "Bad", "https://100.100.100.200", "c", null))).IsValid);
        Assert.False((await validator.ValidateAsync(new UpsertOidcProviderRequest("bad", "Bad", "http://example.com", "c", null))).IsValid);
        Assert.False((await validator.ValidateAsync(new UpsertOidcProviderRequest("bad", "Bad", "https://user:pass@idp.example.test", "c", null))).IsValid);

        using RSA rsa = RSA.Create(2048);
        FakeIdpHandler idp = new(rsa, "https://idp.example.test", "recura-web")
        {
            DiscoveryIssuerOverride = "https://evil.example.test",
        };
        using WebApplicationFactory<Program> factory = TestAppFactory.Create()
            .WithWebHostBuilder(builder =>
                builder.ConfigureServices(services =>
                    services.AddHttpClient(OidcFlowService.HttpClientName)
                        .ConfigurePrimaryHttpMessageHandler(() => idp)));
        using HttpClient anon = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        AuthResponse admin = await TestAppFactory.RegisterUserAsync(anon, "oidc-sec@example.com");
        using HttpClient adminClient = TestAppFactory.CreateAuthenticatedClient(factory, admin.AccessToken);

        await adminClient.PostAsJsonAsync(
            "/api/v1/admin/oidc/providers",
            new UpsertOidcProviderRequest("bad-iss", "Bad Iss", "https://idp.example.test", "recura-web", "secret"),
            TestAppFactory.JsonOptions);

        HttpResponseMessage mismatchStart = await anon.GetAsync("/api/v1/auth/oidc/bad-iss/login");
        Assert.Contains("oidc_error=provider_error", mismatchStart.Headers.Location!.ToString(), StringComparison.Ordinal);

        // Non-HTTPS token endpoint must be rejected for an HTTPS issuer.
        idp.DiscoveryIssuerOverride = null;
        idp.TokenEndpointOverride = "http://idp.example.test/token";
        HttpResponseMessage httpTokenStart = await anon.GetAsync("/api/v1/auth/oidc/bad-iss/login");
        Assert.Contains("oidc_error=provider_error", httpTokenStart.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    private static async Task<string> StartAndCallbackAsync(HttpClient anon, FakeIdpHandler idp, string slug, string? client = null)
    {
        string loginUrl = string.IsNullOrEmpty(client)
            ? $"/api/v1/auth/oidc/{slug}/login"
            : $"/api/v1/auth/oidc/{slug}/login?client={Uri.EscapeDataString(client)}";
        HttpResponseMessage start = await anon.GetAsync(loginUrl);
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        Uri authorizeUri = start.Headers.Location!;
        Dictionary<string, Microsoft.Extensions.Primitives.StringValues> query = QueryHelpers.ParseQuery(authorizeUri.Query);
        idp.LastNonce = query["nonce"].ToString();
        string state = query["state"].ToString();

        HttpResponseMessage callback = await anon.GetAsync($"/api/v1/auth/oidc/{slug}/callback?code=auth-code-123&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        return callback.Headers.Location!.ToString();
    }

    private static async Task<AuthResponse> CompleteOidcLoginAsync(HttpClient anon, FakeIdpHandler idp, string slug)
    {
        string redirect = await StartAndCallbackAsync(anon, idp, slug);
        string queryPart = redirect[(redirect.IndexOf('?', StringComparison.Ordinal) + 1)..];
        string oidcCode = QueryHelpers.ParseQuery(queryPart)["oidc_code"].ToString();
        Assert.NotEmpty(oidcCode);

        HttpResponseMessage exchanged = await anon.PostAsJsonAsync(
            "/api/v1/auth/oidc/exchange",
            new OidcExchangeRequest(oidcCode, "Browser"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, exchanged.StatusCode);
        return (await exchanged.Content.ReadFromJsonAsync<AuthResponse>(TestAppFactory.JsonOptions))!;
    }

    private sealed class FakeIdpHandler(RSA rsa, string issuer, string clientId) : HttpMessageHandler
    {
        private readonly RsaSecurityKey _key = new(rsa) { KeyId = "kid-1" };
        private readonly JsonWebTokenHandler _handler = new();

        public string NextSubject { get; set; } = "sub-1";
        public string NextEmail { get; set; } = "user@example.com";
        public bool NextEmailVerified { get; set; } = true;
        public string LastNonce { get; set; } = string.Empty;
        public string? DiscoveryIssuerOverride { get; set; }
        public string? TokenEndpointOverride { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string url = request.RequestUri!.ToString();
            if (url.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal))
            {
                return JsonOk(new
                {
                    issuer = DiscoveryIssuerOverride ?? issuer,
                    authorization_endpoint = $"{issuer}/authorize",
                    token_endpoint = TokenEndpointOverride ?? $"{issuer}/token",
                    jwks_uri = $"{issuer}/jwks",
                });
            }

            if (url == $"{issuer}/jwks")
            {
                JsonWebKey jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(_key);
                jwk.Use = "sig";
                jwk.Alg = SecurityAlgorithms.RsaSha256;
                return JsonOk(new { keys = new[] { new { kty = jwk.Kty, kid = jwk.Kid, use = jwk.Use, alg = jwk.Alg, n = jwk.N, e = jwk.E } } });
            }

            if (url == $"{issuer}/token")
            {
                DateTime now = DateTime.UtcNow;
                string idToken = _handler.CreateToken(new SecurityTokenDescriptor
                {
                    Issuer = issuer,
                    Audience = clientId,
                    NotBefore = now.AddMinutes(-1),
                    Expires = now.AddMinutes(10),
                    SigningCredentials = new SigningCredentials(_key, SecurityAlgorithms.RsaSha256),
                    Claims = new Dictionary<string, object>
                    {
                        [JwtRegisteredClaimNames.Sub] = NextSubject,
                        [JwtRegisteredClaimNames.Email] = NextEmail,
                        ["email_verified"] = NextEmailVerified,
                        ["nonce"] = LastNonce,
                    },
                });
                return JsonOk(new { access_token = "idp-at", id_token = idToken, token_type = "Bearer" });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static Task<HttpResponseMessage> JsonOk(object body) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
            });
    }
}
