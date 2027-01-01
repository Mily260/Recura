using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Recura.Api.Auth;
using Recura.Application.ExchangeRates;
using Recura.Application.Payments;
using Recura.Application.Subscriptions;
using Recura.Domain.Billing;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.ExchangeRates;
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
            .WithSummary("Returns payment history records for the authenticated user.")
            .Produces<PaymentRecordResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        apiV1.MapPost("/payment-records", CreateManualPaymentRecordAsync)
            .RequireAuthorization()
            .WithName("CreateManualPaymentRecord")
            .WithTags("PaymentRecords")
            .WithSummary("Manually adds a historical payment record for a subscription.")
            .Produces<PaymentRecordResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        apiV1.MapPut("/payment-records/{id:guid}", UpdatePaymentRecordAsync)
            .RequireAuthorization()
            .WithName("UpdatePaymentRecord")
            .WithTags("PaymentRecords")
            .WithSummary("Overrides the charged amount/FX rate or records a full/partial refund on a payment record.")
            .Produces<PaymentRecordResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        apiV1.MapDelete("/payment-records/{id:guid}", DeleteManualPaymentRecordAsync)
            .RequireAuthorization()
            .WithName("DeleteManualPaymentRecord")
            .WithTags("PaymentRecords")
            .WithSummary("Deletes a manually added payment record.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        apiV1.MapGet("/subscriptions/{id:guid}/price-history", GetSubscriptionPriceHistoryAsync)
            .RequireAuthorization()
            .WithName("GetSubscriptionPriceHistory")
            .WithTags("Subscriptions")
            .WithSummary("Returns historical prices, latest price change, and lifetime spend for a subscription.")
            .Produces<SubscriptionPriceHistoryResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        apiV1.MapGet("/price-changes", ListPriceChangesAsync)
            .RequireAuthorization()
            .WithName("GetPriceChanges")
            .WithTags("PaymentRecords")
            .WithSummary("Returns the latest detected price change per active or retained subscription.")
            .Produces<PriceChangeSummary[]>()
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

        IQueryable<PaymentRecord> query = dbContext.PaymentRecords
            .AsNoTracking()
            .Include(pr => pr.Subscription)
            .Include(pr => pr.Settlements)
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

        List<PaymentRecord> entities = await query
            .OrderByDescending(pr => pr.BillingDate)
            .ThenByDescending(pr => pr.CreatedAt)
            .ToListAsync(cancellationToken);

        List<PaymentRecordResponse> rows = entities
            .Select(pr => ToResponse(pr, pr.Subscription.Name))
            .ToList();

        return TypedResults.Ok(rows);
    }

    private static async Task<IResult> CreateManualPaymentRecordAsync(
        CreateManualPaymentRecordRequest request,
        IValidator<CreateManualPaymentRecordRequest> validator,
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
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        Subscription? subscription = await dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.Shares)
            .FirstOrDefaultAsync(
                s => s.Id == request.SubscriptionId && s.UserId == userId && s.DeletedAt == null,
                cancellationToken);
        if (subscription is null)
        {
            return Results.NotFound();
        }

        bool duplicateExists = await dbContext.PaymentRecords
            .AsNoTracking()
            .AnyAsync(
                pr => pr.SubscriptionId == subscription.Id && pr.BillingDate == request.BillingDate,
                cancellationToken);
        if (duplicateExists)
        {
            return Results.Problem(
                title: "Duplicate payment record",
                detail: "A payment record for this subscription and billing date already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        string currencyOrig = request.CurrencyOriginal.Trim().ToUpperInvariant();
        string currencyBase = user.BaseCurrency.Trim().ToUpperInvariant();
        decimal amountOrig = decimal.Round(request.AmountOriginal, 2, MidpointRounding.AwayFromZero);

        decimal exchangeRateUsed;
        decimal amountBase;
        bool isManualOverride = false;

        if (string.Equals(currencyOrig, currencyBase, StringComparison.Ordinal))
        {
            exchangeRateUsed = 1.000000m;
            amountBase = request.AmountBase is decimal explicitBase
                ? decimal.Round(explicitBase, 2, MidpointRounding.AwayFromZero)
                : amountOrig;
            isManualOverride = request.AmountBase.HasValue && amountBase != amountOrig;
        }
        else if (request.AmountBase is decimal explicitBase)
        {
            amountBase = decimal.Round(explicitBase, 2, MidpointRounding.AwayFromZero);
            exchangeRateUsed = request.ExchangeRateUsed is decimal explicitRate
                ? decimal.Round(explicitRate, 6, MidpointRounding.AwayFromZero)
                : amountOrig > 0m
                    ? decimal.Round(amountBase / amountOrig, 6, MidpointRounding.AwayFromZero)
                    : 1.000000m;
            isManualOverride = true;
        }
        else if (request.ExchangeRateUsed is decimal explicitRate)
        {
            exchangeRateUsed = decimal.Round(explicitRate, 6, MidpointRounding.AwayFromZero);
            amountBase = decimal.Round(amountOrig * exchangeRateUsed, 2, MidpointRounding.AwayFromZero);
            isManualOverride = true;
        }
        else
        {
            string pivotCurrency = exchangeRateOptions.Value.BaseCurrency.Trim().ToUpperInvariant();
            ExchangeRateLookupResult latestRates = await exchangeRateSyncService.GetLatestRatesAsync(
                pivotCurrency, cancellationToken);
            Dictionary<string, decimal> rateMap = new(latestRates.Rates, StringComparer.OrdinalIgnoreCase);

            bool hasFrom = string.Equals(currencyOrig, pivotCurrency, StringComparison.Ordinal) || rateMap.ContainsKey(currencyOrig);
            bool hasTo = string.Equals(currencyBase, pivotCurrency, StringComparison.Ordinal) || rateMap.ContainsKey(currencyBase);
            if (!hasFrom || !hasTo)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["amountBase"] = [$"No exchange rate available for {currencyOrig} -> {currencyBase}. Provide amountBase or exchangeRateUsed."],
                });
            }

            exchangeRateUsed = CurrencyConverter.ResolveExchangeRate(currencyOrig, currencyBase, rateMap, pivotCurrency);
            amountBase = CurrencyConverter.Convert(amountOrig, exchangeRateUsed);
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        PaymentRecord record = new()
        {
            SubscriptionId = subscription.Id,
            UserId = userId,
            BillingDate = request.BillingDate,
            AmountOriginal = amountOrig,
            CurrencyOriginal = currencyOrig,
            ExchangeRateUsed = exchangeRateUsed,
            AmountBase = amountBase,
            CurrencyBase = currencyBase,
            IsManualEntry = true,
            IsManualOverride = isManualOverride,
            Notes = NormalizeOptional(request.Notes),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        };

        dbContext.PaymentRecords.Add(record);

        if (subscription.Shares.Any(s => s.IsActive))
        {
            CostSplitBreakdown split = CostSplitCalculator.Compute(amountOrig, amountBase, subscription.Shares);
            foreach (ShareAllocation allocation in split.ParticipantShares)
            {
                ShareSettlement settlement = new()
                {
                    PaymentRecordId = record.Id,
                    SubscriptionShareId = allocation.ShareId,
                    UserId = userId,
                    ParticipantName = allocation.ParticipantName,
                    AmountOriginal = allocation.AmountOriginal,
                    CurrencyOriginal = currencyOrig,
                    AmountBase = allocation.AmountBase,
                    CurrencyBase = currencyBase,
                    IsPaid = false,
                    CreatedAt = utcNow,
                    UpdatedAt = utcNow,
                };
                record.Settlements.Add(settlement);
                dbContext.ShareSettlements.Add(settlement);
            }
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Problem(
                title: "Duplicate payment record",
                detail: "A payment record for this subscription and billing date already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/v1/payment-records/{record.Id}",
            ToResponse(record, subscription.Name));
    }

    private static async Task<IResult> UpdatePaymentRecordAsync(
        Guid id,
        UpdatePaymentRecordRequest request,
        IValidator<UpdatePaymentRecordRequest> validator,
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

        PaymentRecord? record = await dbContext.PaymentRecords
            .Include(pr => pr.Subscription)
            .Include(pr => pr.Settlements)
            .FirstOrDefaultAsync(pr => pr.Id == id && pr.UserId == userId, cancellationToken);

        if (record is null)
        {
            return Results.NotFound();
        }

        bool amountChanged = false;
        decimal newAmountOriginal = record.AmountOriginal;
        decimal newExchangeRate = record.ExchangeRateUsed;
        decimal newAmountBase = record.AmountBase;

        if (request.AmountOriginal is decimal orig)
        {
            decimal roundedOrig = decimal.Round(orig, 2, MidpointRounding.AwayFromZero);
            if (roundedOrig != record.AmountOriginal)
            {
                newAmountOriginal = roundedOrig;
                amountChanged = true;
            }
        }

        if (request.AmountBase is decimal explicitBase)
        {
            decimal roundedBase = decimal.Round(explicitBase, 2, MidpointRounding.AwayFromZero);
            if (roundedBase != record.AmountBase)
            {
                newAmountBase = roundedBase;
                amountChanged = true;
            }

            if (request.ExchangeRateUsed is decimal explicitRate)
            {
                decimal roundedRate = decimal.Round(explicitRate, 6, MidpointRounding.AwayFromZero);
                if (roundedRate != record.ExchangeRateUsed)
                {
                    newExchangeRate = roundedRate;
                    amountChanged = true;
                }
            }
            else if (!string.Equals(record.CurrencyOriginal, record.CurrencyBase, StringComparison.OrdinalIgnoreCase)
                && newAmountOriginal > 0m)
            {
                newExchangeRate = decimal.Round(newAmountBase / newAmountOriginal, 6, MidpointRounding.AwayFromZero);
            }
        }
        else if (request.ExchangeRateUsed is decimal explicitRate)
        {
            decimal roundedRate = decimal.Round(explicitRate, 6, MidpointRounding.AwayFromZero);
            if (roundedRate != record.ExchangeRateUsed || amountChanged)
            {
                newExchangeRate = roundedRate;
                newAmountBase = decimal.Round(newAmountOriginal * newExchangeRate, 2, MidpointRounding.AwayFromZero);
                amountChanged = true;
            }
        }
        else if (amountChanged)
        {
            newAmountBase = decimal.Round(newAmountOriginal * newExchangeRate, 2, MidpointRounding.AwayFromZero);
        }

        if (request.IsRefunded && request.RefundedAmountBase is decimal refAmt)
        {
            decimal roundedRefund = decimal.Round(refAmt, 2, MidpointRounding.AwayFromZero);
            if (roundedRefund > newAmountBase)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["refundedAmountBase"] = ["Refunded amount cannot exceed the payment base amount."],
                });
            }

            record.RefundedAmountBase = roundedRefund;
        }
        else
        {
            record.RefundedAmountBase = null;
        }

        record.AmountOriginal = newAmountOriginal;
        record.ExchangeRateUsed = newExchangeRate;
        record.AmountBase = newAmountBase;
        if (amountChanged)
        {
            record.IsManualOverride = true;
        }

        record.IsRefunded = request.IsRefunded;
        record.Notes = NormalizeOptional(request.Notes);
        record.UpdatedAt = timeProvider.GetUtcNow();

        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(ToResponse(record, record.Subscription.Name));
    }

    private static async Task<IResult> DeleteManualPaymentRecordAsync(
        Guid id,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        PaymentRecord? record = await dbContext.PaymentRecords
            .FirstOrDefaultAsync(pr => pr.Id == id && pr.UserId == userId, cancellationToken);

        if (record is null)
        {
            return Results.NotFound();
        }

        if (!record.IsManualEntry)
        {
            return Results.Problem(
                title: "Cannot delete automatic payment record",
                detail: "Only manually added payment records can be deleted. Edit or mark automatic payments as refunded instead.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        dbContext.PaymentRecords.Remove(record);
        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetSubscriptionPriceHistoryAsync(
        Guid id,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        var sub = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s => s.Id == id && s.UserId == userId && s.DeletedAt == null)
            .Select(s => new { s.Id, s.Name, s.User.BaseCurrency })
            .FirstOrDefaultAsync(cancellationToken);

        if (sub is null)
        {
            return Results.NotFound();
        }

        List<PaymentRecord> records = await dbContext.PaymentRecords
            .AsNoTracking()
            .Where(pr => pr.UserId == userId && pr.SubscriptionId == id)
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(PriceHistoryCalculator.ComputeForSubscription(
            sub.Id, sub.Name, sub.BaseCurrency, records));
    }

    private static async Task<IResult> ListPriceChangesAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        List<PriceChangeRecord> records = await dbContext.PaymentRecords
            .AsNoTracking()
            .Where(pr => pr.UserId == userId && pr.Subscription.DeletedAt == null)
            .Select(pr => new PriceChangeRecord(
                pr.SubscriptionId,
                pr.Subscription.Name,
                pr.BillingDate,
                pr.AmountOriginal,
                pr.CurrencyOriginal,
                pr.CreatedAt))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(PriceHistoryCalculator.ComputeLatestChanges(records));
    }

    private static PaymentRecordResponse ToResponse(PaymentRecord pr, string subscriptionName)
    {
        List<ShareSettlementResponse> settlements = pr.Settlements
            .OrderBy(s => s.ParticipantName, StringComparer.OrdinalIgnoreCase)
            .Select(s => new ShareSettlementResponse(
                s.Id,
                s.PaymentRecordId,
                pr.SubscriptionId,
                subscriptionName,
                pr.BillingDate,
                s.ParticipantName,
                s.AmountOriginal,
                s.CurrencyOriginal,
                s.AmountBase,
                s.CurrencyBase,
                s.IsPaid,
                s.PaidAt))
            .ToList();

        return new PaymentRecordResponse(
            pr.Id,
            pr.SubscriptionId,
            subscriptionName,
            pr.BillingDate,
            pr.AmountOriginal,
            pr.CurrencyOriginal,
            pr.ExchangeRateUsed,
            pr.AmountBase,
            pr.CurrencyBase,
            pr.CreatedAt,
            pr.IsManualOverride,
            pr.IsManualEntry,
            pr.IsRefunded,
            pr.RefundedAmountBase,
            pr.GetNetAmountBase(),
            pr.Notes,
            settlements);
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
