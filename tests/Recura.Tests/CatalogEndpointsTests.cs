using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Recura.Application.Auth;
using Recura.Application.Catalog;

namespace Recura.Tests;

public sealed class CatalogEndpointsTests
{
    [Fact]
    public async Task CatalogLoadsEighteenRealTemplatesAndSupportsSearchAndIcons()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anonClient, "catalog@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        CatalogServiceResponse[]? all = await client.GetFromJsonAsync<CatalogServiceResponse[]>(
            "/api/v1/catalog",
            TestAppFactory.JsonOptions);

        Assert.NotNull(all);
        Assert.Equal(18, all.Length);
        Assert.All(all, service =>
        {
            Assert.False(string.IsNullOrWhiteSpace(service.Slug));
            Assert.False(string.IsNullOrWhiteSpace(service.Name));
            Assert.False(string.IsNullOrWhiteSpace(service.Icon));
            Assert.NotEmpty(service.Plans);
        });

        CatalogServiceResponse[]? spotifySearch = await client.GetFromJsonAsync<CatalogServiceResponse[]>(
            "/api/v1/catalog?q=spot",
            TestAppFactory.JsonOptions);
        Assert.NotNull(spotifySearch);
        Assert.Contains(spotifySearch, s => s.Slug == "spotify");

        CatalogServiceResponse[]? gamingSearch = await client.GetFromJsonAsync<CatalogServiceResponse[]>(
            "/api/v1/catalog?category=Gaming",
            TestAppFactory.JsonOptions);
        Assert.NotNull(gamingSearch);
        Assert.Contains(gamingSearch, s => s.Slug == "playstation-plus");
        Assert.Contains(gamingSearch, s => s.Slug == "xbox-game-pass");

        HttpResponseMessage iconResponse = await anonClient.GetAsync(new Uri("/catalog/icons/spotify.svg", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, iconResponse.StatusCode);
        string svg = await iconResponse.Content.ReadAsStringAsync();
        Assert.Contains("<svg", svg, StringComparison.OrdinalIgnoreCase);
    }
}
