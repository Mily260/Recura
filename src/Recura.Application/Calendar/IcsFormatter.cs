using System.Globalization;
using System.Text;

namespace Recura.Application.Calendar;

/// <summary>Minimal RFC 5545 writer: all-day VEVENTs only.</summary>
public static class IcsFormatter
{
    private const int MaxLineOctets = 75;

    public static string Format(IEnumerable<CalendarItem> items, DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(items);

        StringBuilder sb = new();
        AppendLine(sb, "BEGIN:VCALENDAR");
        AppendLine(sb, "VERSION:2.0");
        AppendLine(sb, "PRODID:-//Recura//Subscriptions//EN");
        AppendLine(sb, "CALSCALE:GREGORIAN");
        AppendLine(sb, "X-WR-CALNAME:Recura");

        string stamp = utcNow.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        foreach (CalendarItem item in items)
        {
            string amount = item.AmountOriginal.ToString("0.00", CultureInfo.InvariantCulture);
            string label = item.Kind == CalendarItemKind.TrialEnd ? "Trial ends: " : string.Empty;
            AppendLine(sb, "BEGIN:VEVENT");
            AppendLine(sb, $"UID:{item.SubscriptionId:N}-{item.Date:yyyyMMdd}@recura");
            AppendLine(sb, $"DTSTAMP:{stamp}");
            AppendLine(sb, $"DTSTART;VALUE=DATE:{item.Date:yyyyMMdd}");
            AppendLine(sb, $"DTEND;VALUE=DATE:{item.Date.AddDays(1):yyyyMMdd}");
            AppendLine(sb, $"SUMMARY:{Escape($"{label}{item.Name} — {amount} {item.CurrencyOriginal}")}");
            AppendLine(sb, "TRANSP:TRANSPARENT");
            AppendLine(sb, "END:VEVENT");
        }

        AppendLine(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    private static string Escape(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("\r\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\n", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    // Folds at 75 octets (not characters) without splitting a UTF-8 sequence; continuation lines start with a space.
    private static void AppendLine(StringBuilder sb, string line)
    {
        int octets = 0;
        foreach (Rune rune in line.EnumerateRunes())
        {
            int size = rune.Utf8SequenceLength;
            if (octets + size > MaxLineOctets)
            {
                sb.Append("\r\n ");
                octets = 1;
            }

            sb.Append(rune.ToString());
            octets += size;
        }

        sb.Append("\r\n");
    }
}
