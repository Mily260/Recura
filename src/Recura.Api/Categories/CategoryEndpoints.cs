using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Recura.Api.Auth;
using Recura.Application.Categories;
using Recura.Domain.Subscriptions;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Categories;

public static class CategoryEndpoints
{
    public static RouteGroupBuilder MapCategoryEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/categories")
            .WithTags("Categories")
            .RequireAuthorization();

        group.MapGet("/", ListAsync)
            .WithName("ListCategories")
            .WithSummary("Lists the authenticated user's active categories.")
            .Produces<CategoryResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/", CreateAsync)
            .WithName("CreateCategory")
            .WithSummary("Creates a new category for the authenticated user.")
            .Produces<CategoryResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateCategory")
            .WithSummary("Updates an existing category.")
            .Produces<CategoryResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteCategory")
            .WithSummary("Soft-deletes a category and unassigns it from active subscriptions.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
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

        List<CategoryResponse> categories = await dbContext.Categories
            .AsNoTracking()
            .Where(c => c.UserId == userId && c.DeletedAt == null)
            .OrderBy(c => c.Name)
            .Select(c => new CategoryResponse(c.Id, c.Name, c.ColorHex, c.Icon, c.UpdatedAt, c.MonthlyBudgetLimit))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(categories);
    }

    private static async Task<IResult> CreateAsync(
        CategoryRequest request,
        IValidator<CategoryRequest> validator,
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
        Category category = new()
        {
            UserId = userId,
            Name = request.Name.Trim(),
            ColorHex = request.ColorHex.Trim().ToUpperInvariant(),
            Icon = NormalizeOptional(request.Icon),
            MonthlyBudgetLimit = request.MonthlyBudgetLimit is decimal lim
                ? decimal.Round(lim, 2, MidpointRounding.AwayFromZero)
                : null,
            UpdatedAt = utcNow,
        };

        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync(cancellationToken);

        CategoryResponse response = ToResponse(category);
        return TypedResults.Created($"/api/v1/categories/{category.Id}", response);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        CategoryRequest request,
        IValidator<CategoryRequest> validator,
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

        Category? category = await dbContext.Categories
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId && c.DeletedAt == null, cancellationToken);

        if (category is null)
        {
            return Results.NotFound();
        }

        category.Name = request.Name.Trim();
        category.ColorHex = request.ColorHex.Trim().ToUpperInvariant();
        category.Icon = NormalizeOptional(request.Icon);
        category.MonthlyBudgetLimit = request.MonthlyBudgetLimit is decimal lim
            ? decimal.Round(lim, 2, MidpointRounding.AwayFromZero)
            : null;
        category.UpdatedAt = timeProvider.GetUtcNow();

        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToResponse(category));
    }

    private static async Task<IResult> DeleteAsync(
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

        Category? category = await dbContext.Categories
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId && c.DeletedAt == null, cancellationToken);

        if (category is null)
        {
            return Results.NotFound();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        category.DeletedAt = utcNow;
        category.UpdatedAt = utcNow;

        List<Subscription> linkedSubscriptions = await dbContext.Subscriptions
            .Where(s => s.UserId == userId && s.DeletedAt == null && s.CategoryId == id)
            .ToListAsync(cancellationToken);

        foreach (Subscription subscription in linkedSubscriptions)
        {
            subscription.CategoryId = null;
            subscription.UpdatedAt = utcNow;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static CategoryResponse ToResponse(Category category) =>
        new(category.Id, category.Name, category.ColorHex, category.Icon, category.UpdatedAt, category.MonthlyBudgetLimit);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
