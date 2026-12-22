using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Recura.Api.Auth;

internal static class ClaimsPrincipalExtensions
{
    public static bool TryGetUserId(this ClaimsPrincipal principal, out Guid userId)
    {
        string? sub = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(sub, out userId);
    }
}
