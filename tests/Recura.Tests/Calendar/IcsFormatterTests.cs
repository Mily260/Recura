using Recura.Application.Calendar;

namespace Recura.Tests.Calendar;

public sealed class IcsFormatterTests
{
    [Fact]
    public void WritesAllDayEventWithEscapingAndStableUid()
    {
        Guid id = Guid.Parse("01950000-0000-7000-8000-000000000001");
        CalendarItem item = new(id, "Foo, Bar; Baz", null, new DateOnly(2026, 12, 31), 9.5m, "PLN", null, CalendarItemKind.Upcoming);

        string ics = IcsFormatter.Format([item], new DateTimeOffset(2026, 12, 24, 10, 0, 0, TimeSpan.Zero));

        Assert.StartsWith("BEGIN:VCALENDAR\r\n", ics, StringComparison.Ordinal);
        Assert.Contains("UID:019500000000700080000000000000" + "01-20261231@recura\r\n", ics, StringComparison.Ordinal);
        Assert.Contains("DTSTART;VALUE=DATE:20261231\r\n", ics, StringComparison.Ordinal);
        Assert.Contains("DTEND;VALUE=DATE:20270101\r\n", ics, StringComparison.Ordinal);
        Assert.Contains("SUMMARY:Foo\\, Bar\\; Baz — 9.50 PLN\r\n", ics, StringComparison.Ordinal);
        Assert.EndsWith("END:VCALENDAR\r\n", ics, StringComparison.Ordinal);
    }

    [Fact]
    public void FoldsLongLinesAtSeventyFiveOctetsWithoutSplittingUtf8()
    {
        CalendarItem item = new(Guid.NewGuid(), new string('ż', 80), null, new DateOnly(2026, 12, 1), 1m, "PLN", null, CalendarItemKind.TrialEnd);

        string ics = IcsFormatter.Format([item], DateTimeOffset.UnixEpoch);

        foreach (string line in ics.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            Assert.True(System.Text.Encoding.UTF8.GetByteCount(line) <= 75, line);
        }

        Assert.Contains("Trial ends: ", ics, StringComparison.Ordinal);
    }

    [Fact]
    public void EscapesBareCarriageReturnToPreventPropertyInjection()
    {
        CalendarItem item = new(
            Guid.NewGuid(),
            "Netflix\rORGANIZER:mailto:evil@example.com",
            null,
            new DateOnly(2026, 12, 1),
            10m,
            "PLN",
            null,
            CalendarItemKind.Upcoming);

        string ics = IcsFormatter.Format([item], DateTimeOffset.UnixEpoch);

        Assert.DoesNotContain("ORGANIZER:", ics.Replace("\\nORGANIZER:", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("\rORGANIZER", ics, StringComparison.Ordinal);
        Assert.Contains("Netflix\\nORGANIZER:mailto:evil@example.com", ics, StringComparison.Ordinal);
    }
}
