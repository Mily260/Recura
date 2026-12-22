using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Recura.Api.Auth;
using Recura.Api.Contracts;
using Recura.Application;
using Recura.Infrastructure;
using Recura.Infrastructure.Persistence;
using Scalar.AspNetCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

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
