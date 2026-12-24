using FluentValidation;
using Recura.Domain.Users;

namespace Recura.Application.Auth;

public sealed record CreateApiTokenRequest(
    string Name,
    ApiTokenScope Scope = ApiTokenScope.ReadOnly,
    int? ExpiresInDays = null);

public sealed record ApiTokenResponse(
    Guid Id,
    string Name,
    string TokenPrefix,
    ApiTokenScope Scope,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset CreatedAt);

public sealed record CreateApiTokenResponse(
    ApiTokenResponse Token,
    string PlaintextToken);

public sealed class CreateApiTokenRequestValidator : AbstractValidator<CreateApiTokenRequest>
{
    public CreateApiTokenRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Scope)
            .IsInEnum();

        RuleFor(x => x.ExpiresInDays)
            .InclusiveBetween(1, 3650)
            .When(x => x.ExpiresInDays.HasValue);
    }
}
