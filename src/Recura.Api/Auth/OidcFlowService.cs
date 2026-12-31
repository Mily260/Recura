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

public sealed record OidcAuthorizeRequest(
    string AuthorizeUrl,
    string State);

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
    private const int MaxResponseBytes = 256 * 1024;
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ExchangeCodeLifetime = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DiscoveryCacheLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan JwksCacheLifetime = TimeSpan.FromMinutes(5);
    private static readonly Lock ConsumeLock = new();
    private static readonly string[] AllowedIdTokenAlgorithms =
    [
        SecurityAlgorithms.RsaSha256,
        SecurityAlgorithms.RsaSha384,
        SecurityAlgorithms.RsaSha512,
        SecurityAlgorithms.EcdsaSha256,
        SecurityAlgorithms.EcdsaSha384,
        SecurityAlgorithms.EcdsaSha512,
        SecurityAlgorithms.RsaSsaPssSha256,
        SecurityAlgorithms.RsaSsaPssSha384,
        SecurityAlgorithms.RsaSsaPssSha512,
    ];
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly JsonWebTokenHandler _tokenHandler = new() { MapInboundClaims = false };

    public async Task<OidcAuthorizeRequest> BuildAuthorizeUrlAsync(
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

        cache.Set(
            StateKey(state),
            new OidcPendingState(provider.Id, codeVerifier, nonce, redirectUri, isMobile),
            new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = StateLifetime, Size = 1 });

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

        return new OidcAuthorizeRequest(QueryHelpers.AddQueryString(discovery.AuthorizationEndpoint, query), state);
    }

    public bool TryConsumeState(string state, Func<OidcPendingState, bool>? predicate, out OidcPendingState? pending)
    {
        string key = StateKey(state);
        lock (ConsumeLock)
        {
            if (cache.TryGetValue(key, out OidcPendingState? found) && found is not null)
            {
                if (predicate is not null && !predicate(found))
                {
                    pending = null;
                    return false;
                }

                cache.Remove(key);
                pending = found;
                return true;
            }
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
        using HttpRequestMessage tokenRequest = new(HttpMethod.Post, discovery.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(form),
        };
        using HttpResponseMessage tokenResponse = await client.SendAsync(
            tokenRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!tokenResponse.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"OIDC token endpoint returned HTTP {(int)tokenResponse.StatusCode}.");
        }

        string tokenBody = await ReadBoundedStringAsync(tokenResponse.Content, cancellationToken);
        using JsonDocument tokenDoc = JsonDocument.Parse(tokenBody);
        if (!tokenDoc.RootElement.TryGetProperty("id_token", out JsonElement idTokenEl) ||
            string.IsNullOrWhiteSpace(idTokenEl.GetString()))
        {
            throw new InvalidOperationException("OIDC token response did not contain an id_token.");
        }

        string idToken = idTokenEl.GetString()!;
        (JsonWebKeySet jwks, bool fromCache) = await FetchJwksAsync(client, discovery.JwksUri, bypassCache: false, cancellationToken);
        TokenValidationResult result = await ValidateIdTokenAsync(idToken, discovery.Issuer, provider.ClientId, jwks);

        // Retry once with fresh JWKS in case the IdP rotated signing keys while the old keyset was cached.
        if (!result.IsValid && fromCache)
        {
            (jwks, _) = await FetchJwksAsync(client, discovery.JwksUri, bypassCache: true, cancellationToken);
            result = await ValidateIdTokenAsync(idToken, discovery.Issuer, provider.ClientId, jwks);
        }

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
        cache.Set(
            ExchangeKey(code),
            userId,
            new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = ExchangeCodeLifetime, Size = 1 });
        return code;
    }

    public bool TryConsumeExchangeCode(string code, out Guid userId)
    {
        string key = ExchangeKey(code);
        lock (ConsumeLock)
        {
            if (cache.TryGetValue(key, out Guid found) && found != Guid.Empty)
            {
                cache.Remove(key);
                userId = found;
                return true;
            }
        }

        userId = Guid.Empty;
        return false;
    }

    private Task<TokenValidationResult> ValidateIdTokenAsync(
        string idToken,
        string issuer,
        string audience,
        JsonWebKeySet jwks)
    {
        TokenValidationParameters parameters = new()
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateLifetime = true,
            RequireSignedTokens = true,
            ValidAlgorithms = AllowedIdTokenAlgorithms,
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

        return _tokenHandler.ValidateTokenAsync(idToken, parameters);
    }

    private async Task<OidcDiscoveryDocument> FetchDiscoveryAsync(string issuer, CancellationToken cancellationToken)
    {
        string normalizedIssuer = issuer.Trim().TrimEnd('/');
        string cacheKey = DiscoveryKey(normalizedIssuer);
        if (cache.TryGetValue(cacheKey, out OidcDiscoveryDocument? cached) && cached is not null)
        {
            return cached;
        }

        if (!Uri.TryCreate(normalizedIssuer, UriKind.Absolute, out Uri? issuerUri))
        {
            throw new InvalidOperationException("OIDC issuer URL is invalid.");
        }

        bool allowLoopbackHttp = string.Equals(issuerUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && issuerUri.IsLoopback;

        string url = $"{normalizedIssuer}/.well-known/openid-configuration";
        HttpClient client = httpClientFactory.CreateClient(HttpClientName);
        using HttpResponseMessage response = await client.GetAsync(
            url,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"OIDC discovery endpoint returned HTTP {(int)response.StatusCode}.");
        }

        string json = await ReadBoundedStringAsync(response.Content, cancellationToken);
        OidcDiscoveryDocument? doc = JsonSerializer.Deserialize<OidcDiscoveryDocument>(json, JsonOptions);
        if (doc is null ||
            string.IsNullOrWhiteSpace(doc.Issuer) ||
            string.IsNullOrWhiteSpace(doc.AuthorizationEndpoint) ||
            string.IsNullOrWhiteSpace(doc.TokenEndpoint) ||
            string.IsNullOrWhiteSpace(doc.JwksUri))
        {
            throw new InvalidOperationException("OIDC discovery document is incomplete.");
        }

        // RFC 8414 / OIDC Discovery §4.3: returned issuer must match the configured issuer URL.
        string docIssuer = doc.Issuer.Trim().TrimEnd('/');
        if (!string.Equals(docIssuer, normalizedIssuer, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("OIDC discovery issuer does not match the configured provider issuer.");
        }

        ValidateDiscoveryEndpoint(doc.AuthorizationEndpoint, allowLoopbackHttp, "authorization_endpoint");
        ValidateDiscoveryEndpoint(doc.TokenEndpoint, allowLoopbackHttp, "token_endpoint");
        ValidateDiscoveryEndpoint(doc.JwksUri, allowLoopbackHttp, "jwks_uri");

        cache.Set(
            cacheKey,
            doc,
            new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = DiscoveryCacheLifetime, Size = 1 });
        return doc;
    }

    private async Task<(JsonWebKeySet Jwks, bool FromCache)> FetchJwksAsync(
        HttpClient client,
        string jwksUri,
        bool bypassCache,
        CancellationToken cancellationToken)
    {
        string cacheKey = JwksKey(jwksUri);
        if (!bypassCache && cache.TryGetValue(cacheKey, out JsonWebKeySet? cached) && cached is not null)
        {
            return (cached, true);
        }

        using HttpResponseMessage response = await client.GetAsync(
            jwksUri,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"OIDC JWKS endpoint returned HTTP {(int)response.StatusCode}.");
        }

        string jwksJson = await ReadBoundedStringAsync(response.Content, cancellationToken);
        JsonWebKeySet jwks = new(jwksJson);
        cache.Set(
            cacheKey,
            jwks,
            new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = JwksCacheLifetime, Size = 1 });
        return (jwks, false);
    }

    private static void ValidateDiscoveryEndpoint(string url, bool allowLoopbackHttp, string fieldName)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            string.IsNullOrWhiteSpace(uri.DnsSafeHost))
        {
            throw new InvalidOperationException($"OIDC discovery '{fieldName}' is invalid.");
        }

        bool isHttps = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        bool isAllowedHttp = allowLoopbackHttp
            && string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && uri.IsLoopback;

        if (!isHttps && !isAllowedHttp)
        {
            throw new InvalidOperationException($"OIDC discovery '{fieldName}' must use HTTPS.");
        }
    }

    private static async Task<string> ReadBoundedStringAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is long contentLength && contentLength > MaxResponseBytes)
        {
            throw new InvalidOperationException("OIDC provider response exceeds the maximum allowed size.");
        }

        await using Stream stream = await content.ReadAsStreamAsync(cancellationToken);
        using MemoryStream buffer = new();
        byte[] chunk = new byte[8192];
        int total = 0;

        while (true)
        {
            int read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > MaxResponseBytes)
            {
                throw new InvalidOperationException("OIDC provider response exceeds the maximum allowed size.");
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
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
    private static string DiscoveryKey(string issuer) => $"oidc:discovery:{issuer}";
    private static string JwksKey(string jwksUri) => $"oidc:jwks:{jwksUri}";
}
