import { useTranslation } from 'react-i18next';
import { useHealthQuery } from './api/health';

const LANGUAGES = [
  { code: 'en', label: 'EN' },
  { code: 'pl', label: 'PL' },
] as const;

export function App() {
  const { t, i18n } = useTranslation();
  const healthQuery = useHealthQuery();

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
              <p className="text-xs font-medium text-recura-cyan">{t('app.phaseBadge')}</p>
            </div>
          </div>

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
                  className={`rounded-md px-2.5 py-1 text-xs font-semibold transition-colors ${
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
        </header>

        <div
          className="my-6 h-0.5 w-full rounded-full"
          style={{ background: 'var(--recura-gradient)' }}
        />

        <p className="text-base text-recura-white">{t('app.tagline')}</p>
        <p className="mt-2 text-sm text-recura-slate-muted">{t('app.readyMessage')}</p>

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

export default App;
