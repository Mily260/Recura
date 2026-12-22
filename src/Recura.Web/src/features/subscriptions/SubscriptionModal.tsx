import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import type {
  BillingIntervalUnit,
  CatalogPlan,
  CatalogService,
  Category,
  PaymentMethod,
  Subscription,
  SubscriptionRequest,
  SubscriptionStatus,
} from '../../api/coreTypes';
import {
  useCatalogQuery,
  useCreateSubscriptionMutation,
  useUpdateSubscriptionMutation,
} from '../../api/subscriptions';
import { ServiceIcon } from '../../components/ServiceIcon';
import { formatMoney, getSafeHttpUrl } from '../../utils/formatMoney';

const COMMON_CURRENCIES = ['PLN', 'EUR', 'USD', 'GBP', 'CHF', 'CZK', 'SEK', 'NOK', 'CAD', 'AUD'];
const INTERVAL_UNITS: BillingIntervalUnit[] = ['Day', 'Week', 'Month', 'Year'];
const STATUSES: SubscriptionStatus[] = ['Active', 'Trial', 'Paused', 'Cancelled'];

function getTodayDateString(): string {
  const now = new Date();
  const year = now.getFullYear();
  const month = String(now.getMonth() + 1).padStart(2, '0');
  const day = String(now.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

interface SubscriptionModalProps {
  open: boolean;
  onClose: () => void;
  subscription: Subscription | null;
  defaultCurrency: string;
  categories: Category[];
  paymentMethods: PaymentMethod[];
}

export function SubscriptionModal({
  open,
  onClose,
  subscription,
  defaultCurrency,
  categories,
  paymentMethods,
}: SubscriptionModalProps) {
  const dialogRef = useRef<HTMLDialogElement>(null);

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) {
      return;
    }

    if (open) {
      if (!dialog.open) {
        if (typeof dialog.showModal === 'function') {
          dialog.showModal();
        } else {
          dialog.setAttribute('open', '');
        }
      }
    } else if (dialog.open) {
      if (typeof dialog.close === 'function') {
        dialog.close();
      } else {
        dialog.removeAttribute('open');
      }
    }
  }, [open]);

  const handleClose = () => {
    const dialog = dialogRef.current;
    if (dialog) {
      dialog.returnValue = '';
    }
    if (open) {
      onClose();
    }
  };

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby="subscription-modal-title"
      onClose={handleClose}
      className="m-auto max-h-[90dvh] w-[calc(100%-1.5rem)] max-w-2xl overflow-y-auto overscroll-contain rounded-2xl border border-recura-surface-elevated bg-recura-surface p-0 text-recura-white shadow-2xl"
    >
      {open ? (
        <SubscriptionModalBody
          key={subscription?.id ?? 'new'}
          subscription={subscription}
          defaultCurrency={defaultCurrency}
          categories={categories}
          paymentMethods={paymentMethods}
          onClose={onClose}
        />
      ) : null}
    </dialog>
  );
}

interface SubscriptionModalBodyProps {
  subscription: Subscription | null;
  defaultCurrency: string;
  categories: Category[];
  paymentMethods: PaymentMethod[];
  onClose: () => void;
}

