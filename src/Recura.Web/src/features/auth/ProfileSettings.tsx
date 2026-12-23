import { useMemo, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useUpdateProfileMutation } from '../../api/auth';
import type { UserProfile } from '../../api/authTypes';
import { useHealthQuery } from '../../api/health';

const COMMON_CURRENCIES = ['PLN', 'EUR', 'USD', 'GBP', 'CHF', 'CZK', 'SEK', 'NOK', 'CAD', 'AUD'];
const FALLBACK_TIMEZONES = [
  'UTC',
  'Europe/Warsaw',
  'Europe/London',
  'Europe/Berlin',
  'America/New_York',
  'America/Los_Angeles',
  'Asia/Tokyo',
];

function getTimezones(currentTimezone: string): string[] {
  const list =
    typeof Intl !== 'undefined' && typeof Intl.supportedValuesOf === 'function'
      ? Intl.supportedValuesOf('timeZone')
      : FALLBACK_TIMEZONES;

  if (list.includes(currentTimezone)) {
    return list;
  }

  return [currentTimezone, ...list];
}

function toTimeInputValue(timeOnly: string): string {
  return timeOnly.slice(0, 5);
}

function toApiTimeValue(inputValue: string): string {
  return inputValue.length === 5 ? `${inputValue}:00` : inputValue;
}

export interface ProfileSettingsProps {
  user: UserProfile;
}

