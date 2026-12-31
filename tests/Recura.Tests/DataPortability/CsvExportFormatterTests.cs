using System.Text;
using Recura.Application.DataPortability;
using Recura.Domain.Billing;
using Recura.Domain.Subscriptions;

namespace Recura.Tests.DataPortability;

public sealed class CsvExportFormatterTests
{
    [Fact]
    public void FormatSubscriptionsIncludesUtf8BomHeaderAndInvariantDecimals()
    {
        SubscriptionCsvRow[] rows =
        [
            new(
                "Spotify Duo",
                SubscriptionStatus.Active,
                30.90m,
                "PLN",
                BillingIntervalUnit.Month,
                1,
                new DateOnly(2026, 1, 31),
                new DateOnly(2026, 2, 28),
                null,
                "Streaming",
                "Revolut",
                "https://www.spotify.com/account",
                "Rodzinny plan"),
        ];

        string csv = CsvExportFormatter.FormatSubscriptions(rows);
        byte[] bytes = CsvExportFormatter.ToUtf8Bytes(csv);

        Assert.StartsWith("\uFEFF", csv, StringComparison.Ordinal);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal(csv, Encoding.UTF8.GetString(bytes[3..]).Insert(0, "\uFEFF"));

        string[] lines = csv.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Equal(
            "Name,Status,Amount,Currency,IntervalUnit,IntervalCount,BillingAnchorDate,NextBillingDate,TrialEndDate,Category,PaymentMethod,CancelUrl,Notes",
            lines[0]);
        Assert.Equal(
            "Spotify Duo,Active,30.90,PLN,Month,1,2026-01-31,2026-02-28,,Streaming,Revolut,https://www.spotify.com/account,Rodzinny plan",
            lines[1]);
    }

    [Theory]
    [InlineData("=cmd|'/C calc'!A0", "'=cmd|'/C calc'!A0")]
    [InlineData("+1+2", "'+1+2")]
    [InlineData("-1+2", "'-1+2")]
    [InlineData("@SUM(A1:A2)", "'@SUM(A1:A2)")]
    [InlineData("\tformula", "'\tformula")]
    [InlineData("\rformula", "\"'\rformula\"")]
    [InlineData("\nformula", "\"'\nformula\"")]
    [InlineData(" =SUM(1,2)", "\"' =SUM(1,2)\"")]
    [InlineData("  +CMD|'/C calc'!A0", "'  +CMD|'/C calc'!A0")]
    [InlineData("=SUM(1,2)", "\"'=SUM(1,2)\"")]
    [InlineData("Plan \"Pro\", v2\nLine 2", "\"Plan \"\"Pro\"\", v2\nLine 2\"")]
    public void FormatSubscriptionsNeutralizesFormulaInjectionAndAppliesRfc4180Quoting(
        string inputNotes,
        string expectedCell)
    {
        SubscriptionCsvRow[] rows =
        [
            new(
                "Test",
                SubscriptionStatus.Trial,
                12.5m,
                "EUR",
                BillingIntervalUnit.Year,
                1,
                new DateOnly(2026, 3, 1),
                new DateOnly(2027, 3, 1),
                new DateOnly(2026, 3, 15),
                null,
                null,
                null,
                inputNotes),
        ];

        string csv = CsvExportFormatter.FormatSubscriptions(rows);
        string[] lines = csv.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        string dataLine = string.Join("\r\n", lines[1..]);

        Assert.EndsWith($",{expectedCell}", dataLine, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatPaymentsFormatsUtcTimestampAndNeutralizesSubscriptionName()
    {
        DateTimeOffset recordedLocal = new(2026, 12, 22, 13, 30, 0, TimeSpan.FromHours(1));
        PaymentCsvRow[] rows =
        [
            new(
                "=SUM(1,2)",
                new DateOnly(2026, 12, 1),
                10.00m,
                "EUR",
                4.253100m,
                42.53m,
                "PLN",
                recordedLocal),
        ];

        string csv = CsvExportFormatter.FormatPayments(rows);
        byte[] bytes = CsvExportFormatter.ToUtf8Bytes(csv);

        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);

        string[] lines = csv.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Equal(
            "SubscriptionName,BillingDate,AmountOriginal,CurrencyOriginal,ExchangeRateUsed,AmountBase,CurrencyBase,RecordedAtUtc",
            lines[0]);
        Assert.Equal(
            "\"'=SUM(1,2)\",2026-12-01,10.00,EUR,4.2531,42.53,PLN,2026-12-22T12:30:00.0000000+00:00",
            lines[1]);
    }
}
