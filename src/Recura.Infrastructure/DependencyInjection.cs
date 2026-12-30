using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recura.Application.Catalog;
using Recura.Application.ExchangeRates;
using Recura.Application.Notifications;
using Recura.Infrastructure.Auth;
using Recura.Infrastructure.Billing;
using Recura.Infrastructure.Catalog;
using Recura.Infrastructure.DataPortability;
using Recura.Infrastructure.ExchangeRates;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;
using Recura.Infrastructure.Workers;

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

        services.AddSingleton<WorkerExecutionCoordinator>();
        services.AddHostedService<WorkerRunRecoveryHostedService>();

        services.Configure<ExchangeRateOptions>(configuration.GetSection(ExchangeRateOptions.SectionName));
        services.AddHttpClient<IExchangeRateClient, FrankfurterExchangeRateClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<ExchangeRateSyncService>();
        services.AddHostedService<ExchangeRateSyncWorker>();

        services.Configure<BillingWorkerOptions>(configuration.GetSection(BillingWorkerOptions.SectionName));
        services.AddScoped<BillingCycleProcessor>();
        services.AddHostedService<BillingCycleWorker>();

        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        services.Configure<WebPushOptions>(configuration.GetSection(WebPushOptions.SectionName));
        services.Configure<NotificationOptions>(configuration.GetSection(NotificationOptions.SectionName));

        services.AddSingleton<IDnsResolver, SystemDnsResolver>();
        services.AddSingleton<WebhookUrlValidator>();

        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<INotificationProvider, SmtpNotificationProvider>();
        services.AddHttpClient<WebhookNotificationProvider>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(10);
            })
            .ConfigurePrimaryHttpMessageHandler(sp => OutboundHttpHandlerFactory.Create(
                sp.GetRequiredService<WebhookUrlValidator>(),
                () => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<NotificationOptions>>().Value.AllowLanHttpWebhooks,
                allowPrivateHttps: true));
        services.AddScoped<INotificationProvider>(sp => sp.GetRequiredService<WebhookNotificationProvider>());

        services.AddHttpClient<WebPushNotificationProvider>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
            })
            .ConfigurePrimaryHttpMessageHandler(sp => OutboundHttpHandlerFactory.Create(
                sp.GetRequiredService<WebhookUrlValidator>(),
                () => false,
                allowPrivateHttps: false));
        services.AddScoped<INotificationProvider>(sp => sp.GetRequiredService<WebPushNotificationProvider>());

        services.AddScoped<NotificationProcessor>();
        services.AddHostedService<NotificationWorker>();

        services.AddScoped<DataPortabilityService>();

        return services;
    }
}