function SubscriptionModalBody({
  subscription,
  defaultCurrency,
  categories,
  paymentMethods,
  onClose,
}: SubscriptionModalBodyProps) {
  const { t, i18n } = useTranslation();
  const isEditing = subscription !== null;

  const [tab, setTab] = useState<'catalog' | 'form'>(isEditing ? 'form' : 'catalog');
  const [catalogSearch, setCatalogSearch] = useState('');
  const [selectedService, setSelectedService] = useState<CatalogService | null>(null);
  const [templateLabel, setTemplateLabel] = useState<string | null>(null);

  const [name, setName] = useState(subscription?.name ?? '');
  const [amount, setAmount] = useState(subscription ? String(subscription.amount) : '');
  const [currency, setCurrency] = useState(subscription?.currency ?? defaultCurrency);
  const [intervalUnit, setIntervalUnit] = useState<BillingIntervalUnit>(
    subscription?.intervalUnit ?? 'Month',
  );
  const [intervalCount, setIntervalCount] = useState(
    subscription ? String(subscription.intervalCount) : '1',
  );
  const [billingAnchorDate, setBillingAnchorDate] = useState(
    subscription?.billingAnchorDate ?? getTodayDateString(),
  );
  const [status, setStatus] = useState<SubscriptionStatus>(subscription?.status ?? 'Active');
  const [trialEndDate, setTrialEndDate] = useState(subscription?.trialEndDate ?? '');
  const [categoryId, setCategoryId] = useState(subscription?.categoryId ?? '');
  const [paymentMethodId, setPaymentMethodId] = useState(subscription?.paymentMethodId ?? '');
  const [notifyDaysBefore, setNotifyDaysBefore] = useState(
    subscription ? String(subscription.notifyDaysBefore) : '3',
  );
  const [cancelUrl, setCancelUrl] = useState(subscription?.cancelUrl ?? '');
  const [notes, setNotes] = useState(subscription?.notes ?? '');
  const [icon, setIcon] = useState<string | null>(subscription?.icon ?? null);
  const [catalogSlug, setCatalogSlug] = useState<string | null>(subscription?.catalogSlug ?? null);
  const [validationError, setValidationError] = useState<string | null>(null);

  const catalogQuery = useCatalogQuery(catalogSearch, !isEditing && tab === 'catalog');
  const createMutation = useCreateSubscriptionMutation();
  const updateMutation = useUpdateSubscriptionMutation();
  const activeMutation = isEditing ? updateMutation : createMutation;

  const currencyOptions = COMMON_CURRENCIES.includes(currency.toUpperCase())
    ? COMMON_CURRENCIES
    : [currency.toUpperCase(), ...COMMON_CURRENCIES];

  const applyTemplate = (service: CatalogService, plan: CatalogPlan | null) => {
    const matchedCategory = categories.find(
      (cat) => cat.name.toLowerCase() === service.category.toLowerCase(),
    );
    setName(service.name);
    setIcon(service.icon);
    setCatalogSlug(service.slug);
    setCancelUrl(service.cancelUrl);
    setCurrency(service.defaultCurrency || defaultCurrency);
    setCategoryId(matchedCategory?.id ?? '');
    setTemplateLabel(plan ? `${service.name} · ${plan.name}` : service.name);
    if (plan) {
      setAmount(String(plan.price));
      setIntervalUnit(plan.intervalUnit);
      setIntervalCount(String(plan.intervalCount));
      setNotes(plan.name);
    }
    setValidationError(null);
    setTab('form');
  };

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();

    const parsedAmount = Number.parseFloat(amount);
    if (!Number.isFinite(parsedAmount) || parsedAmount <= 0) {
      setValidationError(t('subscriptionModal.validation.invalidAmount'));
      return;
    }

    if (status === 'Trial' && !trialEndDate) {
      setValidationError(t('subscriptionModal.validation.trialEndRequired'));
      return;
    }

    const trimmedCancelUrl = cancelUrl.trim();
    if (trimmedCancelUrl && !getSafeHttpUrl(trimmedCancelUrl)) {
      setValidationError(t('subscriptionModal.validation.invalidUrl'));
      return;
    }

    setValidationError(null);

    const payload: SubscriptionRequest = {
      name: name.trim(),
      notes: notes.trim() || null,
      icon,
      catalogSlug,
      categoryId: categoryId || null,
      paymentMethodId: paymentMethodId || null,
      status,
      amount: parsedAmount,
      currency: currency.toUpperCase(),
      intervalUnit,
      intervalCount: Math.max(1, Number.parseInt(intervalCount, 10) || 1),
      billingAnchorDate,
      trialEndDate: status === 'Trial' ? trialEndDate : null,
      notifyDaysBefore: Math.max(0, Math.min(90, Number.parseInt(notifyDaysBefore, 10) || 0)),
      cancelUrl: trimmedCancelUrl || null,
    };

    if (isEditing && subscription) {
      updateMutation.mutate(
        { id: subscription.id, payload },
        {
          onSuccess: () => onClose(),
        },
      );
    } else {
      createMutation.mutate(payload, {
        onSuccess: () => onClose(),
      });
    }
  };

  const resolveApiError = (error: unknown): string => {
    if (error instanceof ApiError && error.detail) {
      return error.detail;
    }
    return t('subscriptionModal.errorGeneric');
  };

  const inputClass =
    'w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-sm text-recura-white placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-recura-cyan';

  return (
    <div className="p-4 pb-[max(1rem,env(safe-area-inset-bottom))] sm:p-7">
      <div className="mb-5 flex items-center justify-between gap-4">
        <h1
          id="subscription-modal-title"
          className="font-display text-xl font-bold tracking-tight text-recura-white"
        >
          {isEditing ? t('subscriptionModal.editTitle') : t('subscriptionModal.addTitle')}
        </h1>
        <button
          type="button"
          aria-label={t('subscriptionModal.close')}
          onClick={onClose}
          className="inline-flex h-8 w-8 items-center justify-center rounded-lg border border-recura-surface-elevated bg-recura-navy text-recura-slate-muted transition-colors hover:text-recura-white focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-recura-cyan"
        >
          <span aria-hidden="true" className="text-lg leading-none">
            ×
          </span>
        </button>
      </div>

      {!isEditing ? (
        <div
          className="mb-5 grid grid-cols-2 gap-1 rounded-lg bg-recura-navy p-1"
          role="tablist"
          aria-label={t('subscriptionModal.tabsLabel')}
        >
          <button
            type="button"
            role="tab"
            aria-selected={tab === 'catalog'}
            onClick={() => {
              setTab('catalog');
              setSelectedService(null);
            }}
            className={`rounded-md px-3 py-2 text-sm font-semibold transition-colors ${
              tab === 'catalog'
                ? 'bg-recura-surface-elevated text-recura-white'
                : 'text-recura-slate-muted hover:text-recura-white'
            }`}
          >
            {t('subscriptionModal.fromCatalogTab')}
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={tab === 'form'}
            onClick={() => setTab('form')}
            className={`rounded-md px-3 py-2 text-sm font-semibold transition-colors ${
              tab === 'form'
                ? 'bg-recura-surface-elevated text-recura-white'
                : 'text-recura-slate-muted hover:text-recura-white'
            }`}
          >
            {t('subscriptionModal.manualEntryTab')}
          </button>
        </div>
      ) : null}

      {!isEditing && tab === 'catalog' ? (
        <div className="space-y-4">
          {selectedService ? (
            <div className="space-y-4">
              <div className="flex items-center justify-between gap-3">
                <div className="flex items-center gap-3">
                  <ServiceIcon name={selectedService.name} icon={selectedService.icon} />
                  <div>
                    <h2 className="font-semibold text-recura-white">
                      {t('subscriptionModal.pickPlanHeading', { name: selectedService.name })}
                    </h2>
                    <p className="text-xs text-recura-slate-muted">{selectedService.category}</p>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setSelectedService(null)}
                  className="rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-1.5 text-xs font-medium text-recura-slate-muted hover:text-recura-white"
                >
                  {t('subscriptionModal.backToCatalog')}
                </button>
              </div>

              <div className="grid gap-2.5 sm:grid-cols-2">
                {selectedService.plans.map((plan) => (
                  <button
                    key={`${selectedService.slug}-${plan.name}`}
                    type="button"
                    onClick={() => applyTemplate(selectedService, plan)}
                    className="flex flex-col items-start gap-1 rounded-xl border border-recura-surface-elevated bg-recura-navy p-3.5 text-left transition-colors hover:border-recura-cyan/60 hover:bg-recura-surface-elevated/60"
                  >
                    <span className="text-sm font-semibold text-recura-white">{plan.name}</span>
                    <span className="text-sm font-medium text-recura-mint tabular-nums">
                      {formatMoney(plan.price, selectedService.defaultCurrency, i18n.language)}
                    </span>
                    <span className="text-xs text-recura-slate-muted">
                      {t(`intervals.every${plan.intervalUnit}`, { count: plan.intervalCount })}
                    </span>
                  </button>
                ))}
              </div>

              <button
                type="button"
                onClick={() => applyTemplate(selectedService, null)}
                className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-4 py-2 text-sm font-medium text-recura-cyan transition-colors hover:bg-recura-surface-elevated"
              >
                {t('subscriptionModal.customizeManually')}
              </button>
            </div>
          ) : (
            <>
              <search>
                <label
                  htmlFor="catalog-search"
                  className="mb-1.5 block text-sm font-medium text-recura-white"
                >
                  {t('subscriptionModal.catalogSearchLabel')}
                </label>
                <input
                  id="catalog-search"
                  name="catalogSearch"
                  type="search"
                  autoFocus
                  spellCheck={false}
                  autoCorrect="off"
                  autoCapitalize="none"
                  value={catalogSearch}
                  onChange={(event) => setCatalogSearch(event.target.value)}
                  placeholder={t('subscriptionModal.catalogSearchPlaceholder')}
                  className={inputClass}
                />
              </search>

              {catalogQuery.isLoading ? (
                <p className="py-6 text-center text-sm text-recura-slate-muted">
                  {t('subscriptionModal.catalogLoading')}
                </p>
              ) : catalogQuery.isError ? (
                <p
                  role="alert"
                  className="rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
                >
                  {t('subscriptionModal.catalogError')}
                </p>
              ) : (catalogQuery.data?.length ?? 0) === 0 ? (
                <p className="py-6 text-center text-sm text-recura-slate-muted">
                  {t('subscriptionModal.catalogEmpty')}
                </p>
              ) : (
                <ul className="grid max-h-80 gap-2 overflow-y-auto pr-1 sm:grid-cols-2">
                  {catalogQuery.data?.map((service) => (
                    <li key={service.slug}>
                      <button
                        type="button"
                        onClick={() => setSelectedService(service)}
                        className="flex w-full items-center gap-3 rounded-xl border border-recura-surface-elevated bg-recura-navy p-3 text-left transition-colors hover:border-recura-cyan/60 hover:bg-recura-surface-elevated/60"
                      >
                        <ServiceIcon name={service.name} icon={service.icon} size="sm" />
                        <span className="min-w-0 flex-1">
                          <span className="block truncate text-sm font-semibold text-recura-white">
                            {service.name}
                          </span>
                          <span className="block truncate text-xs text-recura-slate-muted">
                            {service.category} ·{' '}
                            {t('subscriptionModal.planCount', { count: service.plans.length })}
                          </span>
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </>
          )}
        </div>
      ) : (
        <form
          onSubmit={handleSubmit}
          aria-labelledby="subscription-modal-title"
          className="space-y-4"
        >
          {templateLabel ? (
            <div className="flex items-center gap-2.5 rounded-lg border border-recura-cyan/30 bg-recura-navy px-3 py-2 text-xs text-recura-cyan">
              <ServiceIcon name={name} icon={icon} size="sm" />
              <span>{t('subscriptionModal.usingTemplate', { name: templateLabel })}</span>
            </div>
          ) : null}

          <div className="grid gap-4 sm:grid-cols-2">
            <div className="sm:col-span-2">
              <label
                htmlFor="sub-name"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.name')}
              </label>
              <input
                id="sub-name"
                name="name"
                type="text"
                required
                autoFocus
                maxLength={120}
                value={name}
                onChange={(event) => setName(event.target.value)}
                placeholder={t('subscriptionModal.fields.namePlaceholder')}
                className={inputClass}
              />
            </div>

            <div>
              <label
                htmlFor="sub-amount"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.amount')}
              </label>
              <input
                id="sub-amount"
                name="amount"
                type="number"
                step="0.01"
                min="0.01"
                inputMode="decimal"
                required
                value={amount}
                onChange={(event) => {
                  setAmount(event.target.value);
                  if (validationError) {
                    setValidationError(null);
                  }
                }}
                className={`${inputClass} tabular-nums`}
              />
            </div>

            <div>
              <label
                htmlFor="sub-currency"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.currency')}
              </label>
              <select
                id="sub-currency"
                name="currency"
                value={currency.toUpperCase()}
                onChange={(event) => setCurrency(event.target.value)}
                className={inputClass}
              >
                {currencyOptions.map((code) => (
                  <option key={code} value={code}>
                    {code}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label
                htmlFor="sub-interval-count"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.intervalCount')}
              </label>
              <input
                id="sub-interval-count"
                name="intervalCount"
                type="number"
                min={1}
                max={365}
                step={1}
                inputMode="numeric"
                required
                value={intervalCount}
                onChange={(event) => setIntervalCount(event.target.value)}
                className={`${inputClass} tabular-nums`}
              />
            </div>

            <div>
              <label
                htmlFor="sub-interval-unit"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.intervalUnit')}
              </label>
              <select
                id="sub-interval-unit"
                name="intervalUnit"
                value={intervalUnit}
                onChange={(event) => setIntervalUnit(event.target.value as BillingIntervalUnit)}
                className={inputClass}
              >
                {INTERVAL_UNITS.map((unit) => (
                  <option key={unit} value={unit}>
                    {t(`intervals.${unit}`)}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label
                htmlFor="sub-anchor-date"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.billingAnchorDate')}
              </label>
              <input
                id="sub-anchor-date"
                name="billingAnchorDate"
                type="date"
                required
                aria-describedby="sub-anchor-hint"
                value={billingAnchorDate}
                onChange={(event) => setBillingAnchorDate(event.target.value)}
                className={`${inputClass} tabular-nums`}
              />
              <p id="sub-anchor-hint" className="mt-1 text-xs text-recura-slate-muted">
                {t('subscriptionModal.fields.billingAnchorHint')}
              </p>
            </div>

            <div>
              <label
                htmlFor="sub-status"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.status')}
              </label>
              <select
                id="sub-status"
                name="status"
                value={status}
                onChange={(event) => {
                  setStatus(event.target.value as SubscriptionStatus);
                  if (validationError) {
                    setValidationError(null);
                  }
                }}
                className={inputClass}
              >
                {STATUSES.map((value) => (
                  <option key={value} value={value}>
                    {t(`status.${value}`)}
                  </option>
                ))}
              </select>
            </div>

            {status === 'Trial' ? (
              <div className="sm:col-span-2">
                <label
                  htmlFor="sub-trial-end"
                  className="mb-1.5 block text-sm font-medium text-recura-white"
                >
                  {t('subscriptionModal.fields.trialEndDate')}
                </label>
                <input
                  id="sub-trial-end"
                  name="trialEndDate"
                  type="date"
                  required
                  aria-describedby="sub-trial-hint"
                  value={trialEndDate}
                  onChange={(event) => {
                    setTrialEndDate(event.target.value);
                    if (validationError) {
                      setValidationError(null);
                    }
                  }}
                  className={`${inputClass} tabular-nums`}
                />
                <p id="sub-trial-hint" className="mt-1 text-xs text-recura-slate-muted">
                  {t('subscriptionModal.fields.trialEndHint')}
                </p>
              </div>
            ) : null}

            <div>
              <label
                htmlFor="sub-category"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.category')}
              </label>
              <select
                id="sub-category"
                name="categoryId"
                value={categoryId}
                onChange={(event) => setCategoryId(event.target.value)}
                className={inputClass}
              >
                <option value="">{t('subscriptionModal.fields.uncategorized')}</option>
                {categories.map((cat) => (
                  <option key={cat.id} value={cat.id}>
                    {cat.name}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label
                htmlFor="sub-payment-method"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.paymentMethod')}
              </label>
              <select
                id="sub-payment-method"
                name="paymentMethodId"
                value={paymentMethodId}
                onChange={(event) => setPaymentMethodId(event.target.value)}
                className={inputClass}
              >
                <option value="">{t('subscriptionModal.fields.noPaymentMethod')}</option>
                {paymentMethods.map((pm) => (
                  <option key={pm.id} value={pm.id}>
                    {pm.name}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label
                htmlFor="sub-notify-days"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.notifyDaysBefore')}
              </label>
              <input
                id="sub-notify-days"
                name="notifyDaysBefore"
                type="number"
                min={0}
                max={90}
                step={1}
                inputMode="numeric"
                required
                aria-describedby="sub-notify-hint"
                value={notifyDaysBefore}
                onChange={(event) => setNotifyDaysBefore(event.target.value)}
                className={`${inputClass} tabular-nums`}
              />
              <p id="sub-notify-hint" className="mt-1 text-xs text-recura-slate-muted">
                {t('subscriptionModal.fields.notifyDaysHint')}
              </p>
            </div>

            <div>
              <label
                htmlFor="sub-cancel-url"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.cancelUrl')}
              </label>
              <input
                id="sub-cancel-url"
                name="cancelUrl"
                type="url"
                spellCheck={false}
                autoCorrect="off"
                autoCapitalize="none"
                value={cancelUrl}
                onChange={(event) => {
                  setCancelUrl(event.target.value);
                  if (validationError) {
                    setValidationError(null);
                  }
                }}
                placeholder={t('subscriptionModal.fields.cancelUrlPlaceholder')}
                className={inputClass}
              />
            </div>

            <div className="sm:col-span-2">
              <label
                htmlFor="sub-notes"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('subscriptionModal.fields.notes')}
              </label>
              <textarea
                id="sub-notes"
                name="notes"
                rows={2}
                maxLength={1000}
                value={notes}
                onChange={(event) => setNotes(event.target.value)}
                placeholder={t('subscriptionModal.fields.notesPlaceholder')}
                className={inputClass}
              />
            </div>
          </div>

          {validationError ? (
            <p
              role="alert"
              className="rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
            >
              {validationError}
            </p>
          ) : null}

          {activeMutation.isError ? (
            <p
              role="alert"
              className="rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
            >
              {resolveApiError(activeMutation.error)}
            </p>
          ) : null}

          <div className="flex flex-col-reverse gap-2 pt-2 sm:flex-row sm:justify-end">
            <button
              type="button"
              onClick={onClose}
              className="rounded-lg border border-recura-surface-elevated bg-recura-navy px-4 py-2 text-sm font-semibold text-recura-slate-muted transition-colors hover:text-recura-white"
            >
              {t('subscriptionModal.cancel')}
            </button>
            <button
              type="submit"
              disabled={activeMutation.isPending}
              className="rounded-lg px-5 py-2 text-sm font-semibold text-recura-navy transition-opacity hover:opacity-95 disabled:opacity-60"
              style={{ background: 'var(--recura-gradient)' }}
            >
              {activeMutation.isPending
                ? t('subscriptionModal.saving')
                : isEditing
                  ? t('subscriptionModal.saveUpdate')
                  : t('subscriptionModal.saveCreate')}
            </button>
          </div>
        </form>
      )}
    </div>
  );
}
