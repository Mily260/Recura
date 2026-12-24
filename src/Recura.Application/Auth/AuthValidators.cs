using FluentValidation;

namespace Recura.Application.Auth;

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(255);

        RuleFor(x => x.Password)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(128);

        RuleFor(x => x.DeviceName)
            .MaximumLength(100)
            .When(x => x.DeviceName is not null);
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(255);

        RuleFor(x => x.Password)
            .NotEmpty()
            .MaximumLength(128);
    }
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(255);
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Token)
            .NotEmpty()
            .MaximumLength(256);

        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(128);
    }
}

public sealed class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty()
            .MaximumLength(256);

        RuleFor(x => x.DeviceName)
            .MaximumLength(100)
            .When(x => x.DeviceName is not null);
    }
}

public sealed class LogoutRequestValidator : AbstractValidator<LogoutRequest>
{
    public LogoutRequestValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty()
            .MaximumLength(256);
    }
}

public sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    private static readonly string[] AllowedLocales = ["en", "pl"];

    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.BaseCurrency)
            .NotEmpty()
            .Must(IsValidCurrencyCode)
            .WithMessage("Base currency must be a 3-letter ISO 4217 code.");

        RuleFor(x => x.Timezone)
            .NotEmpty()
            .MaximumLength(64)
            .Must(IsValidTimezone)
            .WithMessage("Timezone must be a valid IANA or system timezone identifier.");

        RuleFor(x => x.Locale)
            .NotEmpty()
            .Must(IsSupportedLocale)
            .WithMessage("Locale must be one of: en, pl.");
    }

    private static bool IsValidCurrencyCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string trimmed = value.Trim();
        return trimmed.Length == 3 && trimmed.All(char.IsAsciiLetter);
    }

    private static bool IsValidTimezone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(value.Trim(), out _);
    }

    private static bool IsSupportedLocale(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string trimmed = value.Trim();
        return AllowedLocales.Contains(trimmed, StringComparer.OrdinalIgnoreCase);
    }
}
