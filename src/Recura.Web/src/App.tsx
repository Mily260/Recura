import {
  BarChart3,
  CalendarDays,
  Download,
  Eye,
  EyeOff,
  LayoutGrid,
  LogOut,
  Monitor,
  Moon,
  MoreHorizontal,
  Plus,
  Repeat,
  SlidersHorizontal,
  Sun,
  WifiOff,
  X,
} from 'lucide-react';
import { useQueryClient } from '@tanstack/react-query';
import { Suspense, lazy, useEffect, useId, useRef, useState, useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { useLogoutMutation, useMeQuery, useUpdateProfileMutation } from './api/auth';
import type { UserProfile } from './api/authTypes';
import { isUnauthorizedError, readJwtSubject } from './api/client';
import type { Subscription } from './api/coreTypes';
import { usePriceChangesQuery } from './api/priceHistory';
import { useCategoriesQuery, useDashboardQuery, usePaymentMethodsQuery } from './api/subscriptions';
import { clearTokens, getTokens, subscribeTokens } from './api/tokenStorage';
import { RecuraLogo } from './components/RecuraLogo';
import { AuthScreen } from './features/auth/AuthScreen';
import { DashboardPage } from './features/dashboard/DashboardPage';
import { SubscriptionsPage } from './features/subscriptions/SubscriptionsPage';
import { usePwaStatus } from './hooks/usePwaStatus';
import { useTheme, type ThemePreference } from './hooks/useTheme';

const loadAnalyticsPage = () =>
  import('./features/analytics/AnalyticsPage').then((mod) => ({ default: mod.AnalyticsPage }));
const loadCalendarPage = () =>
  import('./features/calendar/CalendarPage').then((mod) => ({ default: mod.CalendarPage }));
const loadSettingsPage = () =>
  import('./features/settings/SettingsPage').then((mod) => ({ default: mod.SettingsPage }));
const loadSubscriptionModal = () =>
  import('./features/subscriptions/SubscriptionModal').then((mod) => ({
    default: mod.SubscriptionModal,
  }));

const AnalyticsPage = lazy(loadAnalyticsPage);
const CalendarPage = lazy(loadCalendarPage);
const SettingsPage = lazy(loadSettingsPage);
const SubscriptionModal = lazy(loadSubscriptionModal);

function prefetchView(view: AppView): void {
  if (view === 'calendar') {
    void loadCalendarPage();
  } else if (view === 'analytics') {
    void loadAnalyticsPage();
  } else if (view === 'settings') {
    void loadSettingsPage();
  }
}

const PRIVACY_MODE_STORAGE_KEY = 'recura.privacyMode';
const DESKTOP_MEDIA_QUERY = '(min-width: 1024px)';

const LANGUAGES = [
  { code: 'en', label: 'EN' },
  { code: 'pl', label: 'PL' },
] as const;

type AppView = 'overview' | 'subscriptions' | 'calendar' | 'analytics' | 'settings';

const VIEW_PATHS: Record<AppView, string> = {
  overview: '/',
  subscriptions: '/subscriptions',
  calendar: '/calendar',
  analytics: '/analytics',
  settings: '/settings',
};

function parseViewFromPath(pathname: string): AppView {
  const normalized = pathname.toLowerCase().replace(/\/+$/, '') || '/';
  if (normalized === '/subscriptions') {
    return 'subscriptions';
  }
  if (normalized === '/calendar') {
    return 'calendar';
  }
  if (normalized === '/analytics') {
    return 'analytics';
  }
  if (normalized === '/settings') {
    return 'settings';
  }
  return 'overview';
}

const NAV_ITEMS: ReadonlyArray<{
  id: AppView;
  labelKey:
    'nav.overview' | 'nav.subscriptions' | 'nav.calendar' | 'nav.analytics' | 'nav.settings';
  icon: typeof LayoutGrid;
}> = [
  { id: 'overview', labelKey: 'nav.overview', icon: LayoutGrid },
  { id: 'subscriptions', labelKey: 'nav.subscriptions', icon: Repeat },
  { id: 'calendar', labelKey: 'nav.calendar', icon: CalendarDays },
  { id: 'analytics', labelKey: 'nav.analytics', icon: BarChart3 },
  { id: 'settings', labelKey: 'nav.settings', icon: SlidersHorizontal },
];

const THEME_OPTIONS: ReadonlyArray<{
  value: ThemePreference;
  labelKey: 'theme.system' | 'theme.light' | 'theme.dark';
  icon: typeof Monitor;
}> = [
  { value: 'system', labelKey: 'theme.system', icon: Monitor },
  { value: 'light', labelKey: 'theme.light', icon: Sun },
  { value: 'dark', labelKey: 'theme.dark', icon: Moon },
];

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

function subscribeIsDesktop(callback: () => void): () => void {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
    return () => {};
  }
  const mql = window.matchMedia(DESKTOP_MEDIA_QUERY);
  mql.addEventListener('change', callback);
  return () => mql.removeEventListener('change', callback);
}

