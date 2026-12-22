import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useLogoutMutation, useUpdateProfileMutation } from '../../api/auth';
import type { UserProfile } from '../../api/authTypes';
import { useHealthQuery } from '../../api/health';

const COMMON_CURRENCIES = ['PLN', 'EUR', 'USD', 'GBP', 'CHF', 'CZK'] as const;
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

interface ProfileSettingsProps {
  user: UserProfile;
}

export function ProfileSettings({ user }: ProfileSettingsProps) {
  const { t, i18n } = useTranslation();
  const healthQuery = useHealthQuery();
  const updateProfileMutation = useUpdateProfileMutation();
  const logoutMutation = useLogoutMutation();

  const [baseCurrency, setBaseCurrency] = useState(user.baseCurrency);
  const [timezone, setTimezone] = useState(user.timezone);
  const [locale, setLocale] = useState<'en' | 'pl'>(user.locale);
  const [notifyTime, setNotifyTime] = useState(toTimeInputValue(user.notifyTimeLocal));

  const timezones = getTimezones(user.timezone);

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
          void i18n.changeLanguage(updated.locale);
        },
      },
    );
  };

  const statusText = healthQuery.isLoading
    ? t('health.checking')
    : healthQuery.isSuccess && healthQuery.data.status === 'healthy'
      ? t('health.online')
      : t('health.offline');

  const statusColorClass =
    healthQuery.isSuccess && healthQuery.data.status === 'healthy'
      ? 'bg-recura-mint'
      : healthQuery.isLoading
        ? 'bg-recura-cyan'
        : 'bg-recura-slate';

  return (
    <main className="flex min-h-screen flex-col items-center justify-center bg-recura-navy px-6 py-12 text-recura-white">
      <section className="w-full max-w-lg rounded-2xl border border-recura-surface-elevated bg-recura-surface p-8 shadow-2xl">
        <header className="flex items-center justify-between gap-4">
          <div className="flex items-center gap-3">
            <img src="/favicon.svg" alt={t('app.logoAlt')} className="h-10 w-10" />
            <div>
              <h1 className="font-display text-2xl font-bold tracking-tight text-recura-white">
                {t('app.name')}
              </h1>
              <p className="text-xs font-medium text-recura-slate-muted">
                {t('profile.signedInAs')} <span className="text-recura-white">{user.email}</span>
              </p>
            </div>
          </div>

          <button
            type="button"
            disabled={logoutMutation.isPending}
            onClick={() => logoutMutation.mutate()}
            className="rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-1.5 text-xs font-semibold text-recura-slate-muted transition-colors hover:text-recura-white disabled:opacity-60"
          >
            {logoutMutation.isPending ? t('profile.signingOut') : t('profile.signOut')}
          </button>
        </header>

        <div
          className="my-6 h-0.5 w-full rounded-full"
          style={{ background: 'var(--recura-gradient)' }}
        />

        <h2 className="mb-4 text-lg font-semibold text-recura-white">{t('profile.title')}</h2>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <label
                htmlFor="profile-currency"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('profile.baseCurrencyLabel')}
              </label>
              <select
                id="profile-currency"
                name="baseCurrency"
                value={baseCurrency}
                onChange={(event) => setBaseCurrency(event.target.value)}
                className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2.5 text-sm text-recura-white focus:border-recura-cyan focus:outline-none"
              >
                {COMMON_CURRENCIES.map((code) => (
                  <option key={code} value={code}>
                    {code}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label
                htmlFor="profile-locale"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('profile.localeLabel')}
              </label>
              <select
                id="profile-locale"
                name="locale"
                value={locale}
                onChange={(event) => setLocale(event.target.value === 'pl' ? 'pl' : 'en')}
                className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2.5 text-sm text-recura-white focus:border-recura-cyan focus:outline-none"
              >
                <option value="en">{t('profile.localeEn')}</option>
                <option value="pl">{t('profile.localePl')}</option>
              </select>
            </div>
          </div>

          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <label
                htmlFor="profile-timezone"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('profile.timezoneLabel')}
              </label>
              <select
                id="profile-timezone"
                name="timezone"
                value={timezone}
                onChange={(event) => setTimezone(event.target.value)}
                className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2.5 text-sm text-recura-white focus:border-recura-cyan focus:outline-none"
              >
                {timezones.map((tz) => (
                  <option key={tz} value={tz}>
                    {tz}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label
                htmlFor="profile-notify-time"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('profile.notifyTimeLabel')}
              </label>
              <input
                id="profile-notify-time"
                name="notifyTimeLocal"
                type="time"
                required
                value={notifyTime}
                onChange={(event) => setNotifyTime(event.target.value)}
                className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2.5 text-sm text-recura-white tabular-nums focus:border-recura-cyan focus:outline-none"
              />
            </div>
          </div>

          {updateProfileMutation.isSuccess ? (
            <p
              role="status"
              className="rounded-lg border border-recura-mint/30 bg-emerald-950/30 px-3 py-2 text-sm text-recura-mint"
            >
              {t('profile.savedMessage')}
            </p>
          ) : null}

          {updateProfileMutation.isError ? (
            <p
              role="alert"
              className="rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
            >
              {t('profile.errorMessage')}
            </p>
          ) : null}

          <button
            type="submit"
            disabled={updateProfileMutation.isPending}
            className="w-full rounded-lg px-4 py-2.5 text-sm font-semibold text-recura-navy transition-opacity hover:opacity-95 disabled:opacity-60"
            style={{ background: 'var(--recura-gradient)' }}
          >
            {updateProfileMutation.isPending ? t('profile.savingButton') : t('profile.saveButton')}
          </button>
        </form>

        <footer className="mt-8 flex items-center justify-between rounded-xl bg-recura-navy px-4 py-3 text-sm">
          <span className="text-recura-slate-muted">{t('health.label')}</span>
          <span className="inline-flex items-center gap-2 font-medium tabular-nums">
            <span className={`h-2.5 w-2.5 rounded-full ${statusColorClass}`} aria-hidden="true" />
            {statusText}
          </span>
        </footer>
      </section>
    </main>
  );
}
