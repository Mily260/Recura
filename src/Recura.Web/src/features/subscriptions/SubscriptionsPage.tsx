import { ExternalLink, Search, X } from 'lucide-react';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { UserProfile } from '../../api/authTypes';
import type { Subscription, SubscriptionStatus } from '../../api/coreTypes';
import { usePriceChangesQuery } from '../../api/priceHistory';
import {
  useCategoriesQuery,
  useDeleteSubscriptionMutation,
  useSubscriptionsQuery,
} from '../../api/subscriptions';
import { ConfirmDeleteButton } from '../../components/ConfirmDeleteButton';
import { MaskedMoney } from '../../components/MaskedMoney';
import { PriceChangeBadge } from '../../components/PriceChangeBadge';
import { ServiceIcon } from '../../components/ServiceIcon';
import { useDebouncedValue } from '../../hooks/useDebouncedValue';
import {
  formatDateOnly,
  formatShortDate,
  getSafeHttpUrl,
  getTodayDateInTimeZone,
} from '../../utils/formatMoney';

const STATUS_FILTERS: Array<SubscriptionStatus | ''> = [
  '',
  'Active',
  'Trial',
  'Paused',
  'Cancelled',
];

const STATUS_DOT_CLASSES: Record<SubscriptionStatus, string> = {
  Active: 'bg-[var(--ui-accent)]',
  Trial: 'bg-[var(--ui-warning)]',
  Paused: 'bg-[var(--ui-text-muted)]',
  Cancelled: 'bg-[var(--ui-border-strong)]',
};

export interface SubscriptionsPageProps {
  user: UserProfile;
  privacyMode: boolean;
  onAddSubscription: () => void;
  onEditSubscription: (sub: Subscription) => void;
}

