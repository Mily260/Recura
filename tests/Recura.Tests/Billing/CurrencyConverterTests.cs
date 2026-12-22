using Recura.Domain.Billing;

namespace Recura.Tests.Billing;

public sealed class CurrencyConverterTests
{
    private static readonly Dictionary<string, decimal> EurRates = new()
    {
        ["PLN"] = 4.25m,
        ["USD"] = 1.08m,
    };

    [Theory]
    [InlineData(10.00, 4.25, 42.50)]
    [InlineData(0.00, 4.25, 0.00)]
    [InlineData(10.005, 1.00, 10.01)]
    [InlineData(9.99, 4.255, 42.51)]
    public void ConvertWithDirectRateRoundsAwayFromZero(decimal amount, decimal rate, decimal expected)
    {
        Assert.Equal(expected, CurrencyConverter.Convert(amount, rate));
    }

    [Fact]
    public void SameCurrencyReturnsUnitRateWithoutDictionaryLookup()
    {
        Dictionary<string, decimal> emptyRates = [];

        Assert.Equal(1m, CurrencyConverter.ResolveExchangeRate("PLN", "pln", emptyRates));
        Assert.Equal(10.01m, CurrencyConverter.Convert(10.005m, "PLN", "PLN", emptyRates));
    }

    [Fact]
    public void ResolveExchangeRateHandlesPivotTargetAndCrossRates()
    {
        Assert.Equal(4.25m, CurrencyConverter.ResolveExchangeRate("EUR", "PLN", EurRates));
        Assert.Equal(0.235294m, CurrencyConverter.ResolveExchangeRate("PLN", "EUR", EurRates));
        Assert.Equal(3.935185m, CurrencyConverter.ResolveExchangeRate("USD", "PLN", EurRates));
    }

    [Fact]
    public void ResolveExchangeRateSupportsCustomPivot()
    {
        Dictionary<string, decimal> usdRates = new()
        {
            ["PLN"] = 4.00m,
            ["EUR"] = 0.92m,
        };

        Assert.Equal(4.347826m, CurrencyConverter.ResolveExchangeRate("EUR", "PLN", usdRates, pivotCurrency: "USD"));
    }

    [Fact]
    public void ConvertHandlesWhitespaceAndLowercaseCurrencyCodesAndKeys()
    {
        Dictionary<string, decimal> lowercaseRates = new()
        {
            ["pln"] = 4.25m,
            ["usd"] = 1.08m,
        };

        Assert.Equal(42.50m, CurrencyConverter.Convert(10m, " eur ", "pln", lowercaseRates));
        Assert.Equal(39.35m, CurrencyConverter.Convert(10m, "usd", "PLN", lowercaseRates));
    }

    [Fact]
    public void ThrowsForNegativeAmount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CurrencyConverter.Convert(-1m, 4.25m));
        Assert.Throws<ArgumentOutOfRangeException>(() => CurrencyConverter.Convert(-1m, "EUR", "PLN", EurRates));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4.25)]
    public void ThrowsForNonPositiveRate(decimal rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CurrencyConverter.Convert(10m, rate));

        Dictionary<string, decimal> invalidRates = new() { ["PLN"] = rate };
        Assert.Throws<ArgumentOutOfRangeException>(() => CurrencyConverter.ResolveExchangeRate("EUR", "PLN", invalidRates));
    }

    [Fact]
    public void ThrowsWhenCurrencyMissingFromDictionary()
    {
        Assert.Throws<KeyNotFoundException>(() => CurrencyConverter.ResolveExchangeRate("EUR", "GBP", EurRates));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("12A")]
    public void ThrowsForInvalidCurrencyCode(string invalidCode)
    {
        Assert.Throws<ArgumentException>(() => CurrencyConverter.ResolveExchangeRate(invalidCode, "PLN", EurRates));
        Assert.Throws<ArgumentException>(() => CurrencyConverter.ResolveExchangeRate("EUR", invalidCode, EurRates));
        Assert.Throws<ArgumentException>(() => CurrencyConverter.ResolveExchangeRate("EUR", "PLN", EurRates, invalidCode));
    }

    [Fact]
    public void ThrowsForNullRatesDictionary()
    {
        Assert.Throws<ArgumentNullException>(() => CurrencyConverter.ResolveExchangeRate("EUR", "PLN", null!));
    }
}
