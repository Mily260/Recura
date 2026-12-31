using System.Security.Cryptography;
using System.Threading.Channels;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Recura.Application.Auth;
using Recura.Domain.Users;
using Recura.Infrastructure.Auth;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Auth;

public sealed record PasswordResetEmailItem(string Recipient, string Subject, string Body);

public sealed partial class PasswordResetEmailDispatcher(
    IEmailSender emailSender,
    ILogger<PasswordResetEmailDispatcher> logger) : BackgroundService
{
    private readonly Channel<PasswordResetEmailItem> _channel = Channel.CreateBounded<PasswordResetEmailItem>(
        new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        });

    public bool TryEnqueue(PasswordResetEmailItem item) => _channel.Writer.TryWrite(item);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (PasswordResetEmailItem item in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await emailSender.SendAsync(item.Recipient, item.Subject, item.Body, stoppingToken);
            }
#pragma warning disable CA1031 // Delivery failure must never crash the dispatcher or reveal account existence.
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogResetEmailFailed(logger, ex);
            }
#pragma warning restore CA1031
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Password reset e-mail delivery failed.")]
    private static partial void LogResetEmailFailed(ILogger logger, Exception exception);
}

public static class PasswordResetEndpoints
{
    private const long MaxBodyBytes = 64 * 1024;
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan ResetCooldown = TimeSpan.FromSeconds(60);

