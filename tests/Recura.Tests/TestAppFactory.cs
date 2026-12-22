using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Recura.Application.Auth;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests;

internal static class TestAppFactory
{
    private const string TestJwtSecret = "recura-integration-test-signing-key-at-least-32-bytes!";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static WebApplicationFactory<Program> Create(
        TimeProvider? timeProvider = null,
        Dictionary<string, string?>? extraConfig = null)
    {
        string databaseName = $"recura-tests-{Guid.NewGuid():N}";

        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                Dictionary<string, string?> config = new()
                {
                    ["ALLOW_REGISTRATION"] = "true",
                    ["AUTO_MIGRATE"] = "false",
                    ["ExchangeRates:Enabled"] = "false",
                    ["BillingWorker:Enabled"] = "false",
                    ["Notifications:Enabled"] = "false",
                    ["Jwt:Secret"] = TestJwtSecret,
                    ["Jwt:Issuer"] = "recura-test",
                    ["Jwt:Audience"] = "recura-test",
                };

                if (extraConfig is not null)
                {
                    foreach (KeyValuePair<string, string?> entry in extraConfig)
                    {
                        config[entry.Key] = entry.Value;
                    }
                }

                configBuilder.AddInMemoryCollection(config);
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<RecuraDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<RecuraDbContext>>();
                services.AddDbContext<RecuraDbContext>(options =>
                    options.UseInMemoryDatabase(databaseName));

                if (timeProvider is not null)
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton(timeProvider);
                    services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                    {
                        options.TimeProvider = timeProvider;
                        options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, _) =>
                        {
                            DateTime now = timeProvider.GetUtcNow().UtcDateTime;
                            return (!notBefore.HasValue || now >= notBefore.Value)
                                && (!expires.HasValue || now <= expires.Value);
                        };
                    });
                }
            });
        });
    }

    public static async Task<AuthResponse> RegisterUserAsync(HttpClient client, string email, string password = "StrongPass123!")
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterRequest(email, password, "TestClient"),
            JsonOptions);

        response.EnsureSuccessStatusCode();
        AuthResponse? auth = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        return auth ?? throw new InvalidOperationException("Registration response was empty.");
    }

    public static HttpClient CreateAuthenticatedClient(WebApplicationFactory<Program> factory, string accessToken)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }
}

internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}
