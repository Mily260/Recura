import { Check, Pencil, Plus, X } from 'lucide-react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import {
  useCreateManualPaymentMutation,
  useDeleteManualPaymentMutation,
  usePaymentRecordsQuery,
  useUpdatePaymentRecordMutation,
  useUpdateSettlementMutation,
  type PaymentRecord,
} from '../../api/finance';
import { useSubscriptionPriceHistoryQuery } from '../../api/priceHistory';
import { ConfirmDeleteButton } from '../../components/ConfirmDeleteButton';
import { MaskedMoney } from '../../components/MaskedMoney';
import { PriceChangeBadge } from '../../components/PriceChangeBadge';
import {
  formatDateOnly,
  formatMoney,
  formatShortDate,
  getTodayDateInTimeZone,
} from '../../utils/formatMoney';

export interface SubscriptionPriceHistorySectionProps {
  subscriptionId: string;
  privacyMode: boolean;
  userTimezone?: string;
  subscriptionCurrency?: string;
  baseCurrency?: string;
  defaultAmount?: number;
}

const CHART_W = 320;
const CHART_H = 88;
const PAD_X = 10;
const PAD_Y = 12;

export function SubscriptionPriceHistorySection({
  subscriptionId,
  privacyMode,
  userTimezone,
  subscriptionCurrency = 'PLN',
  baseCurrency = 'PLN',
  defaultAmount,
}: SubscriptionPriceHistorySectionProps) {
  const { t, i18n } = useTranslation();
  const query = useSubscriptionPriceHistoryQuery(subscriptionId);
  const recordsQuery = usePaymentRecordsQuery(subscriptionId);
  const createManualMutation = useCreateManualPaymentMutation();
  const updatePaymentMutation = useUpdatePaymentRecordMutation();
  const deleteManualMutation = useDeleteManualPaymentMutation();
  const updateSettlementMutation = useUpdateSettlementMutation();

  const [addOpen, setAddOpen] = useState(false);
  const [newDate, setNewDate] = useState(() => getTodayDateInTimeZone(userTimezone));
  const [newAmountOrig, setNewAmountOrig] = useState(
    defaultAmount !== undefined ? String(defaultAmount) : '',
  );
  const [newAmountBase, setNewAmountBase] = useState('');
  const [newNotes, setNewNotes] = useState('');
  const [addError, setAddError] = useState<string | null>(null);

  const [editingId, setEditingId] = useState<string | null>(null);
  const [editAmountOrig, setEditAmountOrig] = useState('');
  const [editAmountBase, setEditAmountBase] = useState('');
  const [editIsRefunded, setEditIsRefunded] = useState(false);
  const [editRefundedAmount, setEditRefundedAmount] = useState('');
  const [editNotes, setEditNotes] = useState('');
  const [editError, setEditError] = useState<string | null>(null);
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);

  const hiddenLabel = t('privacy.hiddenValue');

  if (query.isLoading) {
    return (
      <section aria-busy="true" className="border-t border-[var(--ui-border)] pt-5">
        <div className="h-4 w-32 rounded bg-[var(--ui-raised)]" />
      </section>
    );
  }

  if (query.isError || !query.data) {
    return null;
  }

  const history = query.data;
  const points = history.points;
  const records = Array.isArray(recordsQuery.data) ? recordsQuery.data : [];

  const amounts = points.map((p) => p.amountOriginal);
  const minVal = amounts.length > 0 ? Math.min(...amounts) : 0;
  const maxVal = amounts.length > 0 ? Math.max(...amounts) : 0;
  const span = maxVal - minVal;

  const coords = points.map((point, index) => {
    const x =
      points.length > 1
        ? PAD_X + (index / (points.length - 1)) * (CHART_W - PAD_X * 2)
        : CHART_W / 2;
    const normalizedY = span > 0 ? (point.amountOriginal - minVal) / span : 0.5;
    const y = CHART_H - PAD_Y - normalizedY * (CHART_H - PAD_Y * 2);
    return { x, y, point };
  });

  const polylinePoints = coords.map((c) => `${c.x.toFixed(1)},${c.y.toFixed(1)}`).join(' ');
  const chartCurrency = points.length > 0 ? points[points.length - 1].currencyOriginal : '';
  const isForeign =
    subscriptionCurrency.toUpperCase() !== (history.baseCurrency || baseCurrency).toUpperCase();

  const startEdit = (record: PaymentRecord) => {
    setEditingId(record.id);
    setEditAmountOrig(String(record.amountOriginal));
    setEditAmountBase(String(record.amountBase));
    setEditIsRefunded(record.isRefunded);
    setEditRefundedAmount(
      record.refundedAmountBase !== null && record.refundedAmountBase !== undefined
        ? String(record.refundedAmountBase)
        : '',
    );
    setEditNotes(record.notes ?? '');
    setEditError(null);
  };

  const handleAddManual = () => {
    setAddError(null);
    const parsedOrig = Number.parseFloat(newAmountOrig);
    if (!newDate || !Number.isFinite(parsedOrig) || parsedOrig < 0) {
      setAddError(t('paymentHistory.validation.invalidAmount'));
      return;
    }

    const parsedBase = newAmountBase.trim() !== '' ? Number.parseFloat(newAmountBase) : null;
    if (parsedBase !== null && (!Number.isFinite(parsedBase) || parsedBase < 0)) {
      setAddError(t('paymentHistory.validation.invalidAmount'));
      return;
    }

    createManualMutation.mutate(
      {
        subscriptionId,
        billingDate: newDate,
        amountOriginal: parsedOrig,
        currencyOriginal: subscriptionCurrency.toUpperCase(),
        amountBase: parsedBase,
        notes: newNotes.trim() || null,
      },
      {
        onSuccess: () => {
          setAddOpen(false);
          setNewAmountBase('');
          setNewNotes('');
          setAddError(null);
        },
        onError: (err) => {
          setAddError(
            err instanceof ApiError && err.detail ? err.detail : t('paymentHistory.addError'),
          );
        },
      },
    );
  };

  const handleSaveEdit = (record: PaymentRecord) => {
    setEditError(null);
    const parsedOrig = Number.parseFloat(editAmountOrig);
    const parsedBase = Number.parseFloat(editAmountBase);
    if (
      !Number.isFinite(parsedOrig) ||
      parsedOrig < 0 ||
      !Number.isFinite(parsedBase) ||
      parsedBase < 0
    ) {
      setEditError(t('paymentHistory.validation.invalidAmount'));
      return;
    }

    let parsedRefund: number | null = null;
    if (editIsRefunded && editRefundedAmount.trim() !== '') {
      parsedRefund = Number.parseFloat(editRefundedAmount);
      if (!Number.isFinite(parsedRefund) || parsedRefund <= 0 || parsedRefund > parsedBase) {
        setEditError(t('paymentHistory.validation.invalidRefund'));
        return;
      }
    }

    updatePaymentMutation.mutate(
      {
        id: record.id,
        subscriptionId,
        payload: {
          amountOriginal: parsedOrig,
          amountBase: parsedBase,
          isRefunded: editIsRefunded,
          refundedAmountBase: editIsRefunded ? parsedRefund : null,
          notes: editNotes.trim() || null,
        },
      },
      {
        onSuccess: () => {
          setEditingId(null);
          setEditError(null);
        },
        onError: (err) => {
          setEditError(
            err instanceof ApiError && err.detail ? err.detail : t('paymentHistory.updateError'),
          );
        },
      },
    );
  };

  return (
    <section
      aria-labelledby="sub-price-history-title"
      className="space-y-4 border-t border-[var(--ui-border)] pt-5"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <h3
            id="sub-price-history-title"
            className="text-xs font-medium tracking-wide text-[var(--ui-text-muted)] uppercase"
          >
            {t('priceHistory.title')}
          </h3>
          {history.latestChange ? (
            <PriceChangeBadge change={history.latestChange} privacyMode={privacyMode} />
          ) : null}
        </div>

        <button
          type="button"
          onClick={() => {
            setAddOpen((prev) => !prev);
            setAddError(null);
          }}
          className="ui-btn-secondary min-h-8 px-2.5 text-xs"
        >
          {addOpen ? (
            <X size={13} strokeWidth={1.75} aria-hidden="true" />
          ) : (
            <Plus size={13} strokeWidth={1.75} aria-hidden="true" />
          )}
          <span>{addOpen ? t('paymentHistory.cancelAdd') : t('paymentHistory.addPayment')}</span>
        </button>
      </div>

      {addOpen ? (
        <div className="space-y-3 rounded-lg border border-[var(--ui-border)] bg-[var(--ui-surface-low)] p-3.5">
          <p className="text-xs font-medium text-[var(--ui-text)]">
            {t('paymentHistory.addTitle')}
          </p>
          <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
            <div>
              <label
                htmlFor="manual-pay-date"
                className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
              >
                {t('paymentHistory.fields.billingDate')}
              </label>
              <input
                id="manual-pay-date"
                type="date"
                value={newDate}
                onChange={(e) => setNewDate(e.target.value)}
                className="ui-input text-xs tabular-nums"
              />
            </div>

            <div>
              <label
                htmlFor="manual-pay-orig"
                className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
              >
                {t('paymentHistory.fields.amountOriginal', {
                  currency: subscriptionCurrency.toUpperCase(),
                })}
              </label>
              <input
                id="manual-pay-orig"
                type="number"
                step="0.01"
                min="0"
                inputMode="decimal"
                value={newAmountOrig}
                onChange={(e) => setNewAmountOrig(e.target.value)}
                className="ui-input text-xs tabular-nums"
              />
            </div>

            {isForeign ? (
              <div>
                <label
                  htmlFor="manual-pay-base"
                  className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
                >
                  {t('paymentHistory.fields.amountBaseOptional', {
                    currency: history.baseCurrency,
                  })}
                </label>
                <input
                  id="manual-pay-base"
                  type="number"
                  step="0.01"
                  min="0"
                  inputMode="decimal"
                  value={newAmountBase}
                  onChange={(e) => setNewAmountBase(e.target.value)}
                  placeholder={t('paymentHistory.fields.autoRatePlaceholder')}
                  className="ui-input text-xs tabular-nums"
                />
              </div>
            ) : null}

            <div className={isForeign ? '' : 'sm:col-span-2'}>
              <label
                htmlFor="manual-pay-notes"
                className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
              >
                {t('paymentHistory.fields.notes')}
              </label>
              <input
                id="manual-pay-notes"
                type="text"
                maxLength={500}
                value={newNotes}
                onChange={(e) => setNewNotes(e.target.value)}
                placeholder={t('paymentHistory.fields.notesPlaceholder')}
                className="ui-input text-xs"
              />
            </div>
          </div>

          {addError ? (
            <p role="alert" className="text-xs text-[var(--ui-danger)]">
              {addError}
            </p>
          ) : null}

          <div className="flex justify-end gap-2">
            <button
              type="button"
              onClick={() => setAddOpen(false)}
              className="ui-btn-ghost min-h-8 px-2.5 text-xs"
            >
              {t('subscriptionModal.cancel')}
            </button>
            <button
              type="button"
              disabled={createManualMutation.isPending}
              onClick={handleAddManual}
              className="ui-btn-primary min-h-8 px-3 text-xs"
            >
              {createManualMutation.isPending
                ? t('paymentHistory.saving')
                : t('paymentHistory.saveManual')}
            </button>
          </div>
        </div>
      ) : null}

      <div className="flex flex-wrap items-baseline justify-between gap-3 rounded-lg border border-[var(--ui-border)] bg-[var(--ui-surface-low)] px-3.5 py-2.5">
        <div>
          <p className="text-xs text-[var(--ui-text-muted)]">{t('priceHistory.lifetimeSpend')}</p>
          <p className="mt-0.5 text-base font-medium text-[var(--ui-text)]">
            <MaskedMoney
              amount={history.lifetimeSpendBase}
              currency={history.baseCurrency}
              locale={i18n.language}
              privacyMode={privacyMode}
              hiddenLabel={hiddenLabel}
            />
          </p>
        </div>
        <p className="text-xs text-[var(--ui-text-muted)] tabular-nums">
          {t('priceHistory.paymentsCount', { count: history.paymentCount })}
        </p>
      </div>

      {history.skippedOtherBaseCurrencyCount > 0 ? (
        <p className="text-xs text-[var(--ui-text-muted)]">
          {t('priceHistory.skippedOtherBase', { count: history.skippedOtherBaseCurrencyCount })}
        </p>
      ) : null}

      {points.length === 0 ? (
        <p className="text-xs text-[var(--ui-text-muted)]">{t('priceHistory.empty')}</p>
      ) : points.length === 1 ? (
        <p className="text-xs text-[var(--ui-text-secondary)]">
          {formatDateOnly(points[0].billingDate, i18n.language)}
          {' · '}
          <MaskedMoney
            amount={points[0].amountOriginal}
            currency={points[0].currencyOriginal}
            locale={i18n.language}
            privacyMode={privacyMode}
            hiddenLabel={hiddenLabel}
            className="font-medium text-[var(--ui-text)]"
          />
        </p>
      ) : privacyMode ? (
        <p className="text-xs text-[var(--ui-text-muted)]">{t('priceHistory.chartHidden')}</p>
      ) : (
        <div className="space-y-1.5">
          <div className="flex items-center justify-between text-[11px] text-[var(--ui-text-muted)] tabular-nums">
            <span>
              {t('priceHistory.rangeMin', {
                value: formatMoney(minVal, chartCurrency, i18n.language),
              })}
            </span>
            <span>
              {t('priceHistory.rangeMax', {
                value: formatMoney(maxVal, chartCurrency, i18n.language),
              })}
            </span>
          </div>
          <svg
            viewBox={`0 0 ${CHART_W} ${CHART_H}`}
            role="img"
            aria-label={t('priceHistory.chartAria', { count: points.length })}
            className="h-24 w-full rounded-md border border-[var(--ui-border)] bg-[var(--ui-surface)]"
          >
            <polyline
              fill="none"
              stroke="var(--ui-accent)"
              strokeWidth="2"
              strokeLinecap="round"
              strokeLinejoin="round"
              points={polylinePoints}
            />
            {coords.map(({ x, y, point }, idx) => (
              <circle
                key={`${point.billingDate}-${idx}`}
                cx={x}
                cy={y}
                r="3.2"
                fill="var(--ui-surface)"
                stroke="var(--ui-accent)"
                strokeWidth="2"
              >
                <title>
                  {`${formatDateOnly(point.billingDate, i18n.language)}: ${formatMoney(point.amountOriginal, point.currencyOriginal, i18n.language)}`}
                </title>
              </circle>
            ))}
          </svg>
          <div className="flex items-center justify-between text-[11px] text-[var(--ui-text-muted)] tabular-nums">
            <span>{formatShortDate(points[0].billingDate, i18n.language)}</span>
            <span>{formatShortDate(points[points.length - 1].billingDate, i18n.language)}</span>
          </div>
        </div>
      )}

      {records.length > 0 ? (
        <ul className="ui-ledger-list text-xs">
          {records.map((rec) => {
            const isEditingRec = editingId === rec.id;
            const showBaseDiff =
              rec.currencyOriginal.toUpperCase() !== rec.currencyBase.toUpperCase() ||
              rec.isManualOverride;

            return (
              <li key={rec.id} className="space-y-2 py-2.5">
                <div className="flex flex-wrap items-start justify-between gap-2">
                  <div className="min-w-0 flex-1 space-y-0.5">
                    <div className="flex flex-wrap items-center gap-1.5">
                      <span className="font-medium text-[var(--ui-text)] tabular-nums">
                        {formatDateOnly(rec.billingDate, i18n.language)}
                      </span>
                      {rec.isManualEntry ? (
                        <span className="rounded bg-[var(--ui-raised)] px-1.5 py-0.5 text-[10px] font-medium text-[var(--ui-text-secondary)]">
                          {t('paymentHistory.badges.manual')}
                        </span>
                      ) : null}
                      {rec.isManualOverride ? (
                        <span className="rounded bg-[var(--ui-accent-soft)] px-1.5 py-0.5 text-[10px] font-medium text-[var(--ui-accent-soft-text)]">
                          {t('paymentHistory.badges.overridden')}
                        </span>
                      ) : null}
                      {rec.isRefunded ? (
                        <span className="rounded bg-[var(--ui-warning-bg)] px-1.5 py-0.5 text-[10px] font-medium text-[var(--ui-warning-text)]">
                          {t('paymentHistory.badges.refunded')}
                        </span>
                      ) : null}
                    </div>

                    <div className="flex flex-wrap items-baseline gap-2 text-[var(--ui-text-secondary)] tabular-nums">
                      <span
                        className={
                          rec.isRefunded
                            ? 'line-through opacity-65'
                            : 'font-medium text-[var(--ui-text)]'
                        }
                      >
                        <MaskedMoney
                          amount={rec.amountOriginal}
                          currency={rec.currencyOriginal}
                          locale={i18n.language}
                          privacyMode={privacyMode}
                          hiddenLabel={hiddenLabel}
                        />
                      </span>
                      {showBaseDiff ? (
                        <span className="text-[11px] text-[var(--ui-text-muted)]">
                          (
                          <MaskedMoney
                            amount={rec.amountBase}
                            currency={rec.currencyBase}
                            locale={i18n.language}
                            privacyMode={privacyMode}
                            hiddenLabel={hiddenLabel}
                          />
                          )
                        </span>
                      ) : null}
                      {rec.isRefunded ? (
                        <span className="font-medium text-[var(--ui-text)]">
                          {t('paymentHistory.netLabel')}{' '}
                          <MaskedMoney
                            amount={rec.netAmountBase}
                            currency={rec.currencyBase}
                            locale={i18n.language}
                            privacyMode={privacyMode}
                            hiddenLabel={hiddenLabel}
                          />
                        </span>
                      ) : null}
                    </div>

                    {rec.notes ? (
                      <p className="text-[11px] text-[var(--ui-text-muted)]">{rec.notes}</p>
                    ) : null}

                    {rec.settlements && rec.settlements.length > 0 ? (
                      <div className="flex flex-wrap gap-1.5 pt-1">
                        {rec.settlements.map((st) => (
                          <button
                            key={st.id}
                            type="button"
                            disabled={updateSettlementMutation.isPending}
                            onClick={() =>
                              updateSettlementMutation.mutate({ id: st.id, isPaid: !st.isPaid })
                            }
                            className={`inline-flex items-center gap-1 rounded-full border px-2 py-0.5 text-[11px] transition-colors ${
                              st.isPaid
                                ? 'border-[var(--ui-accent)]/40 bg-[var(--ui-accent-soft)] text-[var(--ui-accent-soft-text)]'
                                : 'border-[var(--ui-border-strong)] bg-[var(--ui-surface)] text-[var(--ui-text-secondary)] hover:bg-[var(--ui-raised)]'
                            }`}
                          >
                            {st.isPaid ? (
                              <Check size={10} strokeWidth={2.5} aria-hidden="true" />
                            ) : null}
                            <span>{st.participantName}</span>
                            <span className="tabular-nums">
                              <MaskedMoney
                                amount={st.amountBase}
                                currency={st.currencyBase}
                                locale={i18n.language}
                                privacyMode={privacyMode}
                                hiddenLabel={hiddenLabel}
                              />
                            </span>
                          </button>
                        ))}
                      </div>
                    ) : null}
                  </div>

                  <div className="flex shrink-0 items-center gap-1">
                    <button
                      type="button"
                      onClick={() => (isEditingRec ? setEditingId(null) : startEdit(rec))}
                      aria-label={t('paymentHistory.editAria', {
                        date: formatDateOnly(rec.billingDate, i18n.language),
                      })}
                      className="ui-btn-ghost min-h-7 px-2 text-[11px]"
                    >
                      <Pencil size={12} strokeWidth={1.5} aria-hidden="true" />
                      <span>{t('dashboard.subscriptions.edit')}</span>
                    </button>

                    {rec.isManualEntry ? (
                      <ConfirmDeleteButton
                        itemName={formatDateOnly(rec.billingDate, i18n.language)}
                        deleteLabel={t('dashboard.subscriptions.delete')}
                        deleteAriaLabel={t('paymentHistory.deleteAria', {
                          date: formatDateOnly(rec.billingDate, i18n.language),
                        })}
                        confirmLabel={t('dashboard.subscriptions.confirmDelete')}
                        confirmAriaLabel={t('paymentHistory.deleteAria', {
                          date: formatDateOnly(rec.billingDate, i18n.language),
                        })}
                        cancelLabel={t('dashboard.subscriptions.cancelDelete')}
                        isConfirming={confirmDeleteId === rec.id}
                        isPending={deleteManualMutation.isPending && confirmDeleteId === rec.id}
                        onStartConfirm={() => setConfirmDeleteId(rec.id)}
                        onCancel={() => setConfirmDeleteId(null)}
                        onConfirm={() => {
                          deleteManualMutation.mutate(
                            { id: rec.id, subscriptionId },
                            { onSuccess: () => setConfirmDeleteId(null) },
                          );
                        }}
                      />
                    ) : null}
                  </div>
                </div>

                {isEditingRec ? (
                  <div className="space-y-2.5 rounded-lg border border-[var(--ui-border)] bg-[var(--ui-surface-low)] p-3">
                    <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                      <div>
                        <label
                          htmlFor={`edit-pay-orig-${rec.id}`}
                          className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
                        >
                          {t('paymentHistory.fields.amountOriginal', {
                            currency: rec.currencyOriginal,
                          })}
                        </label>
                        <input
                          id={`edit-pay-orig-${rec.id}`}
                          type="number"
                          step="0.01"
                          min="0"
                          inputMode="decimal"
                          value={editAmountOrig}
                          onChange={(e) => setEditAmountOrig(e.target.value)}
                          className="ui-input text-xs tabular-nums"
                        />
                      </div>

                      <div>
                        <label
                          htmlFor={`edit-pay-base-${rec.id}`}
                          className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
                        >
                          {t('paymentHistory.fields.amountBaseActual', {
                            currency: rec.currencyBase,
                          })}
                        </label>
                        <input
                          id={`edit-pay-base-${rec.id}`}
                          type="number"
                          step="0.01"
                          min="0"
                          inputMode="decimal"
                          value={editAmountBase}
                          onChange={(e) => setEditAmountBase(e.target.value)}
                          className="ui-input text-xs tabular-nums"
                        />
                      </div>
                    </div>

                    <div className="flex flex-wrap items-center gap-4">
                      <label className="inline-flex cursor-pointer items-center gap-2 text-xs text-[var(--ui-text)]">
                        <input
                          type="checkbox"
                          checked={editIsRefunded}
                          onChange={(e) => setEditIsRefunded(e.target.checked)}
                          className="h-4 w-4 rounded border-[var(--ui-border-strong)]"
                        />
                        <span>{t('paymentHistory.fields.isRefunded')}</span>
                      </label>

                      {editIsRefunded ? (
                        <div className="min-w-40 flex-1">
                          <label
                            htmlFor={`edit-pay-refund-${rec.id}`}
                            className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
                          >
                            {t('paymentHistory.fields.partialRefundOptional', {
                              currency: rec.currencyBase,
                            })}
                          </label>
                          <input
                            id={`edit-pay-refund-${rec.id}`}
                            type="number"
                            step="0.01"
                            min="0.01"
                            inputMode="decimal"
                            value={editRefundedAmount}
                            onChange={(e) => setEditRefundedAmount(e.target.value)}
                            placeholder={t('paymentHistory.fields.fullRefundPlaceholder')}
                            className="ui-input text-xs tabular-nums"
                          />
                        </div>
                      ) : null}
                    </div>

                    <div>
                      <label
                        htmlFor={`edit-pay-notes-${rec.id}`}
                        className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
                      >
                        {t('paymentHistory.fields.notes')}
                      </label>
                      <input
                        id={`edit-pay-notes-${rec.id}`}
                        type="text"
                        maxLength={500}
                        value={editNotes}
                        onChange={(e) => setEditNotes(e.target.value)}
                        className="ui-input text-xs"
                      />
                    </div>

                    {editError ? (
                      <p role="alert" className="text-xs text-[var(--ui-danger)]">
                        {editError}
                      </p>
                    ) : null}

                    <div className="flex justify-end gap-2">
                      <button
                        type="button"
                        onClick={() => setEditingId(null)}
                        className="ui-btn-ghost min-h-8 px-2.5 text-xs"
                      >
                        {t('subscriptionModal.cancel')}
                      </button>
                      <button
                        type="button"
                        disabled={updatePaymentMutation.isPending}
                        onClick={() => handleSaveEdit(rec)}
                        className="ui-btn-primary min-h-8 px-3 text-xs"
                      >
                        {updatePaymentMutation.isPending
                          ? t('paymentHistory.saving')
                          : t('paymentHistory.saveOverride')}
                      </button>
                    </div>
                  </div>
                ) : null}
              </li>
            );
          })}
        </ul>
      ) : null}
    </section>
  );
}
