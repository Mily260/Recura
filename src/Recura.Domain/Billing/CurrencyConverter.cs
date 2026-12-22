namespace Recura.Domain.Billing;

public static class CurrencyConverter
{
    private const int AmountDecimals = 2;
    private const int RateDecimals = 6;

    public static decimal Convert(decimal amount, decimal exchangeRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(exchangeRate, 0m);

        return decimal.Round(amount * exchangeRate, AmountDecimals, MidpointRounding.AwayFromZero);
    }

    public static decimal ResolveExchangeRate(
        string fromCurrency,
        string toCurrency,
        IReadOnlyDictionary<string, decimal> ratesPerPivot,
        string pivotCurrency = "EUR")
    {
        ArgumentNullException.ThrowIfNull(ratesPerPivot);

        string from = NormalizeCurrency(fromCurrency, nameof(fromCurrency));
        string to = NormalizeCurrency(toCurrency, nameof(toCurrency));
        string pivot = NormalizeCurrency(pivotCurrency, nameof(pivotCurrency));

        if (string.Equals(from, to, StringComparison.Ordinal))
        {
            return 1m;
        }

        decimal fromRate = string.Equals(from, pivot, StringComparison.Ordinal)
            ? 1m
            : GetRate(ratesPerPivot, from);
        decimal toRate = string.Equals(to, pivot, StringComparison.Ordinal)
            ? 1m
            : GetRate(ratesPerPivot, to);

        return decimal.Round(toRate / fromRate, RateDecimals, MidpointRounding.AwayFromZero);
    }

    public static decimal Convert(
        decimal amount,
        string fromCurrency,
        string toCurrency,
        IReadOnlyDictionary<string, decimal> ratesPerPivot,
        string pivotCurrency = "EUR")
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);

        decimal rate = ResolveExchangeRate(fromCurrency, toCurrency, ratesPerPivot, pivotCurrency);
        return Convert(amount, rate);
    }

    private static string NormalizeCurrency(string currency, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currency, paramName);

        string normalized = currency.Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsAsciiLetter))
        {
            throw new ArgumentException("Currency code must be a 3-letter ISO 4217 code.", paramName);
        }

        return normalized;
    }

    private static decimal GetRate(IReadOnlyDictionary<string, decimal> ratesPerPivot, string currencyCode)
    {
        if (!ratesPerPivot.TryGetValue(currencyCode, out decimal rate))
        {
            bool found = false;
            foreach (KeyValuePair<string, decimal> entry in ratesPerPivot)
            {
                if (string.Equals(entry.Key.Trim(), currencyCode, StringComparison.OrdinalIgnoreCase))
                {
                    rate = entry.Value;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                throw new KeyNotFoundException($"Exchange rate for currency '{currencyCode}' was not found.");
            }
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(rate, 0m, nameof(ratesPerPivot));
        return rate;
    }
}
