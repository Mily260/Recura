using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Recura.Api.Auth;
using Recura.Application.Common;
using Recura.Application.Subscriptions;
using Recura.Domain.Billing;
using Recura.Domain.Subscriptions;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Subscriptions;

public static class SubscriptionEndpoints
{
    public static RouteGroupBuilder MapSubscriptionEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/subscriptions")
            .WithTags("Subscriptions")
            .RequireAuthorization();

        group.MapGet("/", ListAsync)
            .WithName("ListSubscriptions")
            .WithSummary("Lists the authenticated user's subscriptions with optional filters.")
            .Produces<SubscriptionResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/{id:guid}", GetByIdAsync)
            .WithName("GetSubscriptionById")
            .WithSummary("Returns a single subscription owned by the authenticated user.")
            .Produces<SubscriptionResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", CreateAsync)
            .WithName("CreateSubscription")
            .WithSummary("Creates a new subscription and calculates its next billing date.")
            .Produces<SubscriptionResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdateSubscription")
            .WithSummary("Updates an existing subscription and recalculates its next billing date.")
            .Produces<SubscriptionResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteSubscription")
            .WithSummary("Soft-deletes a subscription.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return apiV1;
    }

    private static async Task<IResult> ListAsync(
        SubscriptionStatus? status,
        Guid? categoryId,
        string? q,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        string? timezone = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Timezone)
            .FirstOrDefaultAsync(cancellationToken);

        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, timezone);

        IQueryable<Subscription> query = dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.Category)
            .Include(s => s.PaymentMethod)
            .Where(s => s.UserId == userId && s.DeletedAt == null);

        if (status.HasValue)
        {
            query = query.Where(s => s.Status == status.Value);
        }

        if (categoryId.HasValue)
        {
            query = query.Where(s => s.CategoryId == categoryId.Value);
        }

        List<Subscription> subscriptions = await query.ToListAsync(cancellationToken);
        IEnumerable<Subscription> filtered = subscriptions;

        if (!string.IsNullOrWhiteSpace(q))
        {
            string trimmedQuery = q.Trim();
            filtered = filtered.Where(s =>
                s.Name.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)
                || (s.Notes is not null && s.Notes.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase))
                || (s.CatalogSlug is not null && s.CatalogSlug.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)));
        }

        List<SubscriptionResponse> response = filtered
            .Select(s => ToResponse(s, userToday))
            .OrderBy(s => s.NextBillingDate)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return TypedResults.Ok(response);
    }

    private static async Task<IResult> GetByIdAsync(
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

        Subscription? subscription = await dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.Category)
            .Include(s => s.PaymentMethod)
            .FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId && s.DeletedAt == null, cancellationToken);

        if (subscription is null)
        {
            return Results.NotFound();
        }

        string? timezone = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Timezone)
            .FirstOrDefaultAsync(cancellationToken);

        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, timezone);
        return TypedResults.Ok(ToResponse(subscription, userToday));
    }

    private static async Task<IResult> CreateAsync(
        SubscriptionRequest request,
        IValidator<SubscriptionRequest> validator,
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

        (Category? category, PaymentMethod? paymentMethod, IResult? error) =
            await ResolveOwnedRelationsAsync(request, userId, dbContext, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        string? timezone = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Timezone)
            .FirstOrDefaultAsync(cancellationToken);

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, timezone);
        DateOnly nextBillingDate = BillingDateCalculator.GetNextBillingDate(
            request.BillingAnchorDate,
            request.IntervalUnit,
            request.IntervalCount,
            userToday);

        Subscription subscription = new()
        {
            UserId = userId,
            CategoryId = category?.Id,
            PaymentMethodId = paymentMethod?.Id,
            CatalogSlug = NormalizeOptional(request.CatalogSlug),
            Name = request.Name.Trim(),
            Notes = NormalizeOptional(request.Notes),
            Icon = NormalizeOptional(request.Icon),
            Status = request.Status,
            Amount = decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero),
            PromoAmount = request.PromoAmount is decimal promo ? decimal.Round(promo, 2, MidpointRounding.AwayFromZero) : null,
            PromoEndsOn = request.PromoEndsOn,
            Currency = request.Currency.Trim().ToUpperInvariant(),
            IntervalUnit = request.IntervalUnit,
            IntervalCount = request.IntervalCount,
            BillingAnchorDate = request.BillingAnchorDate,
            NextBillingDate = nextBillingDate,
            TrialEndDate = request.TrialEndDate,
            NotifyDaysBefore = request.NotifyDaysBefore,
            CancelUrl = NormalizeOptional(request.CancelUrl),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        };

        dbContext.Subscriptions.Add(subscription);
        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Created(
            $"/api/v1/subscriptions/{subscription.Id}",
            ToResponse(subscription, category, paymentMethod, nextBillingDate));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        SubscriptionRequest request,
        IValidator<SubscriptionRequest> validator,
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

        Subscription? subscription = await dbContext.Subscriptions
            .FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId && s.DeletedAt == null, cancellationToken);

        if (subscription is null)
        {
            return Results.NotFound();
        }

        (Category? category, PaymentMethod? paymentMethod, IResult? error) =
            await ResolveOwnedRelationsAsync(request, userId, dbContext, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        string? timezone = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Timezone)
            .FirstOrDefaultAsync(cancellationToken);

        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, timezone);
        DateOnly nextBillingDate = BillingDateCalculator.GetNextBillingDate(
            request.BillingAnchorDate,
            request.IntervalUnit,
            request.IntervalCount,
            userToday);

        subscription.CategoryId = category?.Id;
        subscription.PaymentMethodId = paymentMethod?.Id;
        subscription.CatalogSlug = NormalizeOptional(request.CatalogSlug);
        subscription.Name = request.Name.Trim();
        subscription.Notes = NormalizeOptional(request.Notes);
        subscription.Icon = NormalizeOptional(request.Icon);
        subscription.Status = request.Status;
        subscription.Amount = decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero);
        subscription.PromoAmount = request.PromoAmount is decimal promo ? decimal.Round(promo, 2, MidpointRounding.AwayFromZero) : null;
        subscription.PromoEndsOn = request.PromoEndsOn;
        subscription.Currency = request.Currency.Trim().ToUpperInvariant();
        subscription.IntervalUnit = request.IntervalUnit;
        subscription.IntervalCount = request.IntervalCount;
        subscription.BillingAnchorDate = request.BillingAnchorDate;
        subscription.NextBillingDate = nextBillingDate;
        subscription.TrialEndDate = request.TrialEndDate;
        subscription.NotifyDaysBefore = request.NotifyDaysBefore;
        subscription.CancelUrl = NormalizeOptional(request.CancelUrl);
        subscription.UpdatedAt = timeProvider.GetUtcNow();

        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(ToResponse(subscription, category, paymentMethod, nextBillingDate));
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

        Subscription? subscription = await dbContext.Subscriptions
            .FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId && s.DeletedAt == null, cancellationToken);

        if (subscription is null)
        {
            return Results.NotFound();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        subscription.DeletedAt = utcNow;
        subscription.UpdatedAt = utcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<(Category? Category, PaymentMethod? PaymentMethod, IResult? Error)>
        ResolveOwnedRelationsAsync(
            SubscriptionRequest request,
            Guid userId,
            RecuraDbContext dbContext,
            CancellationToken cancellationToken)
    {
        Category? category = null;
        if (request.CategoryId.HasValue)
        {
            category = await dbContext.Categories
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    c => c.Id == request.CategoryId.Value && c.UserId == userId && c.DeletedAt == null,
                    cancellationToken);

            if (category is null)
            {
                return (null, null, Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["categoryId"] = ["Category does not exist."],
                }));
            }
        }

        PaymentMethod? paymentMethod = null;
        if (request.PaymentMethodId.HasValue)
        {
            paymentMethod = await dbContext.PaymentMethods
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    pm => pm.Id == request.PaymentMethodId.Value && pm.UserId == userId && pm.DeletedAt == null,
                    cancellationToken);

            if (paymentMethod is null)
            {
                return (null, null, Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["paymentMethodId"] = ["Payment method does not exist."],
                }));
            }
        }

        return (category, paymentMethod, null);
    }

    private static SubscriptionResponse ToResponse(Subscription subscription, DateOnly userToday)
    {
        DateOnly nextBillingDate = BillingDateCalculator.GetNextBillingDate(
            subscription.BillingAnchorDate,
            subscription.IntervalUnit,
            subscription.IntervalCount,
            userToday);

        return ToResponse(
            subscription,
            subscription.Category is { DeletedAt: null } ? subscription.Category : null,
            subscription.PaymentMethod is { DeletedAt: null } ? subscription.PaymentMethod : null,
            nextBillingDate);
    }

    private static SubscriptionResponse ToResponse(
        Subscription subscription,
        Category? category,
        PaymentMethod? paymentMethod,
        DateOnly nextBillingDate) =>
        new(
            subscription.Id,
            subscription.Name,
            subscription.Notes,
            subscription.Icon,
            subscription.CatalogSlug,
            category?.Id,
            category?.Name,
            category?.ColorHex,
            paymentMethod?.Id,
            paymentMethod?.Name,
            subscription.Status,
            subscription.Amount,
            subscription.Currency,
            subscription.IntervalUnit,
            subscription.IntervalCount,
            subscription.BillingAnchorDate,
            nextBillingDate,
            subscription.TrialEndDate,
            subscription.NotifyDaysBefore,
            subscription.CancelUrl,
            subscription.CreatedAt,
            subscription.UpdatedAt,
            subscription.PromoAmount,
            subscription.PromoEndsOn);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
