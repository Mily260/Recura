using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Recura.Application.Auth;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Infrastructure.Persistence;

namespace Recura.Api.Auth;

public static partial class OidcAuthEndpoints
{
    private const long MaxBodyBytes = 64 * 1024;
    private const string MobileCallbackBase = "recura://auth/callback";
    private const string StateCookieName = "recura_oidc_state";
    private const string StateCookiePath = "/api/v1/auth/oidc";

    public static RouteGroupBuilder MapOidcAuthEndpoints(this RouteGroupBuilder apiV1)
    {
        ArgumentNullException.ThrowIfNull(apiV1);

        RouteGroupBuilder group = apiV1.MapGroup("/auth/oidc").WithTags("Auth");

        group.MapGet("/providers", ListPublicProvidersAsync)
            .AllowAnonymous()
            .WithName("ListPublicOidcProviders")
            .WithSummary("Lists enabled OIDC providers available on the sign-in screen.")
            .Produces<PublicOidcProviderResponse[]>();

        group.MapGet("/{slug}/login", StartLoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("StartOidcLogin")
            .WithSummary("Starts an OIDC Authorization Code + PKCE sign-in flow.")
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{slug}/callback", CallbackAsync)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("OidcCallback")
            .WithSummary("Handles the OIDC provider callback and redirects to the SPA with a short-lived exchange code.")
            .Produces(StatusCodes.Status302Found);

        group.MapPost("/exchange", ExchangeAsync)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .WithName("ExchangeOidcCode")
            .WithSummary("Exchanges a one-time OIDC callback code for JWT and refresh tokens.")
            .Produces<AuthResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return apiV1;
    }

    private static async Task<IResult> ListPublicProvidersAsync(
        RecuraDbContext dbContext,
        CancellationToken cancellationToken)
    {
        List<PublicOidcProviderResponse> providers = await dbContext.OidcProviders
            .AsNoTracking()
            .Where(p => p.IsEnabled)
            .OrderBy(p => p.DisplayName)
            .Select(p => new PublicOidcProviderResponse(p.Id, p.Slug, p.DisplayName))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(providers);
    }

    private static async Task<IResult> StartLoginAsync(
        string slug,
        string? client,
        HttpContext httpContext,
        RecuraDbContext dbContext,
        OidcFlowService oidcFlow,
        IConfiguration configuration,
        ILogger<OidcFlowService> logger,
        CancellationToken cancellationToken)
    {
        bool isMobile = string.Equals(client, "mobile", StringComparison.OrdinalIgnoreCase);
        string normalizedSlug = slug.Trim().ToLowerInvariant();
        OidcProvider? provider = await dbContext.OidcProviders
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Slug == normalizedSlug && p.IsEnabled, cancellationToken);

        if (provider is null)
        {
            return Results.NotFound();
        }

        string callbackUrl = BuildCallbackUrl(configuration, httpContext.Request, provider.Slug);
        try
        {
            OidcAuthorizeRequest authorize = await oidcFlow.BuildAuthorizeUrlAsync(provider, callbackUrl, cancellationToken, isMobile);
            if (!isMobile)
            {
                httpContext.Response.Cookies.Append(StateCookieName, authorize.State, new CookieOptions
                {
                    HttpOnly = true,
                    SameSite = SameSiteMode.Lax,
                    Secure = httpContext.Request.IsHttps,
                    Path = StateCookiePath,
                    MaxAge = TimeSpan.FromMinutes(10),
                });
            }

            return Results.Redirect(authorize.AuthorizeUrl);
        }
#pragma warning disable CA1031 // Provider discovery failure redirects back cleanly to the client.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogOidcStartFailed(logger, provider.Slug, ex);
            return Results.Redirect(BuildClientRedirect(isMobile, "oidc_error=provider_error"));
        }
#pragma warning restore CA1031
    }

    private static async Task<IResult> CallbackAsync(
        string slug,
        string? code,
        string? state,
        string? error,
        HttpContext httpContext,
        RecuraDbContext dbContext,
        OidcFlowService oidcFlow,
        IConfiguration configuration,
        TimeProvider timeProvider,
        ILogger<OidcFlowService> logger,
        CancellationToken cancellationToken)
    {
        string? stateCookie = httpContext.Request.Cookies[StateCookieName];
        bool cookieMatchesState = !string.IsNullOrWhiteSpace(state) && StateCookieMatches(stateCookie, state);
        if (stateCookie is not null)
        {
            httpContext.Response.Cookies.Delete(StateCookieName, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = httpContext.Request.IsHttps,
                Path = StateCookiePath,
            });
        }

        if (!string.IsNullOrWhiteSpace(error))
        {
            if (!string.IsNullOrWhiteSpace(state) &&
                oidcFlow.TryConsumeState(state, p => p.IsMobile || cookieMatchesState, out OidcPendingState? errorPending) &&
                errorPending is not null)
            {
                return Results.Redirect(BuildClientRedirect(errorPending.IsMobile, "oidc_error=denied"));
            }

            return Results.Redirect("/?oidc_error=invalid_state");
        }

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state) ||
            !oidcFlow.TryConsumeState(state, p => p.IsMobile || cookieMatchesState, out OidcPendingState? pending) ||
            pending is null)
        {
            return Results.Redirect("/?oidc_error=invalid_state");
        }

        bool isMobile = pending.IsMobile;
        string normalizedSlug = slug.Trim().ToLowerInvariant();
        OidcProvider? provider = await dbContext.OidcProviders
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == pending.ProviderId && p.Slug == normalizedSlug && p.IsEnabled, cancellationToken);

        if (provider is null)
        {
            return Results.Redirect(BuildClientRedirect(isMobile, "oidc_error=provider_unavailable"));
        }

        OidcValidatedIdentity identity;
        try
        {
            identity = await oidcFlow.ExchangeCodeAndValidateIdTokenAsync(provider, pending, code, cancellationToken);
        }
