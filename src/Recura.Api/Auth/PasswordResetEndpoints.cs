using System.Security.Cryptography;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Recura.Application.Auth;
using Recura.Domain.Users;
using Recura.Infrastructure.Auth;
using Recura.Infrastructure.Notifications;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Auth;

public static partial class PasswordResetEndpoints
{
    private const long MaxBodyBytes = 64 * 1024;
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(1);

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
        IConfiguration configuration,
        TimeProvider timeProvider,
        ILogger<ForgotPasswordRequest> logger,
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
        User? user = await dbContext.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null)
        {
            return Results.Accepted();
        }

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        string rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

        // Only the latest link stays valid.
        List<PasswordResetToken> previous = await dbContext.PasswordResetTokens
            .Where(t => t.UserId == user.Id && t.UsedAt == null)
            .ToListAsync(cancellationToken);
        foreach (PasswordResetToken old in previous)
        {
            old.UsedAt = utcNow;
        }

        dbContext.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = JwtTokenService.HashRefreshToken(rawToken),
            ExpiresAt = utcNow.Add(TokenLifetime),
            CreatedAt = utcNow,
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        string link = $"{configuration["PUBLIC_BASE_URL"]!.TrimEnd('/')}/?reset_token={rawToken}";
        bool polish = string.Equals(user.Locale, "pl", StringComparison.OrdinalIgnoreCase);
        string subject = polish ? "Recura — reset hasła" : "Recura — password reset";
        string body = polish
            ? $"Aby ustawić nowe hasło, otwórz link (ważny 1 godzinę):\n{link}\n\nJeśli to nie Ty, zignoruj tę wiadomość."
            : $"To set a new password, open this link (valid for 1 hour):\n{link}\n\nIf this wasn't you, ignore this message.";

        try
        {
            await emailSender.SendAsync(user.Email, subject, body, cancellationToken);
        }
#pragma warning disable CA1031 // Delivery failure must not reveal whether the account exists.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogResetEmailFailed(logger, ex);
        }
#pragma warning restore CA1031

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

        PasswordResetToken? token = await dbContext.PasswordResetTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
        if (token is null || token.UsedAt is not null || token.ExpiresAt <= utcNow)
        {
            return InvalidToken();
        }

        // Atomic single-use claim: only one concurrent request can flip UsedAt.
        if (!await TryClaimAsync(dbContext, token.Id, utcNow, cancellationToken))
        {
            return InvalidToken();
        }

        User user = await dbContext.Users.SingleAsync(u => u.Id == token.UserId, cancellationToken);
        user.PasswordHash = passwordHasher.Hash(request.NewPassword);
        user.UpdatedAt = utcNow;

        List<RefreshToken> active = await dbContext.RefreshTokens
            .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null && rt.ExpiresAt > utcNow)
            .ToListAsync(cancellationToken);
        foreach (RefreshToken refreshToken in active)
        {
            refreshToken.RevokedAt = utcNow;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<bool> TryClaimAsync(
        RecuraDbContext dbContext,
        Guid tokenId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.IsRelational())
        {
            return await dbContext.PasswordResetTokens
                .Where(t => t.Id == tokenId && t.UsedAt == null && t.ExpiresAt > utcNow)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, utcNow), cancellationToken) == 1;
        }

        // The in-memory provider (tests) has no ExecuteUpdate; it is single-process so a tracked update is enough.
        PasswordResetToken tracked = await dbContext.PasswordResetTokens.SingleAsync(t => t.Id == tokenId, cancellationToken);
        if (tracked.UsedAt is not null || tracked.ExpiresAt <= utcNow)
        {
            return false;
        }

        tracked.UsedAt = utcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static IResult InvalidToken() =>
        Results.Problem(
            title: "Invalid reset token",
            detail: "The password reset link is invalid, expired, or has already been used.",
            statusCode: StatusCodes.Status400BadRequest);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Password reset e-mail delivery failed.")]
    private static partial void LogResetEmailFailed(ILogger logger, Exception exception);
}
