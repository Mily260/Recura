using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Recura.Domain.Users;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Auth;

public sealed class ApiTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    RecuraDbContext dbContext,
    TimeProvider timeProvider)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiToken";
    public const string TokenPrefix = "rec_";
    public const string AuthMethodClaim = "auth_method";
    public const string PatAuthMethod = "pat";
    public const string PatScopeClaim = "pat_scope";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header) ||
            !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        string rawToken = header["Bearer ".Length..].Trim();
        if (!rawToken.StartsWith(TokenPrefix, StringComparison.Ordinal) || rawToken.Length > 256)
        {
            return AuthenticateResult.Fail("Invalid API token format.");
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        string hash = JwtTokenService.HashRefreshToken(rawToken);

        ApiToken? token = await dbContext.ApiTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(
                t => t.TokenHash == hash && t.RevokedAt == null && (t.ExpiresAt == null || t.ExpiresAt > utcNow),
                Context.RequestAborted);

        if (token is null)
        {
            return AuthenticateResult.Fail("Invalid, expired, or revoked API token.");
        }

        if (token.LastUsedAt is null || utcNow - token.LastUsedAt.Value >= TimeSpan.FromMinutes(1))
        {
            token.LastUsedAt = utcNow;
            await dbContext.SaveChangesAsync(Context.RequestAborted);
        }

        List<Claim> claims =
        [
            new(JwtRegisteredClaimNames.Sub, token.UserId.ToString()),
            new(JwtRegisteredClaimNames.Email, token.User.Email),
            new(AuthMethodClaim, PatAuthMethod),
            new(PatScopeClaim, token.Scope.ToString()),
        ];

        ClaimsIdentity identity = new(claims, SchemeName);
        AuthenticationTicket ticket = new(new ClaimsPrincipal(identity), SchemeName);
        return AuthenticateResult.Success(ticket);
    }
}