function getIsDesktopSnapshot(): boolean {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
    return true;
  }
  return window.matchMedia(DESKTOP_MEDIA_QUERY).matches;
}

function useIsDesktop(): boolean {
  return useSyncExternalStore(subscribeIsDesktop, getIsDesktopSnapshot, () => true);
}

interface AuthenticatedShellProps {
  user: UserProfile;
  activeView: AppView;
  onChangeView: (view: AppView) => void;
  privacyMode: boolean;
  onTogglePrivacyMode: () => void;
}

function AuthenticatedShell({
  user,
  activeView,
  onChangeView,
  privacyMode,
  onTogglePrivacyMode,
}: AuthenticatedShellProps) {
  const { t, i18n } = useTranslation();
  const isDesktop = useIsDesktop();
  const { theme, resolvedTheme, setTheme } = useTheme();
  const logoutMutation = useLogoutMutation();
  const updateProfileMutation = useUpdateProfileMutation();
  const { isOnline, canInstall, promptInstall } = usePwaStatus();

  const [modalOpen, setModalOpen] = useState(false);
  const categoriesQuery = useCategoriesQuery(modalOpen);
  const paymentMethodsQuery = usePaymentMethodsQuery(modalOpen);
  const [modalInitialTab, setModalInitialTab] = useState<'catalog' | 'form'>('catalog');
  const [editingSubscription, setEditingSubscription] = useState<Subscription | null>(null);
  const [underReviewFocusTick, setUnderReviewFocusTick] = useState(0);
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);
  const mobileMenuId = useId();
  const moreMenuRef = useRef<HTMLDivElement>(null);
  const mainRef = useRef<HTMLElement>(null);
  const previousViewRef = useRef<AppView>(activeView);

  useEffect(() => {
    if (previousViewRef.current !== activeView) {
      previousViewRef.current = activeView;
      if (typeof window !== 'undefined' && typeof window.scrollTo === 'function') {
        window.scrollTo({ top: 0, behavior: 'auto' });
      }
      const heading = mainRef.current?.querySelector<HTMLElement>('h1');
      if (heading) {
        heading.setAttribute('tabindex', '-1');
        heading.focus({ preventScroll: true });
      }
    }
  }, [activeView]);

  useEffect(() => {
    if (!mobileMenuOpen) {
      return;
    }

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setMobileMenuOpen(false);
      }
    };

    const handlePointerDown = (event: PointerEvent) => {
      if (moreMenuRef.current && !moreMenuRef.current.contains(event.target as Node)) {
        setMobileMenuOpen(false);
      }
    };

    document.addEventListener('keydown', handleKeyDown);
    document.addEventListener('pointerdown', handlePointerDown);
    return () => {
      document.removeEventListener('keydown', handleKeyDown);
      document.removeEventListener('pointerdown', handlePointerDown);
    };
  }, [mobileMenuOpen]);

  const openAddModal = (initialTab: 'catalog' | 'form' = 'catalog') => {
    setEditingSubscription(null);
    setModalInitialTab(initialTab);
    setModalOpen(true);
    setMobileMenuOpen(false);
  };

  const openEditModal = (subscription: Subscription) => {
    setEditingSubscription(subscription);
    setModalInitialTab('form');
    setModalOpen(true);
  };

  const handleLanguageChange = (nextLocale: 'en' | 'pl') => {
    void i18n.changeLanguage(nextLocale);
    if (user.locale !== nextLocale) {
      updateProfileMutation.mutate({
        baseCurrency: user.baseCurrency,
        timezone: user.timezone,
        locale: nextLocale,
        notifyTimeLocal: user.notifyTimeLocal,
      });
    }
  };

  const privacyLabel = privacyMode ? t('nav.privacyShow') : t('nav.privacyHide');
  const PrivacyIcon = privacyMode ? EyeOff : Eye;

  const themeLabel =
    theme === 'system'
      ? t('theme.systemWithCurrent', {
          current: resolvedTheme === 'dark' ? t('theme.dark') : t('theme.light'),
        })
      : theme === 'dark'
        ? t('theme.dark')
        : t('theme.light');

  const offlineBanner = !isOnline ? (
    <div
      role="status"
      className="border-b border-[var(--ui-border)] bg-[var(--ui-warning-bg)] px-4 py-2 text-center text-xs font-medium text-[var(--ui-warning-text)] sm:px-6"
    >
      <span className="inline-flex items-center justify-center gap-2">
        <WifiOff size={14} strokeWidth={1.5} aria-hidden="true" className="shrink-0" />
        <span>{t('pwa.offlineBanner')}</span>
      </span>
    </div>
  ) : null;

  const handleNavigateUnderReview = () => {
    setUnderReviewFocusTick((prev) => prev + 1);
    onChangeView('subscriptions');
  };

  const pageFallback = (
    <div
      role="status"
      aria-busy="true"
      className="py-12 text-center text-sm text-[var(--ui-text-secondary)]"
    >
      {t('app.loadingSession')}
    </div>
  );

  const pageContent =
    activeView === 'overview' ? (
      <DashboardPage
        user={user}
        privacyMode={privacyMode}
        onAddSubscription={() => openAddModal('catalog')}
        onAddManual={() => openAddModal('form')}
        onNavigateSubscriptions={() => onChangeView('subscriptions')}
        onNavigateUnderReview={handleNavigateUnderReview}
      />
    ) : activeView === 'subscriptions' ? (
      <SubscriptionsPage
        user={user}
        privacyMode={privacyMode}
        underReviewFocusTick={underReviewFocusTick}
        onAddSubscription={() => openAddModal('catalog')}
        onEditSubscription={openEditModal}
      />
    ) : (
      <Suspense fallback={pageFallback}>
        {activeView === 'calendar' ? (
          <CalendarPage user={user} privacyMode={privacyMode} />
        ) : activeView === 'analytics' ? (
          <AnalyticsPage
            user={user}
            privacyMode={privacyMode}
            onNavigateUnderReview={handleNavigateUnderReview}
          />
        ) : (
          <SettingsPage user={user} />
        )}
      </Suspense>
    );

  const modal = modalOpen ? (
    <Suspense fallback={null}>
      <SubscriptionModal
        open={modalOpen}
        initialTab={modalInitialTab}
        userTimezone={user.timezone}
        privacyMode={privacyMode}
        onClose={() => {
          setModalOpen(false);
          setEditingSubscription(null);
        }}
        subscription={editingSubscription}
        defaultCurrency={user.baseCurrency}
        categories={categoriesQuery.data ?? []}
        categoriesError={categoriesQuery.isError}
        paymentMethods={paymentMethodsQuery.data ?? []}
        paymentMethodsError={paymentMethodsQuery.isError}
      />
    </Suspense>
  ) : null;

  if (isDesktop) {
    return (
      <div className="flex min-h-svh bg-[var(--ui-bg)] text-[var(--ui-text)]">
        <a href="#main-content" className="skip-link">
          {t('nav.skipToContent')}
        </a>

        <aside className="sticky top-0 flex h-svh w-60 shrink-0 flex-col justify-between overflow-y-auto border-r border-[var(--ui-border)] bg-[var(--ui-sidebar)] px-4 py-6">
          <div className="space-y-6">
            <div className="flex items-center gap-2.5 px-2">
              <RecuraLogo alt={t('app.logoAlt')} size={24} />
              <span className="font-display text-lg font-medium tracking-[-0.01em] text-[var(--ui-text)]">
                {t('app.name')}
              </span>
            </div>

            <button
              type="button"
              onMouseEnter={() => void loadSubscriptionModal()}
              onFocus={() => void loadSubscriptionModal()}
              onClick={() => openAddModal('catalog')}
              className="ui-btn-primary w-full"
            >
              <Plus size={16} strokeWidth={1.75} aria-hidden="true" className="shrink-0" />
              <span>{t('dashboard.addSubscription')}</span>
            </button>

            <nav aria-label={t('nav.label')} className="space-y-1">
              {NAV_ITEMS.map(({ id, labelKey, icon: Icon }) => {
                const isActive = activeView === id;
                return (
                  <button
                    key={id}
                    type="button"
                    aria-current={isActive ? 'page' : undefined}
                    onMouseEnter={() => prefetchView(id)}
                    onFocus={() => prefetchView(id)}
                    onClick={() => onChangeView(id)}
                    className={`flex min-h-10 w-full items-center gap-2.5 rounded-md px-3 py-2 text-left text-sm font-medium whitespace-nowrap transition-colors ${
                      isActive
                        ? 'bg-[var(--ui-accent-soft)] text-[var(--ui-accent-soft-text)]'
                        : 'text-[var(--ui-text-secondary)] hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)]'
                    }`}
                  >
                    <span className="inline-flex w-4 shrink-0 items-center justify-center">
                      <Icon size={16} strokeWidth={1.5} aria-hidden="true" />
                    </span>
                    <span>{t(labelKey)}</span>
                  </button>
                );
              })}
            </nav>
          </div>

          <div className="space-y-3 border-t border-[var(--ui-border)] pt-4">
            <button
              type="button"
              aria-pressed={privacyMode}
              onClick={onTogglePrivacyMode}
              className={`flex min-h-9 w-full items-center gap-2.5 rounded-md px-3 py-1.5 text-left text-sm font-medium whitespace-nowrap transition-colors ${
                privacyMode
                  ? 'bg-[var(--ui-active)] text-[var(--ui-text)]'
                  : 'text-[var(--ui-text-secondary)] hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)]'
              }`}
            >
              <span className="inline-flex w-4 shrink-0 items-center justify-center">
                <PrivacyIcon size={16} strokeWidth={1.5} aria-hidden="true" />
              </span>
              <span>{privacyLabel}</span>
            </button>

            <div className="space-y-1.5 px-3">
              <div className="flex items-center justify-between gap-2">
                <span className="text-xs text-[var(--ui-text-muted)]">{t('theme.label')}</span>
                <span className="text-[11px] text-[var(--ui-text-muted)]">{themeLabel}</span>
              </div>
              <div
                className="ui-segmented grid w-full grid-cols-3"
                role="group"
                aria-label={t('theme.label')}
              >
                {THEME_OPTIONS.map(({ value, labelKey, icon: Icon }) => (
                  <button
                    key={value}
                    type="button"
                    aria-pressed={theme === value}
                    title={t(labelKey)}
                    aria-label={t(labelKey)}
                    onClick={() => setTheme(value)}
                    className="ui-segmented-btn px-1.5"
                  >
                    <Icon size={14} strokeWidth={1.5} aria-hidden="true" />
                  </button>
                ))}
              </div>
            </div>

            <div className="flex items-center justify-between gap-2 px-3">
              <span className="text-xs text-[var(--ui-text-muted)]">{t('app.languageLabel')}</span>
              <div className="ui-segmented" role="group" aria-label={t('app.languageLabel')}>
                {LANGUAGES.map((lang) => {
                  const isActive = i18n.language.startsWith(lang.code);
                  return (
                    <button
                      key={lang.code}
                      type="button"
                      aria-pressed={isActive}
                      onClick={() => handleLanguageChange(lang.code)}
                      className="ui-segmented-btn"
                    >
                      {lang.label}
                    </button>
                  );
                })}
              </div>
            </div>

            {canInstall ? (
              <button
                type="button"
                onClick={() => void promptInstall()}
                className="flex min-h-9 w-full items-center gap-2.5 rounded-md px-3 py-1.5 text-left text-sm font-medium whitespace-nowrap text-[var(--ui-text-secondary)] transition-colors hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)]"
              >
                <span className="inline-flex w-4 shrink-0 items-center justify-center">
                  <Download size={16} strokeWidth={1.5} aria-hidden="true" />
                </span>
                <span>{t('pwa.installApp')}</span>
              </button>
            ) : null}

            <button
              type="button"
              disabled={logoutMutation.isPending}
              onClick={() => logoutMutation.mutate()}
              className="flex min-h-9 w-full items-center gap-2.5 rounded-md px-3 py-1.5 text-left text-sm font-medium whitespace-nowrap text-[var(--ui-text-secondary)] transition-colors hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)] disabled:opacity-50"
            >
              <span className="inline-flex w-4 shrink-0 items-center justify-center">
                <LogOut size={16} strokeWidth={1.5} aria-hidden="true" />
              </span>
              <span>
                {logoutMutation.isPending ? t('profile.signingOut') : t('profile.signOut')}
              </span>
            </button>
          </div>
        </aside>

        <div className="min-w-0 flex-1">
          {offlineBanner}
          <main
            ref={mainRef}
            id="main-content"
            tabIndex={-1}
            className="mx-auto w-full max-w-[1080px] px-8 py-10 focus:outline-none lg:px-12"
          >
            {pageContent}
          </main>
        </div>

        {modal}
      </div>
    );
  }

  return (
    <div className="flex min-h-svh flex-col bg-[var(--ui-bg)] text-[var(--ui-text)]">
      <a href="#main-content" className="skip-link">
        {t('nav.skipToContent')}
      </a>

      <header className="safe-header sticky top-0 z-20 border-b border-[var(--ui-border)] bg-[var(--ui-bg)]">
        <div className="flex items-center justify-between gap-2 px-4 py-2">
          <div className="flex min-w-0 items-center gap-2">
            <RecuraLogo alt={t('app.logoAlt')} size={22} />
            <span className="truncate font-display text-lg font-medium tracking-[-0.01em] text-[var(--ui-text)]">
              {t('app.name')}
            </span>
          </div>

          <div className="flex items-center gap-1" ref={moreMenuRef}>
            <button
              type="button"
              aria-label={t('nav.addQuickAria')}
              onMouseEnter={() => void loadSubscriptionModal()}
              onFocus={() => void loadSubscriptionModal()}
              onClick={() => openAddModal('catalog')}
              className="inline-flex min-h-11 min-w-11 items-center justify-center rounded-md text-[var(--ui-accent)] transition-colors hover:bg-[var(--ui-accent-soft)]"
            >
              <Plus size={18} strokeWidth={2} aria-hidden="true" />
            </button>

            <button
              type="button"
              aria-label={privacyLabel}
              aria-pressed={privacyMode}
              onClick={onTogglePrivacyMode}
              className={`inline-flex min-h-11 min-w-11 items-center justify-center rounded-md transition-colors ${
                privacyMode
                  ? 'bg-[var(--ui-accent-soft)] text-[var(--ui-accent-soft-text)]'
                  : 'text-[var(--ui-text-secondary)] hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)]'
              }`}
            >
              <PrivacyIcon size={18} strokeWidth={1.5} aria-hidden="true" />
            </button>

            <div className="relative">
              <button
                type="button"
                aria-expanded={mobileMenuOpen}
                aria-controls={mobileMenuId}
                aria-label={mobileMenuOpen ? t('app.closeMenu') : t('app.moreMenu')}
                onClick={() => setMobileMenuOpen((prev) => !prev)}
                className="inline-flex min-h-11 min-w-11 items-center justify-center rounded-md text-[var(--ui-text-secondary)] transition-colors hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)]"
              >
                {mobileMenuOpen ? (
                  <X size={18} strokeWidth={1.5} aria-hidden="true" />
                ) : (
                  <MoreHorizontal size={18} strokeWidth={1.5} aria-hidden="true" />
                )}
              </button>

              {mobileMenuOpen ? (
                <div
                  id={mobileMenuId}
                  className="wl-menu-panel absolute top-full right-0 z-40 mt-2 space-y-3 p-3"
                >
                  <div className="space-y-1.5">
                    <p className="text-xs font-medium text-[var(--ui-text-muted)]">
                      {t('theme.label')}
                    </p>
                    <div
                      className="ui-segmented grid w-full grid-cols-3"
                      role="group"
                      aria-label={t('theme.label')}
                    >
                      {THEME_OPTIONS.map(({ value, labelKey }) => (
                        <button
                          key={value}
                          type="button"
                          aria-pressed={theme === value}
                          onClick={() => setTheme(value)}
                          className="ui-segmented-btn min-h-11 px-2"
                        >
                          {t(labelKey)}
                        </button>
                      ))}
                    </div>
                  </div>

                  <div className="space-y-1.5">
                    <p className="text-xs font-medium text-[var(--ui-text-muted)]">
                      {t('app.languageLabel')}
                    </p>
                    <div
                      className="ui-segmented grid w-full grid-cols-2"
                      role="group"
                      aria-label={t('app.languageLabel')}
                    >
                      {LANGUAGES.map((lang) => {
                        const isActive = i18n.language.startsWith(lang.code);
                        return (
                          <button
                            key={lang.code}
                            type="button"
                            aria-pressed={isActive}
                            onClick={() => handleLanguageChange(lang.code)}
                            className="ui-segmented-btn min-h-11"
                          >
                            {lang.label}
                          </button>
                        );
                      })}
                    </div>
                  </div>

                  <div className="space-y-1 border-t border-[var(--ui-border)] pt-2">
                    {canInstall ? (
                      <button
                        type="button"
                        onClick={() => {
                          setMobileMenuOpen(false);
                          void promptInstall();
                        }}
                        className="flex min-h-11 w-full items-center gap-2.5 rounded-md px-2.5 text-left text-sm font-medium text-[var(--ui-text-secondary)] hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)]"
                      >
                        <Download size={16} strokeWidth={1.5} aria-hidden="true" />
                        <span>{t('pwa.installApp')}</span>
                      </button>
                    ) : null}

                    <button
                      type="button"
                      disabled={logoutMutation.isPending}
                      onClick={() => {
                        setMobileMenuOpen(false);
                        logoutMutation.mutate();
                      }}
                      className="flex min-h-11 w-full items-center gap-2.5 rounded-md px-2.5 text-left text-sm font-medium text-[var(--ui-text-secondary)] hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)] disabled:opacity-50"
                    >
                      <LogOut size={16} strokeWidth={1.5} aria-hidden="true" />
                      <span>
                        {logoutMutation.isPending ? t('profile.signingOut') : t('profile.signOut')}
                      </span>
                    </button>
                  </div>
                </div>
              ) : null}
            </div>
          </div>
        </div>
      </header>

      {offlineBanner}

      <main
        ref={mainRef}
        id="main-content"
        tabIndex={-1}
        className="mx-auto w-full min-w-0 max-w-[1080px] flex-1 pt-6 pr-[max(1rem,env(safe-area-inset-right,0px))] pb-[calc(5.5rem+env(safe-area-inset-bottom,0px))] pl-[max(1rem,env(safe-area-inset-left,0px))] focus:outline-none sm:pr-[max(1.5rem,env(safe-area-inset-right,0px))] sm:pl-[max(1.5rem,env(safe-area-inset-left,0px))]"
      >
        {pageContent}
      </main>

      <nav
        aria-label={t('nav.mobileLabel')}
        className="safe-bottom-nav fixed inset-x-0 bottom-0 z-30 border-t border-[var(--ui-border)] bg-[var(--ui-surface)]"
      >
        <div className="grid grid-cols-5 items-stretch">
          {NAV_ITEMS.map(({ id, labelKey, icon: Icon }) => {
            const isActive = activeView === id;
            const label = t(labelKey);
            return (
              <button
                key={id}
                type="button"
                aria-current={isActive ? 'page' : undefined}
                onMouseEnter={() => prefetchView(id)}
                onFocus={() => prefetchView(id)}
                onClick={() => onChangeView(id)}
                className={`relative flex min-h-14 min-w-0 flex-col items-center justify-center gap-0.5 px-0.5 py-1.5 text-[10px] font-medium transition-colors min-[360px]:text-[11px] ${
                  isActive
                    ? 'text-[var(--ui-accent)]'
                    : 'text-[var(--ui-text-secondary)] hover:text-[var(--ui-text)]'
                }`}
              >
                {isActive ? (
                  <span
                    aria-hidden="true"
                    className="absolute inset-x-4 top-0 h-0.5 bg-[var(--ui-accent)]"
                  />
                ) : null}
                <Icon size={18} strokeWidth={1.5} aria-hidden="true" className="shrink-0" />
                <span className="max-w-full truncate">{label}</span>
              </button>
            );
          })}
        </div>
      </nav>

      {modal}
    </div>
  );
}

