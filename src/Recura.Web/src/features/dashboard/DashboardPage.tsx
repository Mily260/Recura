import { AlertTriangle, ArrowRight, CalendarClock, Check, Users } from 'lucide-react';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { UserProfile } from '../../api/authTypes';
import type { UpcomingPaymentItem } from '../../api/coreTypes';
import { useSettlementsQuery, useUpdateSettlementMutation } from '../../api/finance';
import { usePriceChangesQuery } from '../../api/priceHistory';
import { useDashboardQuery } from '../../api/subscriptions';
import { MaskedMoney } from '../../components/MaskedMoney';
import { PriceChangeBadge } from '../../components/PriceChangeBadge';
import { ServiceIcon } from '../../components/ServiceIcon';
import { formatDateOnly, formatPercent, formatShortDate } from '../../utils/formatMoney';

export interface DashboardPageProps {
  user: UserProfile;
  privacyMode: boolean;
  onAddSubscription: () => void;
  onAddManual: () => void;
  onNavigateSubscriptions: () => void;
  onNavigateUnderReview?: () => void;
}

type UpcomingGroupKey = 'groupToday' | 'groupTomorrow' | 'groupThisWeek' | 'groupLater';

function groupUpcomingItems(
  items: UpcomingPaymentItem[],
): Array<{ key: UpcomingGroupKey; items: UpcomingPaymentItem[] }> {
  const buckets: Record<UpcomingGroupKey, UpcomingPaymentItem[]> = {
    groupToday: [],
    groupTomorrow: [],
    groupThisWeek: [],
    groupLater: [],
  };

  for (const item of items) {
    if (item.daysUntilDue <= 0) {
      buckets.groupToday.push(item);
    } else if (item.daysUntilDue === 1) {
      buckets.groupTomorrow.push(item);
    } else if (item.daysUntilDue <= 7) {
      buckets.groupThisWeek.push(item);
    } else {
      buckets.groupLater.push(item);
    }
  }

  const order: UpcomingGroupKey[] = ['groupToday', 'groupTomorrow', 'groupThisWeek', 'groupLater'];
  return order
    .filter((key) => buckets[key].length > 0)
    .map((key) => ({ key, items: buckets[key] }));
}

