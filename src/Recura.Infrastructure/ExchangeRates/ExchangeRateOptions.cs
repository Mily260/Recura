namespace Recura.Infrastructure.ExchangeRates;

public sealed class ExchangeRateOptions
{
    public const string SectionName = "ExchangeRates";

    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "https://api.frankfurter.dev/v1/latest?base=EUR";
    public string BaseCurrency { get; set; } = "EUR";
    public int SyncIntervalHours { get; set; } = 6;
}
