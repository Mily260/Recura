using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Recura.Application.Auth;
using Recura.Application.Categories;
using Recura.Application.PaymentMethods;
using Recura.Application.Subscriptions;
using Recura.Domain.Billing;
using Recura.Domain.Subscriptions;

namespace Recura.Tests;

public sealed class CoreCrudEndpointsTests
{
    [Fact]
    public async Task CoreEndpointsRequireAuthentication()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(new Uri("/api/v1/categories", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(new Uri("/api/v1/payment-methods", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(new Uri("/api/v1/subscriptions", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(new Uri("/api/v1/catalog", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(new Uri("/api/v1/dashboard", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task RegisterSeedsSevenDefaultCategories()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anonClient, "defaults@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        CategoryResponse[]? categories = await client.GetFromJsonAsync<CategoryResponse[]>(
            "/api/v1/categories",
            TestAppFactory.JsonOptions);

        Assert.NotNull(categories);
        Assert.Equal(7, categories.Length);
        Assert.Contains(categories, c => c.Name == "Streaming" && c.ColorHex == "#00D2FF" && c.Icon == "tv");
        Assert.Contains(categories, c => c.Name == "Software & Cloud" && c.ColorHex == "#6366F1" && c.Icon == "cloud");
        Assert.Contains(categories, c => c.Name == "Gaming" && c.ColorHex == "#A855F7" && c.Icon == "gamepad");
        Assert.Contains(categories, c => c.Name == "Utilities & Telecom" && c.ColorHex == "#F59E0B" && c.Icon == "bolt");
        Assert.Contains(categories, c => c.Name == "News & Education" && c.ColorHex == "#10B981" && c.Icon == "book");
        Assert.Contains(categories, c => c.Name == "Health & Fitness" && c.ColorHex == "#EC4899" && c.Icon == "heart");
        Assert.Contains(categories, c => c.Name == "Other" && c.ColorHex == "#64748B" && c.Icon == "tag");
    }

    [Fact]
    public async Task CategoryAndPaymentMethodCrudValidateAndUnassignOnDelete()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(
            new FixedTimeProvider(new DateTimeOffset(2026, 2, 15, 10, 0, 0, TimeSpan.Zero)));
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anonClient, "crud@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        // Invalid category color
        HttpResponseMessage badCategory = await client.PostAsJsonAsync(
            "/api/v1/categories",
            new CategoryRequest("Custom", "not-hex", "star"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badCategory.StatusCode);

        // Create and update category
        HttpResponseMessage createCategory = await client.PostAsJsonAsync(
            "/api/v1/categories",
            new CategoryRequest("Music", "#12ab34", "music"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createCategory.StatusCode);
        CategoryResponse? category = await createCategory.Content.ReadFromJsonAsync<CategoryResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(category);
        Assert.Equal("#12AB34", category.ColorHex);

        HttpResponseMessage updateCategory = await client.PutAsJsonAsync(
            $"/api/v1/categories/{category.Id}",
            new CategoryRequest("Audio", "#223344", "headphones"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, updateCategory.StatusCode);
        CategoryResponse? updatedCategory = await updateCategory.Content.ReadFromJsonAsync<CategoryResponse>(TestAppFactory.JsonOptions);
        Assert.Equal("Audio", updatedCategory?.Name);

        // Payment method validation: only ExpiryMonth set -> 400
        HttpResponseMessage partialExpiry = await client.PostAsJsonAsync(
            "/api/v1/payment-methods",
            new PaymentMethodRequest("Card A", PaymentMethodType.Card, ExpiryMonth: 5, ExpiryYear: null),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, partialExpiry.StatusCode);

        HttpResponseMessage createPm = await client.PostAsJsonAsync(
            "/api/v1/payment-methods",
            new PaymentMethodRequest("Revolut Virtual", PaymentMethodType.Card, ExpiryMonth: 9, ExpiryYear: 2029),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createPm.StatusCode);
        string rawPmJson = await createPm.Content.ReadAsStringAsync();
        Assert.Contains("\"type\":\"Card\"", rawPmJson, StringComparison.Ordinal);

        PaymentMethodResponse? pm = JsonSerializer.Deserialize<PaymentMethodResponse>(rawPmJson, TestAppFactory.JsonOptions);
        Assert.NotNull(pm);

        // Create subscription linked to both, anchored on Jan 31 -> NextBillingDate Feb 28
        HttpResponseMessage createSub = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest(
                Name: "Spotify",
                Notes: "Family plan",
                Icon: "spotify.svg",
                CatalogSlug: "spotify",
                CategoryId: category.Id,
                PaymentMethodId: pm.Id,
                Status: SubscriptionStatus.Active,
                Amount: 37.99m,
                Currency: "pln",
                IntervalUnit: BillingIntervalUnit.Month,
                IntervalCount: 1,
                BillingAnchorDate: new DateOnly(2026, 1, 31),
                TrialEndDate: null,
                NotifyDaysBefore: 3,
                CancelUrl: "https://www.spotify.com/account/"),
            TestAppFactory.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, createSub.StatusCode);
        SubscriptionResponse? sub = await createSub.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(sub);
        Assert.Equal("PLN", sub.Currency);
        Assert.Equal(new DateOnly(2026, 2, 28), sub.NextBillingDate);
        Assert.Equal("Audio", sub.CategoryName);
        Assert.Equal("Revolut Virtual", sub.PaymentMethodName);

        // Delete category & payment method -> unassigns both on active subscription
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(new Uri($"/api/v1/categories/{category.Id}", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(new Uri($"/api/v1/payment-methods/{pm.Id}", UriKind.Relative))).StatusCode);

        SubscriptionResponse? subAfterDelete = await client.GetFromJsonAsync<SubscriptionResponse>(
            $"/api/v1/subscriptions/{sub.Id}",
            TestAppFactory.JsonOptions);
        Assert.NotNull(subAfterDelete);
        Assert.Null(subAfterDelete.CategoryId);
        Assert.Null(subAfterDelete.CategoryName);
        Assert.Null(subAfterDelete.PaymentMethodId);
        Assert.Null(subAfterDelete.PaymentMethodName);

        // Deleted category cannot be deleted/updated again
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(new Uri($"/api/v1/categories/{category.Id}", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(new Uri($"/api/v1/payment-methods/{pm.Id}", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task SubscriptionsSupportFilteringValidationAnchorRecoveryAndUserIsolation()
    {
        // March 1, 2026 -> Jan 31 anchor must recover back to March 31!
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(
            new FixedTimeProvider(new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero)));
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse alice = await TestAppFactory.RegisterUserAsync(anonClient, "alice-iso@example.com");
        AuthResponse bob = await TestAppFactory.RegisterUserAsync(anonClient, "bob-iso@example.com");

        using HttpClient aliceClient = TestAppFactory.CreateAuthenticatedClient(factory, alice.AccessToken);
        using HttpClient bobClient = TestAppFactory.CreateAuthenticatedClient(factory, bob.AccessToken);

        CategoryResponse[]? aliceCategories = await aliceClient.GetFromJsonAsync<CategoryResponse[]>(
            "/api/v1/categories",
            TestAppFactory.JsonOptions);
        Assert.NotNull(aliceCategories);
        CategoryResponse streaming = aliceCategories.First(c => c.Name == "Streaming");

        // Trial without TrialEndDate -> 400
        HttpResponseMessage badTrial = await aliceClient.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest("Trial No Date", null, null, null, null, null, SubscriptionStatus.Trial, 0m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 3, 1), null, 1, null),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badTrial.StatusCode);

        // Invalid CancelUrl -> 400
        HttpResponseMessage badUrl = await aliceClient.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest("Bad Url", null, null, null, null, null, SubscriptionStatus.Active, 10m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 3, 1), null, 3, "ftp://example.com"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badUrl.StatusCode);

        // Valid Active sub anchored Jan 31 -> NextBillingDate recovers to Mar 31
        HttpResponseMessage createSub = await aliceClient.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest("Netflix", "4K", "netflix.svg", "netflix", streaming.Id, null, SubscriptionStatus.Active, 60m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 1, 31), null, 3, "https://www.netflix.com/cancelplan"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createSub.StatusCode);
        SubscriptionResponse? netflix = await createSub.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(netflix);
        Assert.Equal(new DateOnly(2026, 3, 31), netflix.NextBillingDate);

        // Filtering by status, categoryId, q
        SubscriptionResponse[]? filtered = await aliceClient.GetFromJsonAsync<SubscriptionResponse[]>(
            $"/api/v1/subscriptions?status=Active&categoryId={streaming.Id}&q=net",
            TestAppFactory.JsonOptions);
        Assert.NotNull(filtered);
        Assert.Single(filtered);
        Assert.Equal(netflix.Id, filtered[0].Id);

        SubscriptionResponse[]? pausedOnly = await aliceClient.GetFromJsonAsync<SubscriptionResponse[]>(
            "/api/v1/subscriptions?status=Paused",
            TestAppFactory.JsonOptions);
        Assert.NotNull(pausedOnly);
        Assert.Empty(pausedOnly);

        // Cross-user isolation: Bob cannot read/edit/delete Alice's resources or link Alice's category
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.GetAsync(new Uri($"/api/v1/subscriptions/{netflix.Id}", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.DeleteAsync(new Uri($"/api/v1/subscriptions/{netflix.Id}", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.DeleteAsync(new Uri($"/api/v1/categories/{streaming.Id}", UriKind.Relative))).StatusCode);

        HttpResponseMessage bobForeignCategory = await bobClient.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest("Steal Cat", null, null, null, streaming.Id, null, SubscriptionStatus.Active, 10m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 3, 1), null, 3, null),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, bobForeignCategory.StatusCode);

        // Update and soft delete by owner
        HttpResponseMessage updateRes = await aliceClient.PutAsJsonAsync(
            $"/api/v1/subscriptions/{netflix.Id}",
            new SubscriptionRequest("Netflix Premium", "4K updated", "netflix.svg", "netflix", streaming.Id, null, SubscriptionStatus.Paused, 67m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 1, 31), null, 5, "https://www.netflix.com/cancelplan"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        SubscriptionResponse? updated = await updateRes.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions);
        Assert.Equal(SubscriptionStatus.Paused, updated?.Status);
        Assert.Equal(67m, updated?.Amount);

        Assert.Equal(HttpStatusCode.NoContent, (await aliceClient.DeleteAsync(new Uri($"/api/v1/subscriptions/{netflix.Id}", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await aliceClient.GetAsync(new Uri($"/api/v1/subscriptions/{netflix.Id}", UriKind.Relative))).StatusCode);
    }

    [Fact]
    public async Task OpenApiDocumentIncludesCorePhaseThreePaths()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/api/v1/categories", out _));
        Assert.True(paths.TryGetProperty("/api/v1/categories/{id}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/payment-methods", out _));
        Assert.True(paths.TryGetProperty("/api/v1/payment-methods/{id}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/subscriptions", out _));
        Assert.True(paths.TryGetProperty("/api/v1/subscriptions/{id}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/catalog", out _));
        Assert.True(paths.TryGetProperty("/api/v1/dashboard", out _));
    }

    [Fact]
    public async Task SubscriptionRejectsExtremeIntervalCountAndOutOfRangeDates()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anonClient = factory.CreateClient();

        AuthResponse auth = await TestAppFactory.RegisterUserAsync(anonClient, "bounds@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, auth.AccessToken);

        HttpResponseMessage overflowInterval = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest("Bad Interval", null, null, null, null, null, SubscriptionStatus.Trial, 10m, "PLN", BillingIntervalUnit.Week, int.MaxValue, new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 19), 1, null),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, overflowInterval.StatusCode);

        HttpResponseMessage tooOldAnchor = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest("Too Old", null, null, null, null, null, SubscriptionStatus.Active, 10m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(1900, 1, 1), null, 1, null),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, tooOldAnchor.StatusCode);

        HttpResponseMessage tooFarTrial = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest("Too Far", null, null, null, null, null, SubscriptionStatus.Trial, 10m, "PLN", BillingIntervalUnit.Month, 1, new DateOnly(2026, 12, 1), new DateOnly(2200, 1, 1), 1, null),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, tooFarTrial.StatusCode);
    }
}
