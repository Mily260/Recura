using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Recura.Api.Auth;
using Recura.Application.PaymentMethods;
using Recura.Domain.Subscriptions;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.PaymentMethods;

public static class PaymentMethodEndpoints
{
    public static RouteGroupBuilder MapPaymentMethodEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/payment-methods")
            .WithTags("PaymentMethods")
            .RequireAuthorization();

        group.MapGet("/", ListAsync)
            .WithName("ListPaymentMethods")
            .WithSummary("Lists the authenticated user's active payment methods.")
            .Produces<PaymentMethodResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/", CreateAsync)
            .WithName("CreatePaymentMethod")
            .WithSummary("Creates a new payment method label for the authenticated user.")
            .Produces<PaymentMethodResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithName("UpdatePaymentMethod")
            .WithSummary("Updates an existing payment method.")
            .Produces<PaymentMethodResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeletePaymentMethod")
            .WithSummary("Soft-deletes a payment method and unassigns it from active subscriptions.")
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

        List<PaymentMethodResponse> paymentMethods = await dbContext.PaymentMethods
            .AsNoTracking()
            .Where(pm => pm.UserId == userId && pm.DeletedAt == null)
            .OrderBy(pm => pm.Name)
            .Select(pm => new PaymentMethodResponse(pm.Id, pm.Name, pm.Type, pm.ExpiryMonth, pm.ExpiryYear, pm.UpdatedAt))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(paymentMethods);
    }

    private static async Task<IResult> CreateAsync(
        PaymentMethodRequest request,
        IValidator<PaymentMethodRequest> validator,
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

        PaymentMethod paymentMethod = new()
        {
            UserId = userId,
            Name = request.Name.Trim(),
            Type = request.Type,
            ExpiryMonth = request.ExpiryMonth,
            ExpiryYear = request.ExpiryYear,
            UpdatedAt = timeProvider.GetUtcNow(),
        };

        dbContext.PaymentMethods.Add(paymentMethod);
        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Created($"/api/v1/payment-methods/{paymentMethod.Id}", ToResponse(paymentMethod));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        PaymentMethodRequest request,
        IValidator<PaymentMethodRequest> validator,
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

        PaymentMethod? paymentMethod = await dbContext.PaymentMethods
            .FirstOrDefaultAsync(pm => pm.Id == id && pm.UserId == userId && pm.DeletedAt == null, cancellationToken);

        if (paymentMethod is null)
        {
            return Results.NotFound();
        }

        paymentMethod.Name = request.Name.Trim();
        paymentMethod.Type = request.Type;
        paymentMethod.ExpiryMonth = request.ExpiryMonth;
        paymentMethod.ExpiryYear = request.ExpiryYear;
        paymentMethod.UpdatedAt = timeProvider.GetUtcNow();

        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToResponse(paymentMethod));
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

        PaymentMethod? paymentMethod = await dbContext.PaymentMethods
            .FirstOrDefaultAsync(pm => pm.Id == id && pm.UserId == userId && pm.DeletedAt == null, cancellationToken);

        if (paymentMethod is null)
        {
            return Results.NotFound();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        paymentMethod.DeletedAt = utcNow;
        paymentMethod.UpdatedAt = utcNow;

        List<Subscription> linkedSubscriptions = await dbContext.Subscriptions
            .Where(s => s.UserId == userId && s.DeletedAt == null && s.PaymentMethodId == id)
            .ToListAsync(cancellationToken);

        foreach (Subscription subscription in linkedSubscriptions)
        {
            subscription.PaymentMethodId = null;
            subscription.UpdatedAt = utcNow;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static PaymentMethodResponse ToResponse(PaymentMethod paymentMethod) =>
        new(
            paymentMethod.Id,
            paymentMethod.Name,
            paymentMethod.Type,
            paymentMethod.ExpiryMonth,
            paymentMethod.ExpiryYear,
            paymentMethod.UpdatedAt);
}
