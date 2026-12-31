import { Plus } from 'lucide-react';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import type { PaymentMethodType } from '../../api/coreTypes';
import { useBudgetsQuery, useUpdateBudgetsMutation } from '../../api/finance';
import {
  useCategoriesQuery,
  useCreateCategoryMutation,
  useCreatePaymentMethodMutation,
  useDeleteCategoryMutation,
  useDeletePaymentMethodMutation,
  usePaymentMethodsQuery,
} from '../../api/subscriptions';
import { ConfirmDeleteButton } from '../../components/ConfirmDeleteButton';

const PAYMENT_TYPES: PaymentMethodType[] = ['Card', 'BankAccount', 'PayPal', 'Other'];

export interface ManageTaxonomiesProps {
  isActive?: boolean;
}

export function ManageTaxonomies({ isActive = true }: ManageTaxonomiesProps) {
  const { t } = useTranslation();

  const categoriesQuery = useCategoriesQuery(isActive);
  const createCategoryMutation = useCreateCategoryMutation();
  const deleteCategoryMutation = useDeleteCategoryMutation();

  const budgetsQuery = useBudgetsQuery(isActive);
  const updateBudgetsMutation = useUpdateBudgetsMutation();

  const paymentMethodsQuery = usePaymentMethodsQuery(isActive);
  const createPaymentMethodMutation = useCreatePaymentMethodMutation();
  const deletePaymentMethodMutation = useDeletePaymentMethodMutation();

  const [overallBudgetInput, setOverallBudgetInput] = useState('');
  const [categoryBudgetsInput, setCategoryBudgetsInput] = useState<Record<string, string>>({});
  const lastBudgetSyncRef = useRef<number>(0);
  const [budgetFeedback, setBudgetFeedback] = useState<{
    kind: 'ok' | 'error';
    message: string;
  } | null>(null);

  useEffect(() => {
    if (budgetsQuery.data && budgetsQuery.dataUpdatedAt !== lastBudgetSyncRef.current) {
      setOverallBudgetInput(
        budgetsQuery.data.overallMonthlyLimit !== null
          ? String(budgetsQuery.data.overallMonthlyLimit)
          : '',
      );
      const map: Record<string, string> = {};
      for (const cat of budgetsQuery.data.categories) {
        map[cat.categoryId] = cat.monthlyLimit !== null ? String(cat.monthlyLimit) : '';
      }
      setCategoryBudgetsInput(map);
      lastBudgetSyncRef.current = budgetsQuery.dataUpdatedAt;
    }
  }, [budgetsQuery.data, budgetsQuery.dataUpdatedAt]);

  const [categoryName, setCategoryName] = useState('');
  const [categoryColor, setCategoryColor] = useState('#047857');
  const [categoryNameError, setCategoryNameError] = useState<string | null>(null);
  const [categoryFeedback, setCategoryFeedback] = useState<{
    kind: 'ok' | 'error';
    message: string;
  } | null>(null);
  const [confirmCategoryId, setConfirmCategoryId] = useState<string | null>(null);

  const [methodName, setMethodName] = useState('');
  const [methodType, setMethodType] = useState<PaymentMethodType>('Card');
  const [expiryMonth, setExpiryMonth] = useState('');
  const [expiryYear, setExpiryYear] = useState('');
  const [methodNameError, setMethodNameError] = useState<string | null>(null);
  const [expiryError, setExpiryError] = useState<string | null>(null);
  const [methodFeedback, setMethodFeedback] = useState<{
    kind: 'ok' | 'error';
    message: string;
  } | null>(null);
  const [confirmMethodId, setConfirmMethodId] = useState<string | null>(null);

  const handleAddCategory = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setCategoryFeedback(null);
    const trimmed = categoryName.trim();
    if (!trimmed) {
      setCategoryNameError(t('taxonomies.categoryNameRequired'));
      return;
    }

    setCategoryNameError(null);
    createCategoryMutation.mutate(
      { name: trimmed, colorHex: categoryColor.toUpperCase() },
      {
        onSuccess: () => {
          setCategoryName('');
          setCategoryFeedback({ kind: 'ok', message: t('taxonomies.categoryAdded') });
        },
        onError: () => {
          setCategoryFeedback({ kind: 'error', message: t('taxonomies.categoryAddError') });
        },
      },
    );
  };

  const handleAddPaymentMethod = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setMethodFeedback(null);
    const trimmed = methodName.trim();
    if (!trimmed) {
      setMethodNameError(t('taxonomies.paymentMethodNameRequired'));
      return;
    }

    const hasMonth = expiryMonth.trim() !== '';
    const hasYear = expiryYear.trim() !== '';

    if (hasMonth !== hasYear) {
      setExpiryError(t('taxonomies.paymentMethodExpiryError'));
      return;
    }

    let parsedMonth: number | null = null;
    let parsedYear: number | null = null;

    if (hasMonth && hasYear) {
      parsedMonth = Number.parseInt(expiryMonth, 10);
      parsedYear = Number.parseInt(expiryYear, 10);
      if (
        !Number.isInteger(parsedMonth) ||
        parsedMonth < 1 ||
        parsedMonth > 12 ||
        !Number.isInteger(parsedYear) ||
        parsedYear < 2000 ||
        parsedYear > 2100
      ) {
        setExpiryError(t('taxonomies.paymentMethodExpiryError'));
        return;
      }
    }

    setMethodNameError(null);
    setExpiryError(null);
    createPaymentMethodMutation.mutate(
      {
        name: trimmed,
        type: methodType,
        expiryMonth: parsedMonth,
        expiryYear: parsedYear,
      },
      {
        onSuccess: () => {
          setMethodName('');
          setExpiryMonth('');
          setExpiryYear('');
          setMethodFeedback({ kind: 'ok', message: t('taxonomies.paymentMethodAdded') });
        },
        onError: () => {
          setMethodFeedback({ kind: 'error', message: t('taxonomies.paymentMethodAddError') });
        },
      },
    );
  };

  const categories = categoriesQuery.data ?? [];
  const paymentMethods = paymentMethodsQuery.data ?? [];
  const budgetCurrency = budgetsQuery.data?.baseCurrency ?? '';

  const handleSaveBudgets = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setBudgetFeedback(null);

    const parsedOverall =
      overallBudgetInput.trim() === '' ? null : Number.parseFloat(overallBudgetInput);
    if (parsedOverall !== null && (!Number.isFinite(parsedOverall) || parsedOverall <= 0)) {
      setBudgetFeedback({ kind: 'error', message: t('budgets.validation.positive') });
      return;
    }

    const categoryLimits: Array<{ categoryId: string; monthlyBudgetLimit: number | null }> = [];
    for (const cat of categories) {
      const raw = (categoryBudgetsInput[cat.id] ?? '').trim();
      if (raw === '') {
        categoryLimits.push({ categoryId: cat.id, monthlyBudgetLimit: null });
      } else {
        const val = Number.parseFloat(raw);
        if (!Number.isFinite(val) || val <= 0) {
          setBudgetFeedback({ kind: 'error', message: t('budgets.validation.positive') });
          return;
        }
        categoryLimits.push({ categoryId: cat.id, monthlyBudgetLimit: val });
      }
    }

    updateBudgetsMutation.mutate(
      { overallMonthlyLimit: parsedOverall, categoryLimits },
      {
        onSuccess: () => {
          setBudgetFeedback({ kind: 'ok', message: t('budgets.saved') });
        },
        onError: () => {
          setBudgetFeedback({ kind: 'error', message: t('budgets.saveError') });
        },
      },
    );
  };

  return (
    <div className="space-y-12">
      <section aria-labelledby="manage-budgets-title" className="space-y-5">
        <div className="border-b border-[var(--ui-border)] pb-4">
          <h2 id="manage-budgets-title" className="text-lg font-medium text-[var(--ui-text)]">
            {t('budgets.settingsTitle')}
          </h2>
          <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
            {t('budgets.settingsSubtitle')}
          </p>
        </div>

        <form onSubmit={handleSaveBudgets} className="space-y-4">
          <div className="max-w-xs">
            <label
              htmlFor="overall-monthly-budget"
              className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
            >
              {t('budgets.overallInputLabel', { currency: budgetCurrency || '—' })}
            </label>
            <input
              id="overall-monthly-budget"
              type="number"
              step="0.01"
              min="0.01"
              inputMode="decimal"
              value={overallBudgetInput}
              onChange={(event) => {
                setOverallBudgetInput(event.target.value);
                setBudgetFeedback(null);
              }}
              placeholder={t('budgets.noLimitPlaceholder')}
              className="ui-input tabular-nums"
            />
          </div>

          {categories.length > 0 ? (
            <div className="space-y-2.5">
              <p className="text-xs font-medium text-[var(--ui-text-secondary)]">
                {t('budgets.perCategoryHeading')}
              </p>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                {categories.map((cat) => (
                  <div key={cat.id} className="min-w-0">
                    <label
                      htmlFor={`cat-budget-${cat.id}`}
                      className="mb-1 flex items-center gap-2 text-xs font-medium text-[var(--ui-text-secondary)]"
                    >
                      <span
                        className="h-2 w-2 shrink-0 rounded-full"
                        style={{ backgroundColor: cat.colorHex }}
                        aria-hidden="true"
                      />
                      <span className="truncate">{cat.name}</span>
                    </label>
                    <input
                      id={`cat-budget-${cat.id}`}
                      type="number"
                      step="0.01"
                      min="0.01"
                      inputMode="decimal"
                      value={categoryBudgetsInput[cat.id] ?? ''}
                      onChange={(event) => {
                        setCategoryBudgetsInput((prev) => ({
                          ...prev,
                          [cat.id]: event.target.value,
                        }));
                        setBudgetFeedback(null);
                      }}
                      placeholder={t('budgets.noLimitPlaceholder')}
                      className="ui-input text-xs tabular-nums"
                    />
                  </div>
                ))}
              </div>
            </div>
          ) : null}

          <div className="flex flex-wrap items-center gap-3">
            <button
              type="submit"
              disabled={updateBudgetsMutation.isPending}
              className="ui-btn-primary text-xs"
            >
              {updateBudgetsMutation.isPending ? t('budgets.saving') : t('budgets.save')}
            </button>
          </div>

          {budgetFeedback ? (
            <p
              role={budgetFeedback.kind === 'error' ? 'alert' : 'status'}
              className={
                budgetFeedback.kind === 'error'
                  ? 'ui-alert-error px-3.5 py-2.5 text-sm'
                  : 'ui-alert-success px-3.5 py-2.5 text-sm'
              }
            >
              {budgetFeedback.message}
            </p>
          ) : null}
        </form>
      </section>
      <section aria-labelledby="manage-categories-title" className="space-y-5">
        <div className="border-b border-[var(--ui-border)] pb-4">
          <h2 id="manage-categories-title" className="text-lg font-medium text-[var(--ui-text)]">
            {t('taxonomies.categoriesTitle')}
          </h2>
          <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
            {t('taxonomies.categoriesSubtitle')}
          </p>
        </div>

        <form
          onSubmit={handleAddCategory}
          aria-labelledby="manage-categories-title"
          className="space-y-4"
        >
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-[minmax(0,1fr)_auto_auto] sm:items-end">
            <div className="min-w-0">
              <label
                htmlFor="new-category-name"
                className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
              >
                {t('taxonomies.categoryNameLabel')}
              </label>
              <input
                id="new-category-name"
                name="categoryName"
                type="text"
                required
                maxLength={60}
                aria-invalid={categoryNameError ? 'true' : undefined}
                aria-describedby={categoryNameError ? 'new-category-name-error' : undefined}
                value={categoryName}
                onChange={(event) => {
                  setCategoryName(event.target.value);
                  setCategoryNameError(null);
                  setCategoryFeedback(null);
                }}
                placeholder={t('taxonomies.categoryNamePlaceholder')}
                className="ui-input"
              />
            </div>

            <div className="shrink-0">
              <span className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]">
                {t('taxonomies.categoryColorLabel')}
              </span>
              <label htmlFor="new-category-color" className="wl-color-field">
                <input
                  id="new-category-color"
                  name="categoryColor"
                  type="color"
                  value={categoryColor}
                  onChange={(event) => setCategoryColor(event.target.value)}
                  className="wl-color-swatch shrink-0"
                />
                <span className="mono-code text-xs text-[var(--ui-text-secondary)] uppercase">
                  {categoryColor}
                </span>
              </label>
            </div>

            <button
              type="submit"
              disabled={createCategoryMutation.isPending}
              className="ui-btn-secondary shrink-0"
            >
              <Plus className="h-4 w-4 shrink-0" strokeWidth={1.5} aria-hidden="true" />
              {createCategoryMutation.isPending
                ? t('taxonomies.addingCategory')
                : t('taxonomies.addCategory')}
            </button>
          </div>

          {categoryNameError ? (
            <p
              id="new-category-name-error"
              role="alert"
              className="text-xs text-[var(--ui-danger)]"
            >
              {categoryNameError}
            </p>
          ) : null}

          {categoryFeedback ? (
            <p
              role={categoryFeedback.kind === 'error' ? 'alert' : 'status'}
              className={
                categoryFeedback.kind === 'error'
                  ? 'ui-alert-error px-3.5 py-2.5 text-sm'
                  : 'ui-alert-success px-3.5 py-2.5 text-sm'
              }
            >
              {categoryFeedback.message}
            </p>
          ) : null}
        </form>

        {categoriesQuery.isError ? (
          <div
            role="alert"
            className="ui-alert-error flex items-center justify-between gap-3 px-4 py-3 text-sm"
          >
            <span>{t('taxonomies.categoriesLoadError')}</span>
            <button
              type="button"
              onClick={() => void categoriesQuery.refetch()}
              className="ui-btn-secondary px-3 text-xs"
            >
              {t('dashboard.retry')}
            </button>
          </div>
        ) : categories.length === 0 ? (
          <p className="border-t border-[var(--ui-border)] py-5 text-sm text-[var(--ui-text-muted)]">
            {t('taxonomies.categoriesEmpty')}
          </p>
        ) : (
          <ul className="ui-ledger-list">
            {categories.map((category) => (
              <li
                key={category.id}
                className="flex items-center justify-between gap-3 py-3 text-sm"
              >
                <span className="flex min-w-0 flex-1 items-center gap-3">
                  <span
                    className="h-2.5 w-2.5 shrink-0 rounded-full"
                    style={{ backgroundColor: category.colorHex }}
                    aria-hidden="true"
                  />
                  <span className="truncate font-medium text-[var(--ui-text)]">
                    {category.name}
                  </span>
                  <span className="mono-code hidden shrink-0 text-xs text-[var(--ui-text-muted)] uppercase sm:inline">
                    {category.colorHex}
                  </span>
                </span>

                <ConfirmDeleteButton
                  itemName={category.name}
                  deleteLabel={t('taxonomies.delete')}
                  deleteAriaLabel={t('taxonomies.deleteCategoryAria', { name: category.name })}
                  confirmLabel={t('taxonomies.confirmDelete')}
                  confirmAriaLabel={t('taxonomies.confirmDeleteCategoryAria', {
                    name: category.name,
                  })}
                  cancelLabel={t('taxonomies.cancelDelete')}
                  isConfirming={confirmCategoryId === category.id}
                  isPending={deleteCategoryMutation.isPending && confirmCategoryId === category.id}
                  onStartConfirm={() => {
                    setCategoryFeedback(null);
                    setConfirmCategoryId(category.id);
                  }}
                  onCancel={() => setConfirmCategoryId(null)}
                  onConfirm={() => {
                    deleteCategoryMutation.mutate(category.id, {
                      onSuccess: () => {
                        setConfirmCategoryId(null);
                        setCategoryFeedback({
                          kind: 'ok',
                          message: t('taxonomies.categoryDeleted'),
                        });
                      },
                      onError: () => {
                        setCategoryFeedback({
                          kind: 'error',
                          message: t('taxonomies.categoryDeleteError'),
                        });
                      },
                    });
                  }}
                />
              </li>
            ))}
          </ul>
        )}
      </section>

      <section aria-labelledby="manage-payment-methods-title" className="space-y-5">
        <div className="border-b border-[var(--ui-border)] pb-4">
          <h2
            id="manage-payment-methods-title"
            className="text-lg font-medium text-[var(--ui-text)]"
          >
            {t('taxonomies.paymentMethodsTitle')}
          </h2>
          <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
            {t('taxonomies.paymentMethodsSubtitle')}
          </p>
        </div>

        <form
          onSubmit={handleAddPaymentMethod}
          aria-labelledby="manage-payment-methods-title"
          className="space-y-4"
        >
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div className="min-w-0">
              <label
                htmlFor="new-method-name"
                className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
              >
                {t('taxonomies.paymentMethodNameLabel')}
              </label>
              <input
                id="new-method-name"
                name="paymentMethodName"
                type="text"
                required
                maxLength={80}
                aria-invalid={methodNameError ? 'true' : undefined}
                aria-describedby={methodNameError ? 'new-method-name-error' : undefined}
                value={methodName}
                onChange={(event) => {
                  setMethodName(event.target.value);
                  setMethodNameError(null);
                  setMethodFeedback(null);
                }}
                placeholder={t('taxonomies.paymentMethodNamePlaceholder')}
                className="ui-input"
              />
              {methodNameError ? (
                <p
                  id="new-method-name-error"
                  role="alert"
                  className="mt-1 text-xs text-[var(--ui-danger)]"
                >
                  {methodNameError}
                </p>
              ) : null}
            </div>

            <div className="min-w-0">
              <label
                htmlFor="new-method-type"
                className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
              >
                {t('taxonomies.paymentMethodTypeLabel')}
              </label>
              <select
                id="new-method-type"
                name="paymentMethodType"
                value={methodType}
                onChange={(event) => setMethodType(event.target.value as PaymentMethodType)}
                className="ui-input"
              >
                {PAYMENT_TYPES.map((type) => (
                  <option key={type} value={type}>
                    {t(`paymentMethodTypes.${type}`)}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-[minmax(0,1fr)_auto] sm:items-end">
            <div className="grid min-w-0 grid-cols-2 gap-3">
              <div className="min-w-0">
                <label
                  htmlFor="new-method-expiry-month"
                  className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                >
                  {t('taxonomies.expiryMonthLabel')}
                </label>
                <input
                  id="new-method-expiry-month"
                  name="expiryMonth"
                  type="number"
                  min={1}
                  max={12}
                  inputMode="numeric"
                  aria-describedby="method-expiry-hint"
                  aria-invalid={expiryError !== null ? true : undefined}
                  value={expiryMonth}
                  onChange={(event) => {
                    setExpiryMonth(event.target.value);
                    setExpiryError(null);
                  }}
                  placeholder={t('taxonomies.expiryMonthPlaceholder')}
                  className="ui-input tabular-nums"
                />
              </div>

              <div className="min-w-0">
                <label
                  htmlFor="new-method-expiry-year"
                  className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
                >
                  {t('taxonomies.expiryYearLabel')}
                </label>
                <input
                  id="new-method-expiry-year"
                  name="expiryYear"
                  type="number"
                  min={2000}
                  max={2100}
                  inputMode="numeric"
                  aria-describedby="method-expiry-hint"
                  aria-invalid={expiryError !== null ? true : undefined}
                  value={expiryYear}
                  onChange={(event) => {
                    setExpiryYear(event.target.value);
                    setExpiryError(null);
                  }}
                  placeholder={t('taxonomies.expiryYearPlaceholder')}
                  className="ui-input tabular-nums"
                />
              </div>
            </div>

            <button
              type="submit"
              disabled={createPaymentMethodMutation.isPending}
              className="ui-btn-secondary"
            >
              <Plus className="h-4 w-4 shrink-0" strokeWidth={1.5} aria-hidden="true" />
              {createPaymentMethodMutation.isPending
                ? t('taxonomies.addingPaymentMethod')
                : t('taxonomies.addPaymentMethod')}
            </button>
          </div>

          <p id="method-expiry-hint" className="text-xs text-[var(--ui-text-muted)]">
            {t('taxonomies.expiryHint')}
          </p>

          {expiryError ? (
            <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
              {expiryError}
            </p>
          ) : null}

          {methodFeedback ? (
            <p
              role={methodFeedback.kind === 'error' ? 'alert' : 'status'}
              className={
                methodFeedback.kind === 'error'
                  ? 'ui-alert-error px-3.5 py-2.5 text-sm'
                  : 'ui-alert-success px-3.5 py-2.5 text-sm'
              }
            >
              {methodFeedback.message}
            </p>
          ) : null}
        </form>

        {paymentMethodsQuery.isError ? (
          <div
            role="alert"
            className="ui-alert-error flex items-center justify-between gap-3 px-4 py-3 text-sm"
          >
            <span>{t('taxonomies.paymentMethodsLoadError')}</span>
            <button
              type="button"
              onClick={() => void paymentMethodsQuery.refetch()}
              className="ui-btn-secondary px-3 text-xs"
            >
              {t('dashboard.retry')}
            </button>
          </div>
        ) : paymentMethods.length === 0 ? (
          <p className="border-t border-[var(--ui-border)] py-5 text-sm text-[var(--ui-text-muted)]">
            {t('taxonomies.paymentMethodsEmpty')}
          </p>
        ) : (
          <ul className="ui-ledger-list">
            {paymentMethods.map((method) => (
              <li key={method.id} className="flex items-center justify-between gap-3 py-3 text-sm">
                <div className="min-w-0 flex-1">
                  <p className="truncate font-medium text-[var(--ui-text)]">{method.name}</p>
                  <p className="mt-0.5 text-xs text-[var(--ui-text-muted)] tabular-nums">
                    {t(`paymentMethodTypes.${method.type}`)}
                    {method.expiryMonth !== null && method.expiryYear !== null
                      ? ` · ${t('taxonomies.expiryValue', {
                          month: String(method.expiryMonth).padStart(2, '0'),
                          year: method.expiryYear,
                        })}`
                      : ''}
                  </p>
                </div>

                <ConfirmDeleteButton
                  itemName={method.name}
                  deleteLabel={t('taxonomies.delete')}
                  deleteAriaLabel={t('taxonomies.deletePaymentMethodAria', { name: method.name })}
                  confirmLabel={t('taxonomies.confirmDelete')}
                  confirmAriaLabel={t('taxonomies.confirmDeletePaymentMethodAria', {
                    name: method.name,
                  })}
                  cancelLabel={t('taxonomies.cancelDelete')}
                  isConfirming={confirmMethodId === method.id}
                  isPending={deletePaymentMethodMutation.isPending && confirmMethodId === method.id}
                  onStartConfirm={() => {
                    setMethodFeedback(null);
                    setConfirmMethodId(method.id);
                  }}
                  onCancel={() => setConfirmMethodId(null)}
                  onConfirm={() => {
                    deletePaymentMethodMutation.mutate(method.id, {
                      onSuccess: () => {
                        setConfirmMethodId(null);
                        setMethodFeedback({
                          kind: 'ok',
                          message: t('taxonomies.paymentMethodDeleted'),
                        });
                      },
                      onError: () => {
                        setMethodFeedback({
                          kind: 'error',
                          message: t('taxonomies.paymentMethodDeleteError'),
                        });
                      },
                    });
                  }}
                />
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}