export function SubscriptionsPage({
  user,
  privacyMode,
  onAddSubscription,
  onEditSubscription,
}: SubscriptionsPageProps) {
  const { t, i18n } = useTranslation();

  const [statusFilter, setStatusFilter] = useState<SubscriptionStatus | ''>('');
  const [categoryFilter, setCategoryFilter] = useState('');
  const [searchQuery, setSearchQuery] = useState('');
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);
  const [deleteErrorId, setDeleteErrorId] = useState<string | null>(null);

  const debouncedSearch = useDebouncedValue(searchQuery, 280);
  const categoriesQuery = useCategoriesQuery();
  const subscriptionsQuery = useSubscriptionsQuery({
    status: statusFilter,
    categoryId: categoryFilter || undefined,
    q: debouncedSearch,
  });
  const allSubscriptionsQuery = useSubscriptionsQuery({});
  const priceChangesQuery = usePriceChangesQuery();
  const deleteMutation = useDeleteSubscriptionMutation();

  const priceChangesBySub = useMemo(
    () => new Map((priceChangesQuery.data ?? []).map((change) => [change.subscriptionId, change])),
    [priceChangesQuery.data],
  );

  const categories = categoriesQuery.data ?? [];
  const subscriptions = subscriptionsQuery.data ?? [];
  const todayIso = getTodayDateInTimeZone(user.timezone);
  const totalCount = allSubscriptionsQuery.data?.length ?? subscriptions.length;
  const hiddenLabel = t('privacy.hiddenValue');
  const hasActiveFilters =
    statusFilter !== '' || categoryFilter !== '' || searchQuery.trim() !== '';

  const clearFilters = () => {
    setStatusFilter('');
    setCategoryFilter('');
    setSearchQuery('');
  };

  return (
    <div className="min-w-0 space-y-8">
      <header className="flex flex-wrap items-baseline gap-3">
        <h1 className="font-display text-3xl font-medium tracking-[-0.02em] text-[var(--ui-text)] sm:text-[2rem]">
          {t('dashboard.subscriptions.title')}
        </h1>
        {!subscriptionsQuery.isLoading && !subscriptionsQuery.isError ? (
          <span className="text-xs text-[var(--ui-text-muted)] tabular-nums">
            {hasActiveFilters
              ? t('dashboard.subscriptions.filteredCount', {
                  shown: subscriptions.length,
                  total: totalCount,
                })
              : t('dashboard.subscriptions.totalCount', { count: subscriptions.length })}
          </span>
        ) : null}
      </header>

      <section aria-label={t('dashboard.subscriptions.title')} className="space-y-5">
        <div role="search" className="space-y-3">
          <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
            <div className="max-w-full overflow-x-auto pb-0.5">
              <div
                role="group"
                aria-label={t('dashboard.subscriptions.filterLabel')}
                className="ui-segmented min-w-max"
              >
                {STATUS_FILTERS.map((statusOption) => {
                  const isActive = statusFilter === statusOption;
                  return (
                    <button
                      key={statusOption || 'all'}
                      type="button"
                      aria-pressed={isActive}
                      onClick={() => setStatusFilter(statusOption)}
                      className="ui-segmented-btn px-3 py-1.5"
                    >
                      {statusOption === ''
                        ? t('dashboard.subscriptions.statusAll')
                        : t(`status.${statusOption}`)}
                    </button>
                  );
                })}
              </div>
            </div>

            <div className="flex flex-col gap-2.5 sm:flex-row sm:items-center">
              <select
                aria-label={t('dashboard.subscriptions.categoryFilterLabel')}
                value={categoryFilter}
                onChange={(event) => setCategoryFilter(event.target.value)}
                disabled={categoriesQuery.isError}
                className="ui-input sm:w-48"
              >
                <option value="">{t('dashboard.subscriptions.allCategories')}</option>
                {categories.map((cat) => (
                  <option key={cat.id} value={cat.id}>
                    {cat.name}
                  </option>
                ))}
              </select>

              <div className="relative sm:w-64">
                <Search
                  size={16}
                  strokeWidth={1.5}
                  aria-hidden="true"
                  className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-[var(--ui-text-muted)]"
                />
                <input
                  type="search"
                  aria-label={t('dashboard.subscriptions.searchLabel')}
                  spellCheck={false}
                  autoCorrect="off"
                  autoCapitalize="none"
                  value={searchQuery}
                  onChange={(event) => setSearchQuery(event.target.value)}
                  placeholder={t('dashboard.subscriptions.searchPlaceholder')}
                  className="ui-input pl-9"
                />
              </div>

              {hasActiveFilters ? (
                <button
                  type="button"
                  onClick={clearFilters}
                  className="ui-btn-ghost shrink-0 text-xs"
                >
                  <X size={14} strokeWidth={1.5} aria-hidden="true" />
                  <span>{t('dashboard.subscriptions.clearFilters')}</span>
                </button>
              ) : null}
            </div>
          </div>

          {categoriesQuery.isError ? (
            <p role="alert" className="text-xs text-[var(--ui-danger)]">
              {t('dashboard.subscriptions.categoriesLoadError')}
            </p>
          ) : null}
        </div>

        {subscriptions.length > 0 && subscriptionsQuery.isError ? (
          <div
            role="alert"
            className="ui-alert-error flex flex-wrap items-center justify-between gap-3 px-4 py-3 text-sm"
          >
            <span>{t('dashboard.subscriptions.refreshError')}</span>
            <button
              type="button"
              onClick={() => void subscriptionsQuery.refetch()}
              className="ui-btn-secondary px-3 text-xs"
            >
              {t('dashboard.retry')}
            </button>
          </div>
        ) : null}

        {subscriptionsQuery.isLoading && !subscriptionsQuery.data ? (
          <div aria-busy="true" className="ui-ledger-list">
            {[0, 1, 2].map((idx) => (
              <div key={idx} className="flex items-center justify-between gap-4 py-4">
                <div className="flex items-center gap-3">
                  <div className="h-10 w-10 rounded-lg bg-[var(--ui-raised)]" />
                  <div className="space-y-2">
                    <div className="h-4 w-36 rounded bg-[var(--ui-raised)]" />
                    <div className="h-3 w-48 rounded bg-[var(--ui-raised)]" />
                  </div>
                </div>
                <div className="h-4 w-20 rounded bg-[var(--ui-raised)]" />
              </div>
            ))}
          </div>
        ) : subscriptionsQuery.isError && !subscriptionsQuery.data ? (
          <div
            role="alert"
            className="ui-alert-error flex flex-col items-start gap-3 px-5 py-4 text-sm sm:flex-row sm:items-center sm:justify-between"
          >
            <p>{t('dashboard.subscriptions.loadError')}</p>
            <button
              type="button"
              onClick={() => void subscriptionsQuery.refetch()}
              className="ui-btn-secondary shrink-0"
            >
              {t('dashboard.retry')}
            </button>
          </div>
        ) : subscriptions.length === 0 ? (
          <div className="border-t border-b border-[var(--ui-border)] py-12 text-center">
            <p className="mx-auto max-w-md text-sm text-[var(--ui-text-secondary)]">
              {hasActiveFilters
                ? t('dashboard.subscriptions.emptyFiltered')
                : t('dashboard.subscriptions.empty')}
            </p>
            <div className="mt-4 flex flex-wrap justify-center gap-2">
              {hasActiveFilters ? (
                <button type="button" onClick={clearFilters} className="ui-btn-secondary">
                  {t('dashboard.subscriptions.clearFilters')}
                </button>
              ) : (
                <button type="button" onClick={onAddSubscription} className="ui-btn-primary">
                  {t('dashboard.addSubscription')}
                </button>
              )}
            </div>
          </div>
        ) : (
          <div>
            <div
              aria-hidden="true"
              className="hidden grid-cols-[minmax(0,2.2fr)_minmax(0,1.3fr)_minmax(0,1fr)_minmax(0,0.9fr)_7.5rem] gap-4 px-2 pb-2 text-xs font-medium text-[var(--ui-text-muted)] lg:grid"
            >
              <span>{t('dashboard.subscriptions.columns.service')}</span>
              <span>{t('dashboard.subscriptions.columns.schedule')}</span>
              <span>{t('dashboard.subscriptions.columns.paymentMethod')}</span>
              <span className="text-right">{t('dashboard.subscriptions.columns.amount')}</span>
              <span className="text-right">{t('dashboard.subscriptions.columns.actions')}</span>
            </div>

            <ul className="ui-ledger-list">
              {subscriptions.map((sub) => {
                const safeCancelUrl = getSafeHttpUrl(sub.cancelUrl);
                const showNextDate = sub.status === 'Active' || sub.status === 'Trial';
                const rowHasDeleteError = deleteErrorId === sub.id;
                const priceChange = priceChangesBySub.get(sub.id);
                const isForeignCurrency =
                  sub.currency.toUpperCase() !== user.baseCurrency.toUpperCase();
                const hasActivePromo =
                  sub.promoAmount !== null &&
                  sub.promoAmount !== undefined &&
                  Boolean(sub.promoEndsOn) &&
                  todayIso <= (sub.promoEndsOn ?? '');
                const displayAmount = hasActivePromo ? (sub.promoAmount as number) : sub.amount;

                return (
                  <li
                    key={sub.id}
                    className="space-y-3 px-2 py-4 transition-colors hover:bg-[var(--ui-surface-low)]/70"
                  >
                    <div className="grid grid-cols-1 gap-3 lg:grid-cols-[minmax(0,2.2fr)_minmax(0,1.3fr)_minmax(0,1fr)_minmax(0,0.9fr)_7.5rem] lg:items-center lg:gap-4">
                      <div className="flex min-w-0 items-start gap-3 sm:items-center">
                        <ServiceIcon
                          name={sub.name}
                          icon={sub.icon}
                          accentHex={sub.categoryColorHex}
                        />
                        <div className="min-w-0 flex-1 space-y-0.5">
                          <div className="flex flex-wrap items-center gap-x-2.5 gap-y-1">
                            <span className="truncate text-sm font-medium text-[var(--ui-text)]">
                              {sub.name}
                            </span>
                            <span className="inline-flex shrink-0 items-center gap-1.5 text-xs text-[var(--ui-text-secondary)]">
                              <span
                                aria-hidden="true"
                                className={`h-1.5 w-1.5 rounded-full ${STATUS_DOT_CLASSES[sub.status]}`}
                              />
                              {t(`status.${sub.status}`)}
                            </span>
                            {sub.categoryName ? (
                              <span className="inline-flex shrink-0 items-center gap-1.5 text-xs text-[var(--ui-text-muted)]">
                                <span
                                  aria-hidden="true"
                                  className="h-1.5 w-1.5 rounded-full"
                                  style={{ backgroundColor: sub.categoryColorHex ?? '#706B62' }}
                                />
                                {sub.categoryName}
                              </span>
                            ) : null}
                            {priceChange ? (
                              <PriceChangeBadge change={priceChange} privacyMode={privacyMode} />
                            ) : null}
                          </div>

                          <div className="flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-[var(--ui-text-muted)] lg:hidden tabular-nums">
                            <span>
                              {t(`intervals.every${sub.intervalUnit}`, {
                                count: sub.intervalCount,
                              })}
                            </span>
                            {showNextDate ? (
                              <span>
                                {' · '}
                                {sub.status === 'Trial' && sub.trialEndDate
                                  ? t('dashboard.subscriptions.trialEnds', {
                                      date: formatDateOnly(sub.trialEndDate, i18n.language),
                                    })
                                  : t('dashboard.subscriptions.nextBilling', {
                                      date: formatDateOnly(sub.nextBillingDate, i18n.language),
                                    })}
                              </span>
                            ) : null}
                            {sub.paymentMethodName ? (
                              <span>
                                {' · '}
                                {sub.paymentMethodName}
                              </span>
                            ) : null}
                          </div>

                          {safeCancelUrl ? (
                            <a
                              href={safeCancelUrl}
                              target="_blank"
                              rel="noopener noreferrer"
                              className="inline-flex items-center gap-1 text-xs font-medium text-[var(--ui-accent)] underline-offset-2 hover:underline"
                            >
                              <span>{t('dashboard.subscriptions.cancelLink')}</span>
                              <span className="sr-only">{t('nav.opensInNewTab')}</span>
                              <ExternalLink
                                size={12}
                                strokeWidth={1.5}
                                aria-hidden="true"
                                className="shrink-0"
                              />
                            </a>
                          ) : null}
                        </div>
                      </div>

                      <div className="hidden min-w-0 text-xs lg:block tabular-nums">
                        <p className="font-medium text-[var(--ui-text-secondary)]">
                          {t(`intervals.every${sub.intervalUnit}`, { count: sub.intervalCount })}
                        </p>
                        {showNextDate ? (
                          <p className="mt-0.5 text-[var(--ui-text-muted)]">
                            {sub.status === 'Trial' && sub.trialEndDate
                              ? t('dashboard.subscriptions.trialEnds', {
                                  date: formatDateOnly(sub.trialEndDate, i18n.language),
                                })
                              : t('dashboard.subscriptions.nextBilling', {
                                  date: formatDateOnly(sub.nextBillingDate, i18n.language),
                                })}
                          </p>
                        ) : (
                          <p className="mt-0.5 text-[var(--ui-text-muted)]">
                            {t('dashboard.subscriptions.anchorHint', {
                              anchor: formatShortDate(sub.billingAnchorDate, i18n.language),
                            })}
                          </p>
                        )}
                      </div>

                      <div className="hidden min-w-0 truncate text-xs text-[var(--ui-text-secondary)] lg:block">
                        {sub.paymentMethodName ?? '—'}
                      </div>

                      <div className="flex items-center justify-between gap-4 lg:justify-end">
                        <div className="text-left lg:text-right">
                          <p className="text-sm font-medium text-[var(--ui-text)]">
                            <MaskedMoney
                              amount={displayAmount}
                              currency={sub.currency}
                              locale={i18n.language}
                              privacyMode={privacyMode}
                              hiddenLabel={hiddenLabel}
                            />
                          </p>
                          {hasActivePromo && sub.promoEndsOn ? (
                            <p className="text-[11px] text-[var(--ui-accent-soft-text)]">
                              <span className="line-through opacity-70">
                                <MaskedMoney
                                  amount={sub.amount}
                                  currency={sub.currency}
                                  locale={i18n.language}
                                  privacyMode={privacyMode}
                                  hiddenLabel={hiddenLabel}
                                />
                              </span>
                              {' · '}
                              {t('dashboard.subscriptions.promoUntil', {
                                date: formatShortDate(sub.promoEndsOn, i18n.language),
                              })}
                            </p>
                          ) : null}
                          {isForeignCurrency ? (
                            <p className="text-[11px] text-[var(--ui-text-muted)]">
                              {sub.currency.toUpperCase()}
                            </p>
                          ) : null}
                        </div>

                        <div className="flex shrink-0 items-center gap-1 lg:hidden">
                          <button
                            type="button"
                            aria-label={t('dashboard.subscriptions.editAria', { name: sub.name })}
                            onClick={() => onEditSubscription(sub)}
                            className="ui-btn-secondary px-3 text-xs"
                          >
                            {t('dashboard.subscriptions.edit')}
                          </button>
                          <ConfirmDeleteButton
                            itemName={sub.name}
                            deleteLabel={t('dashboard.subscriptions.delete')}
                            deleteAriaLabel={t('dashboard.subscriptions.deleteAria', {
                              name: sub.name,
                            })}
                            confirmLabel={t('dashboard.subscriptions.confirmDelete')}
                            confirmAriaLabel={t('dashboard.subscriptions.confirmDeleteAria', {
                              name: sub.name,
                            })}
                            cancelLabel={t('dashboard.subscriptions.cancelDelete')}
                            deletingLabel={t('dashboard.subscriptions.deleting')}
                            isConfirming={confirmDeleteId === sub.id}
                            isPending={deleteMutation.isPending && confirmDeleteId === sub.id}
                            onStartConfirm={() => {
                              setDeleteErrorId(null);
                              setConfirmDeleteId(sub.id);
                            }}
                            onCancel={() => setConfirmDeleteId(null)}
                            onConfirm={() => {
                              deleteMutation.mutate(sub.id, {
                                onSuccess: () => {
                                  setConfirmDeleteId(null);
                                  setDeleteErrorId(null);
                                },
                                onError: () => {
                                  setDeleteErrorId(sub.id);
                                },
                              });
                            }}
                          />
                        </div>
                      </div>

                      <div className="hidden shrink-0 items-center justify-end gap-1 lg:flex">
                        {confirmDeleteId !== sub.id ? (
                          <button
                            type="button"
                            aria-label={t('dashboard.subscriptions.editAria', { name: sub.name })}
                            onClick={() => onEditSubscription(sub)}
                            className="ui-btn-ghost px-2.5 text-xs"
                          >
                            {t('dashboard.subscriptions.edit')}
                          </button>
                        ) : null}
                        <ConfirmDeleteButton
                          itemName={sub.name}
                          deleteLabel={t('dashboard.subscriptions.delete')}
                          deleteAriaLabel={t('dashboard.subscriptions.deleteAria', {
                            name: sub.name,
                          })}
                          confirmLabel={t('dashboard.subscriptions.confirmDelete')}
                          confirmAriaLabel={t('dashboard.subscriptions.confirmDeleteAria', {
                            name: sub.name,
                          })}
                          cancelLabel={t('dashboard.subscriptions.cancelDelete')}
                          deletingLabel={t('dashboard.subscriptions.deleting')}
                          isConfirming={confirmDeleteId === sub.id}
                          isPending={deleteMutation.isPending && confirmDeleteId === sub.id}
                          onStartConfirm={() => {
                            setDeleteErrorId(null);
                            setConfirmDeleteId(sub.id);
                          }}
                          onCancel={() => setConfirmDeleteId(null)}
                          onConfirm={() => {
                            deleteMutation.mutate(sub.id, {
                              onSuccess: () => {
                                setConfirmDeleteId(null);
                                setDeleteErrorId(null);
                              },
                              onError: () => {
                                setDeleteErrorId(sub.id);
                              },
                            });
                          }}
                        />
                      </div>
                    </div>

                    {rowHasDeleteError ? (
                      <p role="alert" className="ui-alert-error px-3 py-2 text-xs">
                        {t('dashboard.subscriptions.deleteError')}
                      </p>
                    ) : null}
                  </li>
                );
              })}
            </ul>
          </div>
        )}
      </section>
    </div>
  );
}