export function DashboardPage({
  user,
  privacyMode,
  onAddSubscription,
  onAddManual,
  onNavigateSubscriptions,
  onNavigateUnderReview,
}: DashboardPageProps) {
  const { t, i18n } = useTranslation();
  const [upcomingRange, setUpcomingRange] = useState<7 | 30>(7);
  const [shareView, setShareView] = useState<'owner' | 'full'>('owner');
  const dashboardQuery = useDashboardQuery();
  const priceChangesQuery = usePriceChangesQuery();
  const dashboard = dashboardQuery.data;
  const settlementsQuery = useSettlementsQuery(
    { unpaidOnly: true },
    (dashboard?.pendingSettlementsCount ?? 0) > 0,
  );
  const updateSettlementMutation = useUpdateSettlementMutation();

  const priceChangesBySub = useMemo(
    () => new Map((priceChangesQuery.data ?? []).map((change) => [change.subscriptionId, change])),
    [priceChangesQuery.data],
  );

  const baseCurrency = dashboard?.baseCurrency ?? user.baseCurrency;
  const hasShared = Boolean(dashboard?.hasSharedSubscriptions);
  const displayedMonthly =
    hasShared && shareView === 'owner'
      ? (dashboard?.ownerNormalizedMonthlyTotal ?? dashboard?.normalizedMonthlyTotal ?? 0)
      : (dashboard?.normalizedMonthlyTotal ?? 0);
  const displayedYearly =
    hasShared && shareView === 'owner'
      ? (dashboard?.ownerNormalizedYearlyTotal ?? dashboard?.normalizedYearlyTotal ?? 0)
      : (dashboard?.normalizedYearlyTotal ?? 0);
  const budgetSummary = dashboard?.budgetSummary ?? null;
  const configuredCategoryBudgets = (budgetSummary?.categories ?? []).filter(
    (c) => c.monthlyLimit !== null,
  );
  const hasConfiguredBudgets =
    budgetSummary !== null &&
    (budgetSummary.overallMonthlyLimit !== null || configuredCategoryBudgets.length > 0);
  const contractDeadlines = dashboard?.upcomingContractDeadlines ?? [];
  const unpaidSettlements = settlementsQuery.data?.items ?? [];
  const hiddenLabel = t('privacy.hiddenValue');
  const hiddenPercentLabel = t('privacy.hiddenPercent');

  const formatDaysLabel = (daysUntilDue: number): string => {
    if (daysUntilDue === 0) {
      return t('dashboard.upcoming.today');
    }
    if (daysUntilDue === 1) {
      return t('dashboard.upcoming.tomorrow');
    }
    return t('dashboard.upcoming.inDays', { count: daysUntilDue });
  };

  const upcomingItems =
    upcomingRange === 7 ? (dashboard?.upcoming7Days ?? []) : (dashboard?.upcoming30Days ?? []);
  const groupedUpcoming = groupUpcomingItems(upcomingItems);

  const spentPlusRemaining = dashboard
    ? dashboard.currentMonthSpent + dashboard.currentMonthRemaining
    : 0;
  const progressPercent =
    dashboard && spentPlusRemaining > 0
      ? Math.min(100, Math.max(0, (dashboard.currentMonthSpent / spentPlusRemaining) * 100))
      : 0;

  const isEmptyLedger =
    dashboard !== undefined &&
    dashboard.activeSubscriptionsCount === 0 &&
    dashboard.trialSubscriptionsCount === 0;

  return (
    <div className="min-w-0 space-y-10">
      <header className="space-y-1.5">
        <h1 className="font-display text-3xl font-medium tracking-[-0.02em] text-[var(--ui-text)] sm:text-[2rem]">
          {t('dashboard.title')}
        </h1>
        {dashboard ? (
          <p className="text-xs text-[var(--ui-text-muted)] tabular-nums">
            {t('dashboard.activeCount', { count: dashboard.activeSubscriptionsCount })}
            {' · '}
            {t('dashboard.trialCount', { count: dashboard.trialSubscriptionsCount })}
            {' · '}
            {t('dashboard.asOfDate', { date: formatDateOnly(dashboard.asOfDate, i18n.language) })}
            {' · '}
            {dashboard.exchangeRateDate
              ? t('dashboard.exchangeRateDate', {
                  date: formatDateOnly(dashboard.exchangeRateDate, i18n.language),
                })
              : t('dashboard.noRatesYet')}
          </p>
        ) : null}
      </header>

      {dashboard && dashboardQuery.isError ? (
        <div
          role="alert"
          className="ui-alert-error flex flex-wrap items-center justify-between gap-3 px-4 py-3 text-sm"
        >
          <span>{t('dashboard.refreshError')}</span>
          <button
            type="button"
            onClick={() => void dashboardQuery.refetch()}
            className="ui-btn-secondary px-3 text-xs"
          >
            {t('dashboard.retry')}
          </button>
        </div>
      ) : null}

      {dashboard && dashboard.missingCurrencies.length > 0 ? (
        <div role="alert" className="ui-alert-warning flex items-start gap-2.5 px-4 py-3 text-sm">
          <AlertTriangle
            size={16}
            strokeWidth={1.5}
            aria-hidden="true"
            className="mt-0.5 shrink-0"
          />
          <span>
            {t('dashboard.missingCurrenciesWarning', {
              currencies: dashboard.missingCurrencies.join(', '),
            })}
          </span>
        </div>
      ) : null}

      {dashboardQuery.isLoading && !dashboard ? (
        <div aria-busy="true" className="space-y-8">
          <div className="space-y-3 border-b border-[var(--ui-border)] pb-8">
            <div className="h-4 w-44 rounded bg-[var(--ui-raised)]" />
            <div className="h-11 w-56 rounded bg-[var(--ui-raised)]" />
            <div className="h-3 w-64 rounded bg-[var(--ui-raised)]" />
            <div className="mt-6 h-1.5 w-full max-w-xl rounded-full bg-[var(--ui-raised)]" />
          </div>
          <div className="grid grid-cols-1 gap-10 lg:grid-cols-12">
            <div className="space-y-3 lg:col-span-7">
              <div className="h-5 w-40 rounded bg-[var(--ui-raised)]" />
              <div className="h-14 w-full rounded bg-[var(--ui-raised)]" />
              <div className="h-14 w-full rounded bg-[var(--ui-raised)]" />
            </div>
            <div className="space-y-3 lg:col-span-5">
              <div className="h-5 w-32 rounded bg-[var(--ui-raised)]" />
              <div className="h-10 w-full rounded bg-[var(--ui-raised)]" />
              <div className="h-10 w-full rounded bg-[var(--ui-raised)]" />
            </div>
          </div>
        </div>
      ) : dashboardQuery.isError && !dashboard ? (
        <section
          role="alert"
          className="ui-alert-error flex flex-col items-start gap-3 px-5 py-4 text-sm sm:flex-row sm:items-center sm:justify-between"
        >
          <p>{t('dashboard.loadError')}</p>
          <button
            type="button"
            onClick={() => void dashboardQuery.refetch()}
            className="ui-btn-secondary shrink-0"
          >
            {t('dashboard.retry')}
          </button>
        </section>
      ) : dashboard && isEmptyLedger ? (
        <section className="border-t border-b border-[var(--ui-border)] py-12">
          <div className="max-w-lg space-y-4">
            <h2 className="font-display text-2xl font-medium text-[var(--ui-text)]">
              {t('dashboard.emptyTitle')}
            </h2>
            <p className="text-sm leading-relaxed text-[var(--ui-text-secondary)]">
              {t('dashboard.emptyDescription')}
            </p>
            <div className="flex flex-wrap gap-3 pt-2">
              <button type="button" onClick={onAddSubscription} className="ui-btn-primary">
                {t('dashboard.addFromCatalog')}
              </button>
              <button type="button" onClick={onAddManual} className="ui-btn-secondary">
                {t('dashboard.addManually')}
              </button>
            </div>
          </div>
        </section>
      ) : dashboard ? (
        <>
          <section
            aria-label={t('dashboard.kpi.monthlyBurn')}
            className="space-y-7 border-b border-[var(--ui-border)] pb-8"
          >
            <div className="flex flex-col gap-5 sm:flex-row sm:items-end sm:justify-between">
              <div>
                <div className="flex flex-wrap items-center gap-3">
                  <p className="text-sm text-[var(--ui-text-secondary)]">
                    {t('dashboard.kpi.monthlyBurn')}
                  </p>
                  {hasShared ? (
                    <div
                      role="group"
                      aria-label={t('shares.dashboardToggleLabel')}
                      className="ui-segmented"
                    >
                      <button
                        type="button"
                        aria-pressed={shareView === 'owner'}
                        onClick={() => setShareView('owner')}
                        className="ui-segmented-btn px-2.5 py-1 text-xs"
                      >
                        {t('shares.viewOwner')}
                      </button>
                      <button
                        type="button"
                        aria-pressed={shareView === 'full'}
                        onClick={() => setShareView('full')}
                        className="ui-segmented-btn px-2.5 py-1 text-xs"
                      >
                        {t('shares.viewFull')}
                      </button>
                    </div>
                  ) : null}
                </div>
                <p className="mt-2 font-display text-[2.25rem] leading-[1.08] font-medium tracking-[-0.02em] text-[var(--ui-text)] sm:text-[2.75rem]">
                  <MaskedMoney
                    amount={displayedMonthly}
                    currency={baseCurrency}
                    locale={i18n.language}
                    privacyMode={privacyMode}
                    hiddenLabel={hiddenLabel}
                  />
                </p>
                <p className="mt-2 text-xs text-[var(--ui-text-muted)]">
                  {t('dashboard.kpi.normalizedHint', { currency: baseCurrency })}
                  {hasShared ? (
                    <>
                      {' · '}
                      {shareView === 'owner'
                        ? t('shares.fullTotalHint')
                        : t('shares.ownerTotalHint')}{' '}
                      <MaskedMoney
                        amount={
                          shareView === 'owner'
                            ? dashboard.normalizedMonthlyTotal
                            : (dashboard.ownerNormalizedMonthlyTotal ??
                              dashboard.normalizedMonthlyTotal)
                        }
                        currency={baseCurrency}
                        locale={i18n.language}
                        privacyMode={privacyMode}
                        hiddenLabel={hiddenLabel}
                        className="font-medium text-[var(--ui-text-secondary)]"
                      />
                    </>
                  ) : null}
                </p>
              </div>

              <div className="border-t border-[var(--ui-border)] pt-3 sm:border-t-0 sm:pt-0 sm:text-right">
                <p className="text-xs text-[var(--ui-text-muted)]">
                  {t('dashboard.kpi.yearlyBurn')}
                </p>
                <p className="mt-1 text-lg font-medium text-[var(--ui-text)] tabular-nums">
                  <MaskedMoney
                    amount={displayedYearly}
                    currency={baseCurrency}
                    locale={i18n.language}
                    privacyMode={privacyMode}
                    hiddenLabel={hiddenLabel}
                  />
                </p>
                <p className="mt-0.5 text-xs text-[var(--ui-text-muted)]">
                  {t('dashboard.kpi.annualizedHint')}
                </p>
              </div>
            </div>

            <div className="max-w-2xl space-y-2.5">
              <div className="flex items-center justify-between gap-3 text-xs">
                <span className="font-medium text-[var(--ui-text-secondary)]">
                  {t('dashboard.kpi.monthProgress')}
                </span>
                <span className="text-[var(--ui-text-muted)] tabular-nums">
                  {privacyMode ? (
                    <>
                      <span aria-hidden="true">••%</span>
                      <span className="sr-only">{hiddenPercentLabel}</span>
                    </>
                  ) : (
                    t('dashboard.kpi.spentOfTotal', {
                      percent: formatPercent(progressPercent, i18n.language, 0),
                    })
                  )}
                </span>
              </div>

              <div
                role="progressbar"
                aria-label={t('dashboard.kpi.monthProgress')}
                aria-valuemin={0}
                aria-valuemax={100}
                aria-valuenow={privacyMode ? 0 : Math.round(progressPercent)}
                className="h-1.5 w-full overflow-hidden rounded-full bg-[var(--ui-surface-low)] ring-1 ring-inset ring-[var(--ui-border)]"
              >
                <div
                  className="h-full rounded-full bg-[var(--ui-accent)]"
                  style={{ width: privacyMode ? '0%' : `${progressPercent}%` }}
                />
              </div>

              <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-1 text-xs text-[var(--ui-text-muted)]">
                <span>
                  {t('dashboard.kpi.spentThisMonth')}:{' '}
                  <MaskedMoney
                    amount={dashboard.currentMonthSpent}
                    currency={baseCurrency}
                    locale={i18n.language}
                    privacyMode={privacyMode}
                    hiddenLabel={hiddenLabel}
                    className="font-medium text-[var(--ui-text-secondary)]"
                  />
                </span>
                <span>
                  {t('dashboard.kpi.remainingThisMonth')}:{' '}
                  <MaskedMoney
                    amount={dashboard.currentMonthRemaining}
                    currency={baseCurrency}
                    locale={i18n.language}
                    privacyMode={privacyMode}
                    hiddenLabel={hiddenLabel}
                    className="font-medium text-[var(--ui-text-secondary)]"
                  />
                </span>
              </div>
            </div>

            {(dashboard.underReviewCount ?? 0) > 0 ? (
              <div className="ui-alert-warning flex flex-wrap items-center justify-between gap-3 px-4 py-3 text-sm">
                <div className="space-y-0.5">
                  <p className="font-medium">
                    {t('dashboard.underReviewBanner.title', {
                      count: dashboard.underReviewCount ?? 0,
                    })}
                  </p>
                  <p className="text-xs opacity-90">
                    {t('dashboard.underReviewBanner.potential')}{' '}
                    <MaskedMoney
                      amount={dashboard.underReviewMonthlyTotal ?? 0}
                      currency={baseCurrency}
                      locale={i18n.language}
                      privacyMode={privacyMode}
                      hiddenLabel={hiddenLabel}
                      className="font-medium"
                    />{' '}
                    {t('analytics.perMonth')}
                  </p>
                </div>
                <button
                  type="button"
                  onClick={onNavigateUnderReview ?? onNavigateSubscriptions}
                  className="ui-btn-secondary shrink-0 text-xs"
                >
                  <span>{t('dashboard.underReviewBanner.action')}</span>
                  <ArrowRight size={14} strokeWidth={1.5} aria-hidden="true" />
                </button>
              </div>
            ) : null}

            {contractDeadlines.length > 0 ? (
              <div
                aria-label={t('contracts.upcomingTitle')}
                className="ui-alert-warning space-y-2.5 px-4 py-3 text-sm"
              >
                <div className="flex items-center gap-2 font-medium">
                  <CalendarClock size={15} strokeWidth={1.75} aria-hidden="true" />
                  <span>{t('contracts.upcomingTitle')}</span>
                </div>
                <ul className="space-y-1.5 text-xs">
                  {contractDeadlines.map((item) => (
                    <li
                      key={`${item.subscriptionId}-${item.cancellationDeadline}`}
                      className="flex flex-wrap items-center justify-between gap-2"
                    >
                      <span className="font-medium">
                        {item.name}
                        {' · '}
                        {t('contracts.deadlineOn', {
                          date: formatDateOnly(item.cancellationDeadline, i18n.language),
                        })}
                      </span>
                      <span className="tabular-nums opacity-90">
                        {item.daysUntilDeadline === 0
                          ? t('dashboard.upcoming.today')
                          : item.daysUntilDeadline === 1
                            ? t('dashboard.upcoming.tomorrow')
                            : t('dashboard.upcoming.inDays', { count: item.daysUntilDeadline })}
                        {item.autoRenewMonths
                          ? ` · ${t('contracts.autoRenewShort', { months: item.autoRenewMonths })}`
                          : ''}
                      </span>
                    </li>
                  ))}
                </ul>
              </div>
            ) : null}
          </section>

          {hasConfiguredBudgets || (dashboard.pendingSettlementsCount ?? 0) > 0 ? (
            <div className="grid grid-cols-1 gap-8 border-b border-[var(--ui-border)] pb-8 lg:grid-cols-12">
              {hasConfiguredBudgets && budgetSummary ? (
                <section
                  aria-labelledby="dashboard-budgets-title"
                  className={
                    (dashboard.pendingSettlementsCount ?? 0) > 0
                      ? 'min-w-0 space-y-4 lg:col-span-7'
                      : 'min-w-0 space-y-4 lg:col-span-12'
                  }
                >
                  <div className="flex items-baseline justify-between gap-3">
                    <h2
                      id="dashboard-budgets-title"
                      className="text-base font-medium text-[var(--ui-text)]"
                    >
                      {t('budgets.dashboardTitle')}
                    </h2>
                    <span className="text-xs text-[var(--ui-text-muted)]">
                      {t('budgets.ownerBasisHint')}
                    </span>
                  </div>

                  <div className="space-y-3.5">
                    {budgetSummary.overallMonthlyLimit !== null ? (
                      <div className="space-y-1.5">
                        <div className="flex flex-wrap items-baseline justify-between gap-2 text-xs">
                          <span className="font-medium text-[var(--ui-text)]">
                            {t('budgets.overallLabel')}
                          </span>
                          <span className="tabular-nums text-[var(--ui-text-secondary)]">
                            <MaskedMoney
                              amount={budgetSummary.overallMonthlySpend}
                              currency={budgetSummary.baseCurrency}
                              locale={i18n.language}
                              privacyMode={privacyMode}
                              hiddenLabel={hiddenLabel}
                              className="font-medium text-[var(--ui-text)]"
                            />
                            {' / '}
                            <MaskedMoney
                              amount={budgetSummary.overallMonthlyLimit}
                              currency={budgetSummary.baseCurrency}
                              locale={i18n.language}
                              privacyMode={privacyMode}
                              hiddenLabel={hiddenLabel}
                            />
                            {!privacyMode && budgetSummary.overallUtilizationPercent !== null
                              ? ` (${formatPercent(budgetSummary.overallUtilizationPercent, i18n.language, 0)})`
                              : ''}
                          </span>
                        </div>
                        <div
                          role="progressbar"
                          aria-label={t('budgets.overallLabel')}
                          aria-valuemin={0}
                          aria-valuemax={100}
                          aria-valuenow={
                            privacyMode
                              ? 0
                              : Math.min(
                                  100,
                                  Math.round(budgetSummary.overallUtilizationPercent ?? 0),
                                )
                          }
                          className="h-2 w-full overflow-hidden rounded-full bg-[var(--ui-surface-low)] ring-1 ring-inset ring-[var(--ui-border)]"
                        >
                          <div
                            className={`h-full rounded-full ${
                              budgetSummary.isOverallExceeded
                                ? 'bg-[var(--ui-danger)]'
                                : budgetSummary.isOverallWarning
                                  ? 'bg-[var(--ui-warning)]'
                                  : 'bg-[var(--ui-accent)]'
                            }`}
                            style={{
                              width: privacyMode
                                ? '0%'
                                : `${Math.min(100, Math.max(0, budgetSummary.overallUtilizationPercent ?? 0))}%`,
                            }}
                          />
                        </div>
                      </div>
                    ) : null}

                    {configuredCategoryBudgets.map((cat) => (
                      <div key={cat.categoryId} className="space-y-1.5">
                        <div className="flex flex-wrap items-baseline justify-between gap-2 text-xs">
                          <span className="flex items-center gap-2 font-medium text-[var(--ui-text)]">
                            <span
                              className="h-2 w-2 shrink-0 rounded-full"
                              style={{ backgroundColor: cat.colorHex }}
                              aria-hidden="true"
                            />
                            {cat.categoryName}
                          </span>
                          <span className="tabular-nums text-[var(--ui-text-secondary)]">
                            <MaskedMoney
                              amount={cat.currentMonthlySpend}
                              currency={budgetSummary.baseCurrency}
                              locale={i18n.language}
                              privacyMode={privacyMode}
                              hiddenLabel={hiddenLabel}
                              className="font-medium text-[var(--ui-text)]"
                            />
                            {' / '}
                            <MaskedMoney
                              amount={cat.monthlyLimit ?? 0}
                              currency={budgetSummary.baseCurrency}
                              locale={i18n.language}
                              privacyMode={privacyMode}
                              hiddenLabel={hiddenLabel}
                            />
                            {!privacyMode && cat.utilizationPercent !== null
                              ? ` (${formatPercent(cat.utilizationPercent, i18n.language, 0)})`
                              : ''}
                          </span>
                        </div>
                        <div
                          role="progressbar"
                          aria-label={cat.categoryName}
                          aria-valuemin={0}
                          aria-valuemax={100}
                          aria-valuenow={
                            privacyMode ? 0 : Math.min(100, Math.round(cat.utilizationPercent ?? 0))
                          }
                          className="h-1.5 w-full overflow-hidden rounded-full bg-[var(--ui-surface-low)]"
                        >
                          <div
                            className={`h-full rounded-full ${
                              cat.isExceeded
                                ? 'bg-[var(--ui-danger)]'
                                : cat.isWarning
                                  ? 'bg-[var(--ui-warning)]'
                                  : 'bg-[var(--ui-accent)]'
                            }`}
                            style={{
                              width: privacyMode
                                ? '0%'
                                : `${Math.min(100, Math.max(0, cat.utilizationPercent ?? 0))}%`,
                            }}
                          />
                        </div>
                      </div>
                    ))}
                  </div>
                </section>
              ) : null}

              {(dashboard.pendingSettlementsCount ?? 0) > 0 ? (
                <section
                  aria-labelledby="dashboard-settlements-title"
                  className={
                    hasConfiguredBudgets
                      ? 'min-w-0 space-y-4 lg:col-span-5'
                      : 'min-w-0 space-y-4 lg:col-span-12'
                  }
                >
                  <div className="flex flex-wrap items-baseline justify-between gap-2">
                    <h2
                      id="dashboard-settlements-title"
                      className="flex items-center gap-2 text-base font-medium text-[var(--ui-text)]"
                    >
                      <Users size={15} strokeWidth={1.5} aria-hidden="true" />
                      <span>{t('settlements.dashboardTitle')}</span>
                    </h2>
                    <span className="text-sm font-medium text-[var(--ui-accent)] tabular-nums">
                      <MaskedMoney
                        amount={dashboard.pendingSettlementsTotal ?? 0}
                        currency={baseCurrency}
                        locale={i18n.language}
                        privacyMode={privacyMode}
                        hiddenLabel={hiddenLabel}
                      />
                    </span>
                  </div>

                  {unpaidSettlements.length > 0 ? (
                    <ul className="ui-ledger-list text-xs">
                      {unpaidSettlements.slice(0, 6).map((item) => (
                        <li
                          key={item.id}
                          className="flex items-center justify-between gap-3 py-2.5"
                        >
                          <div className="min-w-0 flex-1">
                            <p className="truncate font-medium text-[var(--ui-text)]">
                              {item.participantName}
                            </p>
                            <p className="truncate text-[var(--ui-text-muted)] tabular-nums">
                              {item.subscriptionName}
                              {' · '}
                              {formatShortDate(item.billingDate, i18n.language)}
                            </p>
                          </div>
                          <div className="flex shrink-0 items-center gap-2">
                            <span className="font-medium text-[var(--ui-text)] tabular-nums">
                              <MaskedMoney
                                amount={item.amountBase}
                                currency={item.currencyBase}
                                locale={i18n.language}
                                privacyMode={privacyMode}
                                hiddenLabel={hiddenLabel}
                              />
                            </span>
                            <button
                              type="button"
                              disabled={updateSettlementMutation.isPending}
                              onClick={() =>
                                updateSettlementMutation.mutate({ id: item.id, isPaid: true })
                              }
                              className="ui-btn-secondary min-h-7 px-2.5 text-[11px]"
                            >
                              <Check size={11} strokeWidth={2} aria-hidden="true" />
                              <span>{t('settlements.markPaid')}</span>
                            </button>
                          </div>
                        </li>
                      ))}
                    </ul>
                  ) : null}
                </section>
              ) : null}
            </div>
          ) : null}

          <div className="grid grid-cols-1 gap-10 lg:grid-cols-12">
            <section aria-labelledby="upcoming-payments-title" className="min-w-0 lg:col-span-7">
              <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
                <h2
                  id="upcoming-payments-title"
                  className="text-base font-medium text-[var(--ui-text)]"
                >
                  {t('dashboard.upcoming.title')}
                </h2>

                <div
                  role="group"
                  aria-label={t('dashboard.upcoming.toggleLabel')}
                  className="ui-segmented"
                >
                  {([7, 30] as const).map((days) => (
                    <button
                      key={days}
                      type="button"
                      aria-pressed={upcomingRange === days}
                      onClick={() => setUpcomingRange(days)}
                      className="ui-segmented-btn"
                    >
                      {days === 7
                        ? t('dashboard.upcoming.range7')
                        : t('dashboard.upcoming.range30')}
                    </button>
                  ))}
                </div>
              </div>

              {groupedUpcoming.length === 0 ? (
                <p className="border-t border-[var(--ui-border)] py-8 text-sm text-[var(--ui-text-muted)]">
                  {t('dashboard.upcoming.empty')}
                </p>
              ) : (
                <div className="space-y-6">
                  {groupedUpcoming.map((group) => (
                    <div key={group.key} className="space-y-1">
                      <h3 className="text-xs font-medium text-[var(--ui-text-muted)]">
                        {t(`dashboard.upcoming.${group.key}`)}
                      </h3>
                      <ul className="ui-ledger-list">
                        {group.items.map((item) => {
                          const showConverted =
                            item.currencyOriginal.toUpperCase() !== baseCurrency.toUpperCase();
                          const urgencyClass =
                            item.daysUntilDue === 0
                              ? 'font-medium text-[var(--ui-warning)]'
                              : item.daysUntilDue === 1
                                ? 'font-medium text-[var(--ui-text)]'
                                : 'text-[var(--ui-text-muted)]';

                          return (
                            <li
                              key={`${item.subscriptionId}-${item.dueDate}`}
                              className="flex items-center justify-between gap-3 py-3"
                            >
                              <div className="flex min-w-0 flex-1 items-center gap-3">
                                <ServiceIcon name={item.name} icon={item.icon} size="sm" />
                                <div className="min-w-0 flex-1">
                                  <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
                                    <span className="truncate text-sm font-medium text-[var(--ui-text)]">
                                      {item.name}
                                    </span>
                                    {item.isTrialEnding ? (
                                      <span className="inline-flex shrink-0 items-center gap-1.5 text-xs font-medium text-[var(--ui-accent)]">
                                        <span
                                          aria-hidden="true"
                                          className="h-1.5 w-1.5 rounded-full bg-[var(--ui-accent)]"
                                        />
                                        {t('dashboard.upcoming.trialEnding')}
                                      </span>
                                    ) : null}
                                    {priceChangesBySub.has(item.subscriptionId) ? (
                                      <PriceChangeBadge
                                        change={priceChangesBySub.get(item.subscriptionId)!}
                                        privacyMode={privacyMode}
                                      />
                                    ) : null}
                                  </div>
                                  <p className="text-xs text-[var(--ui-text-muted)] tabular-nums">
                                    {formatShortDate(item.dueDate, i18n.language)}
                                    {' · '}
                                    <span className={urgencyClass}>
                                      {formatDaysLabel(item.daysUntilDue)}
                                    </span>
                                  </p>
                                </div>
                              </div>

                              <div className="shrink-0 text-right">
                                <p className="text-sm font-medium text-[var(--ui-text)]">
                                  <MaskedMoney
                                    amount={item.amountOriginal}
                                    currency={item.currencyOriginal}
                                    locale={i18n.language}
                                    privacyMode={privacyMode}
                                    hiddenLabel={hiddenLabel}
                                  />
                                </p>
                                {showConverted ? (
                                  <p className="text-xs text-[var(--ui-text-muted)]">
                                    {item.amountBase !== null ? (
                                      <>
                                        {t('dashboard.upcoming.basePrefix')}{' '}
                                        <MaskedMoney
                                          amount={item.amountBase}
                                          currency={baseCurrency}
                                          locale={i18n.language}
                                          privacyMode={privacyMode}
                                          hiddenLabel={hiddenLabel}
                                        />
                                      </>
                                    ) : (
                                      t('dashboard.upcoming.rateUnavailable')
                                    )}
                                  </p>
                                ) : null}
                              </div>
                            </li>
                          );
                        })}
                      </ul>
                    </div>
                  ))}
                </div>
              )}
            </section>

            <section aria-labelledby="category-breakdown-title" className="min-w-0 lg:col-span-5">
              <div className="mb-4 flex items-center justify-between gap-3">
                <h2
                  id="category-breakdown-title"
                  className="text-base font-medium text-[var(--ui-text)]"
                >
                  {t('dashboard.categories.title')}
                </h2>
                <button
                  type="button"
                  onClick={onNavigateSubscriptions}
                  className="ui-btn-ghost -mr-2 text-xs"
                >
                  <span>{t('dashboard.subscriptions.viewAll')}</span>
                  <ArrowRight size={14} strokeWidth={1.5} aria-hidden="true" className="shrink-0" />
                </button>
              </div>

              {dashboard.categoryBreakdown.length === 0 ? (
                <p className="border-t border-[var(--ui-border)] py-8 text-sm text-[var(--ui-text-muted)]">
                  {t('dashboard.categories.empty')}
                </p>
              ) : (
                <ul aria-label={t('dashboard.categories.barLabel')} className="ui-ledger-list">
                  {dashboard.categoryBreakdown.map((item) => (
                    <li key={item.categoryId ?? 'uncategorized'} className="py-3.5">
                      <div className="flex items-baseline justify-between gap-3">
                        <div className="flex min-w-0 flex-1 items-center gap-2">
                          <span
                            className="h-2 w-2 shrink-0 rounded-full"
                            style={{ backgroundColor: item.colorHex }}
                            aria-hidden="true"
                          />
                          <span className="min-w-0 truncate text-sm font-medium text-[var(--ui-text)]">
                            {item.categoryName}
                          </span>
                          <span className="shrink-0 text-xs text-[var(--ui-text-muted)] tabular-nums">
                            {t('dashboard.categories.count', { count: item.subscriptionCount })}
                          </span>
                        </div>

                        <div className="flex shrink-0 items-baseline gap-1.5 text-right">
                          <span className="text-sm font-medium text-[var(--ui-text)]">
                            <MaskedMoney
                              amount={item.monthlyAmount}
                              currency={baseCurrency}
                              locale={i18n.language}
                              privacyMode={privacyMode}
                              hiddenLabel={hiddenLabel}
                            />
                          </span>
                          <span className="w-11 text-right text-xs text-[var(--ui-text-muted)] tabular-nums">
                            {privacyMode ? (
                              <>
                                <span aria-hidden="true">••%</span>
                                <span className="sr-only">{hiddenPercentLabel}</span>
                              </>
                            ) : (
                              formatPercent(item.percentage, i18n.language, 0)
                            )}
                          </span>
                        </div>
                      </div>

                      <div
                        aria-hidden="true"
                        className="mt-2 h-1 w-full overflow-hidden rounded-full bg-[var(--ui-surface-low)]"
                      >
                        <div
                          className="h-full rounded-full"
                          style={{
                            width: privacyMode
                              ? '0%'
                              : `${Math.min(100, Math.max(0, item.percentage))}%`,
                            backgroundColor: item.colorHex,
                          }}
                        />
                      </div>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </div>
        </>
      ) : null}
    </div>
  );
}
