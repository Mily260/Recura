import {
  AlertTriangle,
  ArrowUpRight,
  ChevronLeft,
  ChevronRight,
  Flame,
  PiggyBank,
  Send,
  TrendingUp,
} from 'lucide-react';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  useMonthlyWrappedQuery,
  useSendWrappedMutation,
  useYearlyWrappedQuery,
  type WrappedMonthLoadItem,
  type WrappedPeriodKind,
} from '../../api/analytics';
import type { UserProfile } from '../../api/authTypes';
import { ApiError } from '../../api/client';
import { MaskedMoney } from '../../components/MaskedMoney';
import {
  formatDateOnly,
  formatMoney,
  formatPercent,
  getDateFormatter,
  getTodayDateInTimeZone,
} from '../../utils/formatMoney';

export interface AnalyticsPageProps {
  user: UserProfile;
  privacyMode: boolean;
  onNavigateUnderReview: () => void;
}

function formatMonthLabel(yearMonth: string, locale: string): string {
  const [y, m] = yearMonth.split('-').map((n) => Number.parseInt(n, 10));
  if (!y || !m) return yearMonth;
  return getDateFormatter(
    locale,
    { month: 'short', timeZone: 'UTC' },
    `month-short:${locale}`,
  ).format(new Date(Date.UTC(y, m - 1, 1)));
}

function formatFullMonth(year: number, month: number, locale: string): string {
  return getDateFormatter(
    locale,
    { month: 'long', year: 'numeric', timeZone: 'UTC' },
    `month-year:${locale}`,
  ).format(new Date(Date.UTC(year, month - 1, 1)));
}

function MonthLoadBars({
  title,
  subtitle,
  items,
  currency,
  locale,
  privacyMode,
  hiddenLabel,
  peakLabel,
}: {
  title: string;
  subtitle: string;
  items: WrappedMonthLoadItem[];
  currency: string;
  locale: string;
  privacyMode: boolean;
  hiddenLabel: string;
  peakLabel: string;
}) {
  const maxAmount = useMemo(
    () => items.reduce((max, item) => (item.amount > max ? item.amount : max), 0),
    [items],
  );

  return (
    <section className="ui-surface-card space-y-4 p-5">
      <div className="space-y-0.5">
        <h2 className="text-base font-medium text-[var(--ui-text)]">{title}</h2>
        <p className="text-xs text-[var(--ui-text-secondary)]">{subtitle}</p>
      </div>

      <div className="grid grid-cols-2 gap-2.5 sm:grid-cols-3 lg:grid-cols-4">
        {items.map((item) => {
          const ratio =
            maxAmount > 0 ? Math.max(4, Math.round((item.amount / maxAmount) * 100)) : 0;
          return (
            <div
              key={item.month}
              className={`rounded-lg border p-3 ${
                item.isHeaviest
                  ? 'border-[var(--ui-warning)] bg-[var(--ui-warning-bg)]/45'
                  : 'border-[var(--ui-border)] bg-[var(--ui-surface-low)]/60'
              }`}
            >
              <div className="flex items-center justify-between gap-2">
                <span className="text-xs font-medium capitalize text-[var(--ui-text)]">
                  {formatMonthLabel(item.month, locale)}
                </span>
                {item.isHeaviest ? (
                  <span className="inline-flex items-center gap-1 rounded-full bg-[var(--ui-warning-bg)] px-1.5 py-0.5 text-[10px] font-medium text-[var(--ui-warning-text)]">
                    <Flame size={10} strokeWidth={2} aria-hidden="true" />
                    <span>{peakLabel}</span>
                  </span>
                ) : null}
              </div>

              <p className="mt-1.5 text-sm font-medium text-[var(--ui-text)] tabular-nums">
                <MaskedMoney
                  amount={item.amount}
                  currency={currency}
                  locale={locale}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                />
              </p>

              <div className="mt-2 h-1.5 w-full overflow-hidden rounded-full bg-[var(--ui-raised)]">
                <div
                  className={`h-full rounded-full ${
                    item.isHeaviest ? 'bg-[var(--ui-warning)]' : 'bg-[var(--ui-accent)]'
                  }`}
                  style={{ width: privacyMode ? '0%' : `${item.amount > 0 ? ratio : 0}%` }}
                />
              </div>
            </div>
          );
        })}
      </div>
    </section>
  );
}

