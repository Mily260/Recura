using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using FluentValidation;

namespace Recura.Application.Auth;

public sealed record PublicOidcProviderResponse(
    Guid Id,
    string Slug,
    string DisplayName);

public sealed record AdminOidcProviderResponse(
    Guid Id,
    string Slug,
    string DisplayName,
    string Issuer,
    string ClientId,
    bool HasClientSecret,
    string Scopes,
    bool IsEnabled,
    bool AutoRegister,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record UpsertOidcProviderRequest(
    string Slug,
    string DisplayName,
    string Issuer,
    string ClientId,
    string? ClientSecret,
    bool ClearClientSecret = false,
    string Scopes = "openid profile email",
    bool IsEnabled = true,
    bool AutoRegister = true);

public sealed record OidcExchangeRequest(string Code, string? DeviceName = null);

public sealed partial class UpsertOidcProviderRequestValidator : AbstractValidator<UpsertOidcProviderRequest>
{
    public UpsertOidcProviderRequestValidator()
    {
        RuleFor(x => x.Slug)
            .NotEmpty()
            .MaximumLength(64)
            .Must(s => SlugRegex().IsMatch(s.Trim()))
            .WithMessage("Slug must contain only lowercase letters, digits, and hyphens.");

        RuleFor(x => x.DisplayName)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Issuer)
            .NotEmpty()
            .MaximumLength(500)
            .Must(IsValidIssuerUrl)
            .WithMessage("Issuer must be a valid HTTPS URL (or HTTP for localhost).");

        RuleFor(x => x.ClientId)
            .NotEmpty()
            .MaximumLength(255);

        RuleFor(x => x.ClientSecret)
            .MaximumLength(1024)
            .When(x => x.ClientSecret is not null);

        RuleFor(x => x.Scopes)
            .NotEmpty()
            .MaximumLength(255)
            .Must(s => s.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Contains("openid", StringComparer.Ordinal))
            .WithMessage("Scopes must include 'openid'.");
    }

    private static bool IsValidIssuerUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            string.IsNullOrWhiteSpace(uri.DnsSafeHost))
        {
            return false;
        }

        if (IPAddress.TryParse(uri.DnsSafeHost, out IPAddress? ip) && IsBlockedLiteralIp(ip))
        {
            return false;
        }

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback;
    }

    private static bool IsBlockedLiteralIp(IPAddress rawIp)
    {
        IPAddress ip = rawIp.IsIPv4MappedToIPv6 ? rawIp.MapToIPv4() : rawIp;
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] b = ip.GetAddressBytes();
            return b[0] == 0
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 100 && b[1] == 100 && b[2] == 100 && b[3] == 200)
                || b[0] is >= 224 and <= 239
                || (b[0] == 255 && b[1] == 255 && b[2] == 255 && b[3] == 255);
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            byte[] b = ip.GetAddressBytes();
            bool isNat64 = b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B &&
                           ((b[4] == 0 && b[5] == 0 && b[6] == 0 && b[7] == 0 &&
                             b[8] == 0 && b[9] == 0 && b[10] == 0 && b[11] == 0) ||
                            (b[4] == 0x00 && b[5] == 0x01));
            return ip.Equals(IPAddress.IPv6Any)
                || ip.IsIPv6LinkLocal
                || ip.IsIPv6Multicast
                || ip.Equals(IPAddress.Parse("fd00:ec2::254"))
                || isNat64;
        }

        return true;
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugRegex();
}

public sealed class OidcExchangeRequestValidator : AbstractValidator<OidcExchangeRequest>
{
    public OidcExchangeRequestValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty()
            .MaximumLength(256);

        RuleFor(x => x.DeviceName)
            .MaximumLength(100)
            .When(x => x.DeviceName is not null);
    }
}
