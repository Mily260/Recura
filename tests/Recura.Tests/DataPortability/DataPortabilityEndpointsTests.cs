using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Recura.Application.Auth;
using Recura.Application.Categories;
using Recura.Application.DataPortability;
using Recura.Application.Notifications;
using Recura.Application.PaymentMethods;
using Recura.Application.Payments;
using Recura.Application.Subscriptions;
using Recura.Domain.Billing;
using Recura.Domain.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.DataPortability;

public sealed class DataPortabilityEndpointsTests
{
    [Fact]
    public async Task ExportJsonIncludesAllActiveEntitiesVersion1AndZeroSecrets()
    {
        DateTimeOffset nowUtc = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anon = factory.CreateClient();

        AuthResponse alice = await TestAppFactory.RegisterUserAsync(anon, "alice-export@example.com");
        AuthResponse bob = await TestAppFactory.RegisterUserAsync(anon, "bob-export@example.com");

        using HttpClient aliceClient = TestAppFactory.CreateAuthenticatedClient(factory, alice.AccessToken);
        using HttpClient bobClient = TestAppFactory.CreateAuthenticatedClient(factory, bob.AccessToken);

        // Configure a notification channel so we verify it is never leaked in backups.
        HttpResponseMessage notifResp = await aliceClient.PostAsJsonAsync(
            "/api/v1/notifications/channels",
            new UpsertNotificationChannelRequest(
                NotificationChannelType.Webhook,
                true,
                "{\"url\":\"https://hooks.example.com/secret\"}"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, notifResp.StatusCode);

        HttpResponseMessage catResp = await aliceClient.PostAsJsonAsync(
            "/api/v1/categories",
            new CategoryRequest("Narzędzia", "#00D2FF", "wrench"),
            TestAppFactory.JsonOptions);
        CategoryResponse? category = await catResp.Content.ReadFromJsonAsync<CategoryResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(category);

        HttpResponseMessage pmResp = await aliceClient.PostAsJsonAsync(
            "/api/v1/payment-methods",
            new PaymentMethodRequest("Revolut PLN", PaymentMethodType.Card, 12, 2029),
            TestAppFactory.JsonOptions);
        PaymentMethodResponse? paymentMethod = await pmResp.Content.ReadFromJsonAsync<PaymentMethodResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(paymentMethod);

        HttpResponseMessage subResp = await aliceClient.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest(
                "Hetzner Cloud",
                "=SUM(1,2)",
                "hetzner.svg",
                "hetzner",
                category.Id,
                paymentMethod.Id,
                SubscriptionStatus.Active,
                19.99m,
                "EUR",
                BillingIntervalUnit.Month,
                1,
                new DateOnly(2026, 1, 31),
                null,
                3,
                "https://console.hetzner.cloud"),
            TestAppFactory.JsonOptions);
        SubscriptionResponse? sub = await subResp.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(sub);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.PaymentRecords.Add(new PaymentRecord
            {
                SubscriptionId = sub.Id,
                UserId = alice.User.Id,
                BillingDate = new DateOnly(2026, 11, 30),
                AmountOriginal = 19.99m,
                CurrencyOriginal = "EUR",
                ExchangeRateUsed = 4.25m,
                AmountBase = 84.96m,
                CurrencyBase = "PLN",
                CreatedAt = nowUtc,
            });
            await db.SaveChangesAsync();
        }

        HttpResponseMessage exportResp = await aliceClient.GetAsync(new Uri("/api/v1/data/export/json", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, exportResp.StatusCode);
        Assert.Equal("application/json", exportResp.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment; filename=\"recura-backup-2026-12-22.json\"", exportResp.Content.Headers.ContentDisposition?.ToString());

        string rawJson = await exportResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshTokens", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("notificationChannels", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hooks.example.com/secret", rawJson, StringComparison.OrdinalIgnoreCase);

        RecuraExportDocument? doc = JsonSerializer.Deserialize<RecuraExportDocument>(rawJson, TestAppFactory.JsonOptions);
        Assert.NotNull(doc);
        Assert.Equal(1, doc.Version);
        Assert.Equal(nowUtc, doc.ExportedAtUtc);
        Assert.Contains(doc.Categories, c => c.Id == category.Id && c.Name == "Narzędzia");
        Assert.Contains(doc.PaymentMethods, pm => pm.Id == paymentMethod.Id && pm.Name == "Revolut PLN");
        Assert.Single(doc.Subscriptions);
        Assert.Equal(new DateOnly(2026, 12, 31), doc.Subscriptions[0].NextBillingDate);
        Assert.Single(doc.PaymentRecords);
        Assert.Equal(sub.Id, doc.PaymentRecords[0].SubscriptionId);

