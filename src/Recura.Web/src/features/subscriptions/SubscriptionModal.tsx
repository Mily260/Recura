import { AlertTriangle, ArrowLeft, ArrowRight, Search, X } from 'lucide-react';
import { useEffect, useMemo, useRef, useState, type FormEvent, type KeyboardEvent } from 'react';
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
import { useBudgetsQuery } from '../../api/finance';
import {
  useCatalogQuery,
  useCreateSubscriptionMutation,
  useUpdateSubscriptionMutation,
} from '../../api/subscriptions';
import { ServiceIcon } from '../../components/ServiceIcon';
import { SubscriptionPriceHistorySection } from './SubscriptionPriceHistorySection';
import { SubscriptionSharesSection } from './SubscriptionSharesSection';
import { useDebouncedValue } from '../../hooks/useDebouncedValue';
import {
  formatDateOnly,
  formatMoney,
  getSafeHttpUrl,
  getTodayDateInTimeZone,
} from '../../utils/formatMoney';

const COMMON_CURRENCIES = ['PLN', 'EUR', 'USD', 'GBP', 'CHF', 'CZK', 'SEK', 'NOK', 'CAD', 'AUD'];
const INTERVAL_UNITS: BillingIntervalUnit[] = ['Day', 'Week', 'Month', 'Year'];
const STATUSES: SubscriptionStatus[] = ['Active', 'Trial', 'Paused', 'Cancelled'];

interface FieldErrors {
  name?: string;
  amount?: string;
  promoAmount?: string;
  promoEndsOn?: string;
  trialEndDate?: string;
  cancelUrl?: string;
  contractEndDate?: string;
}

export interface SubscriptionModalProps {
  open: boolean;
  initialTab?: 'catalog' | 'form';
  userTimezone?: string;
  privacyMode?: boolean;
  onClose: () => void;
  subscription: Subscription | null;
  defaultCurrency: string;
  categories: Category[];
  categoriesError?: boolean;
  paymentMethods: PaymentMethod[];
  paymentMethodsError?: boolean;
}

export function SubscriptionModal({
  open,
  initialTab = 'catalog',
  userTimezone,
  privacyMode = false,
  onClose,
  subscription,
  defaultCurrency,
  categories,
  categoriesError = false,
  paymentMethods,
  paymentMethodsError = false,
}: SubscriptionModalProps) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const isDirtyRef = useRef(false);
  const requestCloseRef = useRef<(() => void) | null>(null);

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) {
      return;
    }

    dialog.setAttribute('closedby', 'none');

    const handleCancel = (event: Event) => {
      event.preventDefault();
      if (isDirtyRef.current && requestCloseRef.current) {
        requestCloseRef.current();
      } else {
        onClose();
      }
    };

    const isOutside = (event: PointerEvent): boolean => {
      const rect = dialog.getBoundingClientRect();
      return (
        event.clientX < rect.left ||
        event.clientX > rect.right ||
        event.clientY < rect.top ||
        event.clientY > rect.bottom
      );
    };

    let pressedOutside = false;
    const handlePointerDown = (event: PointerEvent) => {
      pressedOutside = isOutside(event);
    };
    const handlePointerUp = (event: PointerEvent) => {
      if (pressedOutside && isOutside(event) && dialog.open) {
        if (isDirtyRef.current && requestCloseRef.current) {
          requestCloseRef.current();
        } else {
          onClose();
        }
      }
      pressedOutside = false;
    };

    dialog.addEventListener('cancel', handleCancel);
    dialog.addEventListener('pointerdown', handlePointerDown);
    dialog.addEventListener('pointerup', handlePointerUp);
    return () => {
      dialog.removeEventListener('cancel', handleCancel);
      dialog.removeEventListener('pointerdown', handlePointerDown);
      dialog.removeEventListener('pointerup', handlePointerUp);
    };
  }, [onClose]);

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
        dialog.querySelector<HTMLElement>('[data-modal-initial-focus]')?.focus();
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
      className="wl-dialog overscroll-contain"
    >
      {open ? (
        <SubscriptionModalBody
          key={`${subscription?.id ?? 'new'}-${initialTab}`}
          initialTab={subscription ? 'form' : initialTab}
          userTimezone={userTimezone}
          privacyMode={privacyMode}
          subscription={subscription}
          defaultCurrency={defaultCurrency}
          categories={categories}
          categoriesError={categoriesError}
          paymentMethods={paymentMethods}
          paymentMethodsError={paymentMethodsError}
          onClose={onClose}
          isDirtyRef={isDirtyRef}
          requestCloseRef={requestCloseRef}
        />
      ) : null}
    </dialog>
  );
}

interface SubscriptionModalBodyProps {
  initialTab: 'catalog' | 'form';
  userTimezone?: string;
  privacyMode: boolean;
  subscription: Subscription | null;
  defaultCurrency: string;
  categories: Category[];
  categoriesError: boolean;
  paymentMethods: PaymentMethod[];
  paymentMethodsError: boolean;
  onClose: () => void;
  isDirtyRef: React.MutableRefObject<boolean>;
  requestCloseRef: React.MutableRefObject<(() => void) | null>;
}

function parseAnchorDay(dateIso: string): number | null {
  const match = /^\d{4}-\d{2}-(\d{2})$/.exec(dateIso);
  return match ? Number(match[1]) : null;
}

function computeCancellationDeadlinePreview(
  contractEndDate: string,
  noticePeriodDays: string,
): string | null {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(contractEndDate)) {
    return null;
  }
  const days = Math.max(0, Number.parseInt(noticePeriodDays, 10) || 0);
  const dt = new Date(`${contractEndDate}T00:00:00Z`);
  if (Number.isNaN(dt.getTime())) {
    return null;
  }
  dt.setUTCDate(dt.getUTCDate() - days);
  return dt.toISOString().slice(0, 10);
}

function estimateMonthlyEquivalent(
  amount: number,
  unit: BillingIntervalUnit,
  count: number,
): number {
  const safeCount = Math.max(1, count);
  switch (unit) {
    case 'Day':
      return (amount * 30.4375) / safeCount;
    case 'Week':
      return (amount * 4.3482) / safeCount;
    case 'Year':
      return amount / (12 * safeCount);
    case 'Month':
    default:
      return amount / safeCount;
  }
}

