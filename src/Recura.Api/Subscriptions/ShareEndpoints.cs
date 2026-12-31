using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Recura.Api.Auth;
using Recura.Application.Common;
using Recura.Application.Subscriptions;
using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Subscriptions;

public static class ShareEndpoints
{
    public static RouteGroupBuilder MapShareEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        apiV1.MapGet("/subscriptions/{id:guid}/shares", GetSharesAsync)
            .RequireAuthorization()
            .WithName("GetSubscriptionShares")
            .WithTags("Subscriptions")
            .WithSummary("Returns cost-splitting participants and calculated amounts for a subscription.")
            .Produces<SubscriptionSharesResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        apiV1.MapPut("/subscriptions/{id:guid}/shares", UpsertSharesAsync)
            .RequireAuthorization()
            .WithName("UpsertSubscriptionShares")
            .WithTags("Subscriptions")
            .WithSummary("Replaces the cost-splitting participants for a subscription.")
            .Produces<SubscriptionSharesResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        apiV1.MapGet("/settlements", ListSettlementsAsync)
            .RequireAuthorization()
            .WithName("ListShareSettlements")
            .WithTags("Settlements")
            .WithSummary("Lists participant reimbursement settlements and pending totals.")
            .Produces<SettlementsListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        apiV1.MapPatch("/settlements/{id:guid}", UpdateSettlementAsync)
            .RequireAuthorization()
            .WithName("UpdateShareSettlement")
            .WithTags("Settlements")
            .WithSummary("Marks a participant reimbursement settlement as paid or unpaid.")
            .Produces<ShareSettlementResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return apiV1;
    }

    private static async Task<IResult> GetSharesAsync(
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
            .Include(s => s.Shares)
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
        return TypedResults.Ok(BuildSharesResponse(subscription, userToday));
    }

    private static async Task<IResult> UpsertSharesAsync(
        Guid id,
        UpsertSubscriptionSharesRequest request,
        IValidator<UpsertSubscriptionSharesRequest> validator,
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
            .Include(s => s.Shares)
            .FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId && s.DeletedAt == null, cancellationToken);

        if (subscription is null)
        {
            return Results.NotFound();
        }

        string? domainError = CostSplitCalculator.ValidateShares(
            subscription.Amount,
            request.Shares.Select(s => (s.SplitType, s.SplitValue, s.IsActive)));
        if (domainError is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["shares"] = [domainError],
            });
        }

        List<string> normalizedEmails = request.Shares
            .Select(s => NormalizeEmail(s.ParticipantEmail))
            .Where(e => e is not null)
            .Select(e => e!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        Dictionary<string, Guid> linkedUsersByEmail = normalizedEmails.Count > 0
            ? await dbContext.Users
                .AsNoTracking()
                .Where(u => normalizedEmails.Contains(u.Email))
                .ToDictionaryAsync(u => u.Email, u => u.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            : [];

        DateTimeOffset utcNow = timeProvider.GetUtcNow();

        dbContext.SubscriptionShares.RemoveRange(subscription.Shares);
        subscription.Shares.Clear();

        foreach (SubscriptionShareInput input in request.Shares)
        {
            string? email = NormalizeEmail(input.ParticipantEmail);
            Guid? linkedUserId = email is not null && linkedUsersByEmail.TryGetValue(email, out Guid uid)
                ? uid
                : null;

            SubscriptionShare share = new()
            {
                SubscriptionId = subscription.Id,
                ParticipantName = input.ParticipantName.Trim(),
                ParticipantEmail = email,
                LinkedUserId = linkedUserId,
                SplitType = input.SplitType,
                SplitValue = input.SplitType == ShareSplitType.Equal
                    ? 0m
                    : decimal.Round(input.SplitValue, 2, MidpointRounding.AwayFromZero),
                IsActive = input.IsActive,
                CreatedAt = utcNow,
                UpdatedAt = utcNow,
            };

            subscription.Shares.Add(share);
            dbContext.SubscriptionShares.Add(share);
        }

        subscription.UpdatedAt = utcNow;
        await dbContext.SaveChangesAsync(cancellationToken);

        string? timezone = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Timezone)
            .FirstOrDefaultAsync(cancellationToken);

        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, timezone);
        return TypedResults.Ok(BuildSharesResponse(subscription, userToday));
    }

    private static async Task<IResult> ListSettlementsAsync(
        Guid? subscriptionId,
        bool? unpaidOnly,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        string baseCurrency = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.BaseCurrency)
            .FirstOrDefaultAsync(cancellationToken) ?? "PLN";

        List<ShareSettlement> allUnpaid = await dbContext.ShareSettlements
            .AsNoTracking()
            .Where(s => s.UserId == userId && !s.IsPaid)
            .ToListAsync(cancellationToken);

        decimal pendingTotal = allUnpaid.Sum(s => s.AmountBase);
        int pendingCount = allUnpaid.Count;

        IQueryable<ShareSettlement> query = dbContext.ShareSettlements
            .AsNoTracking()
            .Include(s => s.PaymentRecord)
            .ThenInclude(pr => pr.Subscription)
            .Where(s => s.UserId == userId);

        if (subscriptionId is Guid subId)
        {
            query = query.Where(s => s.PaymentRecord.SubscriptionId == subId);
        }

        if (unpaidOnly == true)
        {
            query = query.Where(s => !s.IsPaid);
        }

        List<ShareSettlementResponse> items = await query
            .OrderBy(s => s.IsPaid)
            .ThenByDescending(s => s.PaymentRecord.BillingDate)
            .ThenBy(s => s.ParticipantName)
            .Select(s => new ShareSettlementResponse(
                s.Id,
                s.PaymentRecordId,
                s.PaymentRecord.SubscriptionId,
                s.PaymentRecord.Subscription.Name,
                s.PaymentRecord.BillingDate,
                s.ParticipantName,
                s.AmountOriginal,
                s.CurrencyOriginal,
                s.AmountBase,
                s.CurrencyBase,
                s.IsPaid,
                s.PaidAt))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new SettlementsListResponse(
            baseCurrency,
            pendingTotal,
            pendingCount,
            items));
    }

    private static async Task<IResult> UpdateSettlementAsync(
        Guid id,
        UpdateSettlementRequest request,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        ShareSettlement? settlement = await dbContext.ShareSettlements
            .Include(s => s.PaymentRecord)
            .ThenInclude(pr => pr.Subscription)
            .FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId, cancellationToken);

        if (settlement is null)
        {
            return Results.NotFound();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        settlement.IsPaid = request.IsPaid;
        settlement.PaidAt = request.IsPaid ? utcNow : null;
        settlement.UpdatedAt = utcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(new ShareSettlementResponse(
            settlement.Id,
            settlement.PaymentRecordId,
            settlement.PaymentRecord.SubscriptionId,
            settlement.PaymentRecord.Subscription.Name,
            settlement.PaymentRecord.BillingDate,
            settlement.ParticipantName,
            settlement.AmountOriginal,
            settlement.CurrencyOriginal,
            settlement.AmountBase,
            settlement.CurrencyBase,
            settlement.IsPaid,
            settlement.PaidAt));
    }

    private static SubscriptionSharesResponse BuildSharesResponse(Subscription subscription, DateOnly userToday)
    {
        decimal effectiveAmount = subscription.GetEffectiveAmount(userToday);
        CostSplitBreakdown breakdown = CostSplitCalculator.Compute(effectiveAmount, effectiveAmount, subscription.Shares);
        Dictionary<Guid, decimal> calculatedById = breakdown.ParticipantShares
            .Where(a => a.ShareId.HasValue)
            .ToDictionary(a => a.ShareId!.Value, a => a.AmountOriginal);

        List<SubscriptionShareResponse> shareResponses = subscription.Shares
            .OrderBy(s => s.CreatedAt)
            .ThenBy(s => s.ParticipantName, StringComparer.OrdinalIgnoreCase)
            .Select(s => new SubscriptionShareResponse(
                s.Id,
                s.ParticipantName,
                s.ParticipantEmail,
                s.LinkedUserId,
                s.SplitType,
                s.SplitValue,
                s.IsActive,
                s.IsActive ? calculatedById.GetValueOrDefault(s.Id) : 0m))
            .ToList();

        return new SubscriptionSharesResponse(
            subscription.Id,
            breakdown.FullAmountOriginal,
            breakdown.OwnerAmountOriginal,
            subscription.Currency,
            shareResponses);
    }

    private static string? NormalizeEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
}
