using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Recura.Application.Admin;
using Recura.Application.Auth;
using Recura.Application.ExchangeRates;
using Recura.Domain.Notifications;
using Recura.Domain.Workers;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;
using Recura.Infrastructure.Workers;

namespace Recura.Tests.Admin;

public sealed partial class AdminEndpointsTests
{
    [Fact]
    public async Task NonAdminAndPatAreForbiddenFromAdminEndpoints()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create();
        using HttpClient anon = factory.CreateClient();

        AuthResponse admin = await TestAppFactory.RegisterUserAsync(anon, "admin@example.com");
        AuthResponse member = await TestAppFactory.RegisterUserAsync(anon, "member@example.com");

        using HttpClient adminClient = TestAppFactory.CreateAuthenticatedClient(factory, admin.AccessToken);
        using HttpClient memberClient = TestAppFactory.CreateAuthenticatedClient(factory, member.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await memberClient.GetAsync("/api/v1/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await memberClient.GetAsync("/api/v1/admin/workers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await memberClient.GetAsync("/api/v1/admin/notifications/logs")).StatusCode);

        // Even an admin's PAT must be rejected by AdminOnly policy.
        HttpResponseMessage patResp = await adminClient.PostAsJsonAsync(
            "/api/v1/auth/tokens",
            new CreateApiTokenRequest("AdminPat", Recura.Domain.Users.ApiTokenScope.ReadWrite, null),
            TestAppFactory.JsonOptions);
        patResp.EnsureSuccessStatusCode();
        CreateApiTokenResponse pat = (await patResp.Content.ReadFromJsonAsync<CreateApiTokenResponse>(TestAppFactory.JsonOptions))!;

