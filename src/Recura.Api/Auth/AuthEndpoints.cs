using System.Globalization;
using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using Recura.Application.Auth;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Auth;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Auth;

public static class AuthEndpoints
{
    private const long MaxAuthBodyBytes = 64 * 1024;
    private const int MaxFailedLoginsPerAccount = 10;
    private static readonly TimeSpan LoginAccountWindow = TimeSpan.FromSeconds(60);
    private static readonly Lock LoginLimitLock = new();
    private const string DummyPasswordHash =
        "$argon2id$v=19$m=19456,t=3,p=1$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/auth")
            .WithTags("Auth");

        group.MapGet("/config", GetConfig)
            .WithName("GetAuthConfig")
            .WithSummary("Returns public authentication configuration flags.")
            .Produces<AuthConfigResponse>();

        group.MapPost("/register", RegisterAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(MaxAuthBodyBytes))
            .WithName("Register")
            .WithSummary("Creates a new user account and issues JWT and refresh tokens.")
            .Produces<AuthResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/login", LoginAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(MaxAuthBodyBytes))
            .WithName("Login")
            .WithSummary("Authenticates a user and issues JWT and refresh tokens.")
            .Produces<AuthResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/refresh", RefreshAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(MaxAuthBodyBytes))
            .WithName("RefreshToken")
            .WithSummary("Rotates a refresh token and issues a new token pair.")
            .Produces<AuthResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/logout", LogoutAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(MaxAuthBodyBytes))
            .WithName("Logout")
            .WithSummary("Revokes the supplied refresh token.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/me", GetMeAsync)
            .RequireAuthorization()
            .WithName("GetCurrentUser")
            .WithSummary("Returns the authenticated user's profile.")
            .Produces<UserProfileResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPut("/me", UpdateMeAsync)
            .RequireAuthorization("JwtOnly")
            .WithName("UpdateCurrentUser")
            .WithSummary("Updates the authenticated user's profile preferences.")
            .Produces<UserProfileResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return apiV1;
    }

    private static Microsoft.AspNetCore.Http.HttpResults.Ok<AuthConfigResponse> GetConfig(
        IConfiguration configuration,
        IEmailSender emailSender)
    {
        bool allowRegistration = configuration.GetValue("ALLOW_REGISTRATION", true);
        return TypedResults.Ok(new AuthConfigResponse(
            allowRegistration,
            PasswordResetEndpoints.IsEnabled(configuration, emailSender)));
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        IValidator<RegisterRequest> validator,
        RecuraDbContext dbContext,
        IPasswordHasher passwordHasher,
        JwtTokenService tokenService,
        TimeProvider timeProvider,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("ALLOW_REGISTRATION", true))
        {
            return Results.Problem(
                title: "Registration disabled",
                detail: "Open registration is disabled on this instance.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        string email = NormalizeEmail(request.Email);
        string passwordHash = passwordHasher.Hash(request.Password);
        DateTimeOffset utcNow = timeProvider.GetUtcNow();

        await using IDbContextTransaction? transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await AcquireUserAdminLockAsync(dbContext, cancellationToken);

        bool exists = await dbContext.Users
            .AnyAsync(u => u.Email == email, cancellationToken);

        if (exists)
        {
            return Results.Problem(
                title: "Email already registered",
                detail: "An account with this email address already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        bool isFirstUser = !await dbContext.Users.AnyAsync(cancellationToken);
        bool matchesAdminEmail = IsConfiguredAdminEmail(configuration, email);
        User user = new()
        {
            Email = email,
            PasswordHash = passwordHash,
            IsAdmin = isFirstUser || matchesAdminEmail,
            CreatedAt = utcNow,
            UpdatedAt = utcNow,
        };

        AuthResponse response = IssueTokens(user, request.DeviceName, dbContext, tokenService, utcNow);
        dbContext.Users.Add(user);
        dbContext.Categories.AddRange(DefaultCategories.CreateForUser(user.Id, utcNow));
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Problem(
                title: "Email already registered",
                detail: "An account with this email address already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created("/api/v1/auth/me", response);
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        IValidator<LoginRequest> validator,
        HttpContext httpContext,
        RecuraDbContext dbContext,
        IPasswordHasher passwordHasher,
        JwtTokenService tokenService,
        IMemoryCache cache,
        TimeProvider timeProvider,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        string email = NormalizeEmail(request.Email);
        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        string limitKey = $"login:fail:{JwtTokenService.HashRefreshToken(email)}";
        if (IsAccountRateLimited(cache, limitKey, utcNow, out int retryAfterSeconds))
        {
            httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            return Results.Problem(
                title: "Too many login attempts",
                detail: "Too many failed login attempts for this account. Please try again later.",
                statusCode: StatusCodes.Status429TooManyRequests);
        }

        User? user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

        if (user is null || string.IsNullOrEmpty(user.PasswordHash))
        {
            // Equalize Argon2id work to prevent account-existence timing side channel.
            _ = passwordHasher.Verify(request.Password, DummyPasswordHash);
            RecordFailedLogin(cache, limitKey, utcNow);
            return Results.Problem(
                title: "Invalid credentials",
                detail: "Email or password is incorrect.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            RecordFailedLogin(cache, limitKey, utcNow);
            return Results.Problem(
                title: "Invalid credentials",
                detail: "Email or password is incorrect.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        ClearFailedLogins(cache, limitKey);
        if (!user.IsAdmin && IsConfiguredAdminEmail(configuration, user.Email))
        {
            user.IsAdmin = true;
            user.UpdatedAt = utcNow;
        }

        AuthResponse response = IssueTokens(user, request.DeviceName, dbContext, tokenService, utcNow);
        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(response);
    }

    private static async Task<IResult> RefreshAsync(
        RefreshRequest request,
        IValidator<RefreshRequest> validator,
        RecuraDbContext dbContext,
        JwtTokenService tokenService,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        string tokenHash = JwtTokenService.HashRefreshToken(request.RefreshToken);
        DateTimeOffset utcNow = timeProvider.GetUtcNow();

        if (dbContext.Database.IsRelational())
        {
            await using IDbContextTransaction transaction =
                await dbContext.Database.BeginTransactionAsync(cancellationToken);

            RefreshToken? existingRel = await dbContext.RefreshTokens
                .Include(rt => rt.User)
                .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, cancellationToken);

            if (existingRel is null || existingRel.ExpiresAt <= utcNow)
            {
                return InvalidRefreshToken();
            }

            if (existingRel.RevokedAt is not null)
            {
                await RevokeAllActiveTokensAsync(dbContext, existingRel.UserId, utcNow, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return InvalidRefreshToken();
            }

            int updated = await dbContext.RefreshTokens
                .Where(rt => rt.Id == existingRel.Id && rt.RevokedAt == null && rt.ExpiresAt > utcNow)
                .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, utcNow), cancellationToken);

            if (updated != 1)
            {
                await RevokeAllActiveTokensAsync(dbContext, existingRel.UserId, utcNow, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return InvalidRefreshToken();
            }

            AuthResponse relResponse = IssueTokens(
                existingRel.User,
                request.DeviceName ?? existingRel.DeviceName,
                dbContext,
                tokenService,
                utcNow);

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return TypedResults.Ok(relResponse);
        }

        RefreshToken? existing = await dbContext.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, cancellationToken);

        if (existing is null)
        {
            return InvalidRefreshToken();
        }

        if (existing.RevokedAt is not null)
        {
            // Reuse of a rotated/revoked token indicates potential compromise: revoke all active sessions.
            List<RefreshToken> activeTokens = await dbContext.RefreshTokens
                .Where(rt => rt.UserId == existing.UserId && rt.RevokedAt == null && rt.ExpiresAt > utcNow)
                .ToListAsync(cancellationToken);

            foreach (RefreshToken token in activeTokens)
            {
                token.RevokedAt = utcNow;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return InvalidRefreshToken();
        }

        if (existing.ExpiresAt <= utcNow)
        {
            return InvalidRefreshToken();
        }

        existing.RevokedAt = utcNow;
        AuthResponse response = IssueTokens(
            existing.User,
            request.DeviceName ?? existing.DeviceName,
            dbContext,
            tokenService,
            utcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(response);
    }

    private static async Task<IResult> LogoutAsync(
        LogoutRequest request,
        IValidator<LogoutRequest> validator,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        string tokenHash = JwtTokenService.HashRefreshToken(request.RefreshToken);
        RefreshToken? existing = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, cancellationToken);

        if (existing is not null && existing.RevokedAt is null)
        {
            existing.RevokedAt = timeProvider.GetUtcNow();
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetMeAsync(
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!principal.TryGetUserId(out Guid userId))
        {
            return Results.Unauthorized();
        }

        User? user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        return user is null
            ? Results.Unauthorized()
            : TypedResults.Ok(ToProfileResponse(user));
    }

    private static async Task<IResult> UpdateMeAsync(
        UpdateProfileRequest request,
        IValidator<UpdateProfileRequest> validator,
        ClaimsPrincipal principal,
        RecuraDbContext dbContext,
        TimeProvider timeProvider,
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

        User? user = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return Results.Unauthorized();
        }

        user.BaseCurrency = request.BaseCurrency.Trim().ToUpperInvariant();
        user.Timezone = request.Timezone.Trim();
        user.Locale = request.Locale.Trim().ToLowerInvariant();
        user.NotifyTimeLocal = request.NotifyTimeLocal;
        user.UpdatedAt = timeProvider.GetUtcNow();

        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToProfileResponse(user));
    }

    internal static AuthResponse IssueTokens(
        User user,
        string? deviceName,
        RecuraDbContext dbContext,
        JwtTokenService tokenService,
        DateTimeOffset utcNow)
    {
        IssuedAccessToken accessToken = tokenService.CreateAccessToken(user, utcNow);
        IssuedRefreshToken refreshToken = tokenService.CreateRefreshToken(utcNow);

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshToken.TokenHash,
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName.Trim(),
            ExpiresAt = refreshToken.ExpiresAt,
            CreatedAt = utcNow,
        });

        return new AuthResponse(
            accessToken.Token,
            accessToken.ExpiresAt,
            refreshToken.RawToken,
            refreshToken.ExpiresAt,
            ToProfileResponse(user));
    }

    internal static UserProfileResponse ToProfileResponse(User user) =>
        new(
            user.Id,
            user.Email,
            user.BaseCurrency,
            user.Timezone,
            user.Locale,
            user.NotifyTimeLocal,
            user.CreatedAt,
            user.UpdatedAt,
            user.IsAdmin);

    internal static bool IsConfiguredAdminEmail(IConfiguration configuration, string normalizedEmail)
    {
        string? configured = configuration["ADMIN_EMAIL"];
        return !string.IsNullOrWhiteSpace(configured) &&
               string.Equals(configured.Trim(), normalizedEmail, StringComparison.OrdinalIgnoreCase);
    }

    internal static Task AcquireUserAdminLockAsync(RecuraDbContext dbContext, CancellationToken cancellationToken) =>
        dbContext.Database.IsNpgsql()
            ? dbContext.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(724091001)",
                cancellationToken)
            : Task.CompletedTask;

    private static bool IsAccountRateLimited(
        IMemoryCache cache,
        string key,
        DateTimeOffset utcNow,
        out int retryAfterSeconds)
    {
        lock (LoginLimitLock)
        {
            if (cache.TryGetValue(key, out FailedLoginWindow? entry) &&
                entry is not null &&
                entry.WindowEndsAt > utcNow &&
                entry.Count >= MaxFailedLoginsPerAccount)
            {
                retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((entry.WindowEndsAt - utcNow).TotalSeconds));
                return true;
            }
        }

        retryAfterSeconds = 0;
        return false;
    }

    private static void RecordFailedLogin(IMemoryCache cache, string key, DateTimeOffset utcNow)
    {
        lock (LoginLimitLock)
        {
            FailedLoginWindow updated = cache.TryGetValue(key, out FailedLoginWindow? existing) &&
                                        existing is not null &&
                                        existing.WindowEndsAt > utcNow
                ? existing with { Count = existing.Count + 1 }
                : new FailedLoginWindow(1, utcNow.Add(LoginAccountWindow));

            TimeSpan ttl = updated.WindowEndsAt - utcNow;
            if (ttl > TimeSpan.Zero)
            {
                cache.Set(key, updated, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl, Size = 1 });
            }
        }
    }

    private static void ClearFailedLogins(IMemoryCache cache, string key)
    {
        lock (LoginLimitLock)
        {
            cache.Remove(key);
        }
    }

    private sealed record FailedLoginWindow(int Count, DateTimeOffset WindowEndsAt);

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static Task<int> RevokeAllActiveTokensAsync(
        RecuraDbContext dbContext,
        Guid userId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken) =>
        dbContext.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAt == null && rt.ExpiresAt > utcNow)
            .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, utcNow), cancellationToken);

    private static IResult InvalidRefreshToken() =>
        Results.Problem(
            title: "Invalid refresh token",
            detail: "The refresh token is invalid, expired, or has been revoked.",
            statusCode: StatusCodes.Status401Unauthorized);
}
