using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Recura.Api.Auth;
using Recura.Application.Common;
using Recura.Application.Dashboard;
using Recura.Application.ExchangeRates;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Dashboard;

public static class DashboardEndpoints
{
    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        apiV1.MapGet("/dashboard", GetDashboardAsync)
            .RequireAuthorization()
            .WithName("GetDashboard")
            .WithTags("Dashboard")
            .WithSummary("Returns normalized subscription totals, category breakdown, and upcoming payments.")
            .Produces<DashboardResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return apiV1;
    }

    private static async Task<IResult> GetDashboardAsync(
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

        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);
        string pivotCurrency = exchangeRateOptions.Value.BaseCurrency.Trim().ToUpperInvariant();
        ExchangeRateLookupResult latestRates = await exchangeRateSyncService.GetLatestRatesAsync(
            pivotCurrency,
            cancellationToken);

        List<Subscription> subscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.Category)
            .Include(s => s.Shares)
            .Where(s => s.UserId == userId && s.DeletedAt == null
                && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .ToListAsync(cancellationToken);

        List<Category> categories = await dbContext.Categories
            .AsNoTracking()
            .Where(c => c.UserId == userId && c.DeletedAt == null)
            .ToListAsync(cancellationToken);

        var unpaidSummary = await dbContext.ShareSettlements
            .AsNoTracking()
            .Where(s => s.UserId == userId && !s.IsPaid)
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Sum(s => s.AmountBase), Count = g.Count() })
            .FirstOrDefaultAsync(cancellationToken);

        decimal unpaidSettlementTotal = unpaidSummary?.Total ?? 0m;
        int unpaidSettlementCount = unpaidSummary?.Count ?? 0;

        DateOnly firstOfMonth = new(userToday.Year, userToday.Month, 1);
        DateOnly lastOfMonth = new(userToday.Year, userToday.Month, DateTime.DaysInMonth(userToday.Year, userToday.Month));

        List<PaymentRecord> currentMonthPayments = await dbContext.PaymentRecords
            .AsNoTracking()
            .Where(pr => pr.UserId == userId && pr.BillingDate >= firstOfMonth && pr.BillingDate <= lastOfMonth)
            .ToListAsync(cancellationToken);

        DashboardResponse dashboard = DashboardCalculator.Compute(
            user.BaseCurrency,
            userToday,
            latestRates.RateDate,
            latestRates.Rates,
            pivotCurrency,
            subscriptions,
            currentMonthPayments,
            user.MonthlyBudgetLimit,
            categories,
            unpaidSettlementTotal,
            unpaidSettlementCount);

        return TypedResults.Ok(dashboard);
    }
}
