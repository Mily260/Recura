using Recura.Domain.Billing;

namespace Recura.Application.Catalog;

public sealed record CatalogPlanResponse(
    string Name,
    decimal Price,
    BillingIntervalUnit IntervalUnit,
    int IntervalCount);

public sealed record CatalogServiceResponse(
    string Slug,
    string Name,
    IReadOnlyList<string> Aliases,
    string Category,
    string Icon,
    string WebsiteUrl,
    string CancelUrl,
    string DefaultCurrency,
    IReadOnlyList<CatalogPlanResponse> Plans);

public interface ICatalogProvider
{
    IReadOnlyList<CatalogServiceResponse> Search(string? query, string? category);
}
