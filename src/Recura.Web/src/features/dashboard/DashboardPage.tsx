import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { UserProfile } from '../../api/authTypes';
import type { Subscription, SubscriptionStatus } from '../../api/coreTypes';
import {
  useCategoriesQuery,
  useDashboardQuery,
  useDeleteSubscriptionMutation,
  usePaymentMethodsQuery,
  useSubscriptionsQuery,
} from '../../api/subscriptions';
import { ServiceIcon } from '../../components/ServiceIcon';
import { formatDateOnly, formatMoney, getSafeHttpUrl } from '../../utils/formatMoney';
import { SubscriptionModal } from '../subscriptions/SubscriptionModal';

const STATUS_FILTERS: Array<SubscriptionStatus | ''> = [
  '',
  'Active',
  'Trial',
  'Paused',
  'Cancelled',
];

const STATUS_BADGE_CLASSES: Record<SubscriptionStatus, string> = {
  Active: 'border-recura-mint/35 bg-emerald-950/35 text-recura-mint',
  Trial: 'border-recura-cyan/40 bg-sky-950/40 text-recura-cyan',
  Paused: 'border-amber-400/35 bg-amber-950/35 text-amber-200',
  Cancelled: 'border-recura-surface-elevated bg-recura-navy text-recura-slate-muted',
};

interface MaskedMoneyProps {
  amount: number;
  currency: string;
  locale: string;
  privacyMode: boolean;
  hiddenLabel: string;
  className?: string;
}

function MaskedMoney({
  amount,
  currency,
  locale,
  privacyMode,
  hiddenLabel,
  className = '',
}: MaskedMoneyProps) {
  const formatted = formatMoney(amount, currency, locale);
  if (privacyMode) {
    return (
      <span className={className}>
        <span className="blur-sm select-none tabular-nums" aria-hidden="true">
          {formatted}
        </span>
        <span className="sr-only">{hiddenLabel}</span>
      </span>
    );
  }
  return <span className={`${className} tabular-nums`}>{formatted}</span>;
}

interface DashboardPageProps {
  user: UserProfile;
  privacyMode: boolean;
}

