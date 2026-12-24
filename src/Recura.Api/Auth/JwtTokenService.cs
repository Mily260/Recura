using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Recura.Domain.Users;

namespace Recura.Api.Auth;

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);

public sealed record IssuedRefreshToken(string RawToken, string TokenHash, DateTimeOffset ExpiresAt);

public sealed class JwtTokenService(IOptions<JwtOptions> optionsAccessor)
{
    private const int MinSecretBytes = 32;
    private readonly JwtOptions _options = optionsAccessor.Value;
    private readonly JsonWebTokenHandler _tokenHandler = new();

    public IssuedAccessToken CreateAccessToken(User user, DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(user);

        byte[] keyBytes = Encoding.UTF8.GetBytes(_options.Secret);
        if (keyBytes.Length < MinSecretBytes)
        {
            throw new InvalidOperationException("Jwt:Secret must be at least 32 bytes long.");
        }

        DateTimeOffset expiresAt = utcNow.AddMinutes(_options.AccessTokenLifetimeMinutes);
        SigningCredentials credentials = new(
            new SymmetricSecurityKey(keyBytes),
            SecurityAlgorithms.HmacSha256);

        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            NotBefore = utcNow.UtcDateTime,
            IssuedAt = utcNow.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = credentials,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = user.Id.ToString("D"),
                [JwtRegisteredClaimNames.Email] = user.Email,
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("D"),
                ["is_admin"] = user.IsAdmin ? "true" : "false",
            },
        };

        return new IssuedAccessToken(_tokenHandler.CreateToken(descriptor), expiresAt);
    }

    public IssuedRefreshToken CreateRefreshToken(DateTimeOffset utcNow)
    {
        string rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        DateTimeOffset expiresAt = utcNow.AddDays(_options.RefreshTokenLifetimeDays);
        return new IssuedRefreshToken(rawToken, HashRefreshToken(rawToken), expiresAt);
    }

    public static string HashRefreshToken(string rawToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(rawToken);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexStringLower(hash);
    }
}
