using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Recura.Application.ExchangeRates;
using Recura.Domain.ExchangeRates;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests;

public sealed class ExchangeRateSyncTests
{
    [Fact]
    public async Task SyncUpsertsRatesAndHandlesRepeatedDateWithoutDuplicates()
    {
        DbContextOptions<RecuraDbContext> dbOptions = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseInMemoryDatabase($"recura-fx-{Guid.NewGuid():N}")
            .Options;

        await using RecuraDbContext dbContext = new(dbOptions);
        StubHttpMessageHandler handler = new(_ => CreateJsonResponse(
            """{"base":"EUR","date":"2026-12-22","rates":{"PLN":4.2512349,"USD":1.0842,"BAD":-1}}"""));

        using HttpClient httpClient = new(handler);
        IOptions<ExchangeRateOptions> options = Options.Create(new ExchangeRateOptions());
        FrankfurterExchangeRateClient client = new(httpClient, options, NullLogger<FrankfurterExchangeRateClient>.Instance);
        FixedTimeProvider timeProvider = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
        ExchangeRateSyncService service = new(client, dbContext, timeProvider, NullLogger<ExchangeRateSyncService>.Instance);

        int firstCount = await service.SyncAsync(CancellationToken.None);
        Assert.Equal(2, firstCount);

        ExchangeRate plnRate = await dbContext.ExchangeRates.SingleAsync(r => r.TargetCurrency == "PLN");
        Assert.Equal(4.251235m, plnRate.Rate);
        Assert.Equal(new DateOnly(2026, 12, 22), plnRate.RateDate);

        // Update same date -> upsert without duplicate rows
        handler.SetResponder(_ => CreateJsonResponse(
            """{"base":"EUR","date":"2026-12-22","rates":{"PLN":4.30,"USD":1.09}}"""));

        int secondCount = await service.SyncAsync(CancellationToken.None);
        Assert.Equal(2, secondCount);
        Assert.Equal(2, await dbContext.ExchangeRates.CountAsync());

        ExchangeRateLookupResult latest = await service.GetLatestRatesAsync("EUR", CancellationToken.None);
        Assert.Equal(new DateOnly(2026, 12, 22), latest.RateDate);
        Assert.Equal(4.30m, latest.Rates["PLN"]);
        Assert.Equal(1.09m, latest.Rates["USD"]);
    }

    [Fact]
    public async Task SyncDegradesGracefullyWhenProviderFailsOrThrows()
    {
        DbContextOptions<RecuraDbContext> dbOptions = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseInMemoryDatabase($"recura-fx-fail-{Guid.NewGuid():N}")
            .Options;

        await using RecuraDbContext dbContext = new(dbOptions);
        dbContext.ExchangeRates.Add(new ExchangeRate
        {
            BaseCurrency = "EUR",
            TargetCurrency = "PLN",
            RateDate = new DateOnly(2026, 12, 20),
            Rate = 4.20m,
            FetchedAt = new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero),
        });
        await dbContext.SaveChangesAsync();

        StubHttpMessageHandler handler = new(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        using HttpClient httpClient = new(handler);
        IOptions<ExchangeRateOptions> options = Options.Create(new ExchangeRateOptions());
        FrankfurterExchangeRateClient client = new(httpClient, options, NullLogger<FrankfurterExchangeRateClient>.Instance);
        ExchangeRateSyncService service = new(
            client,
            dbContext,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<ExchangeRateSyncService>.Instance);

        int onHttp500 = await service.SyncAsync(CancellationToken.None);
        Assert.Equal(0, onHttp500);

        handler.SetResponder(_ => throw new HttpRequestException("Network unavailable"));
        int onException = await service.SyncAsync(CancellationToken.None);
        Assert.Equal(0, onException);

        ExchangeRateLookupResult latest = await service.GetLatestRatesAsync("EUR", CancellationToken.None);
        Assert.Equal(new DateOnly(2026, 12, 20), latest.RateDate);
        Assert.Equal(4.20m, latest.Rates["PLN"]);
    }

    [Fact]
    public async Task RejectsOverflowRatesAndOversizedResponseBodies()
    {
        DbContextOptions<RecuraDbContext> dbOptions = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseInMemoryDatabase($"recura-fx-bounds-{Guid.NewGuid():N}")
            .Options;

        await using RecuraDbContext dbContext = new(dbOptions);
        StubHttpMessageHandler handler = new(_ => CreateJsonResponse(
            """{"base":"EUR","date":"2026-12-22","rates":{"PLN":4.25,"BAD":1000000.00}}"""));

        using HttpClient httpClient = new(handler);
        IOptions<ExchangeRateOptions> options = Options.Create(new ExchangeRateOptions());
        FrankfurterExchangeRateClient client = new(httpClient, options, NullLogger<FrankfurterExchangeRateClient>.Instance);
        ExchangeRateSyncService service = new(
            client,
            dbContext,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<ExchangeRateSyncService>.Instance);

        int count = await service.SyncAsync(CancellationToken.None);
        Assert.Equal(1, count);
        Assert.Single(await dbContext.ExchangeRates.ToListAsync(), r => r.TargetCurrency == "PLN");

        // Oversized (>1 MB) response must return null cleanly without buffering unbounded data.
        string hugeBody = "{\"pad\":\"" + new string('a', (1024 * 1024) + 16) + "\"}";
        handler.SetResponder(_ => CreateJsonResponse(hugeBody));
        Assert.Null(await client.FetchLatestAsync(CancellationToken.None));
    }

    private static HttpResponseMessage CreateJsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        private Func<HttpRequestMessage, HttpResponseMessage> _responder = responder;

        public void SetResponder(Func<HttpRequestMessage, HttpResponseMessage> responder) =>
            _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_responder(request));
    }
}
