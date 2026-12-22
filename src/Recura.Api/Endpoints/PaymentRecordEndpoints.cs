using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Recura.Api.Auth;
using Recura.Application.Payments;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Endpoints;

public static class PaymentRecordEndpoints
{
    public static RouteGroupBuilder MapPaymentRecordEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        apiV1.MapGet("/payment-records", ListPaymentRecordsAsync)
            .RequireAuthorization()
            .WithName("GetPaymentRecords")
            .WithTags("PaymentRecords")
            .WithSummary("Returns immutable payment history records for the authenticated user.")
            .Produces<PaymentRecordResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return apiV1;
    }

    private static async Task<IResult> ListPaymentRecordsAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        Guid? subscriptionId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        IQueryable<Recura.Domain.Payments.PaymentRecord> query = dbContext.PaymentRecords
            .AsNoTracking()
            .Include(pr => pr.Subscription)
            .Where(pr => pr.UserId == userId);

        if (subscriptionId is Guid subId)
        {
            query = query.Where(pr => pr.SubscriptionId == subId);
        }

        if (from is DateOnly fromDate)
        {
            query = query.Where(pr => pr.BillingDate >= fromDate);
        }

        if (to is DateOnly toDate)
        {
            query = query.Where(pr => pr.BillingDate <= toDate);
        }

        List<PaymentRecordResponse> rows = await query
            .OrderByDescending(pr => pr.BillingDate)
            .ThenByDescending(pr => pr.CreatedAt)
            .Select(pr => new PaymentRecordResponse(
                pr.Id,
                pr.SubscriptionId,
                pr.Subscription.Name,
                pr.BillingDate,
                pr.AmountOriginal,
                pr.CurrencyOriginal,
                pr.ExchangeRateUsed,
                pr.AmountBase,
                pr.CurrencyBase,
                pr.CreatedAt))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(rows);
    }
}