function SubscriptionModalBody({
  initialTab,
  userTimezone,
  privacyMode,
  subscription,
  defaultCurrency,
  categories,
  categoriesError,
  paymentMethods,
  paymentMethodsError,
  onClose,
  isDirtyRef,
  requestCloseRef,
}: SubscriptionModalBodyProps) {
  const { t, i18n } = useTranslation();
  const isEditing = subscription !== null;

  const [tab, setTab] = useState<'catalog' | 'form'>(isEditing ? 'form' : initialTab);
  const [catalogSearch, setCatalogSearch] = useState('');
  const debouncedCatalogSearch = useDebouncedValue(catalogSearch, 250);
  const [selectedService, setSelectedService] = useState<CatalogService | null>(null);
  const [templateLabel, setTemplateLabel] = useState<string | null>(null);
  const [confirmDiscard, setConfirmDiscard] = useState(false);

  const initialAnchorDate = subscription?.billingAnchorDate ?? getTodayDateInTimeZone(userTimezone);
  const [name, setName] = useState(subscription?.name ?? '');
  const [amount, setAmount] = useState(subscription ? String(subscription.amount) : '');
  const [promoAmount, setPromoAmount] = useState(
    subscription?.promoAmount !== null && subscription?.promoAmount !== undefined
      ? String(subscription.promoAmount)
      : '',
  );
  const [promoEndsOn, setPromoEndsOn] = useState(subscription?.promoEndsOn ?? '');
  const [currency, setCurrency] = useState(subscription?.currency ?? defaultCurrency);
  const [intervalUnit, setIntervalUnit] = useState<BillingIntervalUnit>(
    subscription?.intervalUnit ?? 'Month',
  );
  const [intervalCount, setIntervalCount] = useState(
    subscription ? String(subscription.intervalCount) : '1',
  );
  const [billingAnchorDate, setBillingAnchorDate] = useState(initialAnchorDate);
  const [status, setStatus] = useState<SubscriptionStatus>(subscription?.status ?? 'Active');
  const [trialEndDate, setTrialEndDate] = useState(subscription?.trialEndDate ?? '');
  const [categoryId, setCategoryId] = useState(subscription?.categoryId ?? '');
  const [paymentMethodId, setPaymentMethodId] = useState(subscription?.paymentMethodId ?? '');
  const [notifyDaysBefore, setNotifyDaysBefore] = useState(
    subscription ? String(subscription.notifyDaysBefore) : '3',
  );
  const [cancelUrl, setCancelUrl] = useState(subscription?.cancelUrl ?? '');
  const [notes, setNotes] = useState(subscription?.notes ?? '');
  const [isUnderReview, setIsUnderReview] = useState(Boolean(subscription?.isUnderReview));
  const [auditIntervalMonths, setAuditIntervalMonths] = useState(
    subscription?.auditIntervalMonths ? String(subscription.auditIntervalMonths) : '',
  );
  const [contractEndDate, setContractEndDate] = useState(subscription?.contractEndDate ?? '');
  const [noticePeriodDays, setNoticePeriodDays] = useState(
    subscription?.noticePeriodDays !== null && subscription?.noticePeriodDays !== undefined
      ? String(subscription.noticePeriodDays)
      : '',
  );
  const [autoRenewMonths, setAutoRenewMonths] = useState(
    subscription?.autoRenewMonths !== null && subscription?.autoRenewMonths !== undefined
      ? String(subscription.autoRenewMonths)
      : '',
  );
  const [icon, setIcon] = useState<string | null>(subscription?.icon ?? null);
  const [catalogSlug, setCatalogSlug] = useState<string | null>(subscription?.catalogSlug ?? null);
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({});

  const keepEditingRef = useRef<HTMLButtonElement>(null);
  const nameInputRef = useRef<HTMLInputElement>(null);
  const amountInputRef = useRef<HTMLInputElement>(null);
  const trialEndInputRef = useRef<HTMLInputElement>(null);
  const cancelUrlInputRef = useRef<HTMLInputElement>(null);
  const catalogTabRef = useRef<HTMLButtonElement>(null);
  const formTabRef = useRef<HTMLButtonElement>(null);

  const isDirty = useMemo(() => {
    if (isEditing && subscription) {
      return (
        name !== subscription.name ||
        amount !== String(subscription.amount) ||
        promoAmount !==
          (subscription.promoAmount !== null && subscription.promoAmount !== undefined
            ? String(subscription.promoAmount)
            : '') ||
        promoEndsOn !== (subscription.promoEndsOn ?? '') ||
        currency !== subscription.currency ||
        intervalUnit !== subscription.intervalUnit ||
        intervalCount !== String(subscription.intervalCount) ||
        billingAnchorDate !== subscription.billingAnchorDate ||
        status !== subscription.status ||
        trialEndDate !== (subscription.trialEndDate ?? '') ||
        categoryId !== (subscription.categoryId ?? '') ||
        paymentMethodId !== (subscription.paymentMethodId ?? '') ||
        notifyDaysBefore !== String(subscription.notifyDaysBefore) ||
        cancelUrl !== (subscription.cancelUrl ?? '') ||
        notes !== (subscription.notes ?? '') ||
        isUnderReview !== Boolean(subscription.isUnderReview) ||
        auditIntervalMonths !==
          (subscription.auditIntervalMonths ? String(subscription.auditIntervalMonths) : '') ||
        contractEndDate !== (subscription.contractEndDate ?? '') ||
        noticePeriodDays !==
          (subscription.noticePeriodDays !== null && subscription.noticePeriodDays !== undefined
            ? String(subscription.noticePeriodDays)
            : '') ||
        autoRenewMonths !==
          (subscription.autoRenewMonths !== null && subscription.autoRenewMonths !== undefined
            ? String(subscription.autoRenewMonths)
            : '')
      );
    }
    return (
      name.trim() !== '' ||
      amount.trim() !== '' ||
      promoAmount.trim() !== '' ||
      promoEndsOn.trim() !== '' ||
      notes.trim() !== '' ||
      cancelUrl.trim() !== '' ||
      isUnderReview ||
      auditIntervalMonths !== '' ||
      contractEndDate !== '' ||
      noticePeriodDays !== '' ||
      autoRenewMonths !== '' ||
      templateLabel !== null
    );
  }, [
    isEditing,
    subscription,
    name,
    amount,
    promoAmount,
    promoEndsOn,
    currency,
    intervalUnit,
    intervalCount,
    billingAnchorDate,
    status,
    trialEndDate,
    categoryId,
    paymentMethodId,
    notifyDaysBefore,
    cancelUrl,
    notes,
    isUnderReview,
    auditIntervalMonths,
    contractEndDate,
    noticePeriodDays,
    autoRenewMonths,
    templateLabel,
  ]);

  useEffect(() => {
    isDirtyRef.current = isDirty;
    requestCloseRef.current = () => {
      setConfirmDiscard(true);
    };
    return () => {
      isDirtyRef.current = false;
      requestCloseRef.current = null;
    };
  }, [isDirty, isDirtyRef, requestCloseRef]);

  useEffect(() => {
    if (confirmDiscard) {
      keepEditingRef.current?.focus();
    }
  }, [confirmDiscard]);

  const requestClose = () => {
    if (isDirty) {
      setConfirmDiscard(true);
    } else {
      onClose();
    }
  };

  const catalogQuery = useCatalogQuery(debouncedCatalogSearch, !isEditing && tab === 'catalog');
  const budgetsQuery = useBudgetsQuery(isEditing || tab === 'form');
  const createMutation = useCreateSubscriptionMutation();
  const updateMutation = useUpdateSubscriptionMutation();
  const activeMutation = isEditing ? updateMutation : createMutation;

  const currencyOptions = COMMON_CURRENCIES.includes(currency.toUpperCase())
    ? COMMON_CURRENCIES
    : [currency.toUpperCase(), ...COMMON_CURRENCIES];

  const parsedCount = Math.max(1, Number.parseInt(intervalCount, 10) || 1);
  const anchorDay = parseAnchorDay(billingAnchorDate);
  const cancellationDeadlinePreview = computeCancellationDeadlinePreview(
    contractEndDate,
    noticePeriodDays,
  );

  const budgetWarning = useMemo(() => {
    const budgets = budgetsQuery.data;
    if (!budgets || status !== 'Active') {
      return null;
    }
    if (currency.toUpperCase() !== budgets.baseCurrency.toUpperCase()) {
      return null;
    }
    const parsedAmt = Number.parseFloat(amount);
    if (!Number.isFinite(parsedAmt) || parsedAmt <= 0) {
      return null;
    }

    const nextMonthly = estimateMonthlyEquivalent(parsedAmt, intervalUnit, parsedCount);
    const prevMonthly =
      isEditing &&
      subscription &&
      subscription.status === 'Active' &&
      subscription.currency.toUpperCase() === budgets.baseCurrency.toUpperCase()
        ? estimateMonthlyEquivalent(
            subscription.ownerAmountOriginal ?? subscription.amount,
            subscription.intervalUnit,
            subscription.intervalCount,
          )
        : 0;

    const projectedOverall = budgets.overallMonthlySpend - prevMonthly + nextMonthly;
    const overallExceeded =
      budgets.overallMonthlyLimit !== null && projectedOverall > budgets.overallMonthlyLimit;

    const catBudget = categoryId
      ? budgets.categories.find((c) => c.categoryId === categoryId)
      : undefined;
    const prevCatMonthly =
      isEditing && subscription && subscription.categoryId === categoryId ? prevMonthly : 0;
    const projectedCat = catBudget
      ? catBudget.currentMonthlySpend - prevCatMonthly + nextMonthly
      : 0;
    const categoryExceeded =
      catBudget !== undefined &&
      catBudget.monthlyLimit !== null &&
      projectedCat > catBudget.monthlyLimit;

    if (!overallExceeded && !categoryExceeded) {
      return null;
    }

    return {
      baseCurrency: budgets.baseCurrency,
      overallExceeded,
      overallLimit: budgets.overallMonthlyLimit,
      projectedOverall,
      categoryExceeded,
      categoryName: catBudget?.categoryName ?? '',
      categoryLimit: catBudget?.monthlyLimit ?? null,
      projectedCat,
    };
  }, [
    budgetsQuery.data,
    status,
    currency,
    amount,
    intervalUnit,
    parsedCount,
    isEditing,
    subscription,
    categoryId,
  ]);

  const applyTemplate = (service: CatalogService, plan: CatalogPlan | null) => {
    const matchedCategory = categories.find(
      (cat) => cat.name.toLowerCase() === service.category.toLowerCase(),
    );
    setName(service.name);
    setIcon(service.icon);
    setCatalogSlug(service.slug);
    setCancelUrl(service.cancelUrl);
    setCurrency(service.defaultCurrency || defaultCurrency);
    if (matchedCategory) {
      setCategoryId(matchedCategory.id);
    }
    setTemplateLabel(plan ? `${service.name} · ${plan.name}` : service.name);
    if (plan) {
      setAmount(String(plan.price));
      setIntervalUnit(plan.intervalUnit);
      setIntervalCount(String(plan.intervalCount));
      if (!notes.trim()) {
        setNotes(plan.name);
      }
    }
    setFieldErrors({});
    setTab('form');
    window.requestAnimationFrame(() => nameInputRef.current?.focus());
  };

  const clearTemplate = () => {
    setTemplateLabel(null);
    setIcon(null);
    setCatalogSlug(null);
  };

  const handleTabKeyDown = (
    event: KeyboardEvent<HTMLButtonElement>,
    current: 'catalog' | 'form',
  ) => {
    if (
      event.key === 'ArrowRight' ||
      event.key === 'ArrowLeft' ||
      event.key === 'Home' ||
      event.key === 'End'
    ) {
      event.preventDefault();
      const next: 'catalog' | 'form' =
        event.key === 'Home'
          ? 'catalog'
          : event.key === 'End'
            ? 'form'
            : current === 'catalog'
              ? 'form'
              : 'catalog';
      setTab(next);
      if (next === 'catalog') {
        setSelectedService(null);
      }
      (next === 'catalog' ? catalogTabRef : formTabRef).current?.focus();
    }
  };

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();

    const nextErrors: FieldErrors = {};
    if (!name.trim()) {
      nextErrors.name = t('subscriptionModal.validation.nameRequired');
    }

    const parsedAmount = Number.parseFloat(amount);
    if (!Number.isFinite(parsedAmount) || parsedAmount <= 0) {
      nextErrors.amount = t('subscriptionModal.validation.invalidAmount');
    }

    const hasPromoAmount = promoAmount.trim() !== '';
    const hasPromoEndsOn = promoEndsOn.trim() !== '';
    let parsedPromoAmount: number | null = null;
    if (hasPromoAmount || hasPromoEndsOn) {
      if (!hasPromoAmount) {
        nextErrors.promoAmount = t('subscriptionModal.validation.promoPairRequired');
      } else {
        const parsed = Number.parseFloat(promoAmount);
        if (!Number.isFinite(parsed) || parsed < 0) {
          nextErrors.promoAmount = t('subscriptionModal.validation.invalidPromoAmount');
        } else {
          parsedPromoAmount = parsed;
        }
      }
      if (!hasPromoEndsOn) {
        nextErrors.promoEndsOn = t('subscriptionModal.validation.promoPairRequired');
      }
    }

    if (status === 'Trial' && !trialEndDate) {
      nextErrors.trialEndDate = t('subscriptionModal.validation.trialEndRequired');
    }

    const trimmedCancelUrl = cancelUrl.trim();
    if (trimmedCancelUrl && !getSafeHttpUrl(trimmedCancelUrl)) {
      nextErrors.cancelUrl = t('subscriptionModal.validation.invalidUrl');
    }

    if ((noticePeriodDays.trim() !== '' || autoRenewMonths.trim() !== '') && !contractEndDate) {
      nextErrors.contractEndDate = t('contracts.validation.endDateRequired');
    }

    setFieldErrors(nextErrors);

    if (Object.keys(nextErrors).length > 0) {
      if (nextErrors.name) {
        nameInputRef.current?.focus();
      } else if (nextErrors.amount) {
        amountInputRef.current?.focus();
      } else if (nextErrors.trialEndDate) {
        trialEndInputRef.current?.focus();
      } else if (nextErrors.cancelUrl) {
        cancelUrlInputRef.current?.focus();
      }
      return;
    }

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
      intervalCount: parsedCount,
      billingAnchorDate,
      trialEndDate: status === 'Trial' ? trialEndDate : null,
      notifyDaysBefore: Math.max(0, Math.min(90, Number.parseInt(notifyDaysBefore, 10) || 0)),
      cancelUrl: trimmedCancelUrl || null,
      promoAmount: parsedPromoAmount,
      promoEndsOn: hasPromoEndsOn ? promoEndsOn : null,
      isUnderReview: status !== 'Cancelled' && isUnderReview,
      auditIntervalMonths: auditIntervalMonths ? Number.parseInt(auditIntervalMonths, 10) : null,
      contractEndDate: contractEndDate || null,
      noticePeriodDays:
        contractEndDate && noticePeriodDays.trim() !== ''
          ? Math.max(0, Math.min(365, Number.parseInt(noticePeriodDays, 10) || 0))
          : null,
      autoRenewMonths:
        contractEndDate && autoRenewMonths.trim() !== ''
          ? Math.max(1, Math.min(120, Number.parseInt(autoRenewMonths, 10) || 1))
          : null,
    };

    const handleMutationError = (error: unknown) => {
      if (error instanceof ApiError && error.errors) {
        const apiFieldErrors: FieldErrors = {};
        if (error.errors.name?.[0]) {
          apiFieldErrors.name = error.errors.name[0];
        }
        if (error.errors.amount?.[0]) {
          apiFieldErrors.amount = error.errors.amount[0];
        }
        if (error.errors.trialEndDate?.[0]) {
          apiFieldErrors.trialEndDate = error.errors.trialEndDate[0];
        }
        if (error.errors.cancelUrl?.[0]) {
          apiFieldErrors.cancelUrl = error.errors.cancelUrl[0];
        }
        setFieldErrors(apiFieldErrors);
      }
    };

    if (isEditing && subscription) {
      updateMutation.mutate(
        { id: subscription.id, payload },
        {
          onSuccess: () => onClose(),
          onError: handleMutationError,
        },
      );
    } else {
      createMutation.mutate(payload, {
        onSuccess: () => onClose(),
        onError: handleMutationError,
      });
    }
  };

  const resolveApiError = (error: unknown): string => {
    if (error instanceof ApiError && error.detail) {
      return error.detail;
    }
    return t('subscriptionModal.errorGeneric');
  };

  return (
    <div className="flex min-h-0 flex-1 flex-col overflow-hidden">
      <div className="flex shrink-0 items-center justify-between gap-4 border-b border-[var(--ui-border)] bg-[var(--ui-bg)] px-5 py-4 sm:px-6">
        <h1
          id="subscription-modal-title"
          className="font-display text-xl font-medium tracking-[-0.01em] text-[var(--ui-text)]"
        >
          {isEditing ? t('subscriptionModal.editTitle') : t('subscriptionModal.addTitle')}
        </h1>
        <button
          type="button"
          aria-label={t('subscriptionModal.close')}
          onClick={requestClose}
          className="ui-btn-ghost min-h-9 min-w-9 p-1.5"
        >
          <X size={18} strokeWidth={1.5} aria-hidden="true" />
        </button>
      </div>

      {confirmDiscard ? (
        <div
          role="alert"
          className="ui-alert-warning mx-5 mt-4 flex shrink-0 flex-wrap items-center justify-between gap-3 px-4 py-3 text-sm sm:mx-6"
        >
          <span id="discard-changes-message" className="font-medium">
            {t('subscriptionModal.unsavedPrompt')}
          </span>
          <div className="flex items-center gap-2">
            <button
              ref={keepEditingRef}
              type="button"
              onClick={() => setConfirmDiscard(false)}
              className="ui-btn-secondary px-3 text-xs"
            >
              {t('subscriptionModal.keepEditing')}
            </button>
            <button
              type="button"
              aria-describedby="discard-changes-message"
              onClick={onClose}
              className="ui-btn-danger px-3 text-xs"
            >
              {t('subscriptionModal.discardChanges')}
            </button>
          </div>
        </div>
      ) : null}

      <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain px-5 py-5 sm:px-6">
        {!isEditing ? (
          <div
            className="ui-segmented mb-5 grid w-full grid-cols-2"
            role="tablist"
            aria-label={t('subscriptionModal.tabsLabel')}
          >
            <button
              ref={catalogTabRef}
              id="sub-modal-tab-catalog"
              type="button"
              role="tab"
              aria-selected={tab === 'catalog'}
              aria-controls="sub-modal-panel-catalog"
              tabIndex={tab === 'catalog' ? 0 : -1}
              onClick={() => {
                setTab('catalog');
                setSelectedService(null);
              }}
              onKeyDown={(event) => handleTabKeyDown(event, 'catalog')}
              className="ui-segmented-btn py-2 text-sm"
            >
              {t('subscriptionModal.fromCatalogTab')}
            </button>
            <button
              ref={formTabRef}
              id="sub-modal-tab-form"
              type="button"
              role="tab"
              aria-selected={tab === 'form'}
              aria-controls="sub-modal-panel-form"
              tabIndex={tab === 'form' ? 0 : -1}
              onClick={() => setTab('form')}
              onKeyDown={(event) => handleTabKeyDown(event, 'form')}
              className="ui-segmented-btn py-2 text-sm"
            >
              {t('subscriptionModal.manualEntryTab')}
            </button>
          </div>
        ) : null}

        {!isEditing && tab === 'catalog' ? (
          <div
            id="sub-modal-panel-catalog"
            role="tabpanel"
            aria-labelledby="sub-modal-tab-catalog"
            className="space-y-4"
          >
            {selectedService ? (
              <div className="space-y-4">
                <div className="flex flex-wrap items-center justify-between gap-3">
                  <div className="flex items-center gap-3">
                    <ServiceIcon name={selectedService.name} icon={selectedService.icon} />
                    <div>
                      <h2 className="text-sm font-medium text-[var(--ui-text)]">
                        {t('subscriptionModal.pickPlanHeading', { name: selectedService.name })}
                      </h2>
                      <p className="text-xs text-[var(--ui-text-muted)]">
                        {selectedService.category}
                      </p>
                    </div>
                  </div>
                  <button
                    type="button"
                    onClick={() => setSelectedService(null)}
                    className="ui-btn-secondary text-xs"
                  >
                    <ArrowLeft size={14} strokeWidth={1.5} aria-hidden="true" />
                    <span>{t('subscriptionModal.backToCatalog')}</span>
                  </button>
                </div>

                <div className="ui-ledger-list">
                  {selectedService.plans.map((plan) => (
                    <button
                      key={`${selectedService.slug}-${plan.name}`}
                      type="button"
                      onClick={() => applyTemplate(selectedService, plan)}
                      className="flex w-full items-center justify-between gap-4 px-2 py-3.5 text-left transition-colors hover:bg-[var(--ui-surface-low)]"
                    >
                      <span className="min-w-0">
                        <span className="block text-sm font-medium text-[var(--ui-text)]">
                          {plan.name}
                        </span>
                        <span className="block text-xs text-[var(--ui-text-muted)]">
                          {t(`intervals.every${plan.intervalUnit}`, { count: plan.intervalCount })}
                        </span>
                      </span>
                      <span className="shrink-0 text-sm font-medium text-[var(--ui-text)] tabular-nums">
                        {formatMoney(plan.price, selectedService.defaultCurrency, i18n.language)}
                      </span>
                    </button>
                  ))}
                </div>

                <button
                  type="button"
                  onClick={() => applyTemplate(selectedService, null)}
                  className="ui-btn-secondary w-full"
                >
                  {t('subscriptionModal.customizeManually')}
                </button>
              </div>
            ) : (
              <>
                <div role="search">
                  <label
                    htmlFor="catalog-search"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.catalogSearchLabel')}
                  </label>
                  <div className="relative">
                    <Search
                      size={16}
                      strokeWidth={1.5}
                      aria-hidden="true"
                      className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-[var(--ui-text-muted)]"
                    />
                    <input
                      id="catalog-search"
                      name="catalogSearch"
                      type="search"
                      autoFocus
                      data-modal-initial-focus=""
                      spellCheck={false}
                      autoCorrect="off"
                      autoCapitalize="none"
                      value={catalogSearch}
                      onChange={(event) => setCatalogSearch(event.target.value)}
                      placeholder={t('subscriptionModal.catalogSearchPlaceholder')}
                      className="ui-input pl-9"
                    />
                  </div>
                </div>

                {catalogQuery.isLoading && !catalogQuery.data ? (
                  <p className="py-8 text-center text-sm text-[var(--ui-text-muted)]">
                    {t('subscriptionModal.catalogLoading')}
                  </p>
                ) : catalogQuery.isError ? (
                  <div
                    role="alert"
                    className="ui-alert-error flex items-center justify-between gap-3 px-4 py-3 text-sm"
                  >
                    <span>{t('subscriptionModal.catalogError')}</span>
                    <button
                      type="button"
                      onClick={() => void catalogQuery.refetch()}
                      className="ui-btn-secondary px-3 text-xs"
                    >
                      {t('dashboard.retry')}
                    </button>
                  </div>
                ) : (catalogQuery.data?.length ?? 0) === 0 ? (
                  <div className="space-y-3 py-8 text-center">
                    <p className="text-sm text-[var(--ui-text-muted)]">
                      {t('subscriptionModal.catalogEmpty')}
                    </p>
                    <button
                      type="button"
                      onClick={() => setTab('form')}
                      className="ui-btn-secondary"
                    >
                      {t('subscriptionModal.manualEntryTab')}
                    </button>
                  </div>
                ) : (
                  <ul className="ui-ledger-list">
                    {catalogQuery.data?.map((service) => (
                      <li key={service.slug}>
                        <button
                          type="button"
                          onClick={() => setSelectedService(service)}
                          className="flex w-full items-center gap-3 px-2 py-3 text-left transition-colors hover:bg-[var(--ui-surface-low)]"
                        >
                          <ServiceIcon name={service.name} icon={service.icon} size="sm" />
                          <span className="min-w-0 flex-1">
                            <span className="block truncate text-sm font-medium text-[var(--ui-text)]">
                              {service.name}
                            </span>
                            <span className="block truncate text-xs text-[var(--ui-text-muted)]">
                              {service.category}
                              {' · '}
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
            id="sub-modal-panel-form"
            role={!isEditing ? 'tabpanel' : undefined}
            aria-labelledby={!isEditing ? 'sub-modal-tab-form' : 'subscription-modal-title'}
            onSubmit={handleSubmit}
            className="space-y-6"
          >
            {templateLabel ? (
              <div className="ui-inset flex items-center justify-between gap-2.5 px-3 py-2 text-xs text-[var(--ui-text-secondary)]">
                <div className="flex min-w-0 items-center gap-2.5">
                  <ServiceIcon name={name} icon={icon} size="sm" />
                  <span className="truncate">
                    {t('subscriptionModal.usingTemplate', { name: templateLabel })}
                  </span>
                </div>
                <button
                  type="button"
                  onClick={clearTemplate}
                  className="ui-btn-ghost shrink-0 px-2 text-xs"
                >
                  {t('subscriptionModal.clearTemplate')}
                </button>
              </div>
            ) : null}

            <fieldset className="space-y-4">
              <legend className="sr-only">{t('subscriptionModal.groups.basic')}</legend>
              <h2 className="text-xs font-medium text-[var(--ui-text-muted)]">
                {t('subscriptionModal.groups.basic')}
              </h2>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <div className="min-w-0 sm:col-span-2">
                  <label
                    htmlFor="sub-name"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.name')}
                  </label>
                  <input
                    ref={nameInputRef}
                    id="sub-name"
                    name="name"
                    type="text"
                    required
                    autoFocus
                    data-modal-initial-focus=""
                    maxLength={120}
                    aria-invalid={fieldErrors.name ? 'true' : undefined}
                    aria-describedby={fieldErrors.name ? 'sub-name-error' : undefined}
                    value={name}
                    onChange={(event) => {
                      setName(event.target.value);
                      if (fieldErrors.name) {
                        setFieldErrors((prev) => ({ ...prev, name: undefined }));
                      }
                    }}
                    placeholder={t('subscriptionModal.fields.namePlaceholder')}
                    className="ui-input"
                  />
                  {fieldErrors.name ? (
                    <p id="sub-name-error" className="mt-1 text-xs text-[var(--ui-danger)]">
                      {fieldErrors.name}
                    </p>
                  ) : null}
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-status"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.status')}
                  </label>
                  <select
                    id="sub-status"
                    name="status"
                    value={status}
                    onChange={(event) => {
                      setStatus(event.target.value as SubscriptionStatus);
                      if (fieldErrors.trialEndDate) {
                        setFieldErrors((prev) => ({ ...prev, trialEndDate: undefined }));
                      }
                    }}
                    className="ui-input"
                  >
                    {STATUSES.map((value) => (
                      <option key={value} value={value}>
                        {t(`status.${value}`)}
                      </option>
                    ))}
                  </select>
                </div>

                {status === 'Trial' ? (
                  <div className="min-w-0">
                    <label
                      htmlFor="sub-trial-end"
                      className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                    >
                      {t('subscriptionModal.fields.trialEndDate')}
                    </label>
                    <input
                      ref={trialEndInputRef}
                      id="sub-trial-end"
                      name="trialEndDate"
                      type="date"
                      required
                      aria-invalid={fieldErrors.trialEndDate ? 'true' : undefined}
                      aria-describedby={
                        fieldErrors.trialEndDate
                          ? 'sub-trial-error sub-trial-hint'
                          : 'sub-trial-hint'
                      }
                      value={trialEndDate}
                      onChange={(event) => {
                        setTrialEndDate(event.target.value);
                        if (fieldErrors.trialEndDate) {
                          setFieldErrors((prev) => ({ ...prev, trialEndDate: undefined }));
                        }
                      }}
                      className="ui-input tabular-nums"
                    />
                    <p id="sub-trial-hint" className="mt-1 text-xs text-[var(--ui-text-muted)]">
                      {t('subscriptionModal.fields.trialEndHint')}
                    </p>
                    {fieldErrors.trialEndDate ? (
                      <p id="sub-trial-error" className="mt-1 text-xs text-[var(--ui-danger)]">
                        {fieldErrors.trialEndDate}
                      </p>
                    ) : null}
                  </div>
                ) : null}
              </div>
            </fieldset>

            <fieldset className="space-y-4 border-t border-[var(--ui-border)] pt-5">
              <legend className="sr-only">{t('subscriptionModal.groups.billing')}</legend>
              <h2 className="text-xs font-medium text-[var(--ui-text-muted)]">
                {t('subscriptionModal.groups.billing')}
              </h2>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <div className="min-w-0">
                  <label
                    htmlFor="sub-amount"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.amount')}
                  </label>
                  <input
                    ref={amountInputRef}
                    id="sub-amount"
                    name="amount"
                    type="number"
                    step="0.01"
                    min="0.01"
                    inputMode="decimal"
                    required
                    aria-invalid={fieldErrors.amount ? 'true' : undefined}
                    aria-describedby={fieldErrors.amount ? 'sub-amount-error' : undefined}
                    value={amount}
                    onChange={(event) => {
                      setAmount(event.target.value);
                      if (fieldErrors.amount) {
                        setFieldErrors((prev) => ({ ...prev, amount: undefined }));
                      }
                    }}
                    className="ui-input tabular-nums"
                  />
                  {fieldErrors.amount ? (
                    <p id="sub-amount-error" className="mt-1 text-xs text-[var(--ui-danger)]">
                      {fieldErrors.amount}
                    </p>
                  ) : null}
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-currency"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.currency')}
                  </label>
                  <select
                    id="sub-currency"
                    name="currency"
                    value={currency.toUpperCase()}
                    onChange={(event) => setCurrency(event.target.value)}
                    className="ui-input"
                  >
                    {currencyOptions.map((code) => (
                      <option key={code} value={code}>
                        {code}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-promo-amount"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.promoAmount')}
                  </label>
                  <input
                    id="sub-promo-amount"
                    name="promoAmount"
                    type="number"
                    step="0.01"
                    min="0"
                    inputMode="decimal"
                    placeholder={t('subscriptionModal.fields.promoAmountPlaceholder')}
                    aria-invalid={fieldErrors.promoAmount ? 'true' : undefined}
                    aria-describedby={
                      fieldErrors.promoAmount ? 'sub-promo-amount-error' : undefined
                    }
                    value={promoAmount}
                    onChange={(event) => {
                      setPromoAmount(event.target.value);
                      if (fieldErrors.promoAmount) {
                        setFieldErrors((prev) => ({ ...prev, promoAmount: undefined }));
                      }
                    }}
                    className="ui-input tabular-nums"
                  />
                  {fieldErrors.promoAmount ? (
                    <p id="sub-promo-amount-error" className="mt-1 text-xs text-[var(--ui-danger)]">
                      {fieldErrors.promoAmount}
                    </p>
                  ) : null}
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-promo-ends-on"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.promoEndsOn')}
                  </label>
                  <input
                    id="sub-promo-ends-on"
                    name="promoEndsOn"
                    type="date"
                    aria-invalid={fieldErrors.promoEndsOn ? 'true' : undefined}
                    aria-describedby={fieldErrors.promoEndsOn ? 'sub-promo-ends-error' : undefined}
                    value={promoEndsOn}
                    onChange={(event) => {
                      setPromoEndsOn(event.target.value);
                      if (fieldErrors.promoEndsOn) {
                        setFieldErrors((prev) => ({ ...prev, promoEndsOn: undefined }));
                      }
                    }}
                    className="ui-input tabular-nums"
                  />
                  {fieldErrors.promoEndsOn ? (
                    <p id="sub-promo-ends-error" className="mt-1 text-xs text-[var(--ui-danger)]">
                      {fieldErrors.promoEndsOn}
                    </p>
                  ) : null}
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-interval-count"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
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
                    className="ui-input tabular-nums"
                  />
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-interval-unit"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.intervalUnit')}
                  </label>
                  <select
                    id="sub-interval-unit"
                    name="intervalUnit"
                    value={intervalUnit}
                    onChange={(event) => setIntervalUnit(event.target.value as BillingIntervalUnit)}
                    className="ui-input"
                  >
                    {INTERVAL_UNITS.map((unit) => (
                      <option key={unit} value={unit}>
                        {t(`intervals.${unit}`, { count: parsedCount })}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="min-w-0 sm:col-span-2">
                  <label
                    htmlFor="sub-anchor-date"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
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
                    className="ui-input tabular-nums sm:max-w-xs"
                  />
                  <div
                    id="sub-anchor-hint"
                    className="ui-inset mt-2.5 space-y-1.5 px-3.5 py-2.5 text-xs"
                  >
                    <div className="flex flex-wrap items-center gap-2 font-medium text-[var(--ui-text)] tabular-nums">
                      <span>
                        {t('subscriptionModal.anchorTimeline.anchor', {
                          date: formatDateOnly(billingAnchorDate, i18n.language),
                        })}
                      </span>
                      {subscription && billingAnchorDate === subscription.billingAnchorDate ? (
                        <>
                          <ArrowRight
                            size={12}
                            strokeWidth={1.5}
                            aria-hidden="true"
                            className="shrink-0 text-[var(--ui-accent)]"
                          />
                          <span className="text-[var(--ui-accent)]">
                            {t('subscriptionModal.anchorTimeline.next', {
                              date: formatDateOnly(subscription.nextBillingDate, i18n.language),
                            })}
                          </span>
                        </>
                      ) : null}
                    </div>
                    <p className="text-[var(--ui-text-muted)]">
                      {anchorDay !== null
                        ? t('subscriptionModal.anchorTimeline.clampedNote', { day: anchorDay })
                        : t('subscriptionModal.fields.billingAnchorHint')}
                    </p>
                  </div>
                </div>
              </div>
            </fieldset>

            <fieldset className="space-y-4 border-t border-[var(--ui-border)] pt-5">
              <legend className="sr-only">{t('subscriptionModal.groups.reminder')}</legend>
              <h2 className="text-xs font-medium text-[var(--ui-text-muted)]">
                {t('subscriptionModal.groups.reminder')}
              </h2>
              <div className="max-w-xs">
                <label
                  htmlFor="sub-notify-days"
                  className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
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
                  className="ui-input tabular-nums"
                />
                <p id="sub-notify-hint" className="mt-1 text-xs text-[var(--ui-text-muted)]">
                  {t('subscriptionModal.fields.notifyDaysHint')}
                </p>
              </div>
            </fieldset>

            <fieldset className="space-y-4 border-t border-[var(--ui-border)] pt-5">
              <legend className="sr-only">{t('subscriptionModal.groups.additional')}</legend>
              <h2 className="text-xs font-medium text-[var(--ui-text-muted)]">
                {t('subscriptionModal.groups.additional')}
              </h2>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <div className="min-w-0">
                  <label
                    htmlFor="sub-category"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.category')}
                  </label>
                  <select
                    id="sub-category"
                    name="categoryId"
                    disabled={categoriesError}
                    value={categoryId}
                    onChange={(event) => setCategoryId(event.target.value)}
                    className="ui-input"
                  >
                    <option value="">{t('subscriptionModal.fields.uncategorized')}</option>
                    {categories.map((cat) => (
                      <option key={cat.id} value={cat.id}>
                        {cat.name}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-payment-method"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.paymentMethod')}
                  </label>
                  <select
                    id="sub-payment-method"
                    name="paymentMethodId"
                    disabled={paymentMethodsError}
                    value={paymentMethodId}
                    onChange={(event) => setPaymentMethodId(event.target.value)}
                    className="ui-input"
                  >
                    <option value="">{t('subscriptionModal.fields.noPaymentMethod')}</option>
                    {paymentMethods.map((pm) => (
                      <option key={pm.id} value={pm.id}>
                        {pm.name}
                      </option>
                    ))}
                  </select>
                </div>

                <div className="min-w-0 sm:col-span-2">
                  <label
                    htmlFor="sub-cancel-url"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.cancelUrl')}
                  </label>
                  <input
                    ref={cancelUrlInputRef}
                    id="sub-cancel-url"
                    name="cancelUrl"
                    type="url"
                    spellCheck={false}
                    autoCorrect="off"
                    autoCapitalize="none"
                    aria-invalid={fieldErrors.cancelUrl ? 'true' : undefined}
                    aria-describedby={fieldErrors.cancelUrl ? 'sub-cancel-url-error' : undefined}
                    value={cancelUrl}
                    onChange={(event) => {
                      setCancelUrl(event.target.value);
                      if (fieldErrors.cancelUrl) {
                        setFieldErrors((prev) => ({ ...prev, cancelUrl: undefined }));
                      }
                    }}
                    placeholder={t('subscriptionModal.fields.cancelUrlPlaceholder')}
                    className="ui-input mono-code"
                  />
                  {fieldErrors.cancelUrl ? (
                    <p id="sub-cancel-url-error" className="mt-1 text-xs text-[var(--ui-danger)]">
                      {fieldErrors.cancelUrl}
                    </p>
                  ) : null}
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-audit-interval"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('subscriptionModal.fields.auditInterval')}
                  </label>
                  <select
                    id="sub-audit-interval"
                    name="auditIntervalMonths"
                    value={auditIntervalMonths}
                    onChange={(event) => setAuditIntervalMonths(event.target.value)}
                    className="ui-input"
                  >
                    <option value="">{t('subscriptionModal.fields.auditIntervalNone')}</option>
                    <option value="3">{t('subscriptionModal.fields.auditInterval3')}</option>
                    <option value="6">{t('subscriptionModal.fields.auditInterval6')}</option>
                    <option value="12">{t('subscriptionModal.fields.auditInterval12')}</option>
                  </select>
                </div>

                <div className="flex items-end min-w-0">
                  <label className="inline-flex cursor-pointer items-center gap-2 text-sm text-[var(--ui-text)]">
                    <input
                      type="checkbox"
                      checked={isUnderReview}
                      onChange={(event) => setIsUnderReview(event.target.checked)}
                      className="h-4 w-4 rounded border-[var(--ui-border-strong)]"
                    />
                    <span>{t('subscriptionModal.fields.isUnderReview')}</span>
                  </label>
                </div>

                <div className="min-w-0 sm:col-span-2">
                  <label
                    htmlFor="sub-notes"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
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
                    className="ui-input"
                  />
                </div>
              </div>
            </fieldset>

            <fieldset className="space-y-4 border-t border-[var(--ui-border)] pt-5">
              <legend className="sr-only">{t('contracts.groupTitle')}</legend>
              <h2 className="text-xs font-medium text-[var(--ui-text-muted)]">
                {t('contracts.groupTitle')}
              </h2>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
                <div className="min-w-0">
                  <label
                    htmlFor="sub-contract-end"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('contracts.fields.endDate')}
                  </label>
                  <input
                    id="sub-contract-end"
                    name="contractEndDate"
                    type="date"
                    aria-invalid={fieldErrors.contractEndDate ? 'true' : undefined}
                    aria-describedby={
                      fieldErrors.contractEndDate ? 'sub-contract-end-error' : undefined
                    }
                    value={contractEndDate}
                    onChange={(event) => {
                      setContractEndDate(event.target.value);
                      if (fieldErrors.contractEndDate) {
                        setFieldErrors((prev) => ({ ...prev, contractEndDate: undefined }));
                      }
                    }}
                    className="ui-input tabular-nums"
                  />
                  {fieldErrors.contractEndDate ? (
                    <p id="sub-contract-end-error" className="mt-1 text-xs text-[var(--ui-danger)]">
                      {fieldErrors.contractEndDate}
                    </p>
                  ) : null}
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-notice-days"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('contracts.fields.noticeDays')}
                  </label>
                  <input
                    id="sub-notice-days"
                    name="noticePeriodDays"
                    type="number"
                    min={0}
                    max={365}
                    step={1}
                    inputMode="numeric"
                    placeholder="30"
                    value={noticePeriodDays}
                    onChange={(event) => setNoticePeriodDays(event.target.value)}
                    className="ui-input tabular-nums"
                  />
                </div>

                <div className="min-w-0">
                  <label
                    htmlFor="sub-auto-renew"
                    className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                  >
                    {t('contracts.fields.autoRenewMonths')}
                  </label>
                  <input
                    id="sub-auto-renew"
                    name="autoRenewMonths"
                    type="number"
                    min={1}
                    max={120}
                    step={1}
                    inputMode="numeric"
                    placeholder="12"
                    value={autoRenewMonths}
                    onChange={(event) => setAutoRenewMonths(event.target.value)}
                    className="ui-input tabular-nums"
                  />
                </div>
              </div>

              {cancellationDeadlinePreview ? (
                <p className="ui-inset px-3.5 py-2 text-xs text-[var(--ui-text-secondary)] tabular-nums">
                  {t('contracts.deadlinePreview', {
                    date: formatDateOnly(cancellationDeadlinePreview, i18n.language),
                  })}
                </p>
              ) : null}
            </fieldset>

            {budgetWarning ? (
              <div
                role="status"
                className="ui-alert-warning flex items-start gap-2.5 px-4 py-3 text-xs"
              >
                <AlertTriangle
                  size={15}
                  strokeWidth={1.5}
                  aria-hidden="true"
                  className="mt-0.5 shrink-0"
                />
                <div className="space-y-0.5">
                  {budgetWarning.overallExceeded && budgetWarning.overallLimit !== null ? (
                    <p>
                      {t('budgets.modalWarningOverall', {
                        projected: formatMoney(
                          budgetWarning.projectedOverall,
                          budgetWarning.baseCurrency,
                          i18n.language,
                        ),
                        limit: formatMoney(
                          budgetWarning.overallLimit,
                          budgetWarning.baseCurrency,
                          i18n.language,
                        ),
                      })}
                    </p>
                  ) : null}
                  {budgetWarning.categoryExceeded && budgetWarning.categoryLimit !== null ? (
                    <p>
                      {t('budgets.modalWarningCategory', {
                        category: budgetWarning.categoryName,
                        projected: formatMoney(
                          budgetWarning.projectedCat,
                          budgetWarning.baseCurrency,
                          i18n.language,
                        ),
                        limit: formatMoney(
                          budgetWarning.categoryLimit,
                          budgetWarning.baseCurrency,
                          i18n.language,
                        ),
                      })}
                    </p>
                  ) : null}
                </div>
              </div>
            ) : null}

            {activeMutation.isError ? (
              <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
                {resolveApiError(activeMutation.error)}
              </p>
            ) : null}
          </form>
        )}
        {isEditing && subscription ? (
          <div className="mt-6 space-y-6">
            <SubscriptionSharesSection
              subscriptionId={subscription.id}
              fullAmount={Number.parseFloat(amount) || subscription.amount}
              currency={currency.toUpperCase()}
              privacyMode={privacyMode}
            />
            <SubscriptionPriceHistorySection
              subscriptionId={subscription.id}
              userTimezone={userTimezone}
              subscriptionCurrency={currency.toUpperCase()}
              baseCurrency={defaultCurrency}
              defaultAmount={Number.parseFloat(amount) || subscription.amount}
              privacyMode={privacyMode}
            />
          </div>
        ) : null}
      </div>

      {isEditing || tab === 'form' ? (
        <div className="flex shrink-0 items-center justify-end gap-2.5 border-t border-[var(--ui-border)] bg-[var(--ui-bg)] px-5 py-3.5 pb-[max(0.875rem,env(safe-area-inset-bottom))] sm:px-6">
          <button type="button" onClick={requestClose} className="ui-btn-secondary">
            {t('subscriptionModal.cancel')}
          </button>
          <button
            type="submit"
            form="sub-modal-panel-form"
            disabled={activeMutation.isPending}
            className="ui-btn-primary"
          >
            {activeMutation.isPending
              ? t('subscriptionModal.saving')
              : isEditing
                ? t('subscriptionModal.saveUpdate')
                : t('subscriptionModal.saveCreate')}
          </button>
        </div>
      ) : null}
    </div>
  );
}
