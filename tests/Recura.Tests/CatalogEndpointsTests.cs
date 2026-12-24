using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Recura.Application.Auth;
using Recura.Application.Catalog;

namespace Recura.Tests;

public sealed class CatalogEndpointsTests
{
    [Fact]
    public async Task CatalogLoadsAllTemplatesAndSupportsSearchAndIcons()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anonClient, "catalog@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        CatalogServiceResponse[]? all = await client.GetFromJsonAsync<CatalogServiceResponse[]>(
            "/api/v1/catalog",
            TestAppFactory.JsonOptions);

        Assert.NotNull(all);
        Assert.Equal(86, all.Length);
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

    [Fact]
    public async Task CatalogTemplatesAreConsistentAndHaveIcons()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anonClient, "catalog-integrity@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        CatalogServiceResponse[]? all = await client.GetFromJsonAsync<CatalogServiceResponse[]>(
            "/api/v1/catalog",
            TestAppFactory.JsonOptions);

        Assert.NotNull(all);
        Assert.Equal(all.Length, all.Select(s => s.Slug).Distinct(StringComparer.Ordinal).Count());

        foreach (CatalogServiceResponse service in all)
        {
            Assert.Equal($"{service.Slug}.svg", service.Icon);
            Assert.False(string.IsNullOrWhiteSpace(service.Category), service.Slug);
            Assert.Equal(3, service.DefaultCurrency.Length);
            AssertEmptyOrHttps(service.WebsiteUrl, service.Slug);
            AssertEmptyOrHttps(service.CancelUrl, service.Slug);

            Assert.Equal(
                service.Plans.Count,
                service.Plans.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(service.Plans, plan =>
            {
                Assert.False(string.IsNullOrWhiteSpace(plan.Name), service.Slug);
                Assert.True(plan.Price >= 0m, service.Slug);
                Assert.True(plan.IntervalCount > 0, service.Slug);
            });

            HttpResponseMessage icon = await anonClient.GetAsync(
                new Uri($"/catalog/icons/{service.Icon}", UriKind.Relative));
            Assert.True(icon.StatusCode == HttpStatusCode.OK, $"Missing icon for {service.Slug}");
        }
    }

    private static void AssertEmptyOrHttps(string url, string slug)
    {
        if (url.Length == 0)
        {
            return;
        }

        Assert.True(
            Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps,
            $"Invalid URL for {slug}: {url}");
    }
}
