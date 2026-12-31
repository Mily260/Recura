using System.Security.Claims;
using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Recura.Api.Auth;
using Recura.Application.DataPortability;
using Recura.Infrastructure.DataPortability;

namespace Recura.Api.Endpoints;

public static class DataPortabilityEndpoints
{
    private const long MaxImportBodyBytes = 5 * 1024 * 1024;

    public static RouteGroupBuilder MapDataPortabilityEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/data")
            .WithTags("DataPortability")
            .RequireAuthorization();

        group.MapGet("/export/json", ExportJsonAsync)
            .RequireRateLimiting("data-export")
            .WithName("ExportDataJson")
            .WithSummary("Exports the authenticated user's data backup as JSON without secrets.")
            .Produces<RecuraExportDocument>(StatusCodes.Status200OK, "application/json")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/export/csv", ExportCsvAsync)
            .RequireRateLimiting("data-export")
            .WithName("ExportDataCsv")
            .WithSummary("Exports subscriptions or payment history as RFC 4180 CSV with UTF-8 BOM.")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/import", ImportJsonAsync)
            .RequireAuthorization("JwtOnly")
            .RequireRateLimiting("data-import")
            .WithName("ImportDataJson")
            .WithSummary("Imports a Recura JSON backup in Merge or Replace mode.")
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxImportBodyBytes))
            .Produces<ImportDataResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        return apiV1;
    }

    private static async Task<IResult> ExportJsonAsync(
        ClaimsPrincipal principal,
        HttpContext httpContext,
        DataPortabilityService service,
        IOptions<JsonOptions> jsonOptions,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        (RecuraExportDocument Document, string FileName)? export =
            await service.ExportJsonAsync(userId, cancellationToken);

        if (export is null)
        {
            return Results.Unauthorized();
        }

        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(
            export.Value.Document,
            jsonOptions.Value.SerializerOptions);

        httpContext.Response.Headers.ContentDisposition = $"attachment; filename=\"{export.Value.FileName}\"";
        return Results.Bytes(bytes, "application/json; charset=utf-8");
    }

    private static async Task<IResult> ExportCsvAsync(
        string? dataset,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        DataPortabilityService service,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        string normalizedDataset = string.IsNullOrWhiteSpace(dataset)
            ? "subscriptions"
            : dataset.Trim().ToLowerInvariant();

        CsvDataset csvDataset;
        if (string.Equals(normalizedDataset, "subscriptions", StringComparison.Ordinal))
        {
            csvDataset = CsvDataset.Subscriptions;
        }
        else if (string.Equals(normalizedDataset, "payments", StringComparison.Ordinal))
        {
            csvDataset = CsvDataset.Payments;
        }
        else
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["dataset"] = ["Dataset must be either 'subscriptions' or 'payments'."],
            });
        }

        (byte[] Bytes, string FileName)? export =
            await service.ExportCsvAsync(userId, csvDataset, cancellationToken);

        if (export is null)
        {
            return Results.Unauthorized();
        }

        httpContext.Response.Headers.ContentDisposition = $"attachment; filename=\"{export.Value.FileName}\"";
        return Results.Bytes(export.Value.Bytes, "text/csv; charset=utf-8");
    }

    private static async Task<IResult> ImportJsonAsync(
        ImportDataRequest request,
        IValidator<ImportDataRequest> validator,
        ClaimsPrincipal principal,
        DataPortabilityService service,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        ImportDataResponse? result = await service.ImportJsonAsync(userId, request, cancellationToken);
        return result is null
            ? Results.Unauthorized()
            : TypedResults.Ok(result);
    }
}
