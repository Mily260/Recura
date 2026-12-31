using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Recura.Api.Admin;
using Recura.Api.Analytics;
using Recura.Api.Auth;
using Recura.Api.Budgets;
using Recura.Api.Calendar;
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
bool isDevelopment = builder.Environment.IsDevelopment();
builder.Services.AddOptions<JwtOptions>()
    .BindConfiguration(JwtOptions.SectionName)
    .Validate(o => JwtOptions.IsValidSecret(o.Secret, isDevelopment), "Jwt:Secret must be at least 32 bytes and not a known placeholder.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer) && !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Issuer and Jwt:Audience are required.")
    .Validate(o => o.AccessTokenLifetimeMinutes > 0 && o.RefreshTokenLifetimeDays > 0, "JWT token lifetimes must be positive.")
    .ValidateOnStart();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<Recura.Infrastructure.Auth.ISecretProtector>(sp =>
{
    IConfiguration cfg = sp.GetRequiredService<IConfiguration>();
    string masterSecret = cfg["ENCRYPTION_KEY"] is { Length: > 0 } encKey
        ? encKey
        : sp.GetRequiredService<IOptions<JwtOptions>>().Value.Secret;
    return new Recura.Infrastructure.Auth.AesGcmSecretProtector(masterSecret);
});
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient(OidcFlowService.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
});
builder.Services.AddScoped<OidcFlowService>();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();

    string[] configuredProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
    foreach (string proxy in configuredProxies)
    {
        if (IPAddress.TryParse(proxy.Trim(), out IPAddress? proxyIp))
        {
            options.KnownProxies.Add(proxyIp);
        }
    }
});

// shortcut: in-memory rate limiter is per-instance, switch to a distributed store if scaling horizontally.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        await Results.Problem(
            title: "Too many requests",
            detail: "Rate limit exceeded. Please try again later.",
            statusCode: StatusCodes.Status429TooManyRequests).ExecuteAsync(context.HttpContext);
    };

    options.AddPolicy("auth", httpContext =>
    {
        IConfiguration cfg = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        if (!cfg.GetValue("RateLimiting:Enabled", true))
        {
            return RateLimitPartition.GetNoLimiter("disabled");
        }

        int permitLimit = Math.Max(1, cfg.GetValue("RateLimiting:AuthPermitLimit", 20));
        TimeSpan window = TimeSpan.FromSeconds(Math.Max(1, cfg.GetValue("RateLimiting:WindowSeconds", 60)));
        return RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
            });
    });

    options.AddPolicy("notification-test", httpContext =>
    {
        IConfiguration cfg = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        if (!cfg.GetValue("RateLimiting:Enabled", true))
        {
            return RateLimitPartition.GetNoLimiter("disabled");
        }

        int permitLimit = Math.Max(1, cfg.GetValue("RateLimiting:NotificationTestPermitLimit", 10));
        TimeSpan window = TimeSpan.FromSeconds(Math.Max(1, cfg.GetValue("RateLimiting:WindowSeconds", 60)));
        return RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.TryGetUserId(out Guid userId)
                ? $"user:{userId:N}"
                : $"ip:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
            });
    });

    options.AddPolicy("data-import", httpContext =>
    {
        IConfiguration cfg = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        if (!cfg.GetValue("RateLimiting:Enabled", true))
        {
            return RateLimitPartition.GetNoLimiter("disabled");
        }

        int permitLimit = Math.Max(1, cfg.GetValue("RateLimiting:DataImportPermitLimit", 5));
        TimeSpan window = TimeSpan.FromSeconds(Math.Max(1, cfg.GetValue("RateLimiting:WindowSeconds", 60)));
        return RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.TryGetUserId(out Guid userId)
                ? $"user:{userId:N}"
                : $"ip:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
            });
    });
});

builder.Services.AddAuthentication("BearerOrPat")
    .AddPolicyScheme("BearerOrPat", "JWT Bearer or Personal Access Token", options =>
    {
        options.ForwardDefaultSelector = context =>
        {
            string? authHeader = context.Request.Headers.Authorization.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(authHeader) &&
                authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) &&
                authHeader["Bearer ".Length..].TrimStart().StartsWith(ApiTokenAuthenticationHandler.TokenPrefix, StringComparison.Ordinal))
            {
                return ApiTokenAuthenticationHandler.SchemeName;
            }

            return JwtBearerDefaults.AuthenticationScheme;
        };
    })
    .AddJwtBearer()
    .AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(
        ApiTokenAuthenticationHandler.SchemeName,
        _ => { });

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

builder.Services.AddAuthorizationBuilder()
    .SetDefaultPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
        {
            if (!string.Equals(
                    context.User.FindFirst(ApiTokenAuthenticationHandler.AuthMethodClaim)?.Value,
                    ApiTokenAuthenticationHandler.PatAuthMethod,
                    StringComparison.Ordinal))
            {
                return true;
            }

            string? scope = context.User.FindFirst(ApiTokenAuthenticationHandler.PatScopeClaim)?.Value;
            if (!string.Equals(scope, nameof(Recura.Domain.Users.ApiTokenScope.ReadOnly), StringComparison.Ordinal))
            {
                return true;
            }

            if (context.Resource is HttpContext httpContext)
            {
                string method = httpContext.Request.Method;
                return HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
            }

            return false;
        })
        .Build())
    .AddPolicy("JwtOnly", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
            !string.Equals(
                context.User.FindFirst(ApiTokenAuthenticationHandler.AuthMethodClaim)?.Value,
                ApiTokenAuthenticationHandler.PatAuthMethod,
                StringComparison.Ordinal)))
    .AddPolicy("AdminOnly", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
            !string.Equals(
                context.User.FindFirst(ApiTokenAuthenticationHandler.AuthMethodClaim)?.Value,
                ApiTokenAuthenticationHandler.PatAuthMethod,
                StringComparison.Ordinal) &&
            string.Equals(
                context.User.FindFirst("is_admin")?.Value,
                "true",
                StringComparison.Ordinal)));
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddOpenApi("v1");

WebApplication app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

const string ContentSecurityPolicy =
    "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; worker-src 'self'; manifest-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

app.Use(async (context, next) =>
{
    IHeaderDictionary headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers.XFrameOptions = "DENY";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

    bool isDevDocs = app.Environment.IsDevelopment() &&
                     (context.Request.Path.StartsWithSegments("/scalar", StringComparison.OrdinalIgnoreCase) ||
                      context.Request.Path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase));
    if (!isDevDocs)
    {
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
    }

    await next(context);
});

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
app.UseRateLimiter();

RouteGroupBuilder apiV1 = app.MapGroup("/api/v1");

apiV1.MapGet("/health", () =>
        TypedResults.Ok(new HealthResponse("healthy", "recura-api", DateTimeOffset.UtcNow)))
    .WithName("GetHealth")
    .WithTags("System")
    .WithSummary("Returns API liveness and server UTC timestamp.");

apiV1.MapAuthEndpoints();
apiV1.MapPasswordResetEndpoints();
apiV1.MapApiTokenEndpoints();
apiV1.MapOidcAuthEndpoints();
apiV1.MapAdminOidcEndpoints();
apiV1.MapAdminEndpoints();
apiV1.MapCategoryEndpoints();
apiV1.MapPaymentMethodEndpoints();
apiV1.MapSubscriptionEndpoints();
apiV1.MapShareEndpoints();
apiV1.MapBudgetEndpoints();
apiV1.MapCatalogEndpoints();
apiV1.MapDashboardEndpoints();
apiV1.MapAnalyticsEndpoints();
apiV1.MapCalendarEndpoints();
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