export function AnalyticsPage({ user, privacyMode, onNavigateUnderReview }: AnalyticsPageProps) {
  const { t, i18n } = useTranslation();
  const todayIso = getTodayDateInTimeZone(user.timezone);
  const [initialYear, initialMonth] = todayIso.split('-').map((n) => Number.parseInt(n, 10));

  const [mode, setMode] = useState<WrappedPeriodKind>('Yearly');
  const [year, setYear] = useState(initialYear || new Date().getUTCFullYear());
  const [month, setMonth] = useState(initialMonth || new Date().getUTCMonth() + 1);
  const [sendFeedback, setSendFeedback] = useState<{
    kind: 'ok' | 'error';
    message: string;
  } | null>(null);

  const monthlyQuery = useMonthlyWrappedQuery(year, month, mode === 'Monthly');
  const yearlyQuery = useYearlyWrappedQuery(year, mode === 'Yearly');
  const sendMutation = useSendWrappedMutation();

  const hiddenLabel = t('privacy.hiddenValue');
  const hiddenPercentLabel = t('privacy.hiddenPercent');
  const activeQuery = mode === 'Monthly' ? monthlyQuery : yearlyQuery;
  const monthly = monthlyQuery.data;
  const yearly = yearlyQuery.data;
  const baseCurrency =
    (mode === 'Monthly' ? monthly?.baseCurrency : yearly?.baseCurrency) ?? user.baseCurrency;
  const missingCurrencies =
    (mode === 'Monthly' ? monthly?.missingCurrencies : yearly?.missingCurrencies) ?? [];

  const shiftPeriod = (delta: -1 | 1) => {
    setSendFeedback(null);
    if (mode === 'Yearly') {
      setYear((y) => Math.max(2000, Math.min(2100, y + delta)));
      return;
    }

    const next = month + delta;
    if (next < 1) {
      setYear((y) => Math.max(2000, y - 1));
      setMonth(12);
    } else if (next > 12) {
      setYear((y) => Math.min(2100, y + 1));
      setMonth(1);
    } else {
      setMonth(next);
    }
  };

  const handleSendNow = () => {
    setSendFeedback(null);
    sendMutation.mutate(
      mode === 'Monthly' ? { kind: 'Monthly', year, month } : { kind: 'Yearly', year },
      {
        onSuccess: (res) => {
          setSendFeedback({
            kind: res.sentCount > 0 ? 'ok' : 'error',
            message:
              res.sentCount > 0
                ? t('analytics.wrapped.sentSuccess', {
                    sent: res.sentCount,
                    failed: res.failedCount,
                  })
                : t('analytics.wrapped.sentFailed'),
          });
        },
        onError: (err) => {
          setSendFeedback({
            kind: 'error',
            message:
              err instanceof ApiError && err.detail
                ? err.detail
                : t('analytics.wrapped.sentFailed'),
          });
        },
      },
    );
  };

  const periodLabel =
    mode === 'Monthly' ? formatFullMonth(year, month, i18n.language) : String(year);

  const deltaPercent = mode === 'Monthly' ? monthly?.deltaPercent : yearly?.deltaPercent;
  const categories =
    (mode === 'Monthly' ? monthly?.categoryBreakdown : yearly?.categoryBreakdown) ?? [];
  const priceIncreases =
    (mode === 'Monthly' ? monthly?.priceIncreases : yearly?.topPriceIncreases) ?? [];
  const cancelledServices =
    (mode === 'Monthly' ? monthly?.cancelledServices : yearly?.cancelledServices) ?? [];
  const underReviewCount =
    (mode === 'Monthly' ? monthly?.underReviewCount : yearly?.underReviewCount) ?? 0;

  return (
    <div className="min-w-0 space-y-8">
      <header className="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
        <div className="space-y-1">
          <h1 className="font-display text-3xl font-medium tracking-[-0.02em] text-[var(--ui-text)] sm:text-[2rem]">
            {t('analytics.title')}
          </h1>
          <p className="text-sm text-[var(--ui-text-secondary)]">{t('analytics.subtitle')}</p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <div className="ui-segmented" role="group" aria-label={t('analytics.periodModeLabel')}>
            <button
              type="button"
              aria-pressed={mode === 'Monthly'}
              onClick={() => {
                setSendFeedback(null);
                setMode('Monthly');
              }}
              className="ui-segmented-btn px-3"
            >
              {t('analytics.monthly')}
            </button>
            <button
              type="button"
              aria-pressed={mode === 'Yearly'}
              onClick={() => {
                setSendFeedback(null);
                setMode('Yearly');
              }}
              className="ui-segmented-btn px-3"
            >
              {t('analytics.yearly')}
            </button>
          </div>

          <div className="inline-flex items-center gap-1 rounded-md border border-[var(--ui-border)] bg-[var(--ui-surface)] p-0.5">
            <button
              type="button"
              aria-label={t('analytics.prevPeriod')}
              onClick={() => shiftPeriod(-1)}
              className="ui-btn-ghost min-h-8 px-2"
            >
              <ChevronLeft size={16} strokeWidth={1.5} aria-hidden="true" />
            </button>
            <span className="min-w-28 px-2 text-center text-xs font-medium capitalize text-[var(--ui-text)] tabular-nums">
              {periodLabel}
            </span>
            <button
              type="button"
              aria-label={t('analytics.nextPeriod')}
              onClick={() => shiftPeriod(1)}
              className="ui-btn-ghost min-h-8 px-2"
            >
              <ChevronRight size={16} strokeWidth={1.5} aria-hidden="true" />
            </button>
          </div>

          <button
            type="button"
            disabled={sendMutation.isPending}
            onClick={handleSendNow}
            className="ui-btn-secondary text-xs"
          >
            <Send size={14} strokeWidth={1.5} aria-hidden="true" />
            <span>
              {sendMutation.isPending
                ? t('analytics.wrapped.sending')
                : t('analytics.wrapped.sendNow')}
            </span>
          </button>
        </div>
      </header>

      {sendFeedback ? (
        <div
          role={sendFeedback.kind === 'error' ? 'alert' : 'status'}
          className={`px-4 py-3 text-sm ${
            sendFeedback.kind === 'error' ? 'ui-alert-error' : 'ui-alert-success'
          }`}
        >
          {sendFeedback.message}
        </div>
      ) : null}

      {missingCurrencies.length > 0 ? (
        <div role="alert" className="ui-alert-warning flex items-start gap-2.5 px-4 py-3 text-sm">
          <AlertTriangle
            size={16}
            strokeWidth={1.5}
            aria-hidden="true"
            className="mt-0.5 shrink-0"
          />
          <span>
            {t('dashboard.missingCurrenciesWarning', {
              currencies: missingCurrencies.join(', '),
            })}
          </span>
        </div>
      ) : null}

      {activeQuery.isLoading && !monthly && !yearly ? (
        <div aria-busy="true" className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {[0, 1, 2, 3].map((idx) => (
            <div key={idx} className="ui-surface-card h-28 animate-pulse p-4" />
          ))}
        </div>
      ) : activeQuery.isError ? (
        <div
          role="alert"
          className="ui-alert-error flex items-center justify-between gap-3 px-4 py-3 text-sm"
        >
          <span>{t('analytics.loadError')}</span>
          <button
            type="button"
            onClick={() => void activeQuery.refetch()}
            className="ui-btn-secondary text-xs"
          >
            {t('dashboard.retry')}
          </button>
        </div>
      ) : (
        <>
          <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <div className="ui-surface-card p-5">
              <dt className="text-xs text-[var(--ui-text-muted)]">
                {t('analytics.kpi.totalSpent')}
              </dt>
              <dd className="mt-1.5 font-display text-2xl font-medium text-[var(--ui-text)] tabular-nums">
                <MaskedMoney
                  amount={(mode === 'Monthly' ? monthly?.totalSpent : yearly?.totalSpent) ?? 0}
                  currency={baseCurrency}
                  locale={i18n.language}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                />
              </dd>
              <p className="mt-1 text-xs text-[var(--ui-text-muted)] tabular-nums">
                {deltaPercent !== null && deltaPercent !== undefined && !privacyMode
                  ? t('analytics.kpi.deltaVsPrev', {
                      delta: `${deltaPercent > 0 ? '+' : ''}${formatPercent(deltaPercent, i18n.language, 1)}`,
                    })
                  : t('analytics.kpi.paymentsCount', {
                      count:
                        (mode === 'Monthly' ? monthly?.paymentCount : yearly?.paymentCount) ?? 0,
                    })}
              </p>
            </div>

            <div className="ui-surface-card p-5">
              <dt className="flex items-center gap-1.5 text-xs text-[var(--ui-text-muted)]">
                <PiggyBank size={14} strokeWidth={1.5} aria-hidden="true" />
                <span>{t('analytics.kpi.cancelledSavings')}</span>
              </dt>
              <dd className="mt-1.5 font-display text-2xl font-medium text-[var(--ui-positive)] tabular-nums">
                <MaskedMoney
                  amount={
                    (mode === 'Monthly'
                      ? monthly?.cancelledSavingsThisMonth
                      : yearly?.cancelledSavingsInYear) ?? 0
                  }
                  currency={baseCurrency}
                  locale={i18n.language}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                />
              </dd>
              <p className="mt-1 text-xs text-[var(--ui-text-muted)] tabular-nums">
                {mode === 'Yearly' && yearly
                  ? t('analytics.kpi.annualizedRunRate', {
                      amount: privacyMode
                        ? hiddenLabel
                        : formatMoney(
                            yearly.cancelledAnnualizedSavings,
                            baseCurrency,
                            i18n.language,
                          ),
                    })
                  : t('analytics.kpi.cancelledCount', { count: cancelledServices.length })}
              </p>
            </div>

            <div className="ui-surface-card p-5">
              <dt className="flex items-center gap-1.5 text-xs text-[var(--ui-text-muted)]">
                <TrendingUp size={14} strokeWidth={1.5} aria-hidden="true" />
                <span>{t('analytics.kpi.priceIncreases')}</span>
              </dt>
              <dd className="mt-1.5 font-display text-2xl font-medium text-[var(--ui-text)] tabular-nums">
                {priceIncreases.length}
              </dd>
              <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
                {priceIncreases[0] ? (
                  <>
                    {priceIncreases[0].subscriptionName} (
                    {privacyMode ? (
                      <>
                        <span aria-hidden="true">••%</span>
                        <span className="sr-only">{hiddenPercentLabel}</span>
                      </>
                    ) : (
                      `+${formatPercent(priceIncreases[0].percentChange, i18n.language, 1)}`
                    )}
                    )
                  </>
                ) : (
                  t('analytics.kpi.noPriceHikes')
                )}
              </p>
            </div>

            <div className="ui-surface-card flex flex-col justify-between p-5">
              <div>
                <dt className="text-xs text-[var(--ui-text-muted)]">
                  {t('analytics.kpi.underReview')}
                </dt>
                <dd className="mt-1.5 font-display text-2xl font-medium text-[var(--ui-text)] tabular-nums">
                  {underReviewCount}
                </dd>
                <p className="mt-1 text-xs text-[var(--ui-text-muted)] tabular-nums">
                  <MaskedMoney
                    amount={
                      (mode === 'Monthly'
                        ? monthly?.underReviewMonthlyPotential
                        : yearly?.underReviewYearlyPotential) ?? 0
                    }
                    currency={baseCurrency}
                    locale={i18n.language}
                    privacyMode={privacyMode}
                    hiddenLabel={hiddenLabel}
                  />{' '}
                  {mode === 'Monthly' ? t('analytics.perMonth') : t('analytics.perYear')}
                </p>
              </div>
              {underReviewCount > 0 ? (
                <button
                  type="button"
                  onClick={onNavigateUnderReview}
                  className="mt-2 inline-flex items-center gap-1 text-xs font-medium text-[var(--ui-accent)] hover:underline"
                >
                  <span>{t('analytics.reviewNow')}</span>
                  <ArrowUpRight size={12} strokeWidth={1.75} aria-hidden="true" />
                </button>
              ) : null}
            </div>
          </dl>

          {mode === 'Yearly' && yearly ? (
            <>
              <MonthLoadBars
                title={t('analytics.upcomingHeatmap.title', { year: yearly.upcomingYear })}
                subtitle={t('analytics.upcomingHeatmap.subtitle', {
                  year: yearly.upcomingYear,
                  currency: baseCurrency,
                })}
                items={yearly.upcomingYearHeatmap}
                currency={baseCurrency}
                locale={i18n.language}
                privacyMode={privacyMode}
                hiddenLabel={hiddenLabel}
                peakLabel={t('analytics.peakMonth')}
              />

              <MonthLoadBars
                title={t('analytics.pastSeries.title', { year: yearly.year })}
                subtitle={t('analytics.pastSeries.subtitle', { year: yearly.year })}
                items={yearly.monthlySpendSeries}
                currency={baseCurrency}
                locale={i18n.language}
                privacyMode={privacyMode}
                hiddenLabel={hiddenLabel}
                peakLabel={t('analytics.peakMonth')}
              />
            </>
          ) : null}

          <div className="grid grid-cols-1 gap-6 lg:grid-cols-2">
            <section className="ui-surface-card space-y-4 p-5">
              <h2 className="text-base font-medium text-[var(--ui-text)]">
                {t('analytics.sections.priceIncreases')}
              </h2>
              {priceIncreases.length === 0 ? (
                <p className="text-sm text-[var(--ui-text-muted)]">
                  {t('analytics.empty.priceIncreases')}
                </p>
              ) : (
                <ul className="ui-ledger-list">
                  {priceIncreases.map((item) => (
                    <li
                      key={`${item.subscriptionId}-${item.changedOn}`}
                      className="flex flex-wrap items-center justify-between gap-2 py-3 text-sm"
                    >
                      <div className="min-w-0">
                        <p className="font-medium text-[var(--ui-text)]">{item.subscriptionName}</p>
                        <p className="text-xs text-[var(--ui-text-muted)] tabular-nums">
                          {formatDateOnly(item.changedOn, i18n.language)} ·{' '}
                          <MaskedMoney
                            amount={item.previousAmount}
                            currency={item.currency}
                            locale={i18n.language}
                            privacyMode={privacyMode}
                            hiddenLabel={hiddenLabel}
                          />{' '}
                          →{' '}
                          <MaskedMoney
                            amount={item.currentAmount}
                            currency={item.currency}
                            locale={i18n.language}
                            privacyMode={privacyMode}
                            hiddenLabel={hiddenLabel}
                          />
                        </p>
                      </div>
                      <span className="rounded-full bg-[var(--ui-danger-bg)] px-2.5 py-0.5 text-xs font-medium text-[var(--ui-danger-text)] tabular-nums">
                        {privacyMode ? (
                          <>
                            <span aria-hidden="true">••%</span>
                            <span className="sr-only">{hiddenPercentLabel}</span>
                          </>
                        ) : (
                          `+${formatPercent(item.percentChange, i18n.language, 1)}`
                        )}
                      </span>
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <section className="ui-surface-card space-y-4 p-5">
              <h2 className="text-base font-medium text-[var(--ui-text)]">
                {t('analytics.sections.cancelledSavings')}
              </h2>
              {cancelledServices.length === 0 ? (
                <p className="text-sm text-[var(--ui-text-muted)]">
                  {t('analytics.empty.cancelledSavings')}
                </p>
              ) : (
                <ul className="ui-ledger-list">
                  {cancelledServices.map((item) => (
                    <li
                      key={item.subscriptionId}
                      className="flex flex-wrap items-center justify-between gap-2 py-3 text-sm"
                    >
                      <div className="min-w-0">
                        <p className="font-medium text-[var(--ui-text)]">{item.name}</p>
                        <p className="text-xs text-[var(--ui-text-muted)] tabular-nums">
                          {t('analytics.cancelledOn', {
                            date: formatDateOnly(item.cancelledOn, i18n.language),
                          })}
                        </p>
                      </div>
                      <div className="text-right tabular-nums">
                        <p className="font-medium text-[var(--ui-positive)]">
                          <MaskedMoney
                            amount={item.savedAmountInPeriod}
                            currency={baseCurrency}
                            locale={i18n.language}
                            privacyMode={privacyMode}
                            hiddenLabel={hiddenLabel}
                          />
                        </p>
                        <p className="text-[11px] text-[var(--ui-text-muted)]">
                          <MaskedMoney
                            amount={item.annualizedSavings}
                            currency={baseCurrency}
                            locale={i18n.language}
                            privacyMode={privacyMode}
                            hiddenLabel={hiddenLabel}
                          />{' '}
                          {t('analytics.perYear')}
                        </p>
                      </div>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </div>

          <section className="ui-surface-card space-y-4 p-5">
            <h2 className="text-base font-medium text-[var(--ui-text)]">
              {t('analytics.sections.categories')}
            </h2>
            {categories.length === 0 ? (
              <p className="text-sm text-[var(--ui-text-muted)]">
                {t('analytics.empty.categories')}
              </p>
            ) : (
              <ul className="space-y-3">
                {categories.map((cat) => (
                  <li key={cat.categoryId ?? 'uncategorized'} className="space-y-1.5">
                    <div className="flex items-center justify-between gap-3 text-sm">
                      <span className="inline-flex items-center gap-2 font-medium text-[var(--ui-text)]">
                        <span
                          aria-hidden="true"
                          className="h-2.5 w-2.5 rounded-full"
                          style={{ backgroundColor: cat.colorHex }}
                        />
                        <span>{cat.categoryName}</span>
                      </span>
                      <span className="text-xs text-[var(--ui-text-secondary)] tabular-nums">
                        <MaskedMoney
                          amount={cat.amount}
                          currency={baseCurrency}
                          locale={i18n.language}
                          privacyMode={privacyMode}
                          hiddenLabel={hiddenLabel}
                        />{' '}
                        (
                        {privacyMode ? (
                          <>
                            <span aria-hidden="true">••%</span>
                            <span className="sr-only">{hiddenPercentLabel}</span>
                          </>
                        ) : (
                          formatPercent(cat.percentage, i18n.language, 1)
                        )}
                        )
                      </span>
                    </div>
                    <div className="h-1.5 w-full overflow-hidden rounded-full bg-[var(--ui-raised)]">
                      <div
                        className="h-full rounded-full"
                        style={{
                          width: privacyMode ? '0%' : `${Math.min(100, cat.percentage)}%`,
                          backgroundColor: cat.colorHex,
                        }}
                      />
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </>
      )}
    </div>
  );
}
