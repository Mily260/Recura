namespace Recura.Application.Common;

public static class UserTimeHelper
{
    public static DateTimeOffset GetLocalDateTime(TimeProvider timeProvider, string? timezone)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        TimeZoneInfo tz = TimeZoneInfo.Utc;
        if (!string.IsNullOrWhiteSpace(timezone) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(timezone.Trim(), out TimeZoneInfo? resolved))
        {
            tz = resolved;
        }

        return TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), tz);
    }

    public static DateOnly GetLocalToday(TimeProvider timeProvider, string? timezone)
    {
        DateTimeOffset localNow = GetLocalDateTime(timeProvider, timezone);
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
