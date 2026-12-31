using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Recura.Api.Auth;
using Recura.Application.Admin;
using Recura.Domain.Notifications;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Domain.Workers;
using Recura.Infrastructure.Auth;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;
using Recura.Infrastructure.Workers;

namespace Recura.Api.Admin;

public static partial class AdminEndpoints
{
    private static readonly TimeSpan InviteTokenLifetime = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions SummaryJsonOptions = new(JsonSerializerDefaults.Web);

    public static RouteGroupBuilder MapAdminEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/admin")
            .WithTags("Admin")
            .RequireAuthorization("AdminOnly");

        group.MapGet("/users", ListUsersAsync)
            .WithName("AdminListUsers")
            .WithSummary("Lists all instance users with account and activity statistics.")
            .Produces<AdminUsersListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/users", CreateUserAsync)
            .WithName("AdminCreateUser")
            .WithSummary("Creates a new user account with either an invite email link or an initial password.")
            .Produces<AdminCreateUserResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status502BadGateway);

        group.MapPatch("/users/{id:guid}/role", UpdateUserRoleAsync)
            .WithName("AdminUpdateUserRole")
            .WithSummary("Grants or revokes administrator privileges for a user.")
            .Produces<AdminUserSummaryResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/users/{id:guid}/revoke-sessions", RevokeUserSessionsAsync)
            .WithName("AdminRevokeUserSessions")
            .WithSummary("Revokes all active refresh tokens and optionally personal access tokens for a user.")
            .Produces<AdminRevokeSessionsResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/users/{id:guid}/send-password-reset", SendPasswordResetAsync)
            .WithName("AdminSendPasswordReset")
            .WithSummary("Sends a 24-hour password setup/reset link to the user via SMTP.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status502BadGateway);

        group.MapDelete("/users/{id:guid}", DeleteUserAsync)
            .WithName("AdminDeleteUser")
            .WithSummary("Deletes a user account and all of its associated data.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/workers", ListWorkersAsync)
            .WithName("AdminListWorkers")
            .WithSummary("Returns configuration, live state, and recent run history for all background workers.")
            .Produces<AdminWorkersResponse>();

        group.MapPost("/workers/{workerName}/run", TriggerWorkerAsync)
            .WithName("AdminTriggerWorker")
            .WithSummary("Synchronously executes a background worker and records the run.")
            .Produces<AdminWorkerRunResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/notifications/logs", ListNotificationLogsAsync)
            .WithName("AdminListNotificationLogs")
            .WithSummary("Returns paginated notification delivery logs across all users.")
            .Produces<AdminNotificationLogsResponse>();

        group.MapDelete("/notifications/logs/failed", PurgeFailedNotificationLogsAsync)
            .WithName("AdminPurgeFailedNotificationLogs")
            .WithSummary("Deletes failed notification logs older than the specified number of days.")
            .Produces<AdminPurgeNotificationLogsResponse>();

        return apiV1;
    }

    private static async Task<IResult> ListUsersAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        IConfiguration configuration,
        IEmailSender emailSender,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        List<AdminUserSummaryResponse> users = await BuildUserSummariesAsync(
            dbContext,
            configuration,
            utcNow,
            userIdFilter: null,
            cancellationToken);

        return TypedResults.Ok(new AdminUsersListResponse(
            users,
            PasswordResetEndpoints.IsEnabled(configuration, emailSender)));
    }

    private static async Task<IResult> CreateUserAsync(
        AdminCreateUserRequest request,
        IValidator<AdminCreateUserRequest> validator,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        IPasswordHasher passwordHasher,
        IEmailSender emailSender,
        IConfiguration configuration,
        TimeProvider timeProvider,
        ILogger<AdminCreateUserRequest> logger,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        if (request.SendInviteEmail && !PasswordResetEndpoints.IsEnabled(configuration, emailSender))
        {
            return Results.Problem(
                title: "Email invites unavailable",
                detail: "Sending invite emails requires SMTP and PUBLIC_BASE_URL to be configured.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        string email = request.Email.Trim().ToLowerInvariant();
        if (await dbContext.Users.AnyAsync(u => u.Email == email, cancellationToken))
        {
            return Results.Problem(
                title: "Email already registered",
                detail: "An account with this email address already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        User user = new()
        {
            Email = email,
            PasswordHash = request.SendInviteEmail ? null : passwordHasher.Hash(request.Password!),
            IsAdmin = request.IsAdmin || AuthEndpoints.IsConfiguredAdminEmail(configuration, email),
            BaseCurrency = request.BaseCurrency.Trim().ToUpperInvariant(),
            Locale = request.Locale.Trim().ToLowerInvariant(),
            Timezone = request.Timezone.Trim(),
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        };

        string? rawInviteToken = null;
        if (request.SendInviteEmail)
        {
            rawInviteToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            dbContext.PasswordResetTokens.Add(new PasswordResetToken
            {
                UserId = user.Id,
                TokenHash = JwtTokenService.HashRefreshToken(rawInviteToken),
                ExpiresAt = utcNow.Add(InviteTokenLifetime),
                CreatedAt = utcNow,
            });
        }

        dbContext.Users.Add(user);
        dbContext.Categories.AddRange(DefaultCategories.CreateForUser(user.Id, utcNow));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Problem(
                title: "Email already registered",
                detail: "An account with this email address already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        if (request.SendInviteEmail && rawInviteToken is not null)
        {
            try
            {
                await SendInviteEmailAsync(emailSender, configuration, user, rawInviteToken, isInvite: true, cancellationToken);
            }
#pragma warning disable CA1031 // Compensate by removing the brand-new account so failed SMTP does not leave an orphan.
            catch (Exception ex)
            {
                LogAdminEmailFailed(logger, user.Id, ex);
                dbContext.Users.Remove(user);
                await dbContext.SaveChangesAsync(CancellationToken.None);

                if (ex is OperationCanceledException)
                {
                    throw;
                }

                return Results.Problem(
                    title: "Invite email delivery failed",
                    detail: "The account was not created because the invite email could not be sent via SMTP.",
                    statusCode: StatusCodes.Status502BadGateway);
            }
#pragma warning restore CA1031
        }

        List<AdminUserSummaryResponse> createdSummaries = await BuildUserSummariesAsync(
            dbContext,
            configuration,
            utcNow,
            user.Id,
            cancellationToken);

        return TypedResults.Created(
            $"/api/v1/admin/users/{user.Id}",
            new AdminCreateUserResponse(createdSummaries[0], request.SendInviteEmail));
    }

    private static async Task<IResult> UpdateUserRoleAsync(
        Guid id,
        AdminUpdateUserRoleRequest request,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        IConfiguration configuration,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        principal.TryGetUserId(out Guid currentAdminId);
        if (id == currentAdminId)
        {
            return Results.Problem(
                title: "Cannot change own role",
                detail: "You cannot modify your own administrator role.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        await using IDbContextTransaction? transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await AuthEndpoints.AcquireUserAdminLockAsync(dbContext, cancellationToken);

        User? target = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (target is null)
        {
            return Results.NotFound();
        }

        if (!request.IsAdmin && target.IsAdmin)
        {
            if (AuthEndpoints.IsConfiguredAdminEmail(configuration, target.Email))
            {
                return Results.Problem(
                    title: "Protected administrator",
                    detail: "This account is pinned as an administrator via the ADMIN_EMAIL environment variable.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            int adminCount = await dbContext.Users.CountAsync(u => u.IsAdmin, cancellationToken);
            if (adminCount <= 1)
            {
                return Results.Problem(
                    title: "Last administrator",
                    detail: "At least one administrator account must remain active.",
                    statusCode: StatusCodes.Status409Conflict);
            }
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        if (target.IsAdmin != request.IsAdmin)
        {
            target.IsAdmin = request.IsAdmin;
            target.UpdatedAt = utcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        List<AdminUserSummaryResponse> summary = await BuildUserSummariesAsync(
            dbContext,
            configuration,
            utcNow,
            target.Id,
            cancellationToken);

        return TypedResults.Ok(summary[0]);
    }

    private static async Task<IResult> RevokeUserSessionsAsync(
        Guid id,
        AdminRevokeSessionsRequest? request,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        bool exists = await dbContext.Users.AnyAsync(u => u.Id == id, cancellationToken);
        if (!exists)
        {
            return Results.NotFound();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        int revokedRefreshTokens;
        int revokedApiTokens = 0;

        if (dbContext.Database.IsRelational())
        {
            revokedRefreshTokens = await dbContext.RefreshTokens
                .Where(rt => rt.UserId == id && rt.RevokedAt == null && rt.ExpiresAt > utcNow)
                .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, utcNow), cancellationToken);

            if (request?.IncludeApiTokens == true)
            {
                revokedApiTokens = await dbContext.ApiTokens
                    .Where(t => t.UserId == id && t.RevokedAt == null && (t.ExpiresAt == null || t.ExpiresAt > utcNow))
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, utcNow), cancellationToken);
            }
        }
        else
        {
            List<RefreshToken> activeRefreshTokens = await dbContext.RefreshTokens
                .Where(rt => rt.UserId == id && rt.RevokedAt == null && rt.ExpiresAt > utcNow)
                .ToListAsync(cancellationToken);

            foreach (RefreshToken token in activeRefreshTokens)
            {
                token.RevokedAt = utcNow;
            }

            revokedRefreshTokens = activeRefreshTokens.Count;
            if (request?.IncludeApiTokens == true)
            {
                List<ApiToken> activeApiTokens = await dbContext.ApiTokens
                    .Where(t => t.UserId == id && t.RevokedAt == null && (t.ExpiresAt == null || t.ExpiresAt > utcNow))
                    .ToListAsync(cancellationToken);

                foreach (ApiToken token in activeApiTokens)
                {
                    token.RevokedAt = utcNow;
                }

                revokedApiTokens = activeApiTokens.Count;
            }

            if (revokedRefreshTokens > 0 || revokedApiTokens > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        return TypedResults.Ok(new AdminRevokeSessionsResponse(revokedRefreshTokens, revokedApiTokens));
    }

    private static async Task<IResult> SendPasswordResetAsync(
        Guid id,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        IEmailSender emailSender,
        IConfiguration configuration,
        TimeProvider timeProvider,
        ILogger<PasswordResetToken> logger,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        if (!PasswordResetEndpoints.IsEnabled(configuration, emailSender))
        {
            return Results.Problem(
                title: "Password reset unavailable",
                detail: "Sending password reset emails requires SMTP and PUBLIC_BASE_URL to be configured.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        User? user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return Results.NotFound();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        (string rawToken, PasswordResetToken resetToken) = await PasswordResetEndpoints.ReplaceResetTokenAsync(
            dbContext,
            user.Id,
            InviteTokenLifetime,
            utcNow,
            cancellationToken);

        try
        {
            await SendInviteEmailAsync(emailSender, configuration, user, rawToken, isInvite: false, cancellationToken);
        }
#pragma warning disable CA1031 // Mark the unsent token used so it cannot linger after a failed SMTP attempt.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAdminEmailFailed(logger, user.Id, ex);
            resetToken.UsedAt = utcNow;
            await dbContext.SaveChangesAsync(CancellationToken.None);

            return Results.Problem(
                title: "Password reset email failed",
                detail: "Failed to deliver the password reset email via SMTP.",
                statusCode: StatusCodes.Status502BadGateway);
        }
#pragma warning restore CA1031

        return Results.NoContent();
    }

    private static async Task<IResult> DeleteUserAsync(
        Guid id,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        principal.TryGetUserId(out Guid currentAdminId);
        if (id == currentAdminId)
        {
            return Results.Problem(
                title: "Cannot delete own account",
                detail: "You cannot delete the currently signed-in administrator account.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        await using IDbContextTransaction? transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await AuthEndpoints.AcquireUserAdminLockAsync(dbContext, cancellationToken);

        User? target = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (target is null)
        {
            return Results.NotFound();
        }

        if (target.IsAdmin)
        {
            if (AuthEndpoints.IsConfiguredAdminEmail(configuration, target.Email))
            {
                return Results.Problem(
                    title: "Protected administrator",
                    detail: "This account is pinned as an administrator via the ADMIN_EMAIL environment variable.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            int adminCount = await dbContext.Users.CountAsync(u => u.IsAdmin, cancellationToken);
            if (adminCount <= 1)
            {
                return Results.Problem(
                    title: "Last administrator",
                    detail: "At least one administrator account must remain active.",
                    statusCode: StatusCodes.Status409Conflict);
            }
        }

        dbContext.Users.Remove(target);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> ListWorkersAsync(
        int? historyLimit,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        WorkerExecutionCoordinator coordinator,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        int limit = Math.Clamp(historyLimit ?? 15, 1, 50);
        IReadOnlyList<WorkerDescriptor> descriptors = coordinator.GetDescriptors();

        List<AdminWorkerStatusResponse> workers = new(descriptors.Count);
        foreach (WorkerDescriptor d in descriptors)
        {
            // Query per worker so high-frequency workers never evict slower workers' run history.
            List<WorkerRun> runs = await dbContext.WorkerRuns
                .AsNoTracking()
                .Include(r => r.TriggeredByUser)
                .Where(r => r.WorkerName == d.Name)
                .OrderByDescending(r => r.StartedAt)
                .Take(limit)
                .ToListAsync(cancellationToken);

            List<AdminWorkerRunResponse> recent = runs.Select(ToWorkerRunResponse).ToList();
            workers.Add(new AdminWorkerStatusResponse(
                d.Name,
                d.IsEnabled,
                d.IntervalMinutes,
                d.IsRunning,
                recent.FirstOrDefault(),
                recent));
        }

        return TypedResults.Ok(new AdminWorkersResponse(workers));
    }

    private static async Task<IResult> TriggerWorkerAsync(
        string workerName,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        WorkerExecutionCoordinator coordinator,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        principal.TryGetUserId(out Guid adminUserId);
        string normalizedName = workerName.Trim().ToLowerInvariant();
        WorkerExecutionOutcome outcome = await coordinator.RunAsync(
            normalizedName,
            WorkerTriggerSource.Manual,
            adminUserId,
            cancellationToken);

        if (outcome.Kind == WorkerExecutionResultKind.UnknownWorker)
        {
            return Results.NotFound();
        }

        if (outcome.Kind == WorkerExecutionResultKind.AlreadyRunning)
        {
            return Results.Problem(
                title: "Worker already running",
                detail: $"Worker '{normalizedName}' is currently executing. Wait for it to finish before triggering again.",
                statusCode: StatusCodes.Status409Conflict);
        }

        WorkerRun completed = outcome.Run!;
        string? adminEmail = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == adminUserId)
            .Select(u => u.Email)
            .FirstOrDefaultAsync(cancellationToken);

        return TypedResults.Ok(ToWorkerRunResponse(completed, adminEmail));
    }

    private static async Task<IResult> ListNotificationLogsAsync(
        string? status,
        NotificationChannelType? channel,
        string? search,
        int? page,
        int? pageSize,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        int safePage = Math.Max(1, page ?? 1);
        int safePageSize = Math.Clamp(pageSize ?? 25, 1, 100);

        IQueryable<NotificationLog> query = dbContext.NotificationLogs
            .AsNoTracking()
            .Include(l => l.User)
            .Include(l => l.Subscription)
            .Include(l => l.PaymentMethod);

        if (!string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
        {
            NotificationDeliveryStatus targetStatus =
                Enum.TryParse(status, ignoreCase: true, out NotificationDeliveryStatus parsed)
                    ? parsed
                    : NotificationDeliveryStatus.Failed;

            query = query.Where(l => l.Status == targetStatus);
        }

        if (channel.HasValue)
        {
            query = query.Where(l => l.ChannelType == channel.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            string normalizedSearch = search.Trim().ToLowerInvariant();
            if (dbContext.Database.IsRelational())
            {
                string escaped = normalizedSearch
                    .Replace("\\", "\\\\", StringComparison.Ordinal)
                    .Replace("%", "\\%", StringComparison.Ordinal)
                    .Replace("_", "\\_", StringComparison.Ordinal);
                query = query.Where(l => EF.Functions.Like(l.User.Email, $"%{escaped}%", "\\"));
            }
            else
            {
                query = query.Where(l => l.User.Email.Contains(normalizedSearch));
            }
        }

        int totalCount = await query.CountAsync(cancellationToken);
        int failedCount = await dbContext.NotificationLogs
            .AsNoTracking()
            .CountAsync(l => l.Status == NotificationDeliveryStatus.Failed, cancellationToken);

        List<AdminNotificationLogItemResponse> items = await query
            .OrderByDescending(l => l.SentAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(l => new AdminNotificationLogItemResponse(
                l.Id,
                l.UserId,
                l.User.Email,
                l.SubscriptionId,
                l.Subscription != null ? l.Subscription.Name : null,
                l.PaymentMethodId,
                l.PaymentMethod != null ? l.PaymentMethod.Name : null,
                l.ChannelType,
                l.NotificationKind,
                l.TargetDate,
                l.SentAt,
                l.Status,
                l.ErrorMessage))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new AdminNotificationLogsResponse(
            items,
            totalCount,
            failedCount,
            safePage,
            safePageSize));
    }

    private static async Task<IResult> PurgeFailedNotificationLogsAsync(
        int? olderThanDays,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(principal, dbContext, cancellationToken))
        {
            return Results.Forbid();
        }

        int days = Math.Clamp(olderThanDays ?? 30, 1, 3650);
        DateTimeOffset cutoff = timeProvider.GetUtcNow().AddDays(-days);

        int deletedCount;
        if (dbContext.Database.IsRelational())
        {
            deletedCount = await dbContext.NotificationLogs
                .Where(l => l.Status == NotificationDeliveryStatus.Failed && l.SentAt < cutoff)
                .ExecuteDeleteAsync(cancellationToken);
        }
        else
        {
            List<NotificationLog> toDelete = await dbContext.NotificationLogs
                .Where(l => l.Status == NotificationDeliveryStatus.Failed && l.SentAt < cutoff)
                .ToListAsync(cancellationToken);
            deletedCount = toDelete.Count;
            if (deletedCount > 0)
            {
                dbContext.NotificationLogs.RemoveRange(toDelete);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        return TypedResults.Ok(new AdminPurgeNotificationLogsResponse(deletedCount, days));
    }

    private static async Task<List<AdminUserSummaryResponse>> BuildUserSummariesAsync(
        RecuraDbContext dbContext,
        IConfiguration configuration,
        DateTimeOffset utcNow,
        Guid? userIdFilter,
        CancellationToken cancellationToken)
    {
        IQueryable<User> usersQuery = dbContext.Users.AsNoTracking();
        if (userIdFilter.HasValue)
        {
            usersQuery = usersQuery.Where(u => u.Id == userIdFilter.Value);
        }

        List<User> users = await usersQuery
            .OrderByDescending(u => u.IsAdmin)
            .ThenBy(u => u.CreatedAt)
            .ToListAsync(cancellationToken);

        if (users.Count == 0)
        {
            return [];
        }

        List<Guid> userIds = users.Select(u => u.Id).ToList();

        Dictionary<Guid, int> subCounts = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s => userIds.Contains(s.UserId) && s.DeletedAt == null &&
                        (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trial))
            .GroupBy(s => s.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, cancellationToken);

        Dictionary<Guid, int> channelCounts = await dbContext.NotificationChannels
            .AsNoTracking()
            .Where(c => userIds.Contains(c.UserId) && c.IsEnabled)
            .GroupBy(c => c.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, cancellationToken);

        Dictionary<Guid, int> sessionCounts = await dbContext.RefreshTokens
            .AsNoTracking()
            .Where(rt => userIds.Contains(rt.UserId) && rt.RevokedAt == null && rt.ExpiresAt > utcNow)
            .GroupBy(rt => rt.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, cancellationToken);

        Dictionary<Guid, int> apiTokenCounts = await dbContext.ApiTokens
            .AsNoTracking()
            .Where(t => userIds.Contains(t.UserId) && t.RevokedAt == null && (t.ExpiresAt == null || t.ExpiresAt > utcNow))
            .GroupBy(t => t.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, cancellationToken);

        var externalLogins = await dbContext.UserExternalLogins
            .AsNoTracking()
            .Where(l => userIds.Contains(l.UserId))
            .Select(l => new { l.UserId, l.Provider.DisplayName })
            .ToListAsync(cancellationToken);

        Dictionary<Guid, List<string>> oidcByUser = externalLogins
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.DisplayName).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToList());

        return users.Select(u => new AdminUserSummaryResponse(
            u.Id,
            u.Email,
            u.IsAdmin,
            AuthEndpoints.IsConfiguredAdminEmail(configuration, u.Email),
            !string.IsNullOrEmpty(u.PasswordHash),
            oidcByUser.TryGetValue(u.Id, out List<string>? providers) ? providers : [],
            u.BaseCurrency,
            u.Timezone,
            u.Locale,
            u.CreatedAt,
            u.UpdatedAt,
            subCounts.GetValueOrDefault(u.Id),
            channelCounts.GetValueOrDefault(u.Id),
            sessionCounts.GetValueOrDefault(u.Id),
            apiTokenCounts.GetValueOrDefault(u.Id))).ToList();
    }

    private static Task SendInviteEmailAsync(
        IEmailSender emailSender,
        IConfiguration configuration,
        User user,
        string rawToken,
        bool isInvite,
        CancellationToken cancellationToken)
    {
        string link = PasswordResetEndpoints.BuildResetLink(configuration, rawToken);
        bool polish = string.Equals(user.Locale, "pl", StringComparison.OrdinalIgnoreCase);

        string subject;
        string body;
        if (isInvite)
        {
            subject = polish ? "Recura — zaproszenie do konta" : "Recura — account invitation";
            body = polish
                ? $"Administrator utworzył dla Ciebie konto w Recura.\nAby ustawić hasło, otwórz link (ważny 24 godziny):\n{link}"
                : $"An administrator created a Recura account for you.\nOpen this link within 24 hours to set your password:\n{link}";
        }
        else
        {
            subject = polish ? "Recura — reset hasła" : "Recura — password reset";
            body = polish
                ? $"Administrator wysłał link do ustawienia nowego hasła (ważny 24 godziny):\n{link}"
                : $"An administrator sent you a link to set a new password (valid for 24 hours):\n{link}";
        }

        return emailSender.SendAsync(user.Email, subject, body, cancellationToken);
    }

    private static AdminWorkerRunResponse ToWorkerRunResponse(WorkerRun run) =>
        ToWorkerRunResponse(run, run.TriggeredByUser?.Email);

    private static AdminWorkerRunResponse ToWorkerRunResponse(WorkerRun run, string? triggeredByEmail)
    {
        IReadOnlyDictionary<string, int>? summary = null;
        if (!string.IsNullOrWhiteSpace(run.SummaryJson))
        {
            try
            {
                summary = JsonSerializer.Deserialize<Dictionary<string, int>>(run.SummaryJson, SummaryJsonOptions);
            }
            catch (JsonException)
            {
                summary = null;
            }
        }

        return new AdminWorkerRunResponse(
            run.Id,
            run.WorkerName,
            run.TriggerSource,
            run.Status,
            run.StartedAt,
            run.CompletedAt,
            run.DurationMs,
            summary,
            run.ErrorMessage,
            triggeredByEmail);
    }

    private static async Task<bool> IsActiveAdminAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken) =>
        principal.TryGetUserId(out Guid userId) &&
        await dbContext.Users.AnyAsync(u => u.Id == userId && u.IsAdmin, cancellationToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin email delivery failed for user {UserId}.")]
    private static partial void LogAdminEmailFailed(ILogger logger, Guid userId, Exception exception);
}
