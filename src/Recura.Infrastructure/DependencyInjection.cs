using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recura.Application.Catalog;
using Recura.Application.ExchangeRates;
using Recura.Infrastructure.Auth;
using Recura.Infrastructure.Catalog;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Persistence;

namespace Recura.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        string? connectionString = configuration.GetConnectionString("DefaultConnection");

        services.AddDbContext<RecuraDbContext>(options =>
        {
            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                options.UseNpgsql(connectionString);
            }
        });

        services.AddSingleton<IPasswordHasher, Argon2PasswordHasher>();
        services.AddSingleton(TimeProvider.System);

        services.Configure<CatalogOptions>(configuration.GetSection(CatalogOptions.SectionName));
        services.AddSingleton<ICatalogProvider, JsonCatalogProvider>();

        services.Configure<ExchangeRateOptions>(configuration.GetSection(ExchangeRateOptions.SectionName));
        services.AddHttpClient<IExchangeRateClient, FrankfurterExchangeRateClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<ExchangeRateSyncService>();
        services.AddHostedService<ExchangeRateSyncWorker>();

        return services;
    }
}
