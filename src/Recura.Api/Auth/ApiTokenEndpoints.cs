using System.Security.Claims;
using System.Security.Cryptography;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Recura.Application.Auth;
using Recura.Domain.Users;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Auth;

public static class ApiTokenEndpoints
{
    private const int MaxActiveTokensPerUser = 50;

    public static RouteGroupBuilder MapApiTokenEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/auth/tokens")
            .WithTags("ApiTokens")
            .RequireAuthorization("JwtOnly");

        group.MapGet("/", ListAsync)
            .WithName("ListApiTokens")
            .WithSummary("Lists active Personal Access Tokens for the authenticated user.")
            .Produces<ApiTokenResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/", CreateAsync)
            .WithName("CreateApiToken")
            .WithSummary("Creates a Personal Access Token. The plaintext token is returned only once.")
            .Produces<CreateApiTokenResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapDelete("/{id:guid}", RevokeAsync)
            .WithName("RevokeApiToken")
            .WithSummary("Revokes a Personal Access Token.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return apiV1;
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        List<ApiTokenResponse> tokens = await dbContext.ApiTokens
            .AsNoTracking()
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new ApiTokenResponse(
                t.Id, t.Name, t.TokenPrefix, t.Scope, t.ExpiresAt, t.LastUsedAt, t.CreatedAt))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(tokens);
    }

    private static async Task<IResult> CreateAsync(
        CreateApiTokenRequest request,
        IValidator<CreateApiTokenRequest> validator,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        int activeCount = await dbContext.ApiTokens
            .CountAsync(t => t.UserId == userId && t.RevokedAt == null && (t.ExpiresAt == null || t.ExpiresAt > utcNow), cancellationToken);
        if (activeCount >= MaxActiveTokensPerUser)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["name"] = [$"You can have at most {MaxActiveTokensPerUser} active API tokens."],
            });
        }

        string rawToken = $"{ApiTokenAuthenticationHandler.TokenPrefix}{WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32))}";
        ApiToken entity = new()
        {
            UserId = userId,
            Name = request.Name.Trim(),
            TokenPrefix = rawToken[..12],
            TokenHash = JwtTokenService.HashRefreshToken(rawToken),
            Scope = request.Scope,
            ExpiresAt = request.ExpiresInDays is int days ? utcNow.AddDays(days) : null,
            CreatedAt = utcNow,
        };

        dbContext.ApiTokens.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        ApiTokenResponse response = new(
            entity.Id, entity.Name, entity.TokenPrefix, entity.Scope, entity.ExpiresAt, entity.LastUsedAt, entity.CreatedAt);
        return TypedResults.Created($"/api/v1/auth/tokens/{entity.Id}", new CreateApiTokenResponse(response, rawToken));
    }

    private static async Task<IResult> RevokeAsync(
        Guid id,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        ApiToken? token = await dbContext.ApiTokens
            .FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId && t.RevokedAt == null, cancellationToken);
        if (token is null)
        {
            return Results.NotFound();
        }

        token.RevokedAt = timeProvider.GetUtcNow();
        await dbContext.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }
}
