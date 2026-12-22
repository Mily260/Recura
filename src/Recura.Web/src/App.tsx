import { useEffect, useState, useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { useLogoutMutation, useMeQuery } from './api/auth';
import { getTokens, subscribeTokens } from './api/tokenStorage';
import { AuthScreen } from './features/auth/AuthScreen';
import { ProfileSettings } from './features/auth/ProfileSettings';
import { DashboardPage } from './features/dashboard/DashboardPage';
import { ManageDataPortability } from './features/settings/ManageDataPortability';
import { ManageNotifications } from './features/settings/ManageNotifications';
import { ManageTaxonomies } from './features/settings/ManageTaxonomies';
import { usePwaStatus } from './hooks/usePwaStatus';

const PRIVACY_MODE_STORAGE_KEY = 'recura.privacyMode';
const LANGUAGES = [
  { code: 'en', label: 'EN' },
  { code: 'pl', label: 'PL' },
] as const;

type AppTab = 'dashboard' | 'settings';

function readInitialPrivacyMode(): boolean {
  if (typeof window === 'undefined') {
    return false;
  }
  try {
    return window.localStorage.getItem(PRIVACY_MODE_STORAGE_KEY) === 'true';
  } catch {
    return false;
  }
}

export function App() {
  const { t, i18n } = useTranslation();
  const tokens = useSyncExternalStore(subscribeTokens, getTokens);
  const meQuery = useMeQuery(tokens !== null);
  const logoutMutation = useLogoutMutation();
  const { isOnline, canInstall, promptInstall } = usePwaStatus();

  const [activeTab, setActiveTab] = useState<AppTab>('dashboard');
  const [privacyMode, setPrivacyMode] = useState<boolean>(readInitialPrivacyMode);

  useEffect(() => {
    const userLocale = meQuery.data?.locale;
    if (
      userLocale &&
      (userLocale === 'en' || userLocale === 'pl') &&
      i18n.language !== userLocale
    ) {
      void i18n.changeLanguage(userLocale);
    }
  }, [meQuery.data?.locale, i18n]);

  const togglePrivacyMode = () => {
    setPrivacyMode((prev) => {
      const next = !prev;
      try {
        window.localStorage.setItem(PRIVACY_MODE_STORAGE_KEY, String(next));
      } catch {
        // Ignore storage write errors.
      }
      return next;
    });
  };

  if (!tokens) {
    return <AuthScreen />;
  }

  if (meQuery.isLoading) {
    return (
      <main className="flex min-h-screen items-center justify-center bg-recura-navy px-6 text-recura-slate-muted">
        <p className="text-sm">{t('app.loadingSession')}</p>
      </main>
    );
  }

  if (!meQuery.data) {
    return <AuthScreen />;
  }

  return (
    <div className="min-h-screen bg-recura-navy text-recura-white">
      <header className="safe-header sticky top-0 z-10 border-b border-recura-surface-elevated bg-recura-surface/95 backdrop-blur">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-2.5 px-4 py-3 sm:gap-3 sm:px-6">
          <div className="flex flex-wrap items-center gap-3 sm:gap-5">
            <div className="flex items-center gap-2.5">
              <img src="/favicon.svg" alt={t('app.logoAlt')} className="h-8 w-8" />
              <span className="font-display text-xl font-bold tracking-tight text-recura-white">
                {t('app.name')}
              </span>
            </div>

            <nav
              aria-label={t('nav.label')}
              className="flex flex-wrap items-center gap-1 rounded-lg bg-recura-navy p-1"
            >
              <button
                type="button"
                aria-current={activeTab === 'dashboard' ? 'page' : undefined}
                onClick={() => setActiveTab('dashboard')}
                className={`rounded-md px-3 py-1.5 text-xs font-semibold transition-colors sm:text-sm ${
                  activeTab === 'dashboard'
                    ? 'bg-recura-surface-elevated text-recura-white'
                    : 'text-recura-slate-muted hover:text-recura-white'
                }`}
              >
                {t('nav.dashboard')}
              </button>
              <button
                type="button"
                aria-current={activeTab === 'settings' ? 'page' : undefined}
                onClick={() => setActiveTab('settings')}
                className={`rounded-md px-3 py-1.5 text-xs font-semibold transition-colors sm:text-sm ${
                  activeTab === 'settings'
                    ? 'bg-recura-surface-elevated text-recura-white'
                    : 'text-recura-slate-muted hover:text-recura-white'
                }`}
              >
                {t('nav.settings')}
              </button>
            </nav>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {canInstall ? (
              <button
                type="button"
                onClick={() => void promptInstall()}
                className="inline-flex items-center gap-1.5 rounded-lg border border-recura-cyan/40 bg-sky-950/30 px-2.5 py-1.5 text-xs font-semibold text-recura-cyan transition-colors hover:border-recura-cyan hover:text-recura-white"
              >
                <svg
                  aria-hidden="true"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth="2"
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  className="h-3.5 w-3.5"
                >
                  <path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" />
                  <polyline points="7 10 12 15 17 10" />
                  <line x1="12" y1="15" x2="12" y2="3" />
                </svg>
                <span>{t('pwa.installApp')}</span>
              </button>
            ) : null}

            <button
              type="button"
              aria-pressed={privacyMode}
              onClick={togglePrivacyMode}
              className={`inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-xs font-semibold transition-colors ${
                privacyMode
                  ? 'border-recura-cyan/50 bg-sky-950/40 text-recura-cyan'
                  : 'border-recura-surface-elevated bg-recura-navy text-recura-slate-muted hover:text-recura-white'
              }`}
            >
              <svg
                aria-hidden="true"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth="2"
                strokeLinecap="round"
                strokeLinejoin="round"
                className="h-3.5 w-3.5"
              >
                {privacyMode ? (
                  <>
                    <path d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94" />
                    <path d="M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19" />
                    <line x1="1" y1="1" x2="23" y2="23" />
                  </>
                ) : (
                  <>
                    <path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8Z" />
                    <circle cx="12" cy="12" r="3" />
                  </>
                )}
              </svg>
              <span>{privacyMode ? t('nav.privacyShow') : t('nav.privacyHide')}</span>
            </button>

            <div
              className="flex items-center gap-1 rounded-lg bg-recura-navy p-1"
              role="group"
              aria-label={t('app.languageLabel')}
            >
              {LANGUAGES.map((lang) => {
                const isActive = i18n.language === lang.code;
                return (
                  <button
                    key={lang.code}
                    type="button"
                    onClick={() => void i18n.changeLanguage(lang.code)}
                    className={`rounded-md px-2 py-1 text-xs font-semibold transition-colors ${
                      isActive
                        ? 'bg-recura-surface-elevated text-recura-white'
                        : 'text-recura-slate-muted hover:text-recura-white'
                    }`}
                  >
                    {lang.label}
                  </button>
                );
              })}
            </div>

            <button
              type="button"
              disabled={logoutMutation.isPending}
              onClick={() => logoutMutation.mutate()}
              className="rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-1.5 text-xs font-semibold text-recura-slate-muted transition-colors hover:text-recura-white disabled:opacity-60"
            >
              {logoutMutation.isPending ? t('profile.signingOut') : t('profile.signOut')}
            </button>
          </div>
        </div>
      </header>

      {!isOnline ? (
        <div
          role="status"
          className="border-b border-amber-500/40 bg-amber-950/50 px-4 py-2 text-center text-xs font-medium text-amber-200 sm:px-6"
        >
          <span className="inline-flex items-center justify-center gap-1.5">
            <svg
              aria-hidden="true"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              strokeWidth="2"
              strokeLinecap="round"
              strokeLinejoin="round"
              className="h-3.5 w-3.5 shrink-0"
            >
              <line x1="1" y1="1" x2="23" y2="23" />
              <path d="M16.72 11.06A10.94 10.94 0 0 1 19 12.55" />
              <path d="M5 12.55a10.94 10.94 0 0 1 5.17-2.39" />
              <path d="M10.71 5.05A16 16 0 0 1 22.58 9" />
              <path d="M1.42 9a15.91 15.91 0 0 1 4.7-2.88" />
              <path d="M8.53 16.11a6 6 0 0 1 6.95 0" />
              <line x1="12" y1="20" x2="12.01" y2="20" />
            </svg>
            <span>{t('pwa.offlineBanner')}</span>
          </span>
        </div>
      ) : null}

      <main className="safe-main mx-auto max-w-6xl px-4 pt-6 sm:px-6 sm:pt-8">
        {activeTab === 'dashboard' ? (
          <DashboardPage user={meQuery.data} privacyMode={privacyMode} />
        ) : (
          <div className="mx-auto max-w-3xl space-y-6">
            <ProfileSettings key={meQuery.data.id} user={meQuery.data} />
            <ManageNotifications />
            <ManageTaxonomies />
            <ManageDataPortability />
          </div>
        )}
      </main>
    </div>
  );
}

export default App;
