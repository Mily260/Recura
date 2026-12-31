using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Recura.Application.ExchangeRates;

namespace Recura.Infrastructure.ExchangeRates;

public sealed partial class FrankfurterExchangeRateClient(
    HttpClient httpClient,
    IOptions<ExchangeRateOptions> options,
    ILogger<FrankfurterExchangeRateClient> logger) : IExchangeRateClient
{
    private const int RateDecimals = 6;
    private const int MaxResponseBytes = 1024 * 1024;
    private const decimal MaxRateValue = 999_999.999999m;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ExchangeRateSnapshot?> FetchLatestAsync(CancellationToken cancellationToken)
    {
        ExchangeRateOptions settings = options.Value;
        string baseCurrency = settings.BaseCurrency.Trim().ToUpperInvariant();
        Uri requestUri = BuildRequestUri(settings.BaseUrl, baseCurrency);

        try
        {
            using HttpResponseMessage response = await httpClient.GetAsync(
                requestUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LogNonSuccessStatus(logger, (int)response.StatusCode, requestUri);
                return null;
            }

            if (response.Content.Headers.ContentLength is long contentLength && contentLength > MaxResponseBytes)
            {
                LogResponseTooLarge(logger, requestUri, MaxResponseBytes);
                return null;
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using MemoryStream buffer = new();
            byte[] chunk = new byte[8192];
            int totalRead = 0;
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                totalRead += read;
                if (totalRead > MaxResponseBytes)
                {
                    LogResponseTooLarge(logger, requestUri, MaxResponseBytes);
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            buffer.Position = 0;
            FrankfurterResponse? payload = await JsonSerializer.DeserializeAsync<FrankfurterResponse>(
                buffer,
                JsonOptions,
                cancellationToken);

            if (payload is null || payload.Rates is null || payload.Rates.Count == 0)
            {
                LogEmptyPayload(logger, requestUri);
                return null;
            }

            string responseBase = string.IsNullOrWhiteSpace(payload.Base)
                ? baseCurrency
                : payload.Base.Trim().ToUpperInvariant();

            Dictionary<string, decimal> normalizedRates = new(payload.Rates.Count, StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, decimal> entry in payload.Rates)
            {
                string code = entry.Key.Trim().ToUpperInvariant();
                if (code.Length == 3 && code.All(char.IsAsciiLetter) && entry.Value > 0m)
                {
                    decimal rounded = decimal.Round(entry.Value, RateDecimals, MidpointRounding.AwayFromZero);
                    if (rounded > 0m && rounded <= MaxRateValue)
                    {
                        normalizedRates[code] = rounded;
                    }
                }
            }

            return new ExchangeRateSnapshot(responseBase, payload.Date, normalizedRates);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
            || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogFetchFailed(logger, requestUri, ex);
            return null;
        }
    }

    private static Uri BuildRequestUri(string baseUrl, string baseCurrency)
    {
        string trimmed = baseUrl.Trim();
        if (trimmed.Contains("/latest", StringComparison.OrdinalIgnoreCase))
        {
            return new Uri(trimmed, UriKind.Absolute);
        }

        string withTrailingSlash = trimmed.EndsWith('/') ? trimmed : $"{trimmed}/";
        return new Uri(new Uri(withTrailingSlash, UriKind.Absolute), $"latest?base={Uri.EscapeDataString(baseCurrency)}");
    }

    private sealed record FrankfurterResponse(
        string? Base,
        DateOnly Date,
        Dictionary<string, decimal>? Rates);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Exchange rate provider returned HTTP {StatusCode} for {RequestUri}.")]
    private static partial void LogNonSuccessStatus(ILogger logger, int statusCode, Uri requestUri);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Exchange rate provider response exceeded {MaxBytes} bytes for {RequestUri}.")]
    private static partial void LogResponseTooLarge(ILogger logger, Uri requestUri, int maxBytes);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Exchange rate provider returned an empty payload for {RequestUri}.")]
    private static partial void LogEmptyPayload(ILogger logger, Uri requestUri);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to fetch exchange rates from {RequestUri}.")]
    private static partial void LogFetchFailed(ILogger logger, Uri requestUri, Exception exception);
}
