using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Recura.Api.Auth;
using Recura.Application.Budgets;
using Recura.Application.Common;
using Recura.Application.ExchangeRates;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Budgets;

public static class BudgetEndpoints
{
    public static RouteGroupBuilder MapBudgetEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/budgets")
            .WithTags("Budgets")
            .RequireAuthorization();

        group.MapGet("/", GetBudgetsAsync)
            .WithName("GetBudgets")
            .WithSummary("Returns the user's overall and per-category monthly budget utilization.")
            .Produces<BudgetSummaryResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPut("/", UpdateBudgetsAsync)
            .WithName("UpdateBudgets")
            .WithSummary("Updates the user's overall monthly budget and per-category monthly limits.")
            .Produces<BudgetSummaryResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return apiV1;
    }

    private static async Task<IResult> GetBudgetsAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        ExchangeRateSyncService exchangeRateSyncService,
        IOptions<ExchangeRateOptions> exchangeRateOptions,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        User? user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        BudgetSummaryResponse summary = await ComputeSummaryAsync(
            user, dbContext, exchangeRateSyncService, exchangeRateOptions, timeProvider, cancellationToken);

        return TypedResults.Ok(summary);
    }

    private static async Task<IResult> UpdateBudgetsAsync(
        UpdateBudgetsRequest request,
        IValidator<UpdateBudgetsRequest> validator,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        ExchangeRateSyncService exchangeRateSyncService,
        IOptions<ExchangeRateOptions> exchangeRateOptions,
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

        User? user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        user.MonthlyBudgetLimit = request.OverallMonthlyLimit is decimal ov
            ? decimal.Round(ov, 2, MidpointRounding.AwayFromZero)
            : null;
        user.UpdatedAt = utcNow;

        if (request.CategoryLimits.Count > 0)
        {
            Dictionary<Guid, decimal?> requestedById = [];
            foreach (CategoryBudgetLimitInput item in request.CategoryLimits)
            {
                requestedById[item.CategoryId] = item.MonthlyBudgetLimit is decimal lim
                    ? decimal.Round(lim, 2, MidpointRounding.AwayFromZero)
                    : null;
            }

            List<Category> ownedCategories = await dbContext.Categories
                .Where(c => c.UserId == userId && c.DeletedAt == null && requestedById.Keys.Contains(c.Id))
                .ToListAsync(cancellationToken);

            foreach (Category category in ownedCategories)
            {
                category.MonthlyBudgetLimit = requestedById[category.Id];
                category.UpdatedAt = utcNow;
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        BudgetSummaryResponse summary = await ComputeSummaryAsync(
            user, dbContext, exchangeRateSyncService, exchangeRateOptions, timeProvider, cancellationToken);

        return TypedResults.Ok(summary);
    }

    private static async Task<BudgetSummaryResponse> ComputeSummaryAsync(
        User user,
        RecuraDbContext dbContext,
        ExchangeRateSyncService exchangeRateSyncService,
        IOptions<ExchangeRateOptions> exchangeRateOptions,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);
        string pivotCurrency = exchangeRateOptions.Value.BaseCurrency.Trim().ToUpperInvariant();
        ExchangeRateLookupResult latestRates = await exchangeRateSyncService.GetLatestRatesAsync(
            pivotCurrency, cancellationToken);

        List<Category> categories = await dbContext.Categories
            .AsNoTracking()
            .Where(c => c.UserId == user.Id && c.DeletedAt == null)
            .ToListAsync(cancellationToken);

        List<Subscription> subscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.Shares)
            .Where(s => s.UserId == user.Id && s.DeletedAt == null && s.Status == SubscriptionStatus.Active)
            .ToListAsync(cancellationToken);

        return BudgetCalculator.Compute(
            user.BaseCurrency,
            userToday,
            latestRates.Rates,
            pivotCurrency,
            user.MonthlyBudgetLimit,
            categories,
            subscriptions);
    }
}
