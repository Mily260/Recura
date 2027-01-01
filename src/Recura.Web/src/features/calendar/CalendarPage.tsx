import { ChevronLeft, ChevronRight } from 'lucide-react';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { UserProfile } from '../../api/authTypes';
import { useCalendarQuery, useForecastQuery, type CalendarItem } from '../../api/calendar';
import { MaskedMoney } from '../../components/MaskedMoney';
import { ServiceIcon } from '../../components/ServiceIcon';
import { formatDateOnly, getDateFormatter, getTodayDateInTimeZone } from '../../utils/formatMoney';

export interface CalendarPageProps {
  user: UserProfile;
  privacyMode: boolean;
}

function shiftMonth(month: string, delta: number): string {
  const [year, mon] = month.split('-').map(Number);
  const date = new Date(Date.UTC(year, mon - 1 + delta, 1));
  return `${date.getUTCFullYear()}-${String(date.getUTCMonth() + 1).padStart(2, '0')}`;
}

export function CalendarPage({ user, privacyMode }: CalendarPageProps) {
  const { t, i18n } = useTranslation();
  const today = getTodayDateInTimeZone(user.timezone);
  const [month, setMonth] = useState(today.slice(0, 7));
  const [selectedDate, setSelectedDate] = useState<string | null>(null);
  const calendarQuery = useCalendarQuery(month);
  const forecastQuery = useForecastQuery(12);
  const intlLocale = i18n.language.startsWith('pl') ? 'pl-PL' : 'en-US';
  const hiddenLabel = t('privacy.hiddenValue');

  const itemsByDate = useMemo(() => {
    const map = new Map<string, CalendarItem[]>();
    for (const item of calendarQuery.data?.items ?? []) {
      map.set(item.date, [...(map.get(item.date) ?? []), item]);
    }
    return map;
  }, [calendarQuery.data]);

  const [year, monthNumber] = month.split('-').map(Number);
  const daysInMonth = new Date(Date.UTC(year, monthNumber, 0)).getUTCDate();
  // Monday-first offset of the 1st (getUTCDay: Sunday = 0).
  const leadingBlanks = (new Date(Date.UTC(year, monthNumber - 1, 1)).getUTCDay() + 6) % 7;
  const monthLabel = useMemo(
    () =>
      getDateFormatter(
        intlLocale,
        { month: 'long', year: 'numeric', timeZone: 'UTC' },
        `month-year:${intlLocale}`,
      ).format(new Date(Date.UTC(year, monthNumber - 1, 1))),
    [intlLocale, year, monthNumber],
  );
  const weekdayLabels = useMemo(() => {
    const formatter = getDateFormatter(
      intlLocale,
      { weekday: 'short', timeZone: 'UTC' },
      `weekday-short:${intlLocale}`,
    );
    return Array.from({ length: 7 }, (_, index) =>
      formatter.format(new Date(Date.UTC(2024, 0, 1 + index))),
    );
  }, [intlLocale]);

  const activeDate =
    selectedDate && selectedDate.startsWith(month)
      ? selectedDate
      : today.startsWith(month)
        ? today
        : `${month}-01`;
  const dayItems = itemsByDate.get(activeDate) ?? [];
  const baseCurrency = calendarQuery.data?.baseCurrency ?? user.baseCurrency;
  const forecastMonths = forecastQuery.data?.months ?? [];
  const forecastMax = Math.max(1, ...forecastMonths.map((entry) => entry.totalBase));

  return (
    <div className="min-w-0 space-y-10">
      <header className="space-y-1">
        <h1 className="font-display text-3xl font-medium tracking-[-0.02em] text-[var(--ui-text)] sm:text-[2rem]">
          {t('calendar.title')}
        </h1>
        <p className="text-sm text-[var(--ui-text-secondary)]">{t('calendar.subtitle')}</p>
      </header>

      <section aria-labelledby="calendar-month-title" className="space-y-4">
        <div className="flex items-center justify-between gap-3">
          <h2
            id="calendar-month-title"
            className="text-lg font-medium text-[var(--ui-text)] capitalize"
          >
            {monthLabel}
          </h2>
          <div className="flex items-center gap-1">
            <button
              type="button"
              aria-label={t('calendar.prevMonth')}
              onClick={() => setMonth(shiftMonth(month, -1))}
              className="ui-btn-secondary px-2"
            >
              <ChevronLeft className="h-4 w-4" strokeWidth={1.5} aria-hidden="true" />
            </button>
            <button
              type="button"
              onClick={() => setMonth(today.slice(0, 7))}
              className="ui-btn-secondary"
            >
              {t('calendar.today')}
            </button>
            <button
              type="button"
              aria-label={t('calendar.nextMonth')}
              onClick={() => setMonth(shiftMonth(month, 1))}
              className="ui-btn-secondary px-2"
            >
              <ChevronRight className="h-4 w-4" strokeWidth={1.5} aria-hidden="true" />
            </button>
          </div>
        </div>

        {calendarQuery.isError ? (
          <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
            {t('calendar.loadError')}
          </p>
        ) : null}

        <div className="grid grid-cols-7 gap-px text-center text-xs text-[var(--ui-text-muted)]">
          {weekdayLabels.map((label) => (
            <span key={label} className="py-1">
              {label}
            </span>
          ))}
        </div>
        <div className="grid grid-cols-7 gap-px border border-[var(--ui-border)] bg-[var(--ui-border)]">
          {Array.from({ length: leadingBlanks }, (_, index) => (
            <div
              key={`blank-${index}`}
              aria-hidden="true"
              className="min-h-14 bg-[var(--ui-surface-low)]"
            />
          ))}
          {Array.from({ length: daysInMonth }, (_, index) => {
            const day = index + 1;
            const date = `${month}-${String(day).padStart(2, '0')}`;
            const items = itemsByDate.get(date) ?? [];
            const isActive = date === activeDate;
            return (
              <button
                key={date}
                type="button"
                aria-pressed={isActive}
                aria-label={`${formatDateOnly(date, i18n.language)}, ${t('calendar.chargesCount', { count: items.length })}`}
                onClick={() => setSelectedDate(date)}
                className={`flex min-h-14 flex-col items-start gap-1 p-1.5 text-left text-xs transition-colors ${
                  isActive
                    ? 'bg-[var(--ui-accent-soft)] text-[var(--ui-accent-soft-text)]'
                    : 'bg-[var(--ui-surface)] text-[var(--ui-text-secondary)] hover:bg-[var(--ui-raised)]'
                }`}
              >
                <span className={date === today ? 'font-semibold text-[var(--ui-accent)]' : ''}>
                  {day}
                </span>
                {items.length > 0 ? (
                  <span className="flex flex-wrap gap-0.5" aria-hidden="true">
                    {items.slice(0, 4).map((item) => (
                      <span
                        key={`${item.subscriptionId}-${item.kind}`}
                        className={`h-1.5 w-1.5 rounded-full ${
                          item.kind === 'Paid'
                            ? 'bg-[var(--ui-text-muted)]'
                            : item.kind === 'TrialEnd'
                              ? 'bg-[var(--ui-warning)]'
                              : 'bg-[var(--ui-accent)]'
                        }`}
                      />
                    ))}
                  </span>
                ) : null}
              </button>
            );
          })}
        </div>

        <div aria-live="polite" className="space-y-2">
          <h3 className="text-sm font-medium text-[var(--ui-text)]">
            {formatDateOnly(activeDate, i18n.language)}
          </h3>
          {dayItems.length === 0 ? (
            <p className="text-sm text-[var(--ui-text-muted)]">{t('calendar.emptyDay')}</p>
          ) : (
            <ul className="ui-ledger-list">
              {dayItems.map((item) => (
                <li
                  key={`${item.subscriptionId}-${item.kind}`}
                  className="flex items-center justify-between gap-3 py-3"
                >
                  <span className="flex min-w-0 items-center gap-3">
                    <ServiceIcon name={item.name} icon={item.icon} size="sm" />
                    <span className="min-w-0">
                      <span className="block truncate text-sm font-medium text-[var(--ui-text)]">
                        {item.name}
                      </span>
                      <span className="block text-xs text-[var(--ui-text-muted)]">
                        {t(`calendar.kind.${item.kind}`)}
                      </span>
                    </span>
                  </span>
                  <MaskedMoney
                    amount={item.amountOriginal}
                    currency={item.currencyOriginal}
                    locale={i18n.language}
                    privacyMode={privacyMode}
                    hiddenLabel={hiddenLabel}
                    className="shrink-0 text-sm font-medium text-[var(--ui-text)]"
                  />
                </li>
              ))}
            </ul>
          )}
        </div>
      </section>

      <section aria-labelledby="forecast-title" className="space-y-4">
        <div className="border-b border-[var(--ui-border)] pb-3">
          <h2 id="forecast-title" className="text-lg font-medium text-[var(--ui-text)]">
            {t('calendar.forecast.title')}
          </h2>
          <p className="mt-1 text-sm text-[var(--ui-text-muted)]">
            {t('calendar.forecast.subtitle', { currency: baseCurrency })}
          </p>
        </div>
        {forecastQuery.isError ? (
          <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
            {t('calendar.loadError')}
          </p>
        ) : null}
        {forecastQuery.data && forecastQuery.data.missingCurrencies.length > 0 ? (
          <p className="ui-inset px-3 py-2 text-xs text-[var(--ui-text-secondary)]">
            {t('calendar.forecast.missingRates', {
              currencies: forecastQuery.data.missingCurrencies.join(', '),
            })}
          </p>
        ) : null}
        <ol className="space-y-2">
          {forecastMonths.map((entry) => {
            const [entryYear, entryMonth] = entry.month.split('-').map(Number);
            const label = getDateFormatter(
              intlLocale,
              { month: 'short', year: '2-digit', timeZone: 'UTC' },
              `month-short-year2:${intlLocale}`,
            ).format(new Date(Date.UTC(entryYear, entryMonth - 1, 1)));
            return (
              <li key={entry.month} className="grid grid-cols-[4.5rem_1fr_7rem] items-center gap-3">
                <span className="text-xs text-[var(--ui-text-muted)] capitalize">{label}</span>
                <span className="h-2 bg-[var(--ui-raised)]" aria-hidden="true">
                  <span
                    className="block h-full bg-[var(--ui-accent)]"
                    style={{
                      width: privacyMode ? '0%' : `${(entry.totalBase / forecastMax) * 100}%`,
                    }}
                  />
                </span>
                <MaskedMoney
                  amount={entry.totalBase}
                  currency={baseCurrency}
                  locale={i18n.language}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                  className="text-right text-sm text-[var(--ui-text)]"
                />
              </li>
            );
          })}
        </ol>
      </section>
    </div>
  );
}
