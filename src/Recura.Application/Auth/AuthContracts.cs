namespace Recura.Application.Auth;

public sealed record AuthConfigResponse(bool AllowRegistration, bool PasswordResetEnabled = false);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(string Token, string NewPassword);

public sealed record RegisterRequest(string Email, string Password, string? DeviceName = null);

public sealed record LoginRequest(string Email, string Password, string? DeviceName = null);

public sealed record RefreshRequest(string RefreshToken, string? DeviceName = null);

public sealed record LogoutRequest(string RefreshToken);

public sealed record UpdateProfileRequest(
    string BaseCurrency,
    string Timezone,
    string Locale,
    TimeOnly NotifyTimeLocal);

public sealed record UserProfileResponse(
    Guid Id,
    string Email,
    string BaseCurrency,
    string Timezone,
    string Locale,
    TimeOnly NotifyTimeLocal,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool IsAdmin = false);

public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    UserProfileResponse User);
