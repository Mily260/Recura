namespace Recura.Application.Calendar;

public enum CalendarItemKind
{
    Paid,
    Upcoming,
    TrialEnd,
}

public sealed record CalendarItem(
    Guid SubscriptionId,
    string Name,
    string? Icon,
    DateOnly Date,
    decimal AmountOriginal,
    string CurrencyOriginal,
    decimal? AmountBase,
    CalendarItemKind Kind);

public sealed record CalendarResponse(
    string BaseCurrency,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<string> MissingCurrencies,
    IReadOnlyList<CalendarItem> Items);

public sealed record ForecastMonth(string Month, decimal TotalBase);

public sealed record ForecastResponse(
    string BaseCurrency,
    DateOnly? ExchangeRateDate,
    IReadOnlyList<string> MissingCurrencies,
    IReadOnlyList<ForecastMonth> Months);

public sealed record CalendarFeedStatusResponse(bool Enabled);

public sealed record CalendarFeedCreatedResponse(string Url);
