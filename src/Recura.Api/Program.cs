using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Recura.Api.Auth;
using Recura.Api.Catalog;
using Recura.Api.Categories;
using Recura.Api.Contracts;
using Recura.Api.Dashboard;
using Recura.Api.Endpoints;
using Recura.Api.PaymentMethods;
using Recura.Api.Subscriptions;
using Recura.Application;
using Recura.Infrastructure;
using Recura.Infrastructure.Catalog;
using Recura.Infrastructure.Persistence;
using Scalar.AspNetCore;

if (args.Contains("--healthcheck", StringComparer.Ordinal))
{
    string healthUrl = Environment.GetEnvironmentVariable("HEALTHCHECK_URL")
        ?? "http://127.0.0.1:8080/api/v1/health";

    try
    {
        using HttpClient httpClient = new() { Timeout = TimeSpan.FromSeconds(3) };
        using HttpResponseMessage response = await httpClient.GetAsync(new Uri(healthUrl));
        Environment.ExitCode = response.IsSuccessStatusCode ? 0 : 1;
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException)
    {
        Environment.ExitCode = 1;
    }

    return;
}

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.AddSingleton<JwtTokenService>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((jwtBearerOptions, jwtOptionsAccessor) =>
    {
        JwtOptions jwtOptions = jwtOptionsAccessor.Value;
        byte[] keyBytes = Encoding.UTF8.GetBytes(jwtOptions.Secret);

        jwtBearerOptions.MapInboundClaims = false;
        jwtBearerOptions.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = keyBytes.Length >= 32 ? new SymmetricSecurityKey(keyBytes) : null,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddOpenApi("v1");

WebApplication app = builder.Build();

app.UseExceptionHandler();

if (app.Configuration.GetValue<bool>("AUTO_MIGRATE"))
{
    using IServiceScope scope = app.Services.CreateScope();
    RecuraDbContext dbContext = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
    if (dbContext.Database.IsRelational())
    {
        await dbContext.Database.MigrateAsync();
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseAuthentication();
app.UseAuthorization();

RouteGroupBuilder apiV1 = app.MapGroup("/api/v1");

apiV1.MapGet("/health", () =>
        TypedResults.Ok(new HealthResponse("healthy", "recura-api", DateTimeOffset.UtcNow)))
    .WithName("GetHealth")
    .WithTags("System")
    .WithSummary("Returns API liveness and server UTC timestamp.");

apiV1.MapAuthEndpoints();
apiV1.MapCategoryEndpoints();
apiV1.MapPaymentMethodEndpoints();
apiV1.MapSubscriptionEndpoints();
apiV1.MapCatalogEndpoints();
apiV1.MapDashboardEndpoints();
apiV1.MapPaymentRecordEndpoints();
apiV1.MapNotificationEndpoints();
apiV1.MapDataPortabilityEndpoints();

string? catalogIconsDir = CatalogPathResolver.ResolveIconsDirectory(
    app.Configuration[$"{CatalogOptions.SectionName}:Path"],
    app.Environment.ContentRootPath,
    AppContext.BaseDirectory);

if (catalogIconsDir is not null)
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(catalogIconsDir),
        RequestPath = "/catalog/icons",
    });
}

app.UseDefaultFiles();
app.UseStaticFiles();

if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? string.Empty, "index.html")))
{
    app.MapFallbackToFile("index.html");
}

await app.RunAsync();

public partial class Program
{
    protected Program()
    {
    }
}