export function ProfileSettings({ user }: ProfileSettingsProps) {
  const { t, i18n } = useTranslation();
  const healthQuery = useHealthQuery();
  const updateProfileMutation = useUpdateProfileMutation();

  const [baseCurrency, setBaseCurrency] = useState(user.baseCurrency);
  const [timezone, setTimezone] = useState(user.timezone);
  const [timezoneFilter, setTimezoneFilter] = useState('');
  const [locale, setLocale] = useState<'en' | 'pl'>(user.locale);
  const [notifyTime, setNotifyTime] = useState(toTimeInputValue(user.notifyTimeLocal));

  const currencyOptions = useMemo(() => {
    const normalized = user.baseCurrency.toUpperCase();
    return COMMON_CURRENCIES.includes(normalized)
      ? COMMON_CURRENCIES
      : [normalized, ...COMMON_CURRENCIES];
  }, [user.baseCurrency]);

  const allTimezones = useMemo(() => getTimezones(user.timezone), [user.timezone]);
  const filteredTimezones = useMemo(() => {
    const q = timezoneFilter.trim().toLowerCase();
    if (!q) {
      return allTimezones;
    }
    const matches = allTimezones.filter((tz) => tz.toLowerCase().includes(q));
    return matches.includes(timezone) ? matches : [timezone, ...matches];
  }, [allTimezones, timezoneFilter, timezone]);

  const isDirty =
    baseCurrency !== user.baseCurrency ||
    timezone !== user.timezone ||
    locale !== user.locale ||
    notifyTime !== toTimeInputValue(user.notifyTimeLocal);

  const resetFeedback = () => {
    if (updateProfileMutation.isSuccess || updateProfileMutation.isError) {
      updateProfileMutation.reset();
    }
  };

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    updateProfileMutation.mutate(
      {
        baseCurrency,
        timezone,
        locale,
        notifyTimeLocal: toApiTimeValue(notifyTime),
      },
      {
        onSuccess: (updated) => {
          setBaseCurrency(updated.baseCurrency);
          setTimezone(updated.timezone);
          setLocale(updated.locale);
          setNotifyTime(toTimeInputValue(updated.notifyTimeLocal));
          void i18n.changeLanguage(updated.locale);
        },
      },
    );
  };

  const statusText = healthQuery.isLoading
    ? t('health.checking')
    : healthQuery.isSuccess && healthQuery.data.status === 'healthy'
      ? t('health.online')
      : healthQuery.isError
        ? t('health.unknown')
        : t('health.offline');

  const statusColorClass =
    healthQuery.isSuccess && healthQuery.data.status === 'healthy'
      ? 'bg-[var(--ui-accent)]'
      : healthQuery.isLoading
        ? 'bg-[var(--ui-warning)]'
        : 'bg-[var(--ui-text-muted)]';

  return (
    <div className="space-y-10">
      <section aria-labelledby="profile-settings-title" className="space-y-6">
        <div className="border-b border-[var(--ui-border)] pb-4">
          <h2 id="profile-settings-title" className="text-lg font-medium text-[var(--ui-text)]">
            {t('profile.title')}
          </h2>
          <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
            {t('profile.signedInAs')}{' '}
            <span className="font-medium text-[var(--ui-text-secondary)]">{user.email}</span>
          </p>
        </div>

        <form onSubmit={handleSubmit} className="space-y-5">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div className="min-w-0">
              <label
                htmlFor="profile-currency"
                className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
              >
                {t('profile.baseCurrencyLabel')}
              </label>
              <select
                id="profile-currency"
                name="baseCurrency"
                value={baseCurrency}
                onChange={(event) => {
                  setBaseCurrency(event.target.value);
                  resetFeedback();
                }}
                className="ui-input"
              >
                {currencyOptions.map((code) => (
                  <option key={code} value={code}>
                    {code}
                  </option>
                ))}
              </select>
            </div>

            <div className="min-w-0">
              <label
                htmlFor="profile-locale"
                className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
              >
                {t('profile.localeLabel')}
              </label>
              <select
                id="profile-locale"
                name="locale"
                value={locale}
                onChange={(event) => {
                  setLocale(event.target.value === 'pl' ? 'pl' : 'en');
                  resetFeedback();
                }}
                className="ui-input"
              >
                <option value="en">{t('profile.localeEn')}</option>
                <option value="pl">{t('profile.localePl')}</option>
              </select>
            </div>
          </div>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div className="min-w-0 space-y-2">
              <label
                htmlFor="profile-timezone"
                className="block text-sm font-medium text-[var(--ui-text-secondary)]"
              >
                {t('profile.timezoneLabel')}
              </label>
              <input
                type="search"
                aria-label={t('profile.timezoneSearchPlaceholder')}
                value={timezoneFilter}
                onChange={(event) => setTimezoneFilter(event.target.value)}
                placeholder={t('profile.timezoneSearchPlaceholder')}
                className="ui-input text-xs"
              />
              <select
                id="profile-timezone"
                name="timezone"
                value={timezone}
                onChange={(event) => {
                  setTimezone(event.target.value);
                  resetFeedback();
                }}
                className="ui-input"
              >
                {filteredTimezones.map((tz) => (
                  <option key={tz} value={tz}>
                    {tz}
                  </option>
                ))}
              </select>
            </div>

            <div className="min-w-0">
              <label
                htmlFor="profile-notify-time"
                className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
              >
                {t('profile.notifyTimeLabel')}
              </label>
              <input
                id="profile-notify-time"
                name="notifyTimeLocal"
                type="time"
                required
                aria-describedby="profile-notify-time-hint"
                value={notifyTime}
                onChange={(event) => {
                  setNotifyTime(event.target.value);
                  resetFeedback();
                }}
                className="ui-input tabular-nums"
              />
              <p
                id="profile-notify-time-hint"
                className="mt-1.5 text-xs text-[var(--ui-text-muted)]"
              >
                {t('profile.notifyTimeHint')}
              </p>
            </div>
          </div>

          {isDirty && !updateProfileMutation.isPending ? (
            <p role="status" className="text-xs font-medium text-[var(--ui-warning)]">
              {t('profile.unsavedChanges')}
            </p>
          ) : null}

          {updateProfileMutation.isSuccess && !isDirty ? (
            <p role="status" className="ui-alert-success px-3.5 py-2.5 text-sm">
              {t('profile.savedMessage')}
            </p>
          ) : null}

          {updateProfileMutation.isError ? (
            <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
              {t('profile.errorMessage')}
            </p>
          ) : null}

          <div>
            <button
              type="submit"
              disabled={updateProfileMutation.isPending}
              className="ui-btn-primary w-full sm:w-auto"
            >
              {updateProfileMutation.isPending
                ? t('profile.savingButton')
                : t('profile.saveButton')}
            </button>
          </div>
        </form>
      </section>

      <footer className="flex flex-wrap items-center justify-between gap-3 border-t border-[var(--ui-border)] pt-4 text-xs">
        <span className="text-[var(--ui-text-muted)]">{t('health.label')}</span>
        <div className="flex items-center gap-3">
          <span className="inline-flex items-center gap-2 font-medium text-[var(--ui-text-secondary)]">
            <span className={`h-2 w-2 rounded-full ${statusColorClass}`} aria-hidden="true" />
            {statusText}
          </span>
          {healthQuery.isError ? (
            <button
              type="button"
              onClick={() => void healthQuery.refetch()}
              className="ui-btn-ghost px-2 py-1 text-xs"
            >
              {t('dashboard.retry')}
            </button>
          ) : null}
        </div>
      </footer>
    </div>
  );
}
