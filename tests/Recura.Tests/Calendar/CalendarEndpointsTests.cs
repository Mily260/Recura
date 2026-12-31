using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Recura.Application.Auth;
using Recura.Application.Calendar;
using Recura.Domain.Billing;
using Recura.Domain.ExchangeRates;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Calendar;

public sealed class CalendarEndpointsTests
{
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    private static async Task<(WebApplicationFactory<Program> Factory, HttpClient Client, AuthResponse Auth)> SetUpAsync()
    {
        WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(NowUtc));
        using HttpClient anon = factory.CreateClient();
        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anon, "cal@example.com");
        HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        using IServiceScope scope = factory.Services.CreateScope();
        RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
        db.ExchangeRates.Add(new ExchangeRate
        {
            BaseCurrency = "EUR",
            TargetCurrency = "PLN",
            RateDate = new DateOnly(2026, 12, 15),
            Rate = 4m,
            FetchedAt = NowUtc,
        });
        db.Subscriptions.Add(new Subscription
        {
            UserId = auth.User.Id,
            Name = "Music",
            Amount = 20m,
            Currency = "PLN",
            IntervalUnit = BillingIntervalUnit.Month,
            IntervalCount = 1,
            BillingAnchorDate = new DateOnly(2026, 10, 20),
            NextBillingDate = new DateOnly(2026, 12, 20),
            CreatedAt = NowUtc,
            UpdatedAt = NowUtc,
        });
        await db.SaveChangesAsync();
        return (factory, client, auth);
    }

    [Fact]
    public async Task CalendarAndForecastReturnProjectedCharges()
    {
        (WebApplicationFactory<Program> factory, HttpClient client, _) = await SetUpAsync();
        using (factory)
        using (client)
        {
            CalendarResponse? month = await client.GetFromJsonAsync<CalendarResponse>("/api/v1/calendar?month=2026-12", TestAppFactory.JsonOptions);
            Assert.Equal(new DateOnly(2026, 12, 20), Assert.Single(month!.Items).Date);

            ForecastResponse? forecast = await client.GetFromJsonAsync<ForecastResponse>("/api/v1/forecast?months=3", TestAppFactory.JsonOptions);
            Assert.Equal(["2026-12", "2027-01", "2027-02"], forecast!.Months.Select(m => m.Month));
            Assert.All(forecast.Months, m => Assert.Equal(20m, m.TotalBase));

            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/calendar?month=nope")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/forecast?months=99")).StatusCode);
        }
    }

    [Fact]
    public async Task FeedTokenCanBeCreatedServedRotatedAndRevoked()
    {
        (WebApplicationFactory<Program> factory, HttpClient client, _) = await SetUpAsync();
        using (factory)
        using (client)
        using (HttpClient anon = factory.CreateClient())
        {
            Assert.False((await client.GetFromJsonAsync<CalendarFeedStatusResponse>("/api/v1/calendar/feed", TestAppFactory.JsonOptions))!.Enabled);

            CalendarFeedCreatedResponse? first = await (await client.PostAsync("/api/v1/calendar/feed", null))
                .Content.ReadFromJsonAsync<CalendarFeedCreatedResponse>(TestAppFactory.JsonOptions);
            HttpResponseMessage feed = await anon.GetAsync(first!.Url);
            string body = await feed.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
            Assert.Equal("text/calendar", feed.Content.Headers.ContentType?.MediaType);
            Assert.Contains("SUMMARY:Music — 20.00 PLN", body, StringComparison.Ordinal);

            CalendarFeedCreatedResponse? second = await (await client.PostAsync("/api/v1/calendar/feed", null))
                .Content.ReadFromJsonAsync<CalendarFeedCreatedResponse>(TestAppFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync(first.Url)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync(second!.Url)).StatusCode);

            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/v1/calendar/feed")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync(second.Url)).StatusCode);
        }
    }

    [Fact]
    public async Task ReadWritePatCannotMutateFeedWhileJwtCan()
    {
        (WebApplicationFactory<Program> factory, HttpClient jwtClient, _) = await SetUpAsync();
        using (factory)
        using (jwtClient)
        {
            HttpResponseMessage created = await jwtClient.PostAsJsonAsync(
                "/api/v1/auth/tokens",
                new CreateApiTokenRequest("Calendar Script", ApiTokenScope.ReadWrite, ExpiresInDays: 30),
                TestAppFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            CreateApiTokenResponse? tokenRes = await created.Content.ReadFromJsonAsync<CreateApiTokenResponse>(TestAppFactory.JsonOptions);

            using HttpClient patClient = factory.CreateClient();
            patClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenRes!.PlaintextToken);

            Assert.Equal(HttpStatusCode.OK, (await patClient.GetAsync("/api/v1/calendar/feed")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await patClient.PostAsync("/api/v1/calendar/feed", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await patClient.DeleteAsync("/api/v1/calendar/feed")).StatusCode);

            Assert.Equal(HttpStatusCode.OK, (await jwtClient.PostAsync("/api/v1/calendar/feed", null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await jwtClient.DeleteAsync("/api/v1/calendar/feed")).StatusCode);
        }
    }
}
