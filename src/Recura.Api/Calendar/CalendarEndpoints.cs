using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Recura.Api.Auth;
using Recura.Application.Calendar;
using Recura.Application.Common;
using Recura.Application.ExchangeRates;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Calendar;

public static class CalendarEndpoints
{
    private const int MaxForecastMonths = 24;
    private const int FeedHorizonMonths = 12;

    public static RouteGroupBuilder MapCalendarEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        apiV1.MapGet("/calendar", GetCalendarAsync)
            .RequireAuthorization()
            .WithName("GetCalendar")
            .WithTags("Calendar")
            .WithSummary("Returns paid and projected charges for a month (query: month=YYYY-MM).")
            .Produces<CalendarResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        apiV1.MapGet("/forecast", GetForecastAsync)
            .RequireAuthorization()
            .WithName("GetForecast")
            .WithTags("Calendar")
            .WithSummary("Returns projected spending per month in the base currency (query: months=1..24).")
            .Produces<ForecastResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        RouteGroupBuilder feed = apiV1.MapGroup("/calendar/feed").WithTags("Calendar");

        feed.MapGet("/", GetFeedStatusAsync)
            .RequireAuthorization()
            .WithName("GetCalendarFeedStatus")
            .WithSummary("Tells whether a private iCal feed is enabled for the current user.")
            .Produces<CalendarFeedStatusResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        feed.MapPost("/", CreateFeedTokenAsync)
            .RequireAuthorization("JwtOnly")
            .WithName("CreateCalendarFeed")
            .WithSummary("Creates or rotates the secret iCal feed URL. The URL is returned only once.")
            .Produces<CalendarFeedCreatedResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        feed.MapDelete("/", DeleteFeedTokenAsync)
            .RequireAuthorization("JwtOnly")
            .WithName("DeleteCalendarFeed")
            .WithSummary("Disables the iCal feed.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        feed.MapGet("/{token}.ics", GetFeedAsync)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("GetCalendarFeed")
            .WithSummary("Serves the iCal feed for a secret token (used by calendar apps).")
            .Produces<string>(StatusCodes.Status200OK, "text/calendar")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        return apiV1;
    }

    private static async Task<IResult> GetCalendarAsync(
        string? month,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        ExchangeRateSyncService rateService,
        IOptions<ExchangeRateOptions> rateOptions,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        User? user = await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        DateOnly today = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);
        DateOnly first = new(today.Year, today.Month, 1);
        if (month is not null && !DateOnly.TryParseExact(
                month + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out first))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["month"] = ["Use the YYYY-MM format."] });
        }

        DateOnly last = first.AddMonths(1).AddDays(-1);
        (IReadOnlyList<CalendarItem> items, IReadOnlyList<string> missing, _) =
            await BuildAsync(user, today, first, last, dbContext, rateService, rateOptions, cancellationToken);

        return TypedResults.Ok(new CalendarResponse(user.BaseCurrency, first, last, missing, items));
    }

    private static async Task<IResult> GetForecastAsync(
        int? months,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        ExchangeRateSyncService rateService,
        IOptions<ExchangeRateOptions> rateOptions,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        int count = months ?? 12;
        if (count is < 1 or > MaxForecastMonths)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["months"] = [$"Use a value between 1 and {MaxForecastMonths}."] });
        }

        User? user = await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        DateOnly today = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);
        DateOnly first = new(today.Year, today.Month, 1);
        DateOnly last = first.AddMonths(count).AddDays(-1);
        (IReadOnlyList<CalendarItem> items, IReadOnlyList<string> missing, DateOnly? rateDate) =
            await BuildAsync(user, today, first, last, dbContext, rateService, rateOptions, cancellationToken);

        return TypedResults.Ok(new ForecastResponse(
            user.BaseCurrency, rateDate, missing, CalendarCalculator.GroupByMonth(items, first, count)));
    }

    private static async Task<(IReadOnlyList<CalendarItem>, IReadOnlyList<string>, DateOnly?)> BuildAsync(
        User user,
        DateOnly today,
        DateOnly from,
        DateOnly to,
        RecuraDbContext dbContext,
        ExchangeRateSyncService rateService,
        IOptions<ExchangeRateOptions> rateOptions,
        CancellationToken cancellationToken)
    {
        string pivot = rateOptions.Value.BaseCurrency.Trim().ToUpperInvariant();
        ExchangeRateLookupResult rates = await rateService.GetLatestRatesAsync(pivot, cancellationToken);

        List<Subscription> subscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s => s.UserId == user.Id && s.DeletedAt == null
                && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .ToListAsync(cancellationToken);

        List<PaymentRecord> payments = await dbContext.PaymentRecords
            .AsNoTracking()
            .Include(pr => pr.Subscription)
            .Where(pr => pr.UserId == user.Id && pr.BillingDate >= from && pr.BillingDate <= to)
            .ToListAsync(cancellationToken);

        (IReadOnlyList<CalendarItem> items, IReadOnlyList<string> missing) =
            CalendarCalculator.Compute(user.BaseCurrency, today, rates.Rates, pivot, subscriptions, payments, from, to);
        return (items, missing, rates.RateDate);
    }

    private static async Task<IResult> GetFeedStatusAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        bool enabled = await dbContext.Users
            .AnyAsync(u => u.Id == userId && u.CalendarFeedTokenHash != null, cancellationToken);
        return TypedResults.Ok(new CalendarFeedStatusResponse(enabled));
    }

    private static async Task<IResult> CreateFeedTokenAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        User? user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        string token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        user.CalendarFeedTokenHash = JwtTokenService.HashRefreshToken(token);
        await dbContext.SaveChangesAsync(cancellationToken);

        // Relative when PUBLIC_BASE_URL is unset; the SPA prefixes its own origin.
        string baseUrl = configuration["PUBLIC_BASE_URL"]?.TrimEnd('/') ?? string.Empty;
        return TypedResults.Ok(new CalendarFeedCreatedResponse($"{baseUrl}/api/v1/calendar/feed/{token}.ics"));
    }

    private static async Task<IResult> DeleteFeedTokenAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        User? user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        user.CalendarFeedTokenHash = null;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetFeedAsync(
        string token,
        HttpResponse response,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 256)
        {
            return Results.NotFound();
        }

        string hash = JwtTokenService.HashRefreshToken(token);
        User? user = await dbContext.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.CalendarFeedTokenHash == hash, cancellationToken);
        if (user is null)
        {
            return Results.NotFound();
        }

        DateOnly today = UserTimeHelper.GetLocalToday(timeProvider, user.Timezone);
        List<Subscription> subscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s => s.UserId == user.Id && s.DeletedAt == null
                && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .ToListAsync(cancellationToken);

        // Original amounts are enough for the feed, so no exchange rates are needed.
        (IReadOnlyList<CalendarItem> items, _) = CalendarCalculator.Compute(
            user.BaseCurrency, today, new Dictionary<string, decimal>(), "EUR", subscriptions, [],
            today, today.AddMonths(FeedHorizonMonths));

        response.Headers.CacheControl = "private, no-store";
        return Results.Text(IcsFormatter.Format(items, timeProvider.GetUtcNow()), "text/calendar; charset=utf-8");
    }
}
