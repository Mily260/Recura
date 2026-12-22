namespace Recura.Application.Common;

public static class UserTimeHelper
{
    public static DateOnly GetLocalToday(TimeProvider timeProvider, string? timezone)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        TimeZoneInfo tz = TimeZoneInfo.Utc;
        if (!string.IsNullOrWhiteSpace(timezone) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(timezone.Trim(), out TimeZoneInfo? resolved))
        {
            tz = resolved;
        }

        DateTimeOffset localNow = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), tz);
        return DateOnly.FromDateTime(localNow.DateTime);
    }

    internal static bool IsValidCurrencyCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string trimmed = value.Trim();
        return trimmed.Length == 3 && trimmed.All(char.IsAsciiLetter);
    }
}
