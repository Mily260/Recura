import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useAuthConfigQuery, useLoginMutation, useRegisterMutation } from '../../api/auth';
import { ApiError } from '../../api/client';

type AuthMode = 'login' | 'register';

const LANGUAGES = [
  { code: 'en', label: 'EN' },
  { code: 'pl', label: 'PL' },
] as const;

export function AuthScreen() {
  const { t, i18n } = useTranslation();
  const configQuery = useAuthConfigQuery();
  const loginMutation = useLoginMutation();
  const registerMutation = useRegisterMutation();

  const allowRegistration = configQuery.data?.allowRegistration ?? true;

  const [mode, setMode] = useState<AuthMode>('login');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);

  const effectiveMode: AuthMode = mode === 'register' && !allowRegistration ? 'login' : mode;
  const activeMutation = effectiveMode === 'login' ? loginMutation : registerMutation;

  const resolveErrorMessage = (error: unknown): string => {
    if (error instanceof ApiError) {
      if (error.status === 401) {
        return t('auth.errors.invalidCredentials');
      }
      if (error.status === 409) {
        return t('auth.errors.emailTaken');
      }
      if (error.status === 403) {
        return t('auth.errors.registrationDisabled');
      }
      if (error.status === 400) {
        return t('auth.errors.validationFailed');
      }
    }

    return t('auth.errors.generic');
  };

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (effectiveMode === 'login') {
      loginMutation.mutate({ email, password });
    } else {
      registerMutation.mutate({ email, password });
    }
  };

  const switchMode = (nextMode: AuthMode) => {
    setMode(nextMode);
    loginMutation.reset();
    registerMutation.reset();
  };

  return (
    <main className="flex min-h-screen flex-col items-center justify-center bg-recura-navy px-6 py-12 text-recura-white">
      <section className="w-full max-w-md rounded-2xl border border-recura-surface-elevated bg-recura-surface p-8 shadow-2xl">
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

        {allowRegistration ? (
          <div
            className="mb-6 grid grid-cols-2 gap-1 rounded-lg bg-recura-navy p-1"
            role="tablist"
            aria-label={t('auth.modeLabel')}
          >
            <button
              type="button"
              role="tab"
              aria-selected={effectiveMode === 'login'}
              onClick={() => switchMode('login')}
              className={`rounded-md px-3 py-2 text-sm font-semibold transition-colors ${
                effectiveMode === 'login'
                  ? 'bg-recura-surface-elevated text-recura-white'
                  : 'text-recura-slate-muted hover:text-recura-white'
              }`}
            >
              {t('auth.loginTab')}
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={effectiveMode === 'register'}
              onClick={() => switchMode('register')}
              className={`rounded-md px-3 py-2 text-sm font-semibold transition-colors ${
                effectiveMode === 'register'
                  ? 'bg-recura-surface-elevated text-recura-white'
                  : 'text-recura-slate-muted hover:text-recura-white'
              }`}
            >
              {t('auth.registerTab')}
            </button>
          </div>
        ) : (
          <p className="mb-6 rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-xs text-recura-slate-muted">
            {t('auth.registrationDisabled')}
          </p>
        )}

        <h2 className="mb-4 text-lg font-semibold text-recura-white">
          {effectiveMode === 'login' ? t('auth.loginTitle') : t('auth.registerTitle')}
        </h2>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div>
            <label
              htmlFor="auth-email"
              className="mb-1.5 block text-sm font-medium text-recura-white"
            >
              {t('auth.emailLabel')}
            </label>
            <input
              id="auth-email"
              name="email"
              type="email"
              autoComplete="username"
              spellCheck={false}
              enterKeyHint="next"
              required
              value={email}
              onChange={(event) => setEmail(event.target.value)}
              placeholder={t('auth.emailPlaceholder')}
              className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3.5 py-2.5 text-sm text-recura-white placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none"
            />
          </div>

          <div>
            <label
              htmlFor="auth-password"
              className="mb-1.5 block text-sm font-medium text-recura-white"
            >
              {t('auth.passwordLabel')}
            </label>
            {effectiveMode === 'register' ? (
              <p id="auth-password-hint" className="mb-1.5 text-xs text-recura-slate-muted">
                {t('auth.passwordHint')}
              </p>
            ) : null}
            <div className="relative">
              <input
                id="auth-password"
                name="password"
                type={showPassword ? 'text' : 'password'}
                autoComplete={effectiveMode === 'login' ? 'current-password' : 'new-password'}
                minLength={effectiveMode === 'register' ? 8 : undefined}
                maxLength={128}
                enterKeyHint="done"
                required
                aria-describedby={effectiveMode === 'register' ? 'auth-password-hint' : undefined}
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3.5 py-2.5 pr-24 text-sm text-recura-white placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none"
              />
              <button
                type="button"
                aria-pressed={showPassword}
                onClick={() => setShowPassword((prev) => !prev)}
                className="absolute top-1/2 right-2 -translate-y-1/2 rounded-md px-2 py-1 text-xs font-medium text-recura-slate-muted hover:text-recura-white"
              >
                {showPassword ? t('auth.hidePassword') : t('auth.showPassword')}
              </button>
            </div>
          </div>

          {activeMutation.isError ? (
            <p
              role="alert"
              className="rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
            >
              {resolveErrorMessage(activeMutation.error)}
            </p>
          ) : null}

          <button
            type="submit"
            disabled={activeMutation.isPending}
            className="w-full rounded-lg px-4 py-2.5 text-sm font-semibold text-recura-navy transition-opacity hover:opacity-95 disabled:opacity-60"
            style={{ background: 'var(--recura-gradient)' }}
          >
            {effectiveMode === 'login'
              ? activeMutation.isPending
                ? t('auth.loginSubmitting')
                : t('auth.loginSubmit')
              : activeMutation.isPending
                ? t('auth.registerSubmitting')
                : t('auth.registerSubmit')}
          </button>
        </form>
      </section>
    </main>
  );
}
