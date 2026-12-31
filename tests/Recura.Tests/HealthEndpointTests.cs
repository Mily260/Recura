using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Recura.Api.Contracts;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests;

public sealed class HealthEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory = factory.WithWebHostBuilder(builder =>
    {
        string dbName = $"recura-health-tests-{Guid.NewGuid():N}";
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ExchangeRates:Enabled"] = "false",
                ["BillingWorker:Enabled"] = "false",
                ["Notifications:Enabled"] = "false",
            });
        });
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<RecuraDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<RecuraDbContext>>();
            services.AddDbContext<RecuraDbContext>(options => options.UseInMemoryDatabase(dbName));
        });
    });

    [Fact]
    public async Task GetHealthReturnsOkAndHealthyPayload()
    {
        using HttpClient client = _factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(new Uri("/api/v1/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        HealthResponse? payload = await response.Content.ReadFromJsonAsync<HealthResponse>();
        Assert.NotNull(payload);
        Assert.Equal("healthy", payload.Status);
        Assert.Equal("recura-api", payload.Service);
    }

    [Fact]
    public async Task UnknownApiRouteReturnsNotFoundAndCatalogIconsGetSandboxCsp()
    {
        using HttpClient client = _factory.CreateClient();

        HttpResponseMessage missing = await client.GetAsync(new Uri("/api/v1/does-not-exist", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("nosniff", missing.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", missing.Headers.GetValues("X-Frame-Options").Single());
        Assert.True(missing.Headers.Contains("Content-Security-Policy"));

        HttpResponseMessage iconProbe = await client.GetAsync(new Uri("/catalog/icons/nonexistent.svg", UriKind.Relative));
        Assert.Equal("default-src 'none'; sandbox", iconProbe.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task UnhandledExceptionResponsesRetainSecurityHeaders()
    {
        using WebApplicationFactory<Program> boomFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.AddSingleton<IStartupFilter, ThrowingRouteStartupFilter>()));

        using HttpClient client = boomFactory.CreateClient();
        HttpResponseMessage response = await client.GetAsync(new Uri("/boom-test", UriKind.Relative));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
    }

    [Fact]
    public async Task GetOpenApiDocumentReturnsValidV1Spec()
    {
        using HttpClient client = _factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string json = await response.Content.ReadAsStringAsync();
        using JsonDocument doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.TryGetProperty("openapi", out JsonElement openApiVersion));
        Assert.StartsWith("3.1", openApiVersion.GetString(), StringComparison.Ordinal);
        Assert.True(doc.RootElement.TryGetProperty("paths", out JsonElement paths));
        Assert.True(paths.TryGetProperty("/api/v1/health", out _));
    }

    private sealed class ThrowingRouteStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Map("/boom-test", branch => branch.Run(_ => throw new InvalidOperationException("Boom")));
        };
    }
}