        using HttpClient patClient = TestAppFactory.CreateAuthenticatedClient(factory, pat.PlaintextToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await patClient.GetAsync("/api/v1/admin/users")).StatusCode);
    }

    [Fact]
    public async Task AdminCanManageUsersRolesSessionsAndDeleteWithSafetyGuards()
    {
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(
            extraConfig: new Dictionary<string, string?>
            {
                ["ADMIN_EMAIL"] = "admin@example.com",
            });
        using HttpClient anon = factory.CreateClient();

        AuthResponse admin = await TestAppFactory.RegisterUserAsync(anon, "admin@example.com");
        using HttpClient adminClient = TestAppFactory.CreateAuthenticatedClient(factory, admin.AccessToken);

        // Create user with manual password (SMTP not configured).
        HttpResponseMessage createResp = await adminClient.PostAsJsonAsync(
            "/api/v1/admin/users",
            new AdminCreateUserRequest(
                "alice@example.com",
                Password: "AlicePassword123!",
                SendInviteEmail: false,
                IsAdmin: false,
                BaseCurrency: "EUR",
                Locale: "pl",
                Timezone: "UTC"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        AdminCreateUserResponse created = (await createResp.Content.ReadFromJsonAsync<AdminCreateUserResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal("alice@example.com", created.User.Email);
        Assert.False(created.User.IsAdmin);
        Assert.True(created.User.HasPassword);
        Assert.False(created.InviteEmailSent);

        // Alice can log in and create a PAT.
        HttpResponseMessage loginResp = await anon.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("alice@example.com", "AlicePassword123!", "Laptop"),
            TestAppFactory.JsonOptions);
        loginResp.EnsureSuccessStatusCode();
        AuthResponse aliceAuth = (await loginResp.Content.ReadFromJsonAsync<AuthResponse>(TestAppFactory.JsonOptions))!;

        using HttpClient aliceClient = TestAppFactory.CreateAuthenticatedClient(factory, aliceAuth.AccessToken);
        HttpResponseMessage alicePatResp = await aliceClient.PostAsJsonAsync(
            "/api/v1/auth/tokens",
            new CreateApiTokenRequest("Cli", Recura.Domain.Users.ApiTokenScope.ReadOnly, null),
            TestAppFactory.JsonOptions);
        alicePatResp.EnsureSuccessStatusCode();

        // List users shows session + PAT counts.
        AdminUsersListResponse list = (await adminClient.GetFromJsonAsync<AdminUsersListResponse>(
            "/api/v1/admin/users",
            TestAppFactory.JsonOptions))!;
        Assert.False(list.EmailInviteAvailable);
        AdminUserSummaryResponse aliceSummary = Assert.Single(list.Users, u => u.Email == "alice@example.com");
        Assert.Equal(1, aliceSummary.ActiveSessionCount);
        Assert.Equal(1, aliceSummary.ActiveApiTokenCount);

        // Promote Alice to admin.
        HttpResponseMessage promoteResp = await adminClient.PatchAsJsonAsync(
            $"/api/v1/admin/users/{created.User.Id}/role",
            new AdminUpdateUserRoleRequest(true),
            TestAppFactory.JsonOptions);
        promoteResp.EnsureSuccessStatusCode();
        AdminUserSummaryResponse promoted = (await promoteResp.Content.ReadFromJsonAsync<AdminUserSummaryResponse>(TestAppFactory.JsonOptions))!;
        Assert.True(promoted.IsAdmin);

        // Cannot demote own account.
        HttpResponseMessage selfDemote = await adminClient.PatchAsJsonAsync(
            $"/api/v1/admin/users/{admin.User.Id}/role",
            new AdminUpdateUserRoleRequest(false),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, selfDemote.StatusCode);

        // Cannot delete own account.
        Assert.Equal(HttpStatusCode.BadRequest, (await adminClient.DeleteAsync($"/api/v1/admin/users/{admin.User.Id}")).StatusCode);

        // Alice (now admin) cannot demote ADMIN_EMAIL pinned account.
        HttpResponseMessage aliceLogin2 = await anon.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest("alice@example.com", "AlicePassword123!", "Phone"),
            TestAppFactory.JsonOptions);
        AuthResponse aliceAdminAuth = (await aliceLogin2.Content.ReadFromJsonAsync<AuthResponse>(TestAppFactory.JsonOptions))!;
        using HttpClient aliceAdminClient = TestAppFactory.CreateAuthenticatedClient(factory, aliceAdminAuth.AccessToken);

        HttpResponseMessage demotePinned = await aliceAdminClient.PatchAsJsonAsync(
            $"/api/v1/admin/users/{admin.User.Id}/role",
            new AdminUpdateUserRoleRequest(false),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, demotePinned.StatusCode);

        // Alice (now admin) also cannot delete ADMIN_EMAIL pinned account.
        HttpResponseMessage deletePinned = await aliceAdminClient.DeleteAsync($"/api/v1/admin/users/{admin.User.Id}");
        Assert.Equal(HttpStatusCode.Conflict, deletePinned.StatusCode);

        // Revoke Alice's sessions including PATs.
        HttpResponseMessage revokeResp = await adminClient.PostAsJsonAsync(
            $"/api/v1/admin/users/{created.User.Id}/revoke-sessions",
            new AdminRevokeSessionsRequest(IncludeApiTokens: true),
            TestAppFactory.JsonOptions);
        revokeResp.EnsureSuccessStatusCode();
        AdminRevokeSessionsResponse revoked = (await revokeResp.Content.ReadFromJsonAsync<AdminRevokeSessionsResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(2, revoked.RevokedRefreshTokens);
        Assert.Equal(1, revoked.RevokedApiTokens);

        // Alice's refresh token no longer works.
        HttpResponseMessage refreshFail = await anon.PostAsJsonAsync(
            "/api/v1/auth/refresh",
            new RefreshRequest(aliceAdminAuth.RefreshToken),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshFail.StatusCode);

        // Delete Alice.
        Assert.Equal(HttpStatusCode.NoContent, (await adminClient.DeleteAsync($"/api/v1/admin/users/{created.User.Id}")).StatusCode);
    }

    [Fact]
    public async Task AdminCanInviteUserByEmailAndRollbackOnSmtpFailure()
    {
        RecordingEmailSender emailSender = new();
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(
                extraConfig: new Dictionary<string, string?>
                {
                    ["PUBLIC_BASE_URL"] = "https://recura.example.test",
                })
            .WithWebHostBuilder(builder =>
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IEmailSender>();
                    services.AddSingleton<IEmailSender>(emailSender);
                }));

        using HttpClient anon = factory.CreateClient();
        AuthResponse admin = await TestAppFactory.RegisterUserAsync(anon, "admin@example.com");
        using HttpClient adminClient = TestAppFactory.CreateAuthenticatedClient(factory, admin.AccessToken);

        AdminUsersListResponse list = (await adminClient.GetFromJsonAsync<AdminUsersListResponse>(
            "/api/v1/admin/users",
            TestAppFactory.JsonOptions))!;
        Assert.True(list.EmailInviteAvailable);

        // Invite succeeds -> user has no password yet and receives reset_token link.
        HttpResponseMessage inviteResp = await adminClient.PostAsJsonAsync(
            "/api/v1/admin/users",
            new AdminCreateUserRequest("invited@example.com", SendInviteEmail: true, Locale: "pl"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, inviteResp.StatusCode);
        AdminCreateUserResponse invited = (await inviteResp.Content.ReadFromJsonAsync<AdminCreateUserResponse>(TestAppFactory.JsonOptions))!;
        Assert.True(invited.InviteEmailSent);
        Assert.False(invited.User.HasPassword);

        (string to, string subject, string body) sent = Assert.Single(emailSender.Sent);
        Assert.Equal("invited@example.com", sent.to);
        Assert.Contains("zaproszenie", sent.subject, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("/#reset_token=", sent.body, StringComparison.Ordinal);
        Match tokenMatch = ResetTokenRegex().Match(sent.body);
        Assert.True(tokenMatch.Success);

        // Invited user completes password setup using the link token.
        HttpResponseMessage setPwResp = await anon.PostAsJsonAsync(
            "/api/v1/auth/reset-password",
            new ResetPasswordRequest(tokenMatch.Groups[1].Value, "NewUserPass123!"),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.NoContent, setPwResp.StatusCode);

        // Admin can also trigger a password reset email for an existing user.
        HttpResponseMessage adminResetResp = await adminClient.PostAsync(
            $"/api/v1/admin/users/{invited.User.Id}/send-password-reset",
            content: null);
        Assert.Equal(HttpStatusCode.NoContent, adminResetResp.StatusCode);
        Assert.Equal(2, emailSender.Sent.Count);

        // When SMTP fails during invite, no orphan account is left behind.
        emailSender.ShouldThrow = true;
        HttpResponseMessage failedInvite = await adminClient.PostAsJsonAsync(
            "/api/v1/admin/users",
            new AdminCreateUserRequest("orphan@example.com", SendInviteEmail: true),
            TestAppFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadGateway, failedInvite.StatusCode);

        AdminUsersListResponse afterFail = (await adminClient.GetFromJsonAsync<AdminUsersListResponse>(
            "/api/v1/admin/users",
            TestAppFactory.JsonOptions))!;
        Assert.DoesNotContain(afterFail.Users, u => u.Email == "orphan@example.com");
    }

    [Fact]
    public async Task AdminCanInspectAndManuallyTriggerWorkersWithOverlapProtection()
    {
        BlockingExchangeRateClient rateClient = new();
        using WebApplicationFactory<Program> factory = TestAppFactory.Create()
            .WithWebHostBuilder(builder =>
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IExchangeRateClient>();
                    services.AddSingleton<IExchangeRateClient>(rateClient);
                }));

        using HttpClient anon = factory.CreateClient();
        AuthResponse admin = await TestAppFactory.RegisterUserAsync(anon, "admin@example.com");
        using HttpClient adminClient = TestAppFactory.CreateAuthenticatedClient(factory, admin.AccessToken);

        // Initial workers list returns all 3 workers.
        AdminWorkersResponse initial = (await adminClient.GetFromJsonAsync<AdminWorkersResponse>(
            "/api/v1/admin/workers",
            TestAppFactory.JsonOptions))!;
        Assert.Equal(3, initial.Workers.Count);

        // Unknown worker returns 404.
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await adminClient.PostAsync("/api/v1/admin/workers/unknown-worker/run", null)).StatusCode);

        // Trigger billing-cycle worker synchronously -> records Succeeded run with summary.
        HttpResponseMessage billingResp = await adminClient.PostAsync("/api/v1/admin/workers/billing-cycle/run", null);
        billingResp.EnsureSuccessStatusCode();
        AdminWorkerRunResponse billingRun = (await billingResp.Content.ReadFromJsonAsync<AdminWorkerRunResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(WorkerRunStatus.Succeeded, billingRun.Status);
        Assert.Equal(WorkerTriggerSource.Manual, billingRun.TriggerSource);
        Assert.Equal("admin@example.com", billingRun.TriggeredByEmail);
        Assert.NotNull(billingRun.Summary);
        Assert.Equal(0, billingRun.Summary["paymentsRecorded"]);

        // Overlap protection: hold exchange-rate-sync mid-flight, second trigger must return 409 Conflict.
        rateClient.EnableBlocking();
        Task<HttpResponseMessage> firstCall = adminClient.PostAsync("/api/v1/admin/workers/exchange-rate-sync/run", null);
        await rateClient.WaitUntilStartedAsync();

        HttpResponseMessage conflictCall = await adminClient.PostAsync("/api/v1/admin/workers/exchange-rate-sync/run", null);
        Assert.Equal(HttpStatusCode.Conflict, conflictCall.StatusCode);

        rateClient.Release();
        HttpResponseMessage firstResp = await firstCall;
        firstResp.EnsureSuccessStatusCode();
        AdminWorkerRunResponse rateRun = (await firstResp.Content.ReadFromJsonAsync<AdminWorkerRunResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(WorkerRunStatus.Succeeded, rateRun.Status);
        Assert.Equal(1, rateRun.Summary!["ratesSynced"]);

        // RecoverStaleRunsAsync converts orphaned Running rows to Failed.
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.WorkerRuns.Add(new WorkerRun
            {
                WorkerName = WorkerNames.Notification,
                TriggerSource = WorkerTriggerSource.Scheduled,
                Status = WorkerRunStatus.Running,
                StartedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
            });
            await db.SaveChangesAsync();
        }

        WorkerExecutionCoordinator coordinator = factory.Services.GetRequiredService<WorkerExecutionCoordinator>();
        await coordinator.RecoverStaleRunsAsync(CancellationToken.None);

        AdminWorkersResponse afterRecovery = (await adminClient.GetFromJsonAsync<AdminWorkersResponse>(
            "/api/v1/admin/workers",
            TestAppFactory.JsonOptions))!;
        AdminWorkerStatusResponse notifWorker = Assert.Single(afterRecovery.Workers, w => w.Name == WorkerNames.Notification);
        Assert.NotNull(notifWorker.LastRun);
        Assert.Equal(WorkerRunStatus.Failed, notifWorker.LastRun.Status);
        Assert.Contains("restart", notifWorker.LastRun.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        // Slow worker history must not be evicted when a high-frequency worker has more recent runs.
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            DateTimeOffset baseTime = DateTimeOffset.UtcNow;
            for (int i = 0; i < 10; i++)
            {
                db.WorkerRuns.Add(new WorkerRun
                {
                    WorkerName = WorkerNames.Notification,
                    TriggerSource = WorkerTriggerSource.Scheduled,
                    Status = WorkerRunStatus.Succeeded,
                    StartedAt = baseTime.AddSeconds(i),
                    CompletedAt = baseTime.AddSeconds(i + 1),
                });
            }

            await db.SaveChangesAsync();
        }

        AdminWorkersResponse perWorker = (await adminClient.GetFromJsonAsync<AdminWorkersResponse>(
            "/api/v1/admin/workers?historyLimit=2",
            TestAppFactory.JsonOptions))!;
        Assert.NotEmpty(Assert.Single(perWorker.Workers, w => w.Name == WorkerNames.ExchangeRateSync).RecentRuns);
        Assert.NotEmpty(Assert.Single(perWorker.Workers, w => w.Name == WorkerNames.BillingCycle).RecentRuns);
    }

    [Fact]
    public async Task AdminCanFilterAndPurgeFailedNotificationLogsWithoutTouchingSentLogs()
    {
        DateTimeOffset now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        using WebApplicationFactory<Program> factory = TestAppFactory.Create(new FixedTimeProvider(now));
        using HttpClient anon = factory.CreateClient();

        AuthResponse admin = await TestAppFactory.RegisterUserAsync(anon, "admin@example.com");
        AuthResponse bob = await TestAppFactory.RegisterUserAsync(anon, "bob@example.com");
        using HttpClient adminClient = TestAppFactory.CreateAuthenticatedClient(factory, admin.AccessToken);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            RecuraDbContext db = scope.ServiceProvider.GetRequiredService<RecuraDbContext>();
            db.NotificationLogs.AddRange(
                new NotificationLog
                {
                    UserId = bob.User.Id,
                    ChannelType = NotificationChannelType.Webhook,
                    NotificationKind = NotificationKind.Renewal,
                    TargetDate = new DateOnly(2026, 12, 30),
                    SentAt = now.AddHours(-2),
                    Status = NotificationDeliveryStatus.Failed,
                    ErrorMessage = "HTTP 500 Internal Server Error",
                },
                new NotificationLog
                {
                    UserId = bob.User.Id,
                    ChannelType = NotificationChannelType.Email,
                    NotificationKind = NotificationKind.TrialEnding,
                    TargetDate = new DateOnly(2026, 11, 1),
                    SentAt = now.AddDays(-45),
                    Status = NotificationDeliveryStatus.Failed,
                    ErrorMessage = "SMTP timeout",
                },
                new NotificationLog
                {
                    UserId = bob.User.Id,
                    ChannelType = NotificationChannelType.Email,
                    NotificationKind = NotificationKind.Renewal,
                    TargetDate = new DateOnly(2026, 11, 1),
                    SentAt = now.AddDays(-45),
                    Status = NotificationDeliveryStatus.Sent,
                });
            await db.SaveChangesAsync();
        }

        // Default query returns only Failed logs (2 items).
        AdminNotificationLogsResponse defaultLogs = (await adminClient.GetFromJsonAsync<AdminNotificationLogsResponse>(
            "/api/v1/admin/notifications/logs",
            TestAppFactory.JsonOptions))!;
        Assert.Equal(2, defaultLogs.TotalCount);
        Assert.Equal(2, defaultLogs.FailedCount);
        Assert.All(defaultLogs.Items, item => Assert.Equal(NotificationDeliveryStatus.Failed, item.Status));

        // Channel + search filter narrows to Webhook only.
        AdminNotificationLogsResponse webhookOnly = (await adminClient.GetFromJsonAsync<AdminNotificationLogsResponse>(
            "/api/v1/admin/notifications/logs?status=Failed&channel=Webhook&search=BOB",
            TestAppFactory.JsonOptions))!;
        AdminNotificationLogItemResponse item = Assert.Single(webhookOnly.Items);
        Assert.Equal("bob@example.com", item.UserEmail);
        Assert.Equal("HTTP 500 Internal Server Error", item.ErrorMessage);

        // Status=All returns all 3 logs.
        AdminNotificationLogsResponse allLogs = (await adminClient.GetFromJsonAsync<AdminNotificationLogsResponse>(
            "/api/v1/admin/notifications/logs?status=All",
            TestAppFactory.JsonOptions))!;
        Assert.Equal(3, allLogs.TotalCount);

        // Purge failed older than 30 days deletes ONLY the 45-day-old Failed row, preserving recent Failed and old Sent.
        HttpResponseMessage purgeResp = await adminClient.DeleteAsync("/api/v1/admin/notifications/logs/failed?olderThanDays=30");
        purgeResp.EnsureSuccessStatusCode();
        AdminPurgeNotificationLogsResponse purgeResult = (await purgeResp.Content.ReadFromJsonAsync<AdminPurgeNotificationLogsResponse>(TestAppFactory.JsonOptions))!;
        Assert.Equal(1, purgeResult.DeletedCount);

        AdminNotificationLogsResponse afterPurge = (await adminClient.GetFromJsonAsync<AdminNotificationLogsResponse>(
            "/api/v1/admin/notifications/logs?status=All",
            TestAppFactory.JsonOptions))!;
        Assert.Equal(2, afterPurge.TotalCount);
        Assert.Equal(1, afterPurge.FailedCount);
        Assert.Contains(afterPurge.Items, l => l.Status == NotificationDeliveryStatus.Sent);
    }

    [GeneratedRegex(@"#reset_token=([A-Za-z0-9_-]+)")]
    private static partial Regex ResetTokenRegex();

    private sealed class RecordingEmailSender : IEmailSender
    {
        public bool IsConfigured => true;
        public bool ShouldThrow { get; set; }
        public List<(string To, string Subject, string Body)> Sent { get; } = [];

        public Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken)
        {
            if (ShouldThrow)
            {
                throw new InvalidOperationException("Simulated SMTP outage.");
            }

            Sent.Add((toEmail, subject, body));
            return Task.CompletedTask;
        }
    }

    private sealed class BlockingExchangeRateClient : IExchangeRateClient
    {
        private TaskCompletionSource<bool>? _started;
        private TaskCompletionSource<bool>? _release;

        public void EnableBlocking()
        {
            _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public Task<bool> WaitUntilStartedAsync() => _started!.Task.WaitAsync(TimeSpan.FromSeconds(5));

        public void Release() => _release?.TrySetResult(true);

        public async Task<ExchangeRateSnapshot?> FetchLatestAsync(CancellationToken cancellationToken)
        {
            if (_started is not null && _release is not null)
            {
                _started.TrySetResult(true);
                await _release.Task.WaitAsync(cancellationToken);
            }

            return new ExchangeRateSnapshot(
                "EUR",
                new DateOnly(2026, 12, 30),
                new Dictionary<string, decimal> { ["PLN"] = 4.25m });
        }
    }
}
