namespace Recura.Application.ExchangeRates;

public sealed record ExchangeRateSnapshot(
    string BaseCurrency,
    DateOnly RateDate,
    IReadOnlyDictionary<string, decimal> Rates);

public sealed record ExchangeRateLookupResult(
    DateOnly? RateDate,
    IReadOnlyDictionary<string, decimal> Rates);

public interface IExchangeRateClient
{
    Task<ExchangeRateSnapshot?> FetchLatestAsync(CancellationToken cancellationToken);
}
