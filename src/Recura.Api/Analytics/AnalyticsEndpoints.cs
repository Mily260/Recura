using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Recura.Api.Auth;
using Recura.Application.Analytics;
using Recura.Application.Common;
using Recura.Application.ExchangeRates;
using Recura.Application.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Analytics;

public static class AnalyticsEndpoints
{
    public static RouteGroupBuilder MapAnalyticsEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/analytics")
            .RequireAuthorization()
            .WithTags("Analytics");

        group.MapPost("/what-if", ComputeWhatIfAsync)
            .WithName("ComputeWhatIfSavings")
            .WithSummary("Calculates exact monthly and yearly savings if the selected subscriptions were cancelled.")
            .Produces<WhatIfResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/wrapped/monthly", GetMonthlyWrappedAsync)
            .WithName("GetMonthlyWrapped")
            .WithSummary("Returns a monthly Recura Wrapped spending and optimization report.")
            .Produces<MonthlyWrappedResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/wrapped/yearly", GetYearlyWrappedAsync)
            .WithName("GetYearlyWrapped")
            .WithSummary("Returns a yearly Recura Wrapped report with price hikes, cancellation savings, and next-year load map.")
            .Produces<YearlyWrappedResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/wrapped/send", SendWrappedNowAsync)
            .RequireRateLimiting("notification-test")
            .WithName("SendWrappedReport")
            .WithSummary("Sends the selected monthly or yearly Recura Wrapped summary to the user's enabled notification channels.")
            .Produces<SendWrappedResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        return apiV1;
    }

    private static async Task<IResult> ComputeWhatIfAsync(
        WhatIfRequest request,
        IValidator<WhatIfRequest> validator,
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

        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);
        string pivotCurrency = exchangeRateOptions.Value.BaseCurrency.Trim().ToUpperInvariant();
        ExchangeRateLookupResult latestRates = await exchangeRateSyncService.GetLatestRatesAsync(pivotCurrency, cancellationToken);

        List<Subscription> subscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.Shares)
            .Where(s => s.UserId == userId && s.DeletedAt == null && s.Status == SubscriptionStatus.Active)
            .ToListAsync(cancellationToken);

        WhatIfResponse result = AnalyticsCalculator.ComputeWhatIf(
            user.BaseCurrency,
            userToday,
            latestRates.RateDate,
            latestRates.Rates,
            pivotCurrency,
            subscriptions,
            request.SubscriptionIds);

        return TypedResults.Ok(result);
    }

    private static async Task<IResult> GetMonthlyWrappedAsync(
        int? year,
        int? month,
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
        int targetYear = year ?? userToday.Year;
        int targetMonth = month ?? userToday.Month;
        if (targetYear < 2000 || targetYear > 2100 || targetMonth < 1 || targetMonth > 12)
        {
            return Results.Problem(
                title: "Invalid period",
                detail: "Year must be between 2000 and 2100 and month between 1 and 12.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        MonthlyWrappedResponse report = await BuildMonthlyReportAsync(
            user, targetYear, targetMonth, userToday, dbContext, exchangeRateSyncService, exchangeRateOptions, cancellationToken);

        return TypedResults.Ok(report);
    }

    private static async Task<IResult> GetYearlyWrappedAsync(
        int? year,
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
        int targetYear = year ?? userToday.Year;
        if (targetYear < 2000 || targetYear > 2100)
        {
            return Results.Problem(
                title: "Invalid year",
                detail: "Year must be between 2000 and 2100.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        YearlyWrappedResponse report = await BuildYearlyReportAsync(
            user, targetYear, userToday, dbContext, exchangeRateSyncService, exchangeRateOptions, cancellationToken);

        return TypedResults.Ok(report);
    }

    private static async Task<IResult> SendWrappedNowAsync(
        SendWrappedRequest request,
        IValidator<SendWrappedRequest> validator,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        ExchangeRateSyncService exchangeRateSyncService,
        IOptions<ExchangeRateOptions> exchangeRateOptions,
        NotificationProcessor notificationProcessor,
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
            .Include(u => u.NotificationChannels.Where(c => c.IsEnabled))
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        if (user.NotificationChannels.Count == 0)
        {
            return Results.Problem(
                title: "No notification channels enabled",
                detail: "Enable at least one notification channel (Email, Webhook, or Web Push) in Settings before sending a report.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        DateOnly userToday = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);
        NotificationPayload payload;
        if (request.Kind == WrappedPeriodKind.Monthly)
        {
            MonthlyWrappedResponse monthly = await BuildMonthlyReportAsync(
                user, request.Year, request.Month!.Value, userToday, dbContext, exchangeRateSyncService, exchangeRateOptions, cancellationToken);
            payload = AnalyticsCalculator.BuildMonthlyWrappedNotification(monthly, user.Locale);
        }
        else
        {
            YearlyWrappedResponse yearly = await BuildYearlyReportAsync(
                user, request.Year, userToday, dbContext, exchangeRateSyncService, exchangeRateOptions, cancellationToken);
            payload = AnalyticsCalculator.BuildYearlyWrappedNotification(yearly, user.Locale);
        }

        (int sent, int failed) = await notificationProcessor.SendSummaryNowAsync(user, payload, cancellationToken);
        return TypedResults.Ok(new SendWrappedResponse(sent, failed));
    }

    private static async Task<MonthlyWrappedResponse> BuildMonthlyReportAsync(
        User user,
        int year,
        int month,
        DateOnly userToday,
        RecuraDbContext dbContext,
        ExchangeRateSyncService exchangeRateSyncService,
        IOptions<ExchangeRateOptions> exchangeRateOptions,
        CancellationToken cancellationToken)
    {
        string pivotCurrency = exchangeRateOptions.Value.BaseCurrency.Trim().ToUpperInvariant();
        ExchangeRateLookupResult latestRates = await exchangeRateSyncService.GetLatestRatesAsync(pivotCurrency, cancellationToken);

        List<Subscription> subscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.Category)
            .Where(s => s.UserId == user.Id && s.DeletedAt == null)
            .ToListAsync(cancellationToken);

        DateOnly periodEnd = new(year, month, DateTime.DaysInMonth(year, month));
        List<PaymentRecord> payments = await dbContext.PaymentRecords
            .AsNoTracking()
            .Include(p => p.Subscription)
            .Where(p => p.UserId == user.Id && p.BillingDate <= periodEnd)
            .ToListAsync(cancellationToken);

        return AnalyticsCalculator.ComputeMonthlyWrapped(
            year,
            month,
            user.BaseCurrency,
            user.Timezone,
            userToday,
            latestRates.RateDate,
            latestRates.Rates,
            pivotCurrency,
            subscriptions,
            payments);
    }

    private static async Task<YearlyWrappedResponse> BuildYearlyReportAsync(
        User user,
        int year,
        DateOnly userToday,
        RecuraDbContext dbContext,
        ExchangeRateSyncService exchangeRateSyncService,
        IOptions<ExchangeRateOptions> exchangeRateOptions,
        CancellationToken cancellationToken)
    {
        string pivotCurrency = exchangeRateOptions.Value.BaseCurrency.Trim().ToUpperInvariant();
        ExchangeRateLookupResult latestRates = await exchangeRateSyncService.GetLatestRatesAsync(pivotCurrency, cancellationToken);

        List<Subscription> subscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.Category)
            .Where(s => s.UserId == user.Id && s.DeletedAt == null)
            .ToListAsync(cancellationToken);

        DateOnly yearEnd = new(year, 12, 31);
        List<PaymentRecord> payments = await dbContext.PaymentRecords
            .AsNoTracking()
            .Include(p => p.Subscription)
            .Where(p => p.UserId == user.Id && p.BillingDate <= yearEnd)
            .ToListAsync(cancellationToken);

        return AnalyticsCalculator.ComputeYearlyWrapped(
            year,
            user.BaseCurrency,
            user.Timezone,
            userToday,
            latestRates.RateDate,
            latestRates.Rates,
            pivotCurrency,
            subscriptions,
            payments);
    }
}