export function App() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const tokens = useSyncExternalStore(subscribeTokens, getTokens);
  const [activeView, setActiveView] = useState<AppView>(() =>
    typeof window !== 'undefined' ? parseViewFromPath(window.location.pathname) : 'overview',
  );
  const meQuery = useMeQuery(tokens !== null);
  useDashboardQuery(tokens !== null && activeView === 'overview');
  usePriceChangesQuery(
    tokens !== null && (activeView === 'overview' || activeView === 'subscriptions'),
  );
  const sessionSubject = tokens ? readJwtSubject(tokens.accessToken) : null;
  const prevSessionSubjectRef = useRef<string | null>(sessionSubject);
  const prevUserIdRef = useRef<string | null>(null);

  useEffect(() => {
    const isNonConfigQuery = (query: { queryKey: readonly unknown[] }) =>
      !(query.queryKey[0] === 'auth' && query.queryKey[1] === 'config');

    if (tokens === null) {
      prevSessionSubjectRef.current = null;
      prevUserIdRef.current = null;
      queryClient.removeQueries({ predicate: isNonConfigQuery });
      return;
    }

    if (
      prevSessionSubjectRef.current !== null &&
      sessionSubject !== null &&
      prevSessionSubjectRef.current !== sessionSubject
    ) {
      prevUserIdRef.current = null;
      queryClient.removeQueries({
        predicate: (query) => isNonConfigQuery(query) && !query.isActive(),
      });
      void queryClient.resetQueries({
        predicate: (query) => isNonConfigQuery(query) && query.isActive(),
      });
    }
    if (sessionSubject !== null) {
      prevSessionSubjectRef.current = sessionSubject;
    }
  }, [tokens, sessionSubject, queryClient]);

  useEffect(() => {
    const userId = meQuery.data?.id ?? null;
    if (userId === null) {
      return;
    }
    if (prevUserIdRef.current !== null && prevUserIdRef.current !== userId) {
      const isOtherUserQuery = (query: { queryKey: readonly unknown[] }) =>
        !(
          query.queryKey[0] === 'auth' &&
          (query.queryKey[1] === 'config' || query.queryKey[1] === 'me')
        );
      queryClient.removeQueries({
        predicate: (query) => isOtherUserQuery(query) && !query.isActive(),
      });
      void queryClient.resetQueries({
        predicate: (query) => isOtherUserQuery(query) && query.isActive(),
      });
    }
    prevUserIdRef.current = userId;
  }, [meQuery.data?.id, queryClient]);

  const [privacyMode, setPrivacyMode] = useState<boolean>(readInitialPrivacyMode);

  useEffect(() => {
    if (typeof window === 'undefined') {
      return;
    }
    const handlePopState = () => {
      setActiveView(parseViewFromPath(window.location.pathname));
    };
    window.addEventListener('popstate', handlePopState);
    return () => window.removeEventListener('popstate', handlePopState);
  }, []);

  const handleChangeView = (view: AppView) => {
    setActiveView(view);
    if (typeof window !== 'undefined' && window.location.pathname !== VIEW_PATHS[view]) {
      window.history.pushState(null, '', VIEW_PATHS[view]);
    }
  };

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

  const hasValidSession = tokens !== null && Boolean(meQuery.data);
  const hasConfirmedUnauthorized =
    tokens !== null && meQuery.isError && isUnauthorizedError(meQuery.error);
  const hasTransientSessionError =
    tokens !== null && meQuery.isError && !isUnauthorizedError(meQuery.error);

  useEffect(() => {
    if (hasConfirmedUnauthorized) {
      clearTokens();
    }
  }, [hasConfirmedUnauthorized]);

  const titleKey =
    !tokens || hasConfirmedUnauthorized
      ? 'titles.auth'
      : activeView === 'overview'
        ? 'titles.overview'
        : activeView === 'subscriptions'
          ? 'titles.subscriptions'
          : activeView === 'calendar'
            ? 'titles.calendar'
            : activeView === 'analytics'
              ? 'titles.analytics'
              : 'titles.settings';

  useEffect(() => {
    document.title = t(titleKey);
  }, [t, titleKey, i18n.language]);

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

  if (!tokens || hasConfirmedUnauthorized) {
    return <AuthScreen />;
  }

  if (meQuery.isLoading) {
    return (
      <main
        role="status"
        aria-busy="true"
        className="flex min-h-svh items-center justify-center bg-[var(--ui-bg)] px-6 text-[var(--ui-text-secondary)]"
      >
        <p className="text-sm">{t('app.loadingSession')}</p>
      </main>
    );
  }

  if (hasTransientSessionError) {
    return (
      <main className="flex min-h-svh items-center justify-center bg-[var(--ui-bg)] px-6 py-12 text-[var(--ui-text)]">
        <div className="w-full max-w-md space-y-5 border-t border-[var(--ui-border-strong)] pt-6">
          <div className="flex items-center gap-2.5">
            <RecuraLogo alt={t('app.logoAlt')} size={24} />
            <span className="font-display text-lg font-medium">{t('app.name')}</span>
          </div>
          <h1 className="font-display text-2xl font-medium tracking-[-0.015em] text-[var(--ui-text)]">
            {t('errors.sessionUnreachableTitle')}
          </h1>
          <p className="text-sm leading-relaxed text-[var(--ui-text-secondary)]">
            {t('errors.sessionUnreachableDescription')}
          </p>
          <div className="flex flex-wrap gap-3">
            <button type="button" onClick={() => void meQuery.refetch()} className="ui-btn-primary">
              {t('errors.retry')}
            </button>
            <button type="button" onClick={() => clearTokens()} className="ui-btn-secondary">
              {t('errors.signOutLocal')}
            </button>
          </div>
        </div>
      </main>
    );
  }

  if (!hasValidSession || !meQuery.data) {
    return <AuthScreen />;
  }

  return (
    <AuthenticatedShell
      key={meQuery.data.id}
      user={meQuery.data}
      activeView={activeView}
      onChangeView={handleChangeView}
      privacyMode={privacyMode}
      onTogglePrivacyMode={togglePrivacyMode}
    />
  );
}

export default App;
