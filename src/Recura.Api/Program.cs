using Microsoft.EntityFrameworkCore;
using Recura.Api.Contracts;
using Recura.Application;
using Recura.Infrastructure;
using Recura.Infrastructure.Persistence;
using Scalar.AspNetCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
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

RouteGroupBuilder apiV1 = app.MapGroup("/api/v1");

apiV1.MapGet("/health", () =>
        TypedResults.Ok(new HealthResponse("healthy", "recura-api", DateTimeOffset.UtcNow)))
    .WithName("GetHealth")
    .WithTags("System")
    .WithSummary("Returns API liveness and server UTC timestamp.");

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
