using System.Globalization;
using System.Text;

namespace Recura.Application.DataPortability;

public static class CsvExportFormatter
{
    private const char Utf8Bom = '\uFEFF';
    private const string NewLine = "\r\n";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly char[] FormulaTriggerChars = ['=', '+', '-', '@', '\t', '\r', '\n'];
    private static readonly char[] QuotingChars = ['"', ',', '\r', '\n'];

    public static string FormatSubscriptions(IEnumerable<SubscriptionCsvRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        StringBuilder sb = new();
        sb.Append(Utf8Bom);
        sb.Append("Name,Status,Amount,Currency,IntervalUnit,IntervalCount,BillingAnchorDate,NextBillingDate,TrialEndDate,Category,PaymentMethod,CancelUrl,Notes");
        sb.Append(NewLine);

        foreach (SubscriptionCsvRow row in rows)
        {
            AppendEscapedString(sb, row.Name);
            sb.Append(',');
            AppendEscapedString(sb, row.Status.ToString());
            sb.Append(',');
            sb.Append(row.Amount.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(',');
            AppendEscapedString(sb, row.Currency);
            sb.Append(',');
            AppendEscapedString(sb, row.IntervalUnit.ToString());
            sb.Append(',');
            sb.Append(row.IntervalCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(',');
            sb.Append(row.BillingAnchorDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            sb.Append(',');
            sb.Append(row.NextBillingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            sb.Append(',');
            sb.Append(row.TrialEndDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty);
            sb.Append(',');
            AppendEscapedString(sb, row.Category);
            sb.Append(',');
            AppendEscapedString(sb, row.PaymentMethod);
            sb.Append(',');
            AppendEscapedString(sb, row.CancelUrl);
            sb.Append(',');
            AppendEscapedString(sb, row.Notes);
            sb.Append(NewLine);
        }

        return sb.ToString();
    }

    public static string FormatPayments(IEnumerable<PaymentCsvRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        StringBuilder sb = new();
        sb.Append(Utf8Bom);
        sb.Append("SubscriptionName,BillingDate,AmountOriginal,CurrencyOriginal,ExchangeRateUsed,AmountBase,CurrencyBase,RecordedAtUtc");
        sb.Append(NewLine);

        foreach (PaymentCsvRow row in rows)
        {
            AppendEscapedString(sb, row.SubscriptionName);
            sb.Append(',');
            sb.Append(row.BillingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            sb.Append(',');
            sb.Append(row.AmountOriginal.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(',');
            AppendEscapedString(sb, row.CurrencyOriginal);
            sb.Append(',');
            sb.Append(row.ExchangeRateUsed.ToString("0.######", CultureInfo.InvariantCulture));
            sb.Append(',');
            sb.Append(row.AmountBase.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(',');
            AppendEscapedString(sb, row.CurrencyBase);
            sb.Append(',');
            sb.Append(row.RecordedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            sb.Append(NewLine);
        }

        return sb.ToString();
    }

    public static byte[] ToUtf8Bytes(string csvContent)
    {
        ArgumentNullException.ThrowIfNull(csvContent);
        return Utf8NoBom.GetBytes(csvContent);
    }

    private static void AppendEscapedString(StringBuilder sb, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        string trimmedLeading = value.TrimStart(' ');
        bool startsWithFormula = FormulaTriggerChars.Contains(value[0])
            || (trimmedLeading.Length > 0 && FormulaTriggerChars.Contains(trimmedLeading[0]));
        string safeValue = startsWithFormula
            ? "'" + value
            : value;

        if (safeValue.IndexOfAny(QuotingChars) >= 0)
        {
            sb.Append('"');
            sb.Append(safeValue.Replace("\"", "\"\"", StringComparison.Ordinal));
            sb.Append('"');
        }
        else
        {
            sb.Append(safeValue);
        }
    }
}