export function DashboardPage({ user, privacyMode }: DashboardPageProps) {
  const { t, i18n } = useTranslation();

  const [upcomingRange, setUpcomingRange] = useState<7 | 30>(7);
  const [statusFilter, setStatusFilter] = useState<SubscriptionStatus | ''>('');
  const [categoryFilter, setCategoryFilter] = useState('');
  const [searchQuery, setSearchQuery] = useState('');
  const [modalOpen, setModalOpen] = useState(false);
  const [editingSubscription, setEditingSubscription] = useState<Subscription | null>(null);
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);

  const dashboardQuery = useDashboardQuery();
  const categoriesQuery = useCategoriesQuery();
  const paymentMethodsQuery = usePaymentMethodsQuery();
  const subscriptionsQuery = useSubscriptionsQuery({
    status: statusFilter,
    categoryId: categoryFilter || undefined,
    q: searchQuery,
  });
  const deleteMutation = useDeleteSubscriptionMutation();

  const dashboard = dashboardQuery.data;
  const categories = categoriesQuery.data ?? [];
  const paymentMethods = paymentMethodsQuery.data ?? [];
  const subscriptions = subscriptionsQuery.data ?? [];
  const baseCurrency = dashboard?.baseCurrency ?? user.baseCurrency;
  const hiddenLabel = t('privacy.hiddenValue');

  const hasActiveFilters =
    statusFilter !== '' || categoryFilter !== '' || searchQuery.trim() !== '';

  const openAddModal = () => {
    setEditingSubscription(null);
    setModalOpen(true);
  };

  const openEditModal = (subscription: Subscription) => {
    setEditingSubscription(subscription);
    setModalOpen(true);
  };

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

  return (
    <div className="space-y-6">
      <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
        <div>
          <h1 className="font-display text-2xl font-bold tracking-tight text-recura-white">
            {t('dashboard.title')}
          </h1>
          {dashboard ? (
            <p className="mt-1 text-xs font-medium text-recura-slate-muted tabular-nums">
              {t('dashboard.summaryCounts', {
                active: dashboard.activeSubscriptionsCount,
                trial: dashboard.trialSubscriptionsCount,
              })}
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
        </div>

        <button
          type="button"
          onClick={openAddModal}
          className="inline-flex shrink-0 items-center justify-center gap-1.5 rounded-xl px-4 py-2.5 text-sm font-semibold text-recura-navy shadow-lg transition-opacity hover:opacity-95 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-recura-cyan"
          style={{ background: 'var(--recura-gradient)' }}
        >
          <span aria-hidden="true" className="text-base leading-none font-bold">
            +
          </span>
          {t('dashboard.addSubscription')}
        </button>
      </div>

      {dashboard && dashboard.missingCurrencies.length > 0 ? (
        <div
          role="alert"
          className="rounded-xl border border-amber-400/40 bg-amber-950/35 px-4 py-3 text-sm text-amber-100"
        >
          {t('dashboard.missingCurrenciesWarning', {
            currencies: dashboard.missingCurrencies.join(', '),
          })}
        </div>
      ) : null}

      {dashboardQuery.isLoading ? (
        <section className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-8 text-center text-sm text-recura-slate-muted">
          {t('dashboard.loading')}
        </section>
      ) : dashboardQuery.isError ? (
        <section
          role="alert"
          className="flex flex-col items-center gap-3 rounded-2xl border border-rose-500/40 bg-rose-950/35 p-6 text-sm text-rose-100"
        >
          <p>{t('dashboard.loadError')}</p>
          <button
            type="button"
            onClick={() => void dashboardQuery.refetch()}
            className="rounded-lg border border-rose-400/50 px-3 py-1.5 text-xs font-semibold hover:bg-rose-900/40"
          >
            {t('dashboard.retry')}
          </button>
        </section>
      ) : dashboard ? (
        <>
          <section className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <article className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-5 shadow-lg">
              <p className="text-xs font-medium text-recura-slate-muted">
                {t('dashboard.kpi.monthlyBurn')}
              </p>
              <p className="mt-2 font-display text-2xl font-bold tracking-tight text-recura-white">
                <MaskedMoney
                  amount={dashboard.normalizedMonthlyTotal}
                  currency={dashboard.baseCurrency}
                  locale={i18n.language}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                />
              </p>
              <p className="mt-1.5 text-xs text-recura-cyan">
                {t('dashboard.kpi.normalizedHint', { currency: dashboard.baseCurrency })}
              </p>
            </article>

            <article className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-5 shadow-lg">
              <p className="text-xs font-medium text-recura-slate-muted">
                {t('dashboard.kpi.yearlyBurn')}
              </p>
              <p className="mt-2 font-display text-2xl font-bold tracking-tight text-recura-white">
                <MaskedMoney
                  amount={dashboard.normalizedYearlyTotal}
                  currency={dashboard.baseCurrency}
                  locale={i18n.language}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                />
              </p>
              <p className="mt-1.5 text-xs text-recura-slate-muted">
                {t('dashboard.kpi.annualizedHint')}
              </p>
            </article>

            <article className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-5 shadow-lg">
              <p className="text-xs font-medium text-recura-slate-muted">
                {t('dashboard.kpi.spentThisMonth')}
              </p>
              <p className="mt-2 font-display text-2xl font-bold tracking-tight text-recura-mint">
                <MaskedMoney
                  amount={dashboard.currentMonthSpent}
                  currency={dashboard.baseCurrency}
                  locale={i18n.language}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                />
              </p>
              <p className="mt-1.5 text-xs text-recura-slate-muted tabular-nums">
                {formatDateOnly(dashboard.asOfDate, i18n.language)}
              </p>
            </article>

            <article className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-5 shadow-lg">
              <p className="text-xs font-medium text-recura-slate-muted">
                {t('dashboard.kpi.remainingThisMonth')}
              </p>
              <p className="mt-2 font-display text-2xl font-bold tracking-tight text-recura-white">
                <MaskedMoney
                  amount={dashboard.currentMonthRemaining}
                  currency={dashboard.baseCurrency}
                  locale={i18n.language}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                />
              </p>
              <p className="mt-1.5 text-xs text-recura-slate-muted tabular-nums">
                {t('dashboard.summaryCounts', {
                  active: dashboard.activeSubscriptionsCount,
                  trial: dashboard.trialSubscriptionsCount,
                })}
              </p>
            </article>
          </section>

          <div className="grid grid-cols-1 gap-6 lg:grid-cols-2">
            <section
              aria-labelledby="category-breakdown-title"
              className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-6 shadow-lg"
            >
              <h2
                id="category-breakdown-title"
                className="font-display text-lg font-bold tracking-tight text-recura-white"
              >
                {t('dashboard.categories.title')}
              </h2>

              {dashboard.categoryBreakdown.length === 0 ? (
                <p className="mt-6 text-sm text-recura-slate-muted">
                  {t('dashboard.categories.empty')}
                </p>
              ) : (
                <div className="mt-4 space-y-5">
                  <div
                    role="img"
                    aria-label={t('dashboard.categories.barLabel')}
                    className="flex h-3 w-full overflow-hidden rounded-full bg-recura-navy"
                  >
                    {dashboard.categoryBreakdown.map((item) => (
                      <div
                        key={item.categoryId ?? 'uncategorized'}
                        style={{
                          width: `${item.percentage}%`,
                          backgroundColor: item.colorHex,
                        }}
                        className="h-full transition-all"
                        title={`${item.categoryName}: ${item.percentage.toFixed(1)}%`}
                      />
                    ))}
                  </div>

                  <ul className="space-y-2.5">
                    {dashboard.categoryBreakdown.map((item) => (
                      <li
                        key={item.categoryId ?? 'uncategorized'}
                        className="flex items-center justify-between gap-3 rounded-xl bg-recura-navy/60 px-3.5 py-2.5 text-sm"
                      >
                        <div className="flex min-w-0 items-center gap-2.5">
                          <span
                            className="h-3 w-3 shrink-0 rounded-full"
                            style={{ backgroundColor: item.colorHex }}
                            aria-hidden="true"
                          />
                          <div className="min-w-0">
                            <p className="truncate font-medium text-recura-white">
                              {item.categoryName}
                            </p>
                            <p className="text-xs text-recura-slate-muted tabular-nums">
                              {t('dashboard.categories.count', { count: item.subscriptionCount })}
                            </p>
                          </div>
                        </div>

                        <div className="shrink-0 text-right">
                          <p className="font-semibold text-recura-white">
                            <MaskedMoney
                              amount={item.monthlyAmount}
                              currency={dashboard.baseCurrency}
                              locale={i18n.language}
                              privacyMode={privacyMode}
                              hiddenLabel={hiddenLabel}
                            />{' '}
                            <span className="text-xs font-normal text-recura-slate-muted">
                              {t('dashboard.categories.perMonth')}
                            </span>
                          </p>
                          <p className="text-xs text-recura-slate-muted tabular-nums">
                            {item.percentage.toFixed(1)}%
                          </p>
                        </div>
                      </li>
                    ))}
                  </ul>
                </div>
              )}
            </section>

            <section
              aria-labelledby="upcoming-payments-title"
              className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-6 shadow-lg"
            >
              <div className="flex flex-wrap items-center justify-between gap-3">
                <h2
                  id="upcoming-payments-title"
                  className="font-display text-lg font-bold tracking-tight text-recura-white"
                >
                  {t('dashboard.upcoming.title')}
                </h2>

                <div
                  role="group"
                  aria-label={t('dashboard.upcoming.toggleLabel')}
                  className="inline-flex rounded-lg bg-recura-navy p-1"
                >
                  {([7, 30] as const).map((days) => (
                    <button
                      key={days}
                      type="button"
                      aria-pressed={upcomingRange === days}
                      onClick={() => setUpcomingRange(days)}
                      className={`rounded-md px-3 py-1 text-xs font-semibold transition-colors ${
                        upcomingRange === days
                          ? 'bg-recura-surface-elevated text-recura-white'
                          : 'text-recura-slate-muted hover:text-recura-white'
                      }`}
                    >
                      {days === 7
                        ? t('dashboard.upcoming.range7')
                        : t('dashboard.upcoming.range30')}
                    </button>
                  ))}
                </div>
              </div>

              {upcomingItems.length === 0 ? (
                <p className="mt-6 text-sm text-recura-slate-muted">
                  {t('dashboard.upcoming.empty')}
                </p>
              ) : (
                <ul className="mt-4 space-y-2.5">
                  {upcomingItems.map((item) => {
                    const showConverted =
                      item.currencyOriginal.toUpperCase() !== dashboard.baseCurrency.toUpperCase();
                    return (
                      <li
                        key={`${item.subscriptionId}-${item.dueDate}`}
                        className="flex items-center justify-between gap-3 rounded-xl bg-recura-navy/60 px-3.5 py-2.5 text-sm"
                      >
                        <div className="flex min-w-0 items-center gap-3">
                          <ServiceIcon name={item.name} icon={item.icon} size="sm" />
                          <div className="min-w-0">
                            <div className="flex flex-wrap items-center gap-2">
                              <span className="truncate font-semibold text-recura-white">
                                {item.name}
                              </span>
                              {item.isTrialEnding ? (
                                <span className="rounded-full border border-recura-cyan/40 bg-sky-950/40 px-2 py-0.5 text-[11px] font-semibold text-recura-cyan">
                                  {t('dashboard.upcoming.trialEnding')}
                                </span>
                              ) : null}
                            </div>
                            <p className="text-xs text-recura-slate-muted tabular-nums">
                              {formatDateOnly(item.dueDate, i18n.language)} ·{' '}
                              {formatDaysLabel(item.daysUntilDue)}
                            </p>
                          </div>
                        </div>

                        <div className="shrink-0 text-right">
                          <p className="font-semibold text-recura-white">
                            <MaskedMoney
                              amount={item.amountOriginal}
                              currency={item.currencyOriginal}
                              locale={i18n.language}
                              privacyMode={privacyMode}
                              hiddenLabel={hiddenLabel}
                            />
                          </p>
                          {showConverted ? (
                            <p className="text-xs text-recura-slate-muted">
                              {item.amountBase !== null ? (
                                <>
                                  {t('dashboard.upcoming.basePrefix')}{' '}
                                  <MaskedMoney
                                    amount={item.amountBase}
                                    currency={dashboard.baseCurrency}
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
              )}
            </section>
          </div>
        </>
      ) : null}

      <section
        aria-labelledby="subscriptions-list-title"
        className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-6 shadow-lg"
      >
        <div className="flex flex-col gap-4 lg:flex-row lg:items-center lg:justify-between">
          <h2
            id="subscriptions-list-title"
            className="font-display text-lg font-bold tracking-tight text-recura-white"
          >
            {t('dashboard.subscriptions.title')}
          </h2>

          <search className="flex flex-col gap-3 sm:flex-row sm:flex-wrap sm:items-center">
            <div
              role="group"
              aria-label={t('dashboard.subscriptions.filterLabel')}
              className="flex flex-wrap gap-1 rounded-lg bg-recura-navy p-1"
            >
              {STATUS_FILTERS.map((statusOption) => (
                <button
                  key={statusOption || 'all'}
                  type="button"
                  aria-pressed={statusFilter === statusOption}
                  onClick={() => setStatusFilter(statusOption)}
                  className={`rounded-md px-2.5 py-1 text-xs font-semibold transition-colors ${
                    statusFilter === statusOption
                      ? 'bg-recura-surface-elevated text-recura-white'
                      : 'text-recura-slate-muted hover:text-recura-white'
                  }`}
                >
                  {statusOption === ''
                    ? t('dashboard.subscriptions.statusAll')
                    : t(`status.${statusOption}`)}
                </button>
              ))}
            </div>

            <select
              aria-label={t('dashboard.subscriptions.categoryFilterLabel')}
              value={categoryFilter}
              onChange={(event) => setCategoryFilter(event.target.value)}
              className="rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-1.5 text-xs text-recura-white focus:border-recura-cyan focus:outline-none focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-recura-cyan"
            >
              <option value="">{t('dashboard.subscriptions.allCategories')}</option>
              {categories.map((cat) => (
                <option key={cat.id} value={cat.id}>
                  {cat.name}
                </option>
              ))}
            </select>

            <input
              type="search"
              aria-label={t('dashboard.subscriptions.searchLabel')}
              spellCheck={false}
              autoCorrect="off"
              autoCapitalize="none"
              value={searchQuery}
              onChange={(event) => setSearchQuery(event.target.value)}
              placeholder={t('dashboard.subscriptions.searchPlaceholder')}
              className="rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-1.5 text-sm text-recura-white placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-recura-cyan sm:w-56"
            />
          </search>
        </div>

        {deleteMutation.isError ? (
          <p
            role="alert"
            className="mt-4 rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
          >
            {t('dashboard.subscriptions.deleteError')}
          </p>
        ) : null}

        {subscriptionsQuery.isLoading ? (
          <p className="mt-6 text-sm text-recura-slate-muted">
            {t('dashboard.subscriptions.loading')}
          </p>
        ) : subscriptionsQuery.isError ? (
          <p
            role="alert"
            className="mt-4 rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
          >
            {t('dashboard.subscriptions.loadError')}
          </p>
        ) : subscriptions.length === 0 ? (
          <p className="mt-6 rounded-xl bg-recura-navy/50 px-4 py-8 text-center text-sm text-recura-slate-muted">
            {hasActiveFilters
              ? t('dashboard.subscriptions.emptyFiltered')
              : t('dashboard.subscriptions.empty')}
          </p>
        ) : (
          <ul className="mt-5 divide-y divide-recura-surface-elevated overflow-hidden rounded-xl border border-recura-surface-elevated bg-recura-navy/40">
            {subscriptions.map((sub) => {
              const safeCancelUrl = getSafeHttpUrl(sub.cancelUrl);
              return (
                <li
                  key={sub.id}
                  className="flex flex-col gap-3 p-4 sm:flex-row sm:items-center sm:justify-between"
                >
                  <div className="flex min-w-0 items-start gap-3">
                    <ServiceIcon name={sub.name} icon={sub.icon} accentHex={sub.categoryColorHex} />
                    <div className="min-w-0 space-y-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="truncate font-semibold text-recura-white">{sub.name}</span>
                        <span
                          className={`rounded-full border px-2 py-0.5 text-[11px] font-semibold ${STATUS_BADGE_CLASSES[sub.status]}`}
                        >
                          {t(`status.${sub.status}`)}
                        </span>
                        {sub.categoryName ? (
                          <span className="inline-flex items-center gap-1.5 rounded-full border border-recura-surface-elevated bg-recura-surface px-2 py-0.5 text-[11px] font-medium text-recura-slate-muted">
                            <span
                              className="h-2 w-2 rounded-full"
                              style={{ backgroundColor: sub.categoryColorHex ?? '#64748B' }}
                              aria-hidden="true"
                            />
                            {sub.categoryName}
                          </span>
                        ) : null}
                      </div>

                      <p className="text-xs text-recura-slate-muted tabular-nums">
                        {t(`intervals.every${sub.intervalUnit}`, { count: sub.intervalCount })}
                        {' · '}
                        {sub.status === 'Trial' && sub.trialEndDate
                          ? t('dashboard.subscriptions.trialEnds', {
                              date: formatDateOnly(sub.trialEndDate, i18n.language),
                            })
                          : t('dashboard.subscriptions.nextBilling', {
                              date: formatDateOnly(sub.nextBillingDate, i18n.language),
                            })}
                        {sub.paymentMethodName ? ` · ${sub.paymentMethodName}` : ''}
                      </p>

                      {safeCancelUrl ? (
                        <a
                          href={safeCancelUrl}
                          target="_blank"
                          rel="noopener noreferrer"
                          className="inline-block text-xs font-medium text-recura-cyan underline-offset-2 hover:underline"
                        >
                          {t('dashboard.subscriptions.cancelLink')}
                        </a>
                      ) : null}
                    </div>
                  </div>

                  <div className="flex items-center justify-between gap-4 sm:justify-end">
                    <p className="text-base font-bold text-recura-white">
                      <MaskedMoney
                        amount={sub.amount}
                        currency={sub.currency}
                        locale={i18n.language}
                        privacyMode={privacyMode}
                        hiddenLabel={hiddenLabel}
                      />
                    </p>

                    <div className="flex shrink-0 items-center gap-1.5">
                      {confirmDeleteId === sub.id ? (
                        <>
                          <button
                            type="button"
                            disabled={deleteMutation.isPending}
                            onClick={() => {
                              deleteMutation.mutate(sub.id, {
                                onSettled: () => setConfirmDeleteId(null),
                              });
                            }}
                            className="rounded-lg bg-rose-500/20 px-2.5 py-1.5 text-xs font-semibold text-rose-200 hover:bg-rose-500/30 disabled:opacity-60"
                          >
                            {deleteMutation.isPending
                              ? t('dashboard.subscriptions.deleting')
                              : t('dashboard.subscriptions.confirmDelete')}
                          </button>
                          <button
                            type="button"
                            onClick={() => setConfirmDeleteId(null)}
                            className="rounded-lg px-2.5 py-1.5 text-xs font-medium text-recura-slate-muted hover:text-recura-white"
                          >
                            {t('dashboard.subscriptions.cancelDelete')}
                          </button>
                        </>
                      ) : (
                        <>
                          <button
                            type="button"
                            aria-label={t('dashboard.subscriptions.editAria', { name: sub.name })}
                            onClick={() => openEditModal(sub)}
                            className="rounded-lg border border-recura-surface-elevated bg-recura-surface px-2.5 py-1.5 text-xs font-semibold text-recura-white transition-colors hover:border-recura-cyan/50"
                          >
                            {t('dashboard.subscriptions.edit')}
                          </button>
                          <button
                            type="button"
                            aria-label={t('dashboard.subscriptions.deleteAria', { name: sub.name })}
                            onClick={() => setConfirmDeleteId(sub.id)}
                            className="rounded-lg px-2.5 py-1.5 text-xs font-medium text-recura-slate-muted transition-colors hover:bg-rose-950/40 hover:text-rose-200"
                          >
                            {t('dashboard.subscriptions.delete')}
                          </button>
                        </>
                      )}
                    </div>
                  </div>
                </li>
              );
            })}
          </ul>
        )}
      </section>

      <SubscriptionModal
        open={modalOpen}
        onClose={() => {
          setModalOpen(false);
          setEditingSubscription(null);
        }}
        subscription={editingSubscription}
        defaultCurrency={baseCurrency}
        categories={categories}
        paymentMethods={paymentMethods}
      />
    </div>
  );
}