        // Cross-user isolation: Bob's export must not contain Alice's data.
        RecuraExportDocument? bobDoc = await bobClient.GetFromJsonAsync<RecuraExportDocument>(
            "/api/v1/data/export/json",
            TestAppFactory.JsonOptions);
        Assert.NotNull(bobDoc);
        Assert.Empty(bobDoc.Subscriptions);
        Assert.Empty(bobDoc.PaymentMethods);
        Assert.Empty(bobDoc.PaymentRecords);
        Assert.DoesNotContain(bobDoc.Categories, c => c.Name == "Narzędzia");
    }

    [Fact]
    public async Task ExportCsvSupportsBothDatasetsWithBomAndRejectsInvalidDataset()
    {
        DateTimeOffset nowUtc = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anon = factory.CreateClient();

        AuthResponse alice = await TestAppFactory.RegisterUserAsync(anon, "alice-csv@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, alice.AccessToken);

        HttpResponseMessage subResp = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest(
                "Zażółć gęślą",
                "=SUM(1,2)",
                null,
                null,
                null,
                null,
                SubscriptionStatus.Active,
                29.99m,
                "PLN",
                BillingIntervalUnit.Month,
                1,
                new DateOnly(2026, 1, 31),
                null,
                3,
                null),
            TestAppFactory.JsonOptions);
        SubscriptionResponse? sub = await subResp.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(sub);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.PaymentRecords.Add(new PaymentRecord
            {
                SubscriptionId = sub.Id,
                UserId = alice.User.Id,
                BillingDate = new DateOnly(2026, 11, 30),
                AmountOriginal = 29.99m,
                CurrencyOriginal = "PLN",
                ExchangeRateUsed = 1m,
                AmountBase = 29.99m,
                CurrencyBase = "PLN",
                CreatedAt = nowUtc,
            });
            await db.SaveChangesAsync();
        }

        HttpResponseMessage subsCsvResp = await client.GetAsync(new Uri("/api/v1/data/export/csv", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, subsCsvResp.StatusCode);
        Assert.Equal("text/csv", subsCsvResp.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment; filename=\"recura-subscriptions-2026-12-22.csv\"", subsCsvResp.Content.Headers.ContentDisposition?.ToString());

        byte[] subsBytes = await subsCsvResp.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], subsBytes[..3]);
        string subsCsv = Encoding.UTF8.GetString(subsBytes[3..]);
        Assert.Contains("Zażółć gęślą", subsCsv, StringComparison.Ordinal);
        Assert.Contains("\"'=SUM(1,2)\"", subsCsv, StringComparison.Ordinal);

        HttpResponseMessage paymentsCsvResp = await client.GetAsync(new Uri("/api/v1/data/export/csv?dataset=payments", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, paymentsCsvResp.StatusCode);
        Assert.Equal("attachment; filename=\"recura-payments-2026-12-22.csv\"", paymentsCsvResp.Content.Headers.ContentDisposition?.ToString());

        byte[] payBytes = await paymentsCsvResp.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], payBytes[..3]);
        string payCsv = Encoding.UTF8.GetString(payBytes[3..]);
        Assert.StartsWith("SubscriptionName,BillingDate,AmountOriginal,CurrencyOriginal,ExchangeRateUsed,AmountBase,CurrencyBase,RecordedAtUtc\r\n", payCsv, StringComparison.Ordinal);
        Assert.Contains("Zażółć gęślą,2026-11-30,29.99,PLN,1,29.99,PLN,", payCsv, StringComparison.Ordinal);

        HttpResponseMessage badDatasetResp = await client.GetAsync(new Uri("/api/v1/data/export/csv?dataset=users", UriKind.Relative));
        Assert.Equal(HttpStatusCode.BadRequest, badDatasetResp.StatusCode);
    }

    [Fact]
    public async Task ImportMergeReusesExistingNamesRecalculatesNextBillingDateAndSkipsDuplicatePayments()
    {
        DateTimeOffset nowUtc = new(2026, 2, 10, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anon = factory.CreateClient();

        AuthResponse user = await TestAppFactory.RegisterUserAsync(anon, "merge-import@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, user.AccessToken);

        CategoryResponse[] initialCategories = await client.GetFromJsonAsync<CategoryResponse[]>(
            "/api/v1/categories",
            TestAppFactory.JsonOptions) ?? [];
        Assert.Contains(initialCategories, c => c.Name == "Streaming");

        HttpResponseMessage pmResp = await client.PostAsJsonAsync(
            "/api/v1/payment-methods",
            new PaymentMethodRequest("Main Visa", PaymentMethodType.Card, 5, 2028),
            TestAppFactory.JsonOptions);
        PaymentMethodResponse? existingPm = await pmResp.Content.ReadFromJsonAsync<PaymentMethodResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(existingPm);

        Guid exportedStreamingId = Guid.CreateVersion7();
        Guid exportedCustomCatId = Guid.CreateVersion7();
        Guid exportedPmId = Guid.CreateVersion7();
        Guid exportedSubId = Guid.CreateVersion7();

        RecuraExportDocument backup = new(
            1,
            nowUtc,
            new ExportProfile("EUR", "Europe/Warsaw", "pl", new TimeOnly(8, 30)),
            [
                new ExportCategory(exportedStreamingId, "  streaming  ", "#111111", "tv"),
                new ExportCategory(exportedCustomCatId, "Home Lab", "#22C55E", "server"),
            ],
            [
                new ExportPaymentMethod(exportedPmId, "main visa", PaymentMethodType.Card, 5, 2028),
            ],
            [
                new ExportSubscription(
                    exportedSubId,
                    exportedStreamingId,
                    exportedPmId,
                    "netflix",
                    "Netflix",
                    "Anchored on 31st",
                    "netflix.svg",
                    SubscriptionStatus.Active,
                    43.00m,
                    "PLN",
                    BillingIntervalUnit.Month,
                    1,
                    new DateOnly(2026, 1, 31),
                    new DateOnly(2020, 1, 1), // Stale value must be recalculated on import!
                    null,
                    3,
                    "https://www.netflix.com/account"),
            ],
            [
                new ExportPaymentRecord(
                    exportedSubId,
                    new DateOnly(2026, 1, 31),
                    43.00m,
                    "PLN",
                    1m,
                    43.00m,
                    "PLN",
                    nowUtc),
                new ExportPaymentRecord(
                    exportedSubId,
                    new DateOnly(2026, 1, 31),
                    43.00m,
                    "PLN",
                    1m,
                    43.00m,
                    "PLN",
                    nowUtc),
            ]);

        HttpResponseMessage importResp = await client.PostAsJsonAsync(
            "/api/v1/data/import",
            new ImportDataRequest(ImportMode.Merge, backup),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, importResp.StatusCode);

        ImportDataResponse? result = await importResp.Content.ReadFromJsonAsync<ImportDataResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(ImportMode.Merge, result.Mode);
        Assert.Equal(1, result.CategoriesImported); // Only "Home Lab"; "streaming" reused existing.
        Assert.Equal(0, result.PaymentMethodsImported); // "main visa" reused existing.
        Assert.Equal(1, result.SubscriptionsImported);
        Assert.Equal(1, result.PaymentRecordsImported);
        Assert.Equal(1, result.PaymentRecordsSkipped);

        CategoryResponse[] categoriesAfter = await client.GetFromJsonAsync<CategoryResponse[]>(
            "/api/v1/categories",
            TestAppFactory.JsonOptions) ?? [];
        Assert.Equal(initialCategories.Length + 1, categoriesAfter.Length);
        Assert.Single(categoriesAfter, c => c.Name.Equals("Streaming", StringComparison.OrdinalIgnoreCase));

        SubscriptionResponse[] subsAfter = await client.GetFromJsonAsync<SubscriptionResponse[]>(
            "/api/v1/subscriptions",
            TestAppFactory.JsonOptions) ?? [];
        Assert.Single(subsAfter);
        Assert.Equal(new DateOnly(2026, 2, 28), subsAfter[0].NextBillingDate);
        Assert.Equal("Streaming", subsAfter[0].CategoryName);
        Assert.Equal(existingPm.Id, subsAfter[0].PaymentMethodId);

        PaymentRecordResponse[] paymentsAfter = await client.GetFromJsonAsync<PaymentRecordResponse[]>(
            "/api/v1/payment-records",
            TestAppFactory.JsonOptions) ?? [];
        Assert.Single(paymentsAfter);

        UserProfileResponse? profileAfter = await client.GetFromJsonAsync<UserProfileResponse>(
            "/api/v1/auth/me",
            TestAppFactory.JsonOptions);
        Assert.NotNull(profileAfter);
        Assert.Equal("EUR", profileAfter.BaseCurrency);
        Assert.Equal("Europe/Warsaw", profileAfter.Timezone);
        Assert.Equal("pl", profileAfter.Locale);
        Assert.Equal(new TimeOnly(8, 30), profileAfter.NotifyTimeLocal);
    }

    [Fact]
    public async Task ImportReplaceSoftDeletesExistingEntitiesAndRestoresBackupState()
    {
        DateTimeOffset nowUtc = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anon = factory.CreateClient();

        AuthResponse user = await TestAppFactory.RegisterUserAsync(anon, "replace-import@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, user.AccessToken);

        HttpResponseMessage oldSubResp = await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest(
                "Old Service",
                null,
                null,
                null,
                null,
                null,
                SubscriptionStatus.Active,
                15m,
                "PLN",
                BillingIntervalUnit.Month,
                1,
                new DateOnly(2026, 1, 1),
                null,
                3,
                null),
            TestAppFactory.JsonOptions);
        SubscriptionResponse? oldSub = await oldSubResp.Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(oldSub);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.PaymentRecords.Add(new PaymentRecord
            {
                SubscriptionId = oldSub.Id,
                UserId = user.User.Id,
                BillingDate = new DateOnly(2026, 11, 1),
                AmountOriginal = 15m,
                CurrencyOriginal = "PLN",
                ExchangeRateUsed = 1m,
                AmountBase = 15m,
                CurrencyBase = "PLN",
                CreatedAt = nowUtc,
            });
            await db.SaveChangesAsync();
        }

        Guid newCatId = Guid.CreateVersion7();
        Guid newSubId = Guid.CreateVersion7();
        RecuraExportDocument backup = new(
            1,
            nowUtc,
            new ExportProfile("USD", "UTC", "en", new TimeOnly(10, 0)),
            [new ExportCategory(newCatId, "Restored Cat", "#6366F1", "cloud")],
            [],
            [
                new ExportSubscription(
                    newSubId,
                    newCatId,
                    null,
                    null,
                    "Restored Sub",
                    null,
                    null,
                    SubscriptionStatus.Active,
                    9.99m,
                    "USD",
                    BillingIntervalUnit.Year,
                    1,
                    new DateOnly(2024, 2, 29),
                    new DateOnly(2024, 2, 29),
                    null,
                    5,
                    null),
            ],
            [
                new ExportPaymentRecord(
                    newSubId,
                    new DateOnly(2026, 2, 28),
                    9.99m,
                    "USD",
                    1m,
                    9.99m,
                    "USD",
                    nowUtc),
            ]);

        HttpResponseMessage importResp = await client.PostAsJsonAsync(
            "/api/v1/data/import",
            new ImportDataRequest(ImportMode.Replace, backup),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, importResp.StatusCode);

        ImportDataResponse? result = await importResp.Content.ReadFromJsonAsync<ImportDataResponse>(TestAppFactory.JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(1, result.CategoriesImported);
        Assert.Equal(0, result.PaymentMethodsImported);
        Assert.Equal(1, result.SubscriptionsImported);
        Assert.Equal(1, result.PaymentRecordsImported);
        Assert.Equal(0, result.PaymentRecordsSkipped);

        CategoryResponse[] categories = await client.GetFromJsonAsync<CategoryResponse[]>("/api/v1/categories", TestAppFactory.JsonOptions) ?? [];
        Assert.Single(categories);
        Assert.Equal("Restored Cat", categories[0].Name);

        SubscriptionResponse[] subs = await client.GetFromJsonAsync<SubscriptionResponse[]>("/api/v1/subscriptions", TestAppFactory.JsonOptions) ?? [];
        Assert.Single(subs);
        Assert.Equal("Restored Sub", subs[0].Name);
        Assert.Equal(new DateOnly(2027, 2, 28), subs[0].NextBillingDate);

        PaymentRecordResponse[] payments = await client.GetFromJsonAsync<PaymentRecordResponse[]>("/api/v1/payment-records", TestAppFactory.JsonOptions) ?? [];
        Assert.Single(payments);
        Assert.Equal("Restored Sub", payments[0].SubscriptionName);

        // Verify previous subscription was soft-deleted rather than hard-deleted.
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            Subscription? softDeletedOldSub = db.Subscriptions.FirstOrDefault(s => s.Id == oldSub.Id);
            Assert.NotNull(softDeletedOldSub);
            Assert.NotNull(softDeletedOldSub.DeletedAt);
        }
    }

    [Fact]
    public async Task ImportRejectsInvalidVersionCurrencyOrAmount()
    {
        DateTimeOffset nowUtc = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anon = factory.CreateClient();

        AuthResponse user = await TestAppFactory.RegisterUserAsync(anon, "validate-import@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, user.AccessToken);

        RecuraExportDocument badVersion = new(
            2,
            nowUtc,
            new ExportProfile("PLN", "UTC", "en", new TimeOnly(9, 0)),
            [],
            [],
            [],
            []);

        HttpResponseMessage badVersionResp = await client.PostAsJsonAsync(
            "/api/v1/data/import",
            new ImportDataRequest(ImportMode.Merge, badVersion),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badVersionResp.StatusCode);

        RecuraExportDocument badSub = new(
            1,
            nowUtc,
            new ExportProfile("PLN", "UTC", "en", new TimeOnly(9, 0)),
            [],
            [],
            [
                new ExportSubscription(
                    Guid.CreateVersion7(),
                    null,
                    null,
                    null,
                    "Bad",
                    null,
                    null,
                    SubscriptionStatus.Active,
                    -5.00m,
                    "EURO",
                    BillingIntervalUnit.Month,
                    1,
                    new DateOnly(2026, 1, 1),
                    new DateOnly(2026, 2, 1),
                    null,
                    3,
                    null),
            ],
            []);

        HttpResponseMessage badSubResp = await client.PostAsJsonAsync(
            "/api/v1/data/import",
            new ImportDataRequest(ImportMode.Merge, badSub),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badSubResp.StatusCode);
    }

    [Fact]
    public async Task RoundTripReplacePreservesFinanceAuditShareSettlementFieldsAndRepeatedMergeIsIdempotent()
    {
        DateTimeOffset nowUtc = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(nowUtc));
        using HttpClient anon = factory.CreateClient();

        AuthResponse friend = await TestAppFactory.RegisterUserAsync(anon, "rt-friend@example.com");
        AuthResponse owner = await TestAppFactory.RegisterUserAsync(anon, "rt-owner@example.com");
        using HttpClient client = TestAppFactory.CreateAuthenticatedClient(factory, owner.AccessToken);

        // Configure budgets, summary prefs, category budget, contract/audit sub, share, manual refunded payment & settlement.
        await client.PutAsJsonAsync(
            "/api/v1/notifications/summary-preferences",
            new UpdateNotificationSummaryPreferencesRequest(false, true),
            TestAppFactory.JsonOptions);

        CategoryResponse category = (await (await client.PostAsJsonAsync(
            "/api/v1/categories",
            new CategoryRequest("Media", "#00D2FF", "tv", 150.00m),
            TestAppFactory.JsonOptions)).Content.ReadFromJsonAsync<CategoryResponse>(TestAppFactory.JsonOptions))!;

        SubscriptionResponse sub = (await (await client.PostAsJsonAsync(
            "/api/v1/subscriptions",
            new SubscriptionRequest(
                "StreamX",
                "Family",
                null,
                null,
                category.Id,
                null,
                SubscriptionStatus.Active,
                80.00m,
                "PLN",
                BillingIntervalUnit.Month,
                1,
                new DateOnly(2026, 1, 15),
                null,
                3,
                null,
                IsUnderReview: true,
                AuditIntervalMonths: 6,
                ContractEndDate: new DateOnly(2027, 6, 15),
                NoticePeriodDays: 30,
                AutoRenewMonths: 12),
            TestAppFactory.JsonOptions)).Content.ReadFromJsonAsync<SubscriptionResponse>(TestAppFactory.JsonOptions))!;

        await client.PutAsJsonAsync(
            $"/api/v1/subscriptions/{sub.Id}/shares",
            new UpsertSubscriptionSharesRequest(
            [
                new SubscriptionShareInput("Friend", friend.User.Email, ShareSplitType.Equal, 0m, true),
            ]),
            TestAppFactory.JsonOptions);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            Recura.Domain.Users.User userEntity = db.Users.Single(u => u.Id == owner.User.Id);
            userEntity.MonthlyBudgetLimit = 300.00m;
            PaymentRecord pr = new()
            {
                SubscriptionId = sub.Id,
                UserId = owner.User.Id,
                BillingDate = new DateOnly(2026, 12, 15),
                AmountOriginal = 80.00m,
                CurrencyOriginal = "PLN",
                ExchangeRateUsed = 1m,
                AmountBase = 80.00m,
                CurrencyBase = "PLN",
                IsManualEntry = true,
                IsManualOverride = true,
                IsRefunded = true,
                RefundedAmountBase = 20.00m,
                Notes = "Partial refund",
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
            };
            db.PaymentRecords.Add(pr);
            SubscriptionShare share = db.SubscriptionShares.Single(sh => sh.SubscriptionId == sub.Id);
            db.ShareSettlements.Add(new ShareSettlement
            {
                PaymentRecordId = pr.Id,
                SubscriptionShareId = share.Id,
                UserId = owner.User.Id,
                ParticipantName = "Friend",
                AmountOriginal = 40.00m,
                CurrencyOriginal = "PLN",
                AmountBase = 40.00m,
                CurrencyBase = "PLN",
                IsPaid = true,
                PaidAt = nowUtc,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
            });
            await db.SaveChangesAsync();
        }

        RecuraExportDocument? exported = await client.GetFromJsonAsync<RecuraExportDocument>(
            "/api/v1/data/export/json",
            TestAppFactory.JsonOptions);
        Assert.NotNull(exported);
        Assert.Equal(300.00m, exported.Profile.MonthlyBudgetLimit);
        Assert.False(exported.Profile.MonthlySummaryEnabled);
        Assert.True(exported.Profile.YearlySummaryEnabled);
        Assert.NotNull(exported.SubscriptionShares);
        Assert.Single(exported.SubscriptionShares);
        Assert.NotNull(exported.ShareSettlements);
        Assert.Single(exported.ShareSettlements);

        // Repeated Merge must NOT duplicate the subscription, share, or payment record.
        HttpResponseMessage mergeResp = await client.PostAsJsonAsync(
            "/api/v1/data/import",
            new ImportDataRequest(ImportMode.Merge, exported),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, mergeResp.StatusCode);
        ImportDataResponse? mergeResult = await mergeResp.Content.ReadFromJsonAsync<ImportDataResponse>(TestAppFactory.JsonOptions);
        Assert.Equal(0, mergeResult!.SubscriptionsImported);
        Assert.Equal(0, mergeResult.PaymentRecordsImported);
        Assert.Equal(1, mergeResult.PaymentRecordsSkipped);

        // Replace restores every Finance/Audit/Share/Settlement/Payment metadata field without LinkedUserId.
        HttpResponseMessage replaceResp = await client.PostAsJsonAsync(
            "/api/v1/data/import",
            new ImportDataRequest(ImportMode.Replace, exported),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, replaceResp.StatusCode);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            Recura.Domain.Users.User restoredUser = db.Users.Single(u => u.Id == owner.User.Id);
            Assert.Equal(300.00m, restoredUser.MonthlyBudgetLimit);
            Assert.False(restoredUser.MonthlySummaryEnabled);
            Assert.True(restoredUser.YearlySummaryEnabled);

            Category restoredCat = db.Categories.Single(c => c.UserId == owner.User.Id && c.DeletedAt == null && c.Name == "Media");
            Assert.Equal(150.00m, restoredCat.MonthlyBudgetLimit);

            Subscription restoredSub = db.Subscriptions.Single(s => s.UserId == owner.User.Id && s.DeletedAt == null);
            Assert.True(restoredSub.IsUnderReview);
            Assert.Equal(6, restoredSub.AuditIntervalMonths);
            Assert.Equal(new DateOnly(2027, 6, 15), restoredSub.ContractEndDate);
            Assert.Equal(30, restoredSub.NoticePeriodDays);
            Assert.Equal(12, restoredSub.AutoRenewMonths);

            SubscriptionShare restoredShare = db.SubscriptionShares.Single(sh => sh.SubscriptionId == restoredSub.Id);
            Assert.Null(restoredShare.LinkedUserId);

            PaymentRecord restoredPr = db.PaymentRecords.Single(p => p.UserId == owner.User.Id);
            Assert.True(restoredPr.IsManualEntry);
            Assert.True(restoredPr.IsManualOverride);
            Assert.True(restoredPr.IsRefunded);
            Assert.Equal(20.00m, restoredPr.RefundedAmountBase);
            Assert.Equal("Partial refund", restoredPr.Notes);
            Assert.Equal(nowUtc, restoredPr.UpdatedAt);

            ShareSettlement restoredSt = db.ShareSettlements.Single(st => st.PaymentRecordId == restoredPr.Id);
            Assert.True(restoredSt.IsPaid);
            Assert.Equal(restoredShare.Id, restoredSt.SubscriptionShareId);
        }
    }
}