    public static RouteGroupBuilder MapPasswordResetEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/forgot-password", ForgotPasswordAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .WithName("ForgotPassword")
            .WithSummary("Sends a one-time password reset link by e-mail. Always returns 202 to avoid account enumeration.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/reset-password", ResetPasswordAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .WithName("ResetPassword")
            .WithSummary("Sets a new password using a one-time reset token and revokes all refresh tokens.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        return apiV1;
    }

    // The link base comes from configuration (never from the Host header) to prevent reset-link poisoning.
    public static bool IsEnabled(IConfiguration configuration, IEmailSender emailSender) =>
        emailSender.IsConfigured && !string.IsNullOrWhiteSpace(configuration["PUBLIC_BASE_URL"]);

    private static async Task<IResult> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        IValidator<ForgotPasswordRequest> validator,
        RecuraDbContext dbContext,
        IEmailSender emailSender,
        PasswordResetEmailDispatcher emailDispatcher,
        IConfiguration configuration,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!IsEnabled(configuration, emailSender))
        {
            return Results.Problem(
                title: "Password reset unavailable",
                detail: "Password reset requires SMTP and PUBLIC_BASE_URL to be configured.",
                statusCode: StatusCodes.Status404NotFound);
        }

        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        string email = request.Email.Trim().ToLowerInvariant();
        User? user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null)
        {
            return Results.Accepted();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        DateTimeOffset cooldownCutoff = utcNow.Subtract(ResetCooldown);
        bool recentlyIssued = await dbContext.PasswordResetTokens
            .AsNoTracking()
            .AnyAsync(
                t => t.UserId == user.Id && t.UsedAt == null && t.ExpiresAt > utcNow && t.CreatedAt > cooldownCutoff,
                cancellationToken);
        if (recentlyIssued)
        {
            return Results.Accepted();
        }

        (string rawToken, _) = await ReplaceResetTokenAsync(dbContext, user.Id, TokenLifetime, utcNow, cancellationToken);

        string link = BuildResetLink(configuration, rawToken);
        bool polish = string.Equals(user.Locale, "pl", StringComparison.OrdinalIgnoreCase);
        string subject = polish ? "Recura — reset hasła" : "Recura — password reset";
        string body = polish
            ? $"Aby ustawić nowe hasło, otwórz link (ważny 1 godzinę):\n{link}\n\nJeśli to nie Ty, zignoruj tę wiadomość."
            : $"To set a new password, open this link (valid for 1 hour):\n{link}\n\nIf this wasn't you, ignore this message.";

        // Dispatch asynchronously so SMTP latency never reveals whether the email exists.
        _ = emailDispatcher.TryEnqueue(new PasswordResetEmailItem(user.Email, subject, body));

        return Results.Accepted();
    }

    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordRequest request,
        IValidator<ResetPasswordRequest> validator,
        RecuraDbContext dbContext,
        IPasswordHasher passwordHasher,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        string tokenHash = JwtTokenService.HashRefreshToken(request.Token);
        DateTimeOffset utcNow = timeProvider.GetUtcNow();

        await using IDbContextTransaction? transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        PasswordResetToken? token = await dbContext.PasswordResetTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
        if (token is null || token.UsedAt is not null || token.ExpiresAt <= utcNow)
        {
            return InvalidToken();
        }

        // Hash before claiming the token so CPU work finishes before holding row locks or modifying state.
        string newPasswordHash = passwordHasher.Hash(request.NewPassword);

        if (dbContext.Database.IsRelational())
        {
            // Atomic single-use claim inside the transaction: only one concurrent request can flip UsedAt,
            // and any failure saving the password or revocations rolls the claim back.
            int claimed = await dbContext.PasswordResetTokens
                .Where(t => t.Id == token.Id && t.UsedAt == null && t.ExpiresAt > utcNow)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, utcNow), cancellationToken);
            if (claimed != 1)
            {
                return InvalidToken();
            }
        }
        else
        {
            PasswordResetToken tracked = await dbContext.PasswordResetTokens.SingleAsync(t => t.Id == token.Id, cancellationToken);
            if (tracked.UsedAt is not null || tracked.ExpiresAt <= utcNow)
            {
                return InvalidToken();
            }

            tracked.UsedAt = utcNow;
        }

        User user = await dbContext.Users.SingleAsync(u => u.Id == token.UserId, cancellationToken);
        user.PasswordHash = newPasswordHash;
        user.UpdatedAt = utcNow;

        List<RefreshToken> activeRefreshTokens = await dbContext.RefreshTokens
            .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null && rt.ExpiresAt > utcNow)
            .ToListAsync(cancellationToken);
        foreach (RefreshToken refreshToken in activeRefreshTokens)
        {
            refreshToken.RevokedAt = utcNow;
        }

        List<ApiToken> activeApiTokens = await dbContext.ApiTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null && (t.ExpiresAt == null || t.ExpiresAt > utcNow))
            .ToListAsync(cancellationToken);
        foreach (ApiToken apiToken in activeApiTokens)
        {
            apiToken.RevokedAt = utcNow;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return Results.NoContent();
    }

    internal static async Task<(string RawToken, PasswordResetToken Entity)> ReplaceResetTokenAsync(
        RecuraDbContext dbContext,
        Guid userId,
        TimeSpan lifetime,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        string rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

        // Only the latest link stays valid.
        List<PasswordResetToken> previous = await dbContext.PasswordResetTokens
            .Where(t => t.UserId == userId && t.UsedAt == null)
            .ToListAsync(cancellationToken);
        foreach (PasswordResetToken old in previous)
        {
            old.UsedAt = utcNow;
        }

        PasswordResetToken resetToken = new()
        {
            UserId = userId,
            TokenHash = JwtTokenService.HashRefreshToken(rawToken),
            ExpiresAt = utcNow.Add(lifetime),
            CreatedAt = utcNow,
        };
        dbContext.PasswordResetTokens.Add(resetToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return (rawToken, resetToken);
    }

    // Use a URL fragment so the secret reset token is never sent in HTTP requests or proxy access logs.
    internal static string BuildResetLink(IConfiguration configuration, string rawToken) =>
        $"{configuration["PUBLIC_BASE_URL"]!.TrimEnd('/')}/#reset_token={rawToken}";

    private static IResult InvalidToken() =>
        Results.Problem(
            title: "Invalid reset token",
            detail: "The password reset link is invalid, expired, or has already been used.",
            statusCode: StatusCodes.Status400BadRequest);
}
