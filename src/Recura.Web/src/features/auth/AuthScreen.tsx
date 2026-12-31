import { Eye, EyeOff, Monitor, Moon, Sun } from 'lucide-react';
import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useAuthConfigQuery, useLoginMutation, useRegisterMutation } from '../../api/auth';
import { ApiError } from '../../api/client';
import { useOidcExchangeMutation, usePublicOidcProvidersQuery } from '../../api/oidc';
import { RecuraLogo } from '../../components/RecuraLogo';
import { useTheme, type ThemePreference } from '../../hooks/useTheme';
import { formatMoney } from '../../utils/formatMoney';
import { PasswordResetPanel } from './PasswordResetPanel';

type AuthMode = 'login' | 'register';

const LANGUAGES = [
  { code: 'en', label: 'EN' },
  { code: 'pl', label: 'PL' },
] as const;

const THEME_OPTIONS: ReadonlyArray<{
  value: ThemePreference;
  labelKey: 'theme.system' | 'theme.light' | 'theme.dark';
  icon: typeof Monitor;
}> = [
  { value: 'system', labelKey: 'theme.system', icon: Monitor },
  { value: 'light', labelKey: 'theme.light', icon: Sun },
  { value: 'dark', labelKey: 'theme.dark', icon: Moon },
];

function readResetTokenFromLocation(): string | null {
  if (typeof window === 'undefined') {
    return null;
  }
  const hash = window.location.hash.startsWith('#')
    ? window.location.hash.slice(1)
    : window.location.hash;
  if (hash) {
    const fromHash = new URLSearchParams(hash).get('reset_token');
    if (fromHash) {
      return fromHash;
    }
  }
  return new URLSearchParams(window.location.search).get('reset_token');
}

