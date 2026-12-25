using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Recura.Domain.Users;
using Recura.Infrastructure.Auth;

namespace Recura.Api.Auth;

public sealed record OidcDiscoveryDocument(
    [property: JsonPropertyName("issuer")] string Issuer,
    [property: JsonPropertyName("authorization_endpoint")] string AuthorizationEndpoint,
    [property: JsonPropertyName("token_endpoint")] string TokenEndpoint,
    [property: JsonPropertyName("jwks_uri")] string JwksUri);

public sealed record OidcPendingState(
    Guid ProviderId,
    string CodeVerifier,
    string Nonce,
    string RedirectUri,
    bool IsMobile = false);

public sealed record OidcValidatedIdentity(
    string Subject,
    string? Email,
    bool EmailVerified);

// shortcut: OIDC login state and 60s exchange codes live in IMemoryCache (single-instance); move to DB/Redis when scaling horizontally.
public sealed class OidcFlowService(
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache,
    ISecretProtector secretProtector,
    TimeProvider timeProvider)
{
    public const string HttpClientName = "oidc";
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ExchangeCodeLifetime = TimeSpan.FromSeconds(60);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly JsonWebTokenHandler _tokenHandler = new() { MapInboundClaims = false };

    public async Task<string> BuildAuthorizeUrlAsync(
        OidcProvider provider,
        string redirectUri,
        CancellationToken cancellationToken,
        bool isMobile = false)
    {
        OidcDiscoveryDocument discovery = await FetchDiscoveryAsync(provider.Issuer, cancellationToken);

        string state = RandomToken();
        string nonce = RandomToken();
        string codeVerifier = RandomToken();
        string codeChallenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        cache.Set(StateKey(state), new OidcPendingState(provider.Id, codeVerifier, nonce, redirectUri, isMobile), StateLifetime);

        Dictionary<string, string?> query = new()
        {
            ["client_id"] = provider.ClientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = provider.Scopes,
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
        };

        return QueryHelpers.AddQueryString(discovery.AuthorizationEndpoint, query);
    }

    public bool TryConsumeState(string state, out OidcPendingState? pending)
    {
        string key = StateKey(state);
        if (cache.TryGetValue(key, out OidcPendingState? found) && found is not null)
        {
            cache.Remove(key);
            pending = found;
            return true;
        }

        pending = null;
        return false;
    }

    public async Task<OidcValidatedIdentity> ExchangeCodeAndValidateIdTokenAsync(
        OidcProvider provider,
        OidcPendingState pending,
        string authorizationCode,
        CancellationToken cancellationToken)
    {
        OidcDiscoveryDocument discovery = await FetchDiscoveryAsync(provider.Issuer, cancellationToken);

        Dictionary<string, string> form = new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = authorizationCode,
            ["redirect_uri"] = pending.RedirectUri,
            ["client_id"] = provider.ClientId,
            ["code_verifier"] = pending.CodeVerifier,
        };

        if (!string.IsNullOrWhiteSpace(provider.ClientSecretEncrypted))
        {
            form["client_secret"] = secretProtector.Decrypt(provider.ClientSecretEncrypted);
        }

        HttpClient client = httpClientFactory.CreateClient(HttpClientName);
        using FormUrlEncodedContent content = new(form);
        using HttpResponseMessage tokenResponse = await client.PostAsync(discovery.TokenEndpoint, content, cancellationToken);
        if (!tokenResponse.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"OIDC token endpoint returned HTTP {(int)tokenResponse.StatusCode}.");
        }

        using JsonDocument tokenDoc = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(cancellationToken));
        if (!tokenDoc.RootElement.TryGetProperty("id_token", out JsonElement idTokenEl) ||
            string.IsNullOrWhiteSpace(idTokenEl.GetString()))
        {
            throw new InvalidOperationException("OIDC token response did not contain an id_token.");
        }

        string idToken = idTokenEl.GetString()!;
        string jwksJson = await client.GetStringAsync(discovery.JwksUri, cancellationToken);
        JsonWebKeySet jwks = new(jwksJson);

        TokenValidationParameters parameters = new()
        {
            ValidateIssuer = true,
            ValidIssuer = discovery.Issuer,
            ValidateAudience = true,
            ValidAudience = provider.ClientId,
            ValidateLifetime = true,
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = jwks.GetSigningKeys(),
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                DateTime now = timeProvider.GetUtcNow().UtcDateTime;
                DateTime skewedNowFuture = now.AddMinutes(2);
                DateTime skewedNowPast = now.AddMinutes(-2);
                return (!notBefore.HasValue || skewedNowFuture >= notBefore.Value)
                    && (!expires.HasValue || skewedNowPast <= expires.Value);
            },
        };

        TokenValidationResult result = await _tokenHandler.ValidateTokenAsync(idToken, parameters);
        if (!result.IsValid)
        {
            throw new SecurityTokenValidationException("OIDC id_token validation failed.", result.Exception);
        }

        string? tokenNonce = GetStringClaim(result.Claims, "nonce");
        if (!string.Equals(tokenNonce, pending.Nonce, StringComparison.Ordinal))
        {
            throw new SecurityTokenValidationException("OIDC nonce mismatch.");
        }

        string? subject = GetStringClaim(result.Claims, JwtRegisteredClaimNames.Sub);
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new SecurityTokenValidationException("OIDC id_token is missing 'sub'.");
        }

        string? email = GetStringClaim(result.Claims, JwtRegisteredClaimNames.Email);
        bool emailVerified = GetBoolClaim(result.Claims, "email_verified");

        return new OidcValidatedIdentity(subject.Trim(), email?.Trim().ToLowerInvariant(), emailVerified);
    }

    public string IssueExchangeCode(Guid userId)
    {
        string code = RandomToken();
        cache.Set(ExchangeKey(code), userId, ExchangeCodeLifetime);
        return code;
    }

    public bool TryConsumeExchangeCode(string code, out Guid userId)
    {
        string key = ExchangeKey(code);
        if (cache.TryGetValue(key, out Guid found) && found != Guid.Empty)
        {
            cache.Remove(key);
            userId = found;
            return true;
        }

        userId = Guid.Empty;
        return false;
    }

    private async Task<OidcDiscoveryDocument> FetchDiscoveryAsync(string issuer, CancellationToken cancellationToken)
    {
        string url = $"{issuer.TrimEnd('/')}/.well-known/openid-configuration";
        HttpClient client = httpClientFactory.CreateClient(HttpClientName);
        string json = await client.GetStringAsync(url, cancellationToken);
        OidcDiscoveryDocument? doc = JsonSerializer.Deserialize<OidcDiscoveryDocument>(json, JsonOptions);
        if (doc is null ||
            string.IsNullOrWhiteSpace(doc.Issuer) ||
            string.IsNullOrWhiteSpace(doc.AuthorizationEndpoint) ||
            string.IsNullOrWhiteSpace(doc.TokenEndpoint) ||
            string.IsNullOrWhiteSpace(doc.JwksUri))
        {
            throw new InvalidOperationException("OIDC discovery document is incomplete.");
        }

        return doc;
    }

    private static string? GetStringClaim(IDictionary<string, object> claims, string name) =>
        claims.TryGetValue(name, out object? value) ? value?.ToString() : null;

    private static bool GetBoolClaim(IDictionary<string, object> claims, string name)
    {
        if (!claims.TryGetValue(name, out object? value) || value is null)
        {
            return false;
        }

        return value switch
        {
            bool b => b,
            string s => string.Equals(s, "true", StringComparison.OrdinalIgnoreCase),
            JsonElement el when el.ValueKind == JsonValueKind.True => true,
            JsonElement el when el.ValueKind == JsonValueKind.String => string.Equals(el.GetString(), "true", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private static string RandomToken() =>
        WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    private static string StateKey(string state) => $"oidc:state:{state}";
    private static string ExchangeKey(string code) => $"oidc:exchange:{code}";
}
