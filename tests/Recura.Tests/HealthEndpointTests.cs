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

    [Fact]
    public async Task StaticAssetsAndSpaFallbackEmitExpectedCacheControlHeaders()
    {
        string tempWebRoot = Path.Combine(Path.GetTempPath(), $"recura-webroot-{Guid.NewGuid():N}");
        string assetsDir = Path.Combine(tempWebRoot, "assets");
        Directory.CreateDirectory(assetsDir);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(tempWebRoot, "index.html"), "<!doctype html><title>Recura</title>");
            await File.WriteAllTextAsync(Path.Combine(tempWebRoot, "registerSW.js"), "// sw");
            await File.WriteAllTextAsync(Path.Combine(tempWebRoot, "theme-init.js"), "// theme");
            await File.WriteAllTextAsync(Path.Combine(assetsDir, "app-abc123.js"), "// bundle");

            using WebApplicationFactory<Program> staticFactory = _factory.WithWebHostBuilder(builder =>
                builder.UseWebRoot(tempWebRoot));

            using HttpClient client = staticFactory.CreateClient();

            HttpResponseMessage hashedAsset = await client.GetAsync(new Uri("/assets/app-abc123.js", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, hashedAsset.StatusCode);
            Assert.Equal("public, max-age=31536000, immutable", hashedAsset.Headers.CacheControl?.ToString());

            HttpResponseMessage registerSw = await client.GetAsync(new Uri("/registerSW.js", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, registerSw.StatusCode);
            Assert.Equal("no-cache", registerSw.Headers.CacheControl?.ToString());

            HttpResponseMessage themeInit = await client.GetAsync(new Uri("/theme-init.js", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, themeInit.StatusCode);
            Assert.Equal("public, max-age=86400", themeInit.Headers.CacheControl?.ToString());

            HttpResponseMessage spaRoute = await client.GetAsync(new Uri("/subscriptions", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, spaRoute.StatusCode);
            Assert.Equal("no-cache", spaRoute.Headers.CacheControl?.ToString());
        }
        finally
        {
            Directory.Delete(tempWebRoot, recursive: true);
        }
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
