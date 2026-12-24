using System.Text;

namespace Recura.Api.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const string PlaceholderSecret = "replace-with-a-strong-random-secret-at-least-32-chars";
    public const string DevelopmentSecret = "recura-local-development-signing-key-min-32-bytes!";

    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = "recura";
    public string Audience { get; set; } = "recura";
    public int AccessTokenLifetimeMinutes { get; set; } = 15;
    public int RefreshTokenLifetimeDays { get; set; } = 30;

    public static bool IsValidSecret(string? secret, bool allowDevelopmentKey)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return false;
        }

        if (Encoding.UTF8.GetByteCount(secret) < 32)
        {
            return false;
        }

        if (string.Equals(secret, PlaceholderSecret, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!allowDevelopmentKey && string.Equals(secret, DevelopmentSecret, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }
}