#pragma warning disable CA1031 // Invalid/failed token exchange returns a generic client error code.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogOidcCallbackFailed(logger, provider.Slug, ex);
            return Results.Redirect(BuildClientRedirect(isMobile, "oidc_error=token_exchange_failed"));
        }
#pragma warning restore CA1031

        DateTimeOffset utcNow = timeProvider.GetUtcNow();
        UserExternalLogin? existingLink = await dbContext.UserExternalLogins
            .Include(l => l.User)
            .FirstOrDefaultAsync(l => l.ProviderId == provider.Id && l.Subject == identity.Subject, cancellationToken);

        User user;
        if (existingLink is not null)
        {
            user = existingLink.User;
            if (!user.IsAdmin && AuthEndpoints.IsConfiguredAdminEmail(configuration, user.Email))
            {
                user.IsAdmin = true;
                user.UpdatedAt = utcNow;
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(identity.Email))
            {
                return Results.Redirect(BuildClientRedirect(isMobile, "oidc_error=email_missing"));
            }

            if (!identity.EmailVerified)
            {
                return Results.Redirect(BuildClientRedirect(isMobile, "oidc_error=email_unverified"));
            }

            await using IDbContextTransaction? transaction = dbContext.Database.IsRelational()
                ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;
            await AuthEndpoints.AcquireUserAdminLockAsync(dbContext, cancellationToken);

            User? byEmail = await dbContext.Users
                .FirstOrDefaultAsync(u => u.Email == identity.Email, cancellationToken);

            try
            {
                if (byEmail is not null)
                {
                    user = byEmail;
                    if (!user.IsAdmin && AuthEndpoints.IsConfiguredAdminEmail(configuration, user.Email))
                    {
                        user.IsAdmin = true;
                        user.UpdatedAt = utcNow;
                    }

                    dbContext.UserExternalLogins.Add(new UserExternalLogin
                    {
                        UserId = user.Id,
                        ProviderId = provider.Id,
                        Subject = identity.Subject,
                        Email = identity.Email,
                        CreatedAt = utcNow,
                    });
                    await dbContext.SaveChangesAsync(cancellationToken);
                }
                else
                {
                    if (!provider.AutoRegister)
                    {
                        return Results.Redirect(BuildClientRedirect(isMobile, "oidc_error=registration_disabled"));
                    }

                    bool isFirstUser = !await dbContext.Users.AnyAsync(cancellationToken);
                    user = new User
                    {
                        Email = identity.Email,
                        PasswordHash = null,
                        IsAdmin = isFirstUser || AuthEndpoints.IsConfiguredAdminEmail(configuration, identity.Email),
                        CreatedAt = utcNow,
                        UpdatedAt = utcNow,
                    };
                    dbContext.Users.Add(user);
                    dbContext.Categories.AddRange(DefaultCategories.CreateForUser(user.Id, utcNow));
                    dbContext.UserExternalLogins.Add(new UserExternalLogin
                    {
                        UserId = user.Id,
                        ProviderId = provider.Id,
                        Subject = identity.Subject,
                        Email = identity.Email,
                        CreatedAt = utcNow,
                    });
                    await dbContext.SaveChangesAsync(cancellationToken);
                }

                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                return Results.Redirect(BuildClientRedirect(isMobile, "oidc_error=account_conflict"));
            }
        }

        string exchangeCode = oidcFlow.IssueExchangeCode(user.Id);
        return Results.Redirect(BuildClientRedirect(isMobile, $"oidc_code={Uri.EscapeDataString(exchangeCode)}"));
    }

    private static async Task<IResult> ExchangeAsync(
        OidcExchangeRequest request,
        IValidator<OidcExchangeRequest> validator,
        RecuraDbContext dbContext,
        OidcFlowService oidcFlow,
        JwtTokenService tokenService,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ValidationResult validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return Results.ValidationProblem(validation.ToDictionary());
        }

        if (!oidcFlow.TryConsumeExchangeCode(request.Code, out Guid userId))
        {
            return Results.Problem(
                title: "Invalid OIDC exchange code",
                detail: "The sign-in code is invalid or has expired.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        User? user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        AuthResponse response = AuthEndpoints.IssueTokens(
            user, request.DeviceName, dbContext, tokenService, timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(response);
    }

    private static bool StateCookieMatches(string? cookieValue, string state)
    {
        if (string.IsNullOrEmpty(cookieValue))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(cookieValue),
            Encoding.UTF8.GetBytes(state));
    }

    private static string BuildClientRedirect(bool isMobile, string query) =>
        isMobile ? $"{MobileCallbackBase}?{query}" : $"/?{query}";

    private static string BuildCallbackUrl(IConfiguration configuration, HttpRequest request, string slug)
    {
        string? publicBase = configuration["PUBLIC_BASE_URL"]?.TrimEnd('/');
        string origin = !string.IsNullOrWhiteSpace(publicBase)
            ? publicBase
            : $"{request.Scheme}://{request.Host}";
        return $"{origin}/api/v1/auth/oidc/{slug}/callback";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "OIDC sign-in start failed for provider {Slug}.")]
    private static partial void LogOidcStartFailed(ILogger logger, string slug, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "OIDC callback failed for provider {Slug}.")]
    private static partial void LogOidcCallbackFailed(ILogger logger, string slug, Exception exception);
}
