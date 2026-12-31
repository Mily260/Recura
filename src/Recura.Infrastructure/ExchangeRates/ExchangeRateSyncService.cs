using System.Collections.Concurrent;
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
    internal const decimal MaxRateValue = 999_999.999999m;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);
    private static readonly ConcurrentDictionary<string, CachedSnapshot> RateCache = new(StringComparer.Ordinal);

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

            if (entry.Value > MaxRateValue)
            {
                LogSkippedOverflowRate(logger, baseCurrency, targetCurrency, entry.Value);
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

        if (upserted > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            if (GetCacheKey(baseCurrency) is string cacheKey)
            {
                RateCache.TryRemove(cacheKey, out _);
            }
        }

        LogRatesSynced(logger, upserted, baseCurrency, rateDate);
        return upserted;
    }

    public async Task<ExchangeRateLookupResult> GetLatestRatesAsync(
        string baseCurrency,
        CancellationToken cancellationToken)
    {
        string normalizedBase = baseCurrency.Trim().ToUpperInvariant();
        DateTimeOffset now = timeProvider.GetUtcNow();
        string? cacheKey = GetCacheKey(normalizedBase);
        if (cacheKey is not null &&
            RateCache.TryGetValue(cacheKey, out CachedSnapshot? cached) &&
            cached.ExpiresAtUtc > now)
        {
            return cached.Result;
        }

        DateOnly? latestDate = await dbContext.ExchangeRates
            .AsNoTracking()
            .Where(r => r.BaseCurrency == normalizedBase)
            .Select(r => (DateOnly?)r.RateDate)
            .OrderByDescending(d => d)
            .FirstOrDefaultAsync(cancellationToken);

        ExchangeRateLookupResult result;
        if (latestDate is null)
        {
            result = new ExchangeRateLookupResult(null, new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase));
        }
        else
        {
            List<ExchangeRate> rows = await dbContext.ExchangeRates
                .AsNoTracking()
                .Where(r => r.BaseCurrency == normalizedBase && r.RateDate == latestDate.Value)
                .ToListAsync(cancellationToken);

            Dictionary<string, decimal> rates = new(rows.Count, StringComparer.OrdinalIgnoreCase);
            foreach (ExchangeRate row in rows)
            {
                rates[row.TargetCurrency.Trim().ToUpperInvariant()] = row.Rate;
            }

            result = new ExchangeRateLookupResult(latestDate, rates);
        }

        if (cacheKey is not null)
        {
            RateCache[cacheKey] = new CachedSnapshot(now + CacheTtl, result);
        }

        return result;
    }

    private string? GetCacheKey(string normalizedBase)
    {
        if (!dbContext.Database.IsRelational())
        {
            return null;
        }

        string? connectionString = dbContext.Database.GetConnectionString();
        return string.IsNullOrWhiteSpace(connectionString)
            ? null
            : $"{connectionString}\n{normalizedBase}";
    }

    private sealed record CachedSnapshot(DateTimeOffset ExpiresAtUtc, ExchangeRateLookupResult Result);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping exchange rate {BaseCurrency}->{TargetCurrency} with out-of-range value {Rate}.")]
    private static partial void LogSkippedOverflowRate(ILogger logger, string baseCurrency, string targetCurrency, decimal rate);

    [LoggerMessage(Level = LogLevel.Information, Message = "Synced {Count} exchange rates for base {BaseCurrency} on {RateDate}.")]
    private static partial void LogRatesSynced(ILogger logger, int count, string baseCurrency, DateOnly rateDate);
}
