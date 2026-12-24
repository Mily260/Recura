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

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback;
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
