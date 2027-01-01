const numberFormatters = new Map<string, Intl.NumberFormat>();
const dateFormatters = new Map<string, Intl.DateTimeFormat>();

function getNumberFormatter(
  locale: string,
  options: Intl.NumberFormatOptions,
  cacheKey: string,
): Intl.NumberFormat {
  let formatter = numberFormatters.get(cacheKey);
  if (!formatter) {
    formatter = new Intl.NumberFormat(locale, options);
    numberFormatters.set(cacheKey, formatter);
  }
  return formatter;
}

export function getDateFormatter(
  locale: string,
  options: Intl.DateTimeFormatOptions,
  cacheKey: string,
): Intl.DateTimeFormat {
  let formatter = dateFormatters.get(cacheKey);
  if (!formatter) {
    formatter = new Intl.DateTimeFormat(locale, options);
    dateFormatters.set(cacheKey, formatter);
  }
  return formatter;
}

export function formatMoney(amount: number, currency: string, locale: string): string {
  const intlLocale = locale.toLowerCase().startsWith('pl') ? 'pl-PL' : 'en-US';
  const normalizedCurrency = currency.toUpperCase();
  try {
    return getNumberFormatter(
      intlLocale,
      {
        style: 'currency',
        currency: normalizedCurrency,
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
        useGrouping: true,
      },
      `currency:${intlLocale}:${normalizedCurrency}`,
    ).format(amount);
  } catch {
    return `${amount.toFixed(2)} ${normalizedCurrency}`;
  }
}

export function formatPercent(value: number, locale: string, maximumFractionDigits = 1): string {
  const intlLocale = locale.toLowerCase().startsWith('pl') ? 'pl-PL' : 'en-US';
  return getNumberFormatter(
    intlLocale,
    {
      style: 'percent',
      minimumFractionDigits: 0,
      maximumFractionDigits,
    },
    `percent:${intlLocale}:${maximumFractionDigits}`,
  ).format(value / 100);
}

export function formatDateOnly(dateIso: string, locale: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(dateIso);
  if (!match) {
    return dateIso;
  }

  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  const intlLocale = locale.toLowerCase().startsWith('pl') ? 'pl-PL' : 'en-US';

  // Use UTC midnight so DateOnly values never shift across timezones.
  const date = new Date(Date.UTC(year, month - 1, day));
  return getDateFormatter(
    intlLocale,
    {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
      timeZone: 'UTC',
    },
    `date-only:${intlLocale}`,
  ).format(date);
}

export function formatShortDate(dateIso: string, locale: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(dateIso);
  if (!match) {
    return dateIso;
  }

  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  const intlLocale = locale.toLowerCase().startsWith('pl') ? 'pl-PL' : 'en-US';

  const date = new Date(Date.UTC(year, month - 1, day));
  return getDateFormatter(
    intlLocale,
    {
      month: 'short',
      day: 'numeric',
      timeZone: 'UTC',
    },
    `short-date:${intlLocale}`,
  ).format(date);
}

export function formatDateTimeUtc(dateIso: string, locale: string, timezone?: string): string {
  const parsed = new Date(dateIso);
  if (Number.isNaN(parsed.getTime())) {
    return dateIso;
  }
  const intlLocale = locale.toLowerCase().startsWith('pl') ? 'pl-PL' : 'en-US';
  const tz = timezone || undefined;
  try {
    return getDateFormatter(
      intlLocale,
      {
        year: 'numeric',
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
        timeZone: tz,
      },
      `datetime:${intlLocale}:${tz ?? 'local'}`,
    ).format(parsed);
  } catch {
    return getDateFormatter(
      intlLocale,
      {
        year: 'numeric',
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
      },
      `datetime:${intlLocale}:local`,
    ).format(parsed);
  }
}

export function getTodayDateInTimeZone(timezone?: string): string {
  const now = new Date();
  if (timezone) {
    try {
      const parts = getDateFormatter(
        'en-CA',
        {
          year: 'numeric',
          month: '2-digit',
          day: '2-digit',
          timeZone: timezone,
        },
        `iso-today:${timezone}`,
      ).formatToParts(now);
      const year = parts.find((part) => part.type === 'year')?.value;
      const month = parts.find((part) => part.type === 'month')?.value;
      const day = parts.find((part) => part.type === 'day')?.value;
      if (year && month && day) {
        return `${year}-${month}-${day}`;
      }
    } catch {
      // Fallback to local clock when timezone identifier is invalid.
    }
  }
  const year = now.getFullYear();
  const month = String(now.getMonth() + 1).padStart(2, '0');
  const day = String(now.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

export function getSafeHttpUrl(rawUrl: string | null | undefined): string | null {
  if (!rawUrl) {
    return null;
  }
  try {
    const parsed = new URL(rawUrl);
    return parsed.protocol === 'https:' || parsed.protocol === 'http:' ? parsed.toString() : null;
  } catch {
    return null;
  }
}