export function AuthScreen() {
  const { t, i18n } = useTranslation();
  const { theme, setTheme } = useTheme();
  const configQuery = useAuthConfigQuery();
  const oidcProvidersQuery = usePublicOidcProvidersQuery();
  const oidcExchangeMutation = useOidcExchangeMutation();
  const loginMutation = useLoginMutation();
  const registerMutation = useRegisterMutation();

  const isConfigLoading = configQuery.isLoading;
  const isConfigError = configQuery.isError;
  const allowRegistration = configQuery.data?.allowRegistration ?? false;
  const passwordResetEnabled = configQuery.data?.passwordResetEnabled ?? false;
  const oidcProviders = oidcProvidersQuery.data ?? [];

  const [mode, setMode] = useState<AuthMode>('login');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [oidcError, setOidcError] = useState<string | null>(() => {
    if (typeof window === 'undefined') {
      return null;
    }
    return new URLSearchParams(window.location.search).get('oidc_error');
  });
  const oidcExchangedRef = useRef(false);
  const [resetToken] = useState(readResetTokenFromLocation);
  const [resetView, setResetView] = useState<'none' | 'forgot' | 'reset'>(
    resetToken ? 'reset' : 'none',
  );

  useEffect(() => {
    if (typeof window === 'undefined') {
      return;
    }
    const params = new URLSearchParams(window.location.search);
    const code = params.get('oidc_code');
    const hasResetInUrl =
      params.has('reset_token') ||
      new URLSearchParams(window.location.hash.replace(/^#/, '')).has('reset_token');

    if (code && !oidcExchangedRef.current) {
      oidcExchangedRef.current = true;
      window.history.replaceState(null, '', window.location.pathname);
      oidcExchangeMutation.mutate(code, {
        onError: () => setOidcError('exchange_failed'),
      });
    } else if (params.has('oidc_error') || hasResetInUrl) {
      window.history.replaceState(null, '', window.location.pathname);
    }
  }, [oidcExchangeMutation]);

  const leaveResetView = () => {
    setResetView('none');
  };

  const loginTabRef = useRef<HTMLButtonElement>(null);
  const registerTabRef = useRef<HTMLButtonElement>(null);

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

  const resetMutationErrors = () => {
    if (loginMutation.isError) {
      loginMutation.reset();
    }
    if (registerMutation.isError) {
      registerMutation.reset();
    }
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

  const handleTabKeyDown = (event: KeyboardEvent<HTMLButtonElement>, current: AuthMode) => {
    if (
      event.key === 'ArrowRight' ||
      event.key === 'ArrowLeft' ||
      event.key === 'Home' ||
      event.key === 'End'
    ) {
      event.preventDefault();
      const next: AuthMode =
        event.key === 'Home'
          ? 'login'
          : event.key === 'End'
            ? 'register'
            : current === 'login'
              ? 'register'
              : 'login';
      switchMode(next);
      (next === 'login' ? loginTabRef : registerTabRef).current?.focus();
    }
  };

  const controls = (
    <div className="flex items-center gap-2">
      <div className="ui-segmented" role="group" aria-label={t('theme.label')}>
        {THEME_OPTIONS.map(({ value, labelKey, icon: Icon }) => (
          <button
            key={value}
            type="button"
            aria-pressed={theme === value}
            aria-label={t(labelKey)}
            title={t(labelKey)}
            onClick={() => setTheme(value)}
            className="ui-segmented-btn px-2"
          >
            <Icon size={14} strokeWidth={1.5} aria-hidden="true" />
          </button>
        ))}
      </div>

      <div className="ui-segmented" role="group" aria-label={t('app.languageLabel')}>
        {LANGUAGES.map((lang) => {
          const isActive = i18n.language.startsWith(lang.code);
          return (
            <button
              key={lang.code}
              type="button"
              aria-pressed={isActive}
              onClick={() => void i18n.changeLanguage(lang.code)}
              className="ui-segmented-btn"
            >
              {lang.label}
            </button>
          );
        })}
      </div>
    </div>
  );

  return (
    <main className="grid min-h-svh grid-cols-1 bg-[var(--ui-bg)] text-[var(--ui-text)] lg:grid-cols-2">
      {/* Editorial left panel (desktop only) */}
      <aside className="hidden flex-col justify-between border-r border-[var(--ui-border)] bg-[var(--ui-sidebar)] p-12 lg:flex xl:p-16">
        <div className="flex items-center gap-2.5">
          <RecuraLogo alt={t('app.logoAlt')} size={26} />
          <h1 className="font-display text-xl font-medium tracking-[-0.015em] text-[var(--ui-text)]">
            {t('app.name')}
          </h1>
        </div>

        <div className="max-w-md space-y-10">
          <p className="font-display text-[2rem] leading-[1.2] font-medium tracking-[-0.02em] text-[var(--ui-text)]">
            {t('app.tagline')}
          </p>

          <ul aria-hidden="true" className="ui-ledger-list text-sm">
            <li className="flex items-baseline justify-between gap-4 py-3">
              <span className="min-w-0">
                <span className="block font-medium text-[var(--ui-text)]">Spotify Family</span>
                <span className="block text-xs text-[var(--ui-warning)]">
                  {t('auth.preview.today')}
                </span>
              </span>
              <span className="shrink-0 font-medium text-[var(--ui-text)] tabular-nums">
                {formatMoney(37.99, 'PLN', i18n.language)}
              </span>
            </li>
            <li className="flex items-baseline justify-between gap-4 py-3">
              <span className="min-w-0">
                <span className="block font-medium text-[var(--ui-text)]">Hetzner Cloud</span>
                <span className="block text-xs text-[var(--ui-text-muted)]">
                  {t('auth.preview.anchor')}
                </span>
              </span>
              <span className="shrink-0 font-medium text-[var(--ui-text)] tabular-nums">
                {formatMoney(5.83, 'EUR', i18n.language)}
              </span>
            </li>
            <li className="flex items-baseline justify-between gap-4 py-3">
              <span className="min-w-0">
                <span className="block font-medium text-[var(--ui-text)]">Bitwarden</span>
                <span className="block text-xs text-[var(--ui-text-muted)]">
                  {t('auth.preview.yearly')}
                </span>
              </span>
              <span className="shrink-0 font-medium text-[var(--ui-text)] tabular-nums">
                {formatMoney(40.0, 'PLN', i18n.language)}
              </span>
            </li>
          </ul>
        </div>

        <p className="text-xs text-[var(--ui-text-muted)]">{t('auth.privacyFootnote')}</p>
      </aside>

      {/* Form column */}
      <div className="flex min-h-svh flex-col px-5 py-6 sm:px-8 lg:px-12 lg:py-10">
        <div className="flex items-center justify-between gap-4 lg:justify-end">
          <div className="flex items-center gap-2 lg:hidden">
            <RecuraLogo alt={t('app.logoAlt')} size={24} />
            <span className="font-display text-lg font-medium tracking-[-0.015em] text-[var(--ui-text)]">
              {t('app.name')}
            </span>
          </div>
          {controls}
        </div>

        <section className="mx-auto mt-10 flex w-full max-w-sm flex-col justify-center lg:my-auto lg:mt-auto">
          <div className="mb-7 space-y-2">
            <h2 className="font-display text-[1.75rem] leading-[1.15] font-medium tracking-[-0.02em] text-[var(--ui-text)] sm:text-[2rem]">
              {resetView === 'forgot'
                ? t('auth.forgot.title')
                : resetView === 'reset'
                  ? t('auth.reset.title')
                  : effectiveMode === 'login'
                    ? t('auth.loginTitle')
                    : t('auth.registerTitle')}
            </h2>
            <p className="text-sm leading-relaxed text-[var(--ui-text-secondary)] lg:hidden">
              {t('app.tagline')}
            </p>
          </div>

          {resetView !== 'none' ? (
            <PasswordResetPanel
              token={resetView === 'reset' ? resetToken : null}
              onBack={leaveResetView}
            />
          ) : (
            <>
              {isConfigLoading ? (
                <p role="status" className="mb-5 text-xs text-[var(--ui-text-muted)]">
                  {t('auth.loadingConfig')}
                </p>
              ) : isConfigError ? (
                <div
                  role="alert"
                  className="ui-alert-error mb-5 flex items-center justify-between gap-3 px-3.5 py-2.5 text-xs"
                >
                  <span>{t('auth.configError')}</span>
                  <button
                    type="button"
                    onClick={() => void configQuery.refetch()}
                    className="ui-btn-secondary shrink-0 px-2.5 py-1 text-xs"
                  >
                    {t('errors.retry')}
                  </button>
                </div>
              ) : allowRegistration ? (
                <div
                  className="ui-segmented mb-6 grid w-full grid-cols-2"
                  role="tablist"
                  aria-label={t('auth.modeLabel')}
                >
                  <button
                    ref={loginTabRef}
                    id="auth-tab-login"
                    type="button"
                    role="tab"
                    aria-selected={effectiveMode === 'login'}
                    aria-controls="auth-panel"
                    tabIndex={effectiveMode === 'login' ? 0 : -1}
                    onClick={() => switchMode('login')}
                    onKeyDown={(event) => handleTabKeyDown(event, 'login')}
                    className="ui-segmented-btn py-2 text-sm"
                  >
                    {t('auth.loginTab')}
                  </button>
                  <button
                    ref={registerTabRef}
                    id="auth-tab-register"
                    type="button"
                    role="tab"
                    aria-selected={effectiveMode === 'register'}
                    aria-controls="auth-panel"
                    tabIndex={effectiveMode === 'register' ? 0 : -1}
                    onClick={() => switchMode('register')}
                    onKeyDown={(event) => handleTabKeyDown(event, 'register')}
                    className="ui-segmented-btn py-2 text-sm"
                  >
                    {t('auth.registerTab')}
                  </button>
                </div>
              ) : (
                <p className="ui-inset mb-6 px-3 py-2 text-xs text-[var(--ui-text-secondary)]">
                  {t('auth.registrationDisabled')}
                </p>
              )}

              <div
                id="auth-panel"
                role={allowRegistration ? 'tabpanel' : undefined}
                aria-labelledby={
                  allowRegistration
                    ? effectiveMode === 'login'
                      ? 'auth-tab-login'
                      : 'auth-tab-register'
                    : undefined
                }
              >
                <form onSubmit={handleSubmit} className="space-y-4">
                  <div>
                    <label
                      htmlFor="auth-email"
                      className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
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
                      onChange={(event) => {
                        setEmail(event.target.value);
                        resetMutationErrors();
                      }}
                      placeholder={t('auth.emailPlaceholder')}
                      className="ui-input py-2.5"
                    />
                  </div>

                  <div>
                    <label
                      htmlFor="auth-password"
                      className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                    >
                      {t('auth.passwordLabel')}
                    </label>
                    {effectiveMode === 'register' ? (
                      <p
                        id="auth-password-hint"
                        className="mb-1.5 text-xs text-[var(--ui-text-muted)]"
                      >
                        {t('auth.passwordHint')}
                      </p>
                    ) : null}
                    <div className="relative">
                      <input
                        id="auth-password"
                        name="password"
                        type={showPassword ? 'text' : 'password'}
                        autoComplete={
                          effectiveMode === 'login' ? 'current-password' : 'new-password'
                        }
                        minLength={effectiveMode === 'register' ? 8 : undefined}
                        maxLength={128}
                        enterKeyHint="done"
                        required
                        aria-describedby={
                          effectiveMode === 'register' ? 'auth-password-hint' : undefined
                        }
                        value={password}
                        onChange={(event) => {
                          setPassword(event.target.value);
                          resetMutationErrors();
                        }}
                        className="ui-input py-2.5 pr-12"
                      />
                      <button
                        type="button"
                        aria-label={showPassword ? t('auth.hidePassword') : t('auth.showPassword')}
                        aria-pressed={showPassword}
                        onClick={() => setShowPassword((prev) => !prev)}
                        className="absolute top-1/2 right-1 inline-flex min-h-9 min-w-9 -translate-y-1/2 items-center justify-center rounded-md text-[var(--ui-text-muted)] transition-colors hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)]"
                      >
                        {showPassword ? (
                          <EyeOff size={16} strokeWidth={1.5} aria-hidden="true" />
                        ) : (
                          <Eye size={16} strokeWidth={1.5} aria-hidden="true" />
                        )}
                      </button>
                    </div>
                  </div>

                  {effectiveMode === 'login' && passwordResetEnabled ? (
                    <button
                      type="button"
                      onClick={() => setResetView('forgot')}
                      className="text-xs text-[var(--ui-text-muted)] underline underline-offset-2 hover:text-[var(--ui-text)]"
                    >
                      {t('auth.forgotLink')}
                    </button>
                  ) : null}

                  {activeMutation.isError ? (
                    <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
                      {resolveErrorMessage(activeMutation.error)}
                    </p>
                  ) : null}

                  {oidcError ? (
                    <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
                      {t(`auth.oidcErrors.${oidcError}`, {
                        defaultValue: t('auth.oidcErrors.generic'),
                      })}
                    </p>
                  ) : null}

                  <button
                    type="submit"
                    disabled={activeMutation.isPending || oidcExchangeMutation.isPending}
                    className="ui-btn-primary mt-2 w-full py-2.5"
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

                {oidcProviders.length > 0 ? (
                  <div className="mt-6 space-y-3 border-t border-[var(--ui-border)] pt-5">
                    <p className="text-center text-xs text-[var(--ui-text-muted)]">
                      {t('auth.oidcDivider')}
                    </p>
                    <div className="space-y-2">
                      {oidcProviders.map((provider) => (
                        <a
                          key={provider.id}
                          href={`/api/v1/auth/oidc/${encodeURIComponent(provider.slug)}/login`}
                          className="ui-btn-secondary flex w-full items-center justify-center py-2.5 text-sm"
                        >
                          {t('auth.oidcSignInWith', { provider: provider.displayName })}
                        </a>
                      ))}
                    </div>
                  </div>
                ) : null}
              </div>
            </>
          )}

          <p className="mt-8 text-xs text-[var(--ui-text-muted)] lg:hidden">
            {t('auth.privacyFootnote')}
          </p>
        </section>
      </div>
    </main>
  );
}
