using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Recura.Application.Auth;
using Recura.Domain.Users;
using Recura.Infrastructure.Auth;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Auth;

public static class AdminOidcEndpoints
{
    public static RouteGroupBuilder MapAdminOidcEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/admin/oidc/providers")
            .WithTags("Admin")
            .RequireAuthorization("AdminOnly");

        group.MapGet("/", ListAsync)
            .WithName("AdminListOidcProviders")
            .WithSummary("Lists all configured OIDC providers (secrets redacted).")
            .Produces<AdminOidcProviderResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/", CreateAsync)
            .WithName("AdminCreateOidcProvider")
            .WithSummary("Creates a new OIDC provider configuration.")
            .Produces<AdminOidcProviderResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("AdminUpdateOidcProvider")
            .WithSummary("Updates an existing OIDC provider configuration.")
            .Produces<AdminOidcProviderResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("AdminDeleteOidcProvider")
            .WithSummary("Deletes an OIDC provider and its linked external logins.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return apiV1;
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        List<AdminOidcProviderResponse> providers = await dbContext.OidcProviders
            .AsNoTracking()
            .OrderBy(p => p.DisplayName)
            .Select(p => ToResponse(p))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(providers);
    }

    private static async Task<IResult> CreateAsync(
        UpsertOidcProviderRequest request,
        IValidator<UpsertOidcProviderRequest> validator,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        ISecretProtector secretProtector,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        string slug = request.Slug.Trim().ToLowerInvariant();
        if (await dbContext.OidcProviders.AnyAsync(p => p.Slug == slug, cancellationToken))
        {
            return Results.Problem(
                title: "Duplicate provider slug",
                detail: $"An OIDC provider with slug '{slug}' already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        OidcProvider provider = new()
        {
            Slug = slug,
            DisplayName = request.DisplayName.Trim(),
            Issuer = request.Issuer.Trim().TrimEnd('/'),
            ClientId = request.ClientId.Trim(),
            ClientSecretEncrypted = string.IsNullOrWhiteSpace(request.ClientSecret)
                ? null
                : secretProtector.Encrypt(request.ClientSecret.Trim()),
            Scopes = NormalizeScopes(request.Scopes),
            IsEnabled = request.IsEnabled,
            AutoRegister = request.AutoRegister,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        };

        dbContext.OidcProviders.Add(provider);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return DuplicateSlugConflict(slug);
        }

        return TypedResults.Created($"/api/v1/admin/oidc/providers/{provider.Id}", ToResponse(provider));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpsertOidcProviderRequest request,
        IValidator<UpsertOidcProviderRequest> validator,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        ISecretProtector secretProtector,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        OidcProvider? provider = await dbContext.OidcProviders.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (provider is null)
        {
            return Results.NotFound();
        }

        string slug = request.Slug.Trim().ToLowerInvariant();
        if (await dbContext.OidcProviders.AnyAsync(p => p.Slug == slug && p.Id != id, cancellationToken))
        {
            return Results.Problem(
                title: "Duplicate provider slug",
                detail: $"An OIDC provider with slug '{slug}' already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        provider.Slug = slug;
        provider.DisplayName = request.DisplayName.Trim();
        provider.Issuer = request.Issuer.Trim().TrimEnd('/');
        provider.ClientId = request.ClientId.Trim();
        if (request.ClearClientSecret)
        {
            provider.ClientSecretEncrypted = null;
        }
        else if (!string.IsNullOrWhiteSpace(request.ClientSecret))
        {
            provider.ClientSecretEncrypted = secretProtector.Encrypt(request.ClientSecret.Trim());
        }

        provider.Scopes = NormalizeScopes(request.Scopes);
        provider.IsEnabled = request.IsEnabled;
        provider.AutoRegister = request.AutoRegister;
        provider.UpdatedAt = timeProvider.GetUtcNow();

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return DuplicateSlugConflict(slug);
        }

        return TypedResults.Ok(ToResponse(provider));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        OidcProvider? provider = await dbContext.OidcProviders.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (provider is null)
        {
            return Results.NotFound();
        }

        dbContext.OidcProviders.Remove(provider);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<bool> IsActiveAdminAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken) =>
        principal.TryGetUserId(out Guid userId) &&
        await dbContext.Users.AnyAsync(u => u.Id == userId && u.IsAdmin, cancellationToken);

    private static string NormalizeScopes(string scopes) =>
        string.Join(' ', scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static IResult DuplicateSlugConflict(string slug) =>
        Results.Problem(
            title: "Duplicate provider slug",
            detail: $"An OIDC provider with slug '{slug}' already exists.",
            statusCode: StatusCodes.Status409Conflict);

    private static AdminOidcProviderResponse ToResponse(OidcProvider p) =>
        new(
            p.Id,
            p.Slug,
            p.DisplayName,
            p.Issuer,
            p.ClientId,
            !string.IsNullOrWhiteSpace(p.ClientSecretEncrypted),
            p.Scopes,
            p.IsEnabled,
            p.AutoRegister,
            p.CreatedAt,
            p.UpdatedAt);
}
