import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import type { PaymentMethodType } from '../../api/coreTypes';
import {
  useCategoriesQuery,
  useCreateCategoryMutation,
  useCreatePaymentMethodMutation,
  useDeleteCategoryMutation,
  useDeletePaymentMethodMutation,
  usePaymentMethodsQuery,
} from '../../api/subscriptions';

const PAYMENT_TYPES: PaymentMethodType[] = ['Card', 'BankAccount', 'PayPal', 'Other'];

export function ManageTaxonomies() {
  const { t } = useTranslation();

  const categoriesQuery = useCategoriesQuery();
  const createCategoryMutation = useCreateCategoryMutation();
  const deleteCategoryMutation = useDeleteCategoryMutation();

  const paymentMethodsQuery = usePaymentMethodsQuery();
  const createPaymentMethodMutation = useCreatePaymentMethodMutation();
  const deletePaymentMethodMutation = useDeletePaymentMethodMutation();

  const [categoryName, setCategoryName] = useState('');
  const [categoryColor, setCategoryColor] = useState('#00D2FF');
  const [confirmCategoryId, setConfirmCategoryId] = useState<string | null>(null);

  const [methodName, setMethodName] = useState('');
  const [methodType, setMethodType] = useState<PaymentMethodType>('Card');
  const [expiryMonth, setExpiryMonth] = useState('');
  const [expiryYear, setExpiryYear] = useState('');
  const [expiryError, setExpiryError] = useState<string | null>(null);
  const [confirmMethodId, setConfirmMethodId] = useState<string | null>(null);

  const handleAddCategory = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const trimmed = categoryName.trim();
    if (!trimmed) {
      return;
    }

    createCategoryMutation.mutate(
      { name: trimmed, colorHex: categoryColor.toUpperCase() },
      {
        onSuccess: () => {
          setCategoryName('');
        },
      },
    );
  };

  const handleAddPaymentMethod = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const trimmed = methodName.trim();
    if (!trimmed) {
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
        },
      },
    );
  };

  const categories = categoriesQuery.data ?? [];
  const paymentMethods = paymentMethodsQuery.data ?? [];

  return (
    <div className="space-y-6">
      <section
        aria-labelledby="manage-categories-title"
        className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-6 shadow-xl sm:p-8"
      >
        <div className="mb-5">
          <h2 id="manage-categories-title" className="font-display text-lg font-bold">
            {t('taxonomies.categoriesTitle')}
          </h2>
          <p className="mt-1 text-xs text-recura-slate-muted">
            {t('taxonomies.categoriesSubtitle')}
          </p>
        </div>

        <form
          onSubmit={handleAddCategory}
          aria-labelledby="manage-categories-title"
          className="mb-5 flex flex-col gap-3 sm:flex-row sm:items-end"
        >
          <div className="flex-1">
            <label
              htmlFor="new-category-name"
              className="mb-1.5 block text-sm font-medium text-recura-white"
            >
              {t('taxonomies.categoryNameLabel')}
            </label>
            <input
              id="new-category-name"
              name="categoryName"
              type="text"
              required
              maxLength={60}
              value={categoryName}
              onChange={(event) => setCategoryName(event.target.value)}
              placeholder={t('taxonomies.categoryNamePlaceholder')}
              className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-sm text-recura-white placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-recura-cyan"
            />
          </div>

          <div>
            <label
              htmlFor="new-category-color"
              className="mb-1.5 block text-sm font-medium text-recura-white"
            >
              {t('taxonomies.categoryColorLabel')}
            </label>
            <div className="flex items-center gap-2 rounded-lg border border-recura-surface-elevated bg-recura-navy px-2 py-1.5">
              <input
                id="new-category-color"
                name="categoryColor"
                type="color"
                value={categoryColor}
                onChange={(event) => setCategoryColor(event.target.value)}
                className="h-6 w-8 cursor-pointer rounded border-0 bg-transparent p-0"
              />
              <span className="font-mono text-xs text-recura-slate-muted uppercase tabular-nums">
                {categoryColor}
              </span>
            </div>
          </div>

          <button
            type="submit"
            disabled={createCategoryMutation.isPending}
            className="rounded-lg border border-recura-cyan/40 bg-recura-navy px-4 py-2 text-sm font-semibold text-recura-cyan transition-colors hover:bg-recura-surface-elevated disabled:opacity-60"
          >
            {createCategoryMutation.isPending
              ? t('taxonomies.addingCategory')
              : t('taxonomies.addCategory')}
          </button>
        </form>

        {createCategoryMutation.isError || deleteCategoryMutation.isError ? (
          <p
            role="alert"
            className="mb-4 rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
          >
            {t('taxonomies.categoryError')}
          </p>
        ) : null}

        {categories.length === 0 ? (
          <p className="text-sm text-recura-slate-muted">{t('taxonomies.categoriesEmpty')}</p>
        ) : (
          <ul className="divide-y divide-recura-surface-elevated rounded-xl border border-recura-surface-elevated bg-recura-navy/50">
            {categories.map((category) => (
              <li
                key={category.id}
                className="flex items-center justify-between gap-3 px-4 py-2.5 text-sm"
              >
                <span className="flex min-w-0 items-center gap-2.5">
                  <span
                    className="h-3 w-3 shrink-0 rounded-full"
                    style={{ backgroundColor: category.colorHex }}
                    aria-hidden="true"
                  />
                  <span className="truncate font-medium text-recura-white">{category.name}</span>
                  <span className="hidden font-mono text-xs text-recura-slate-muted uppercase sm:inline">
                    {category.colorHex}
                  </span>
                </span>

                {confirmCategoryId === category.id ? (
                  <div className="flex shrink-0 items-center gap-2">
                    <button
                      type="button"
                      disabled={deleteCategoryMutation.isPending}
                      onClick={() => {
                        deleteCategoryMutation.mutate(category.id, {
                          onSettled: () => setConfirmCategoryId(null),
                        });
                      }}
                      className="rounded-md bg-rose-500/20 px-2.5 py-1 text-xs font-semibold text-rose-200 hover:bg-rose-500/30 disabled:opacity-60"
                    >
                      {t('taxonomies.confirmDelete')}
                    </button>
                    <button
                      type="button"
                      onClick={() => setConfirmCategoryId(null)}
                      className="rounded-md px-2.5 py-1 text-xs font-medium text-recura-slate-muted hover:text-recura-white"
                    >
                      {t('taxonomies.cancelDelete')}
                    </button>
                  </div>
                ) : (
                  <button
                    type="button"
                    aria-label={t('taxonomies.deleteCategoryAria', { name: category.name })}
                    onClick={() => setConfirmCategoryId(category.id)}
                    className="shrink-0 rounded-md px-2.5 py-1 text-xs font-medium text-recura-slate-muted transition-colors hover:bg-rose-950/40 hover:text-rose-200"
                  >
                    {t('taxonomies.delete')}
                  </button>
                )}
              </li>
            ))}
          </ul>
        )}
      </section>

      <section
        aria-labelledby="manage-payment-methods-title"
        className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-6 shadow-xl sm:p-8"
      >
        <div className="mb-5">
          <h2 id="manage-payment-methods-title" className="font-display text-lg font-bold">
            {t('taxonomies.paymentMethodsTitle')}
          </h2>
          <p className="mt-1 text-xs text-recura-slate-muted">
            {t('taxonomies.paymentMethodsSubtitle')}
          </p>
        </div>

        <form
          onSubmit={handleAddPaymentMethod}
          aria-labelledby="manage-payment-methods-title"
          className="mb-5 space-y-3"
        >
          <div className="grid gap-3 sm:grid-cols-2">
            <div>
              <label
                htmlFor="new-method-name"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('taxonomies.paymentMethodNameLabel')}
              </label>
              <input
                id="new-method-name"
                name="paymentMethodName"
                type="text"
                required
                maxLength={80}
                value={methodName}
                onChange={(event) => setMethodName(event.target.value)}
                placeholder={t('taxonomies.paymentMethodNamePlaceholder')}
                className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-sm text-recura-white placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-recura-cyan"
              />
            </div>

            <div>
              <label
                htmlFor="new-method-type"
                className="mb-1.5 block text-sm font-medium text-recura-white"
              >
                {t('taxonomies.paymentMethodTypeLabel')}
              </label>
              <select
                id="new-method-type"
                name="paymentMethodType"
                value={methodType}
                onChange={(event) => setMethodType(event.target.value as PaymentMethodType)}
                className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-sm text-recura-white focus:border-recura-cyan focus:outline-none focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-recura-cyan"
              >
                {PAYMENT_TYPES.map((type) => (
                  <option key={type} value={type}>
                    {t(`paymentMethodTypes.${type}`)}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
            <div className="grid flex-1 grid-cols-2 gap-3">
              <div>
                <label
                  htmlFor="new-method-expiry-month"
                  className="mb-1.5 block text-sm font-medium text-recura-white"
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
                    if (expiryError) {
                      setExpiryError(null);
                    }
                  }}
                  placeholder={t('taxonomies.expiryMonthPlaceholder')}
                  className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-sm text-recura-white tabular-nums placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-recura-cyan"
                />
              </div>

              <div>
                <label
                  htmlFor="new-method-expiry-year"
                  className="mb-1.5 block text-sm font-medium text-recura-white"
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
                    if (expiryError) {
                      setExpiryError(null);
                    }
                  }}
                  placeholder={t('taxonomies.expiryYearPlaceholder')}
                  className="w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-sm text-recura-white tabular-nums placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-recura-cyan"
                />
              </div>
            </div>

            <button
              type="submit"
              disabled={createPaymentMethodMutation.isPending}
              className="rounded-lg border border-recura-cyan/40 bg-recura-navy px-4 py-2 text-sm font-semibold text-recura-cyan transition-colors hover:bg-recura-surface-elevated disabled:opacity-60"
            >
              {createPaymentMethodMutation.isPending
                ? t('taxonomies.addingPaymentMethod')
                : t('taxonomies.addPaymentMethod')}
            </button>
          </div>

          <p id="method-expiry-hint" className="text-xs text-recura-slate-muted">
            {t('taxonomies.expiryHint')}
          </p>
        </form>

        {expiryError ? (
          <p
            role="alert"
            className="mb-4 rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
          >
            {expiryError}
          </p>
        ) : null}

        {createPaymentMethodMutation.isError || deletePaymentMethodMutation.isError ? (
          <p
            role="alert"
            className="mb-4 rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-sm text-rose-200"
          >
            {t('taxonomies.paymentMethodError')}
          </p>
        ) : null}

        {paymentMethods.length === 0 ? (
          <p className="text-sm text-recura-slate-muted">{t('taxonomies.paymentMethodsEmpty')}</p>
        ) : (
          <ul className="divide-y divide-recura-surface-elevated rounded-xl border border-recura-surface-elevated bg-recura-navy/50">
            {paymentMethods.map((method) => (
              <li
                key={method.id}
                className="flex flex-wrap items-center justify-between gap-3 px-4 py-2.5 text-sm"
              >
                <div className="min-w-0">
                  <p className="truncate font-medium text-recura-white">{method.name}</p>
                  <p className="text-xs text-recura-slate-muted tabular-nums">
                    {t(`paymentMethodTypes.${method.type}`)}
                    {method.expiryMonth !== null && method.expiryYear !== null
                      ? ` · ${t('taxonomies.expiryValue', {
                          month: String(method.expiryMonth).padStart(2, '0'),
                          year: method.expiryYear,
                        })}`
                      : ''}
                  </p>
                </div>

                {confirmMethodId === method.id ? (
                  <div className="flex shrink-0 items-center gap-2">
                    <button
                      type="button"
                      disabled={deletePaymentMethodMutation.isPending}
                      onClick={() => {
                        deletePaymentMethodMutation.mutate(method.id, {
                          onSettled: () => setConfirmMethodId(null),
                        });
                      }}
                      className="rounded-md bg-rose-500/20 px-2.5 py-1 text-xs font-semibold text-rose-200 hover:bg-rose-500/30 disabled:opacity-60"
                    >
                      {t('taxonomies.confirmDelete')}
                    </button>
                    <button
                      type="button"
                      onClick={() => setConfirmMethodId(null)}
                      className="rounded-md px-2.5 py-1 text-xs font-medium text-recura-slate-muted hover:text-recura-white"
                    >
                      {t('taxonomies.cancelDelete')}
                    </button>
                  </div>
                ) : (
                  <button
                    type="button"
                    aria-label={t('taxonomies.deletePaymentMethodAria', { name: method.name })}
                    onClick={() => setConfirmMethodId(method.id)}
                    className="shrink-0 rounded-md px-2.5 py-1 text-xs font-medium text-recura-slate-muted transition-colors hover:bg-rose-950/40 hover:text-rose-200"
                  >
                    {t('taxonomies.delete')}
                  </button>
                )}
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}
