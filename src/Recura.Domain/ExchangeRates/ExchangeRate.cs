namespace Recura.Domain.ExchangeRates;

public sealed class ExchangeRate
{
    public string BaseCurrency { get; init; } = "EUR";
    public string TargetCurrency { get; init; } = string.Empty;
    public DateOnly RateDate { get; init; }
    public decimal Rate { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
}
