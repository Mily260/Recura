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
using Recura.Application.Notifications;
using Recura.Infrastructure;
using Recura.Infrastructure.Catalog;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;
using Scalar.AspNetCore;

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
builder.Services.AddOptions<JwtOptions>("EncryptionKey")
    .Configure<IConfiguration>((opts, cfg) => opts.Secret = cfg["ENCRYPTION_KEY"] ?? string.Empty)
    .Validate(o => o.Secret.Length == 0 || JwtOptions.IsValidSecret(o.Secret, isDevelopment), "ENCRYPTION_KEY must be at least 32 bytes and not a known placeholder or whitespace.")
    .ValidateOnStart();

builder.Services.AddSingleton<Recura.Infrastructure.Auth.ISecretProtector>(sp =>
{
    IConfiguration cfg = sp.GetRequiredService<IConfiguration>();
    string masterSecret = cfg["ENCRYPTION_KEY"] is { Length: > 0 } encKey
        ? encKey
        : sp.GetRequiredService<IOptions<JwtOptions>>().Value.Secret;
    return new Recura.Infrastructure.Auth.AesGcmSecretProtector(masterSecret);
});
builder.Services.AddMemoryCache(options => options.SizeLimit = 10_000);
builder.Services.AddSingleton<PasswordResetEmailDispatcher>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<PasswordResetEmailDispatcher>());
builder.Services.AddHttpClient(OidcFlowService.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
}).ConfigurePrimaryHttpMessageHandler(sp => OutboundHttpHandlerFactory.Create(
    sp.GetRequiredService<WebhookUrlValidator>(),
    () => false,
    allowPrivateHttps: true,
    allowLoopbackHttpOnlyForLoopbackOrigin: true));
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

    string[] configuredNetworks = builder.Configuration.GetSection("ForwardedHeaders:KnownIPNetworks").Get<string[]>() ?? [];
    foreach (string network in configuredNetworks)
    {
        if (System.Net.IPNetwork.TryParse(network.Trim(), out System.Net.IPNetwork ipNetwork))
        {
            options.KnownIPNetworks.Add(ipNetwork);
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

    AddFixedRateLimitPolicy(options, "auth", "RateLimiting:AuthPermitLimit", 20, partitionByUser: false);
    AddFixedRateLimitPolicy(options, "notification-test", "RateLimiting:NotificationTestPermitLimit", 10, partitionByUser: true);
    AddFixedRateLimitPolicy(options, "data-import", "RateLimiting:DataImportPermitLimit", 5, partitionByUser: true);
    AddFixedRateLimitPolicy(options, "data-export", "RateLimiting:DataExportPermitLimit", 10, partitionByUser: true);
    AddFixedRateLimitPolicy(options, "shares", "RateLimiting:SharesPermitLimit", 20, partitionByUser: true);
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
builder.Services.AddResponseCompression(options => options.EnableForHttps = true);
builder.Services.AddOpenApi("v1");

WebApplication app = builder.Build();

app.UseForwardedHeaders();

const string ContentSecurityPolicy =
    "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; worker-src 'self'; manifest-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
const string CatalogIconCsp = "default-src 'none'; sandbox";

void ApplySecurityHeaders(HttpContext context)
{
    IHeaderDictionary headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers.XFrameOptions = "DENY";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

    bool isDevDocs = app.Environment.IsDevelopment() &&
                     (context.Request.Path.StartsWithSegments("/scalar", StringComparison.OrdinalIgnoreCase) ||
                      context.Request.Path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase));
    if (context.Request.Path.StartsWithSegments("/catalog/icons", StringComparison.OrdinalIgnoreCase))
    {
        headers.ContentSecurityPolicy = CatalogIconCsp;
    }
    else if (!isDevDocs)
    {
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
    }
}

// Register before UseExceptionHandler and re-apply OnStarting so 500 error responses retain security headers.
app.Use(async (context, next) =>
{
    ApplySecurityHeaders(context);
    context.Response.OnStarting(() =>
    {
        ApplySecurityHeaders(context);
        return Task.CompletedTask;
    });

    await next(context);
});

app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseResponseCompression();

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

apiV1.MapGet("/health", async (RecuraDbContext dbContext, CancellationToken cancellationToken) =>
    {
        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));

        bool dbReady;
        try
        {
            dbReady = await dbContext.Database.CanConnectAsync(timeoutCts.Token);
        }
#pragma warning disable CA1031 // Health check must return 503 instead of throwing on DB failures.
        catch (Exception)
        {
            dbReady = false;
        }
#pragma warning restore CA1031

        HealthResponse payload = new(dbReady ? "healthy" : "unhealthy", "recura-api", DateTimeOffset.UtcNow);
        return dbReady
            ? Results.Ok(payload)
            : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
    })
    .WithName("GetHealth")
    .WithTags("System")
    .WithSummary("Returns API and database readiness status with server UTC timestamp.")
    .Produces<HealthResponse>()
    .Produces<HealthResponse>(StatusCodes.Status503ServiceUnavailable);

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
        OnPrepareResponse = context =>
            context.Context.Response.Headers.CacheControl = "public, max-age=86400",
    });
}

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ApplyStaticCacheHeaders,
});

// Return 404 for unknown API paths instead of falling through to SPA index.html (HTTP 200).
app.Map("/api/{**rest}", () => Results.NotFound()).ExcludeFromDescription();

if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? string.Empty, "index.html")))
{
    app.MapFallbackToFile("index.html", new StaticFileOptions
    {
        OnPrepareResponse = ApplyStaticCacheHeaders,
    });
}

await app.RunAsync();

static void ApplyStaticCacheHeaders(Microsoft.AspNetCore.StaticFiles.StaticFileResponseContext context)
{
    PathString path = context.Context.Request.Path;
    IHeaderDictionary headers = context.Context.Response.Headers;

    if (path.StartsWithSegments("/assets", StringComparison.OrdinalIgnoreCase))
    {
        headers.CacheControl = "public, max-age=31536000, immutable";
    }
    else if (path.Equals("/index.html", StringComparison.OrdinalIgnoreCase) ||
             path.Equals("/sw.js", StringComparison.OrdinalIgnoreCase) ||
             path.Equals("/registerSW.js", StringComparison.OrdinalIgnoreCase) ||
             path.Equals("/sw-push.js", StringComparison.OrdinalIgnoreCase) ||
             path.Equals("/site.webmanifest", StringComparison.OrdinalIgnoreCase))
    {
        headers.CacheControl = "no-cache";
    }
    else
    {
        headers.CacheControl = "public, max-age=86400";
    }
}

static void AddFixedRateLimitPolicy(
    Microsoft.AspNetCore.RateLimiting.RateLimiterOptions options,
    string policyName,
    string permitLimitKey,
    int defaultPermitLimit,
    bool partitionByUser)
{
    options.AddPolicy(policyName, httpContext =>
    {
        IConfiguration cfg = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        if (!cfg.GetValue("RateLimiting:Enabled", true))
        {
            return RateLimitPartition.GetNoLimiter("disabled");
        }

        int permitLimit = Math.Max(1, cfg.GetValue(permitLimitKey, defaultPermitLimit));
        TimeSpan window = TimeSpan.FromSeconds(Math.Max(1, cfg.GetValue("RateLimiting:WindowSeconds", 60)));
        string partitionKey = partitionByUser && httpContext.User.TryGetUserId(out Guid userId)
            ? $"user:{userId:N}"
            : partitionByUser
                ? $"ip:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}"
                : httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
            });
    });
}

public partial class Program
{
    protected Program()
    {
    }
}
