using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recura.Application.ExchangeRates;
using Recura.Domain.ExchangeRates;
using Recura.Infrastructure.Persistence;

namespace Recura.Infrastructure.ExchangeRates;

public sealed partial class ExchangeRateSyncService(
    IExchangeRateClient client,
    RecuraDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<ExchangeRateSyncService> logger)
{
    public async Task<int> SyncAsync(CancellationToken cancellationToken)
    {
        ExchangeRateSnapshot? snapshot = await client.FetchLatestAsync(cancellationToken);
        if (snapshot is null || snapshot.Rates.Count == 0)
        {
            return 0;
        }

        string baseCurrency = snapshot.BaseCurrency.Trim().ToUpperInvariant();
        DateOnly rateDate = snapshot.RateDate;
        DateTimeOffset fetchedAt = timeProvider.GetUtcNow();

        Dictionary<string, ExchangeRate> existingByTarget = await dbContext.ExchangeRates
            .Where(r => r.BaseCurrency == baseCurrency && r.RateDate == rateDate)
            .ToDictionaryAsync(r => r.TargetCurrency, StringComparer.OrdinalIgnoreCase, cancellationToken);

        int upserted = 0;
        foreach (KeyValuePair<string, decimal> entry in snapshot.Rates)
        {
            string targetCurrency = entry.Key.Trim().ToUpperInvariant();
            if (targetCurrency.Length != 3 || !targetCurrency.All(char.IsAsciiLetter) || entry.Value <= 0m)
            {
                continue;
            }

            if (existingByTarget.TryGetValue(targetCurrency, out ExchangeRate? existing))
            {
                existing.Rate = entry.Value;
                existing.FetchedAt = fetchedAt;
            }
            else
            {
                dbContext.ExchangeRates.Add(new ExchangeRate
                {
                    BaseCurrency = baseCurrency,
                    TargetCurrency = targetCurrency,
                    RateDate = rateDate,
                    Rate = entry.Value,
                    FetchedAt = fetchedAt,
                });
            }

            upserted++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        LogRatesSynced(logger, upserted, baseCurrency, rateDate);
        return upserted;
    }

    public async Task<ExchangeRateLookupResult> GetLatestRatesAsync(
        string baseCurrency,
        CancellationToken cancellationToken)
    {
        string normalizedBase = baseCurrency.Trim().ToUpperInvariant();
        DateOnly? latestDate = await dbContext.ExchangeRates
            .AsNoTracking()
            .Where(r => r.BaseCurrency == normalizedBase)
            .Select(r => (DateOnly?)r.RateDate)
            .OrderByDescending(d => d)
            .FirstOrDefaultAsync(cancellationToken);

        if (latestDate is null)
        {
            return new ExchangeRateLookupResult(null, new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase));
        }

        List<ExchangeRate> rows = await dbContext.ExchangeRates
            .AsNoTracking()
            .Where(r => r.BaseCurrency == normalizedBase && r.RateDate == latestDate.Value)
            .ToListAsync(cancellationToken);

        Dictionary<string, decimal> rates = new(rows.Count, StringComparer.OrdinalIgnoreCase);
        foreach (ExchangeRate row in rows)
        {
            rates[row.TargetCurrency.Trim().ToUpperInvariant()] = row.Rate;
        }

        return new ExchangeRateLookupResult(latestDate, rates);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Synced {Count} exchange rates for base {BaseCurrency} on {RateDate}.")]
    private static partial void LogRatesSynced(ILogger logger, int count, string baseCurrency, DateOnly rateDate);
}
