using Recura.Application.Catalog;

namespace Recura.Api.Catalog;

public static class CatalogEndpoints
{
    public static RouteGroupBuilder MapCatalogEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        apiV1.MapGet("/catalog", (string? q, string? category, ICatalogProvider catalogProvider) =>
                TypedResults.Ok(catalogProvider.Search(q, category)))
            .RequireAuthorization()
            .WithName("SearchCatalog")
            .WithTags("Catalog")
            .WithSummary("Searches pre-defined subscription service templates.")
            .Produces<CatalogServiceResponse[]>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return apiV1;
    }
}
