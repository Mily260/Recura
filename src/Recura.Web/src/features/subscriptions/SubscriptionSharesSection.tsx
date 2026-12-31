import { Plus, Trash2, Users } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import {
  useSubscriptionSharesQuery,
  useUpsertSubscriptionSharesMutation,
  type ShareSplitType,
  type SubscriptionShareInput,
} from '../../api/finance';
import { MaskedMoney } from '../../components/MaskedMoney';

export interface SubscriptionSharesSectionProps {
  subscriptionId: string;
  fullAmount: number;
  currency: string;
  privacyMode: boolean;
}

interface DraftShareRow {
  key: string;
  participantName: string;
  participantEmail: string;
  splitType: ShareSplitType;
  splitValue: string;
  isActive: boolean;
  linkedUserId: string | null;
}

const SPLIT_TYPES: ShareSplitType[] = ['Equal', 'FixedAmount', 'Percentage'];

function estimateOwnerShare(fullAmount: number, rows: DraftShareRow[]): number {
  const active = rows.filter((r) => r.isActive && r.participantName.trim().length > 0);
  if (active.length === 0 || !Number.isFinite(fullAmount) || fullAmount <= 0) {
    return Math.max(0, fullAmount || 0);
  }

  let nonEqual = 0;
  let equalCount = 0;
  for (const row of active) {
    const val = Number.parseFloat(row.splitValue) || 0;
    if (row.splitType === 'FixedAmount') {
      nonEqual += Math.max(0, val);
    } else if (row.splitType === 'Percentage') {
      nonEqual += (fullAmount * Math.min(100, Math.max(0, val))) / 100;
    } else {
      equalCount += 1;
    }
  }

  const remaining = Math.max(0, fullAmount - nonEqual);
  if (equalCount > 0) {
    const perEqual = Math.round((remaining / (equalCount + 1)) * 100) / 100;
    return Math.max(0, Math.round((remaining - perEqual * equalCount) * 100) / 100);
  }

  return Math.round(remaining * 100) / 100;
}

export function SubscriptionSharesSection({
  subscriptionId,
  fullAmount,
  currency,
  privacyMode,
}: SubscriptionSharesSectionProps) {
  const { t, i18n } = useTranslation();
  const sharesQuery = useSubscriptionSharesQuery(subscriptionId);
  const upsertMutation = useUpsertSubscriptionSharesMutation();

  const [rows, setRows] = useState<DraftShareRow[]>([]);
  const [initialized, setInitialized] = useState(false);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'error'; message: string } | null>(null);

  useEffect(() => {
    setInitialized(false);
    setFeedback(null);
  }, [subscriptionId]);

  useEffect(() => {
    if (!initialized && sharesQuery.data) {
      setRows(
        sharesQuery.data.shares.map((s) => ({
          key: s.id,
          participantName: s.participantName,
          participantEmail: s.participantEmail ?? '',
          splitType: s.splitType,
          splitValue: s.splitType === 'Equal' ? '' : String(s.splitValue),
          isActive: s.isActive,
          linkedUserId: s.linkedUserId,
        })),
      );
      setInitialized(true);
    }
  }, [initialized, sharesQuery.data]);

  const hiddenLabel = t('privacy.hiddenValue');
  const previewOwnerAmount = estimateOwnerShare(fullAmount, rows);

  const handleAddRow = () => {
    setFeedback(null);
    setInitialized(true);
    setRows((prev) => [
      ...prev,
      {
        key: `draft-${Date.now()}-${prev.length}`,
        participantName: '',
        participantEmail: '',
        splitType: 'Equal',
        splitValue: '',
        isActive: true,
        linkedUserId: null,
      },
    ]);
  };

  const handleRemoveRow = (key: string) => {
    setFeedback(null);
    setRows((prev) => prev.filter((row) => row.key !== key));
  };

  const updateRow = (key: string, patch: Partial<DraftShareRow>) => {
    setFeedback(null);
    setRows((prev) => prev.map((row) => (row.key === key ? { ...row, ...patch } : row)));
  };

  const handleSave = () => {
    setFeedback(null);
    const payload: SubscriptionShareInput[] = [];
    for (const row of rows) {
      const name = row.participantName.trim();
      if (!name) {
        setFeedback({ kind: 'error', message: t('shares.validation.nameRequired') });
        return;
      }

      let splitValue = 0;
      if (row.splitType !== 'Equal') {
        splitValue = Number.parseFloat(row.splitValue);
        if (!Number.isFinite(splitValue) || splitValue <= 0) {
          setFeedback({ kind: 'error', message: t('shares.validation.valuePositive') });
          return;
        }
        if (row.splitType === 'Percentage' && splitValue > 100) {
          setFeedback({ kind: 'error', message: t('shares.validation.percentRange') });
          return;
        }
      }

      payload.push({
        participantName: name,
        participantEmail: row.participantEmail.trim() || null,
        splitType: row.splitType,
        splitValue,
        isActive: row.isActive,
      });
    }

    upsertMutation.mutate(
      { subscriptionId, shares: payload },
      {
        onSuccess: (saved) => {
          setRows(
            saved.shares.map((s) => ({
              key: s.id,
              participantName: s.participantName,
              participantEmail: s.participantEmail ?? '',
              splitType: s.splitType,
              splitValue: s.splitType === 'Equal' ? '' : String(s.splitValue),
              isActive: s.isActive,
              linkedUserId: s.linkedUserId,
            })),
          );
          setFeedback({ kind: 'ok', message: t('shares.saved') });
        },
        onError: (err) => {
          const msg =
            err instanceof ApiError && err.errors?.shares?.[0]
              ? err.errors.shares[0]
              : err instanceof ApiError && err.detail
                ? err.detail
                : t('shares.saveError');
          setFeedback({ kind: 'error', message: msg });
        },
      },
    );
  };

  return (
    <section
      aria-labelledby="sub-shares-title"
      className="space-y-4 border-t border-[var(--ui-border)] pt-5"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <Users
            size={14}
            strokeWidth={1.5}
            aria-hidden="true"
            className="text-[var(--ui-accent)]"
          />
          <h3
            id="sub-shares-title"
            className="text-xs font-medium tracking-wide text-[var(--ui-text-muted)] uppercase"
          >
            {t('shares.title')}
          </h3>
        </div>

        <button
          type="button"
          disabled={sharesQuery.isLoading && !initialized}
          onClick={handleAddRow}
          className="ui-btn-secondary min-h-8 px-2.5 text-xs"
        >
          <Plus size={13} strokeWidth={1.75} aria-hidden="true" />
          <span>{t('shares.addParticipant')}</span>
        </button>
      </div>

      <p className="text-xs text-[var(--ui-text-muted)]">{t('shares.subtitle')}</p>

      {sharesQuery.isLoading && !initialized ? (
        <div aria-busy="true" className="h-10 w-full rounded bg-[var(--ui-raised)]" />
      ) : (
        <div className="space-y-3">
          {rows.length === 0 ? (
            <p className="text-xs text-[var(--ui-text-muted)]">{t('shares.empty')}</p>
          ) : (
            <div className="space-y-2.5">
              {rows.map((row, idx) => (
                <div
                  key={row.key}
                  className="space-y-2 rounded-lg border border-[var(--ui-border)] bg-[var(--ui-surface-low)] p-3"
                >
                  <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                    <div className="min-w-0">
                      <label
                        htmlFor={`share-name-${idx}`}
                        className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
                      >
                        {t('shares.fields.name')}
                      </label>
                      <input
                        id={`share-name-${idx}`}
                        type="text"
                        maxLength={100}
                        value={row.participantName}
                        onChange={(e) => updateRow(row.key, { participantName: e.target.value })}
                        placeholder={t('shares.fields.namePlaceholder')}
                        className="ui-input text-xs"
                      />
                    </div>

                    <div className="min-w-0">
                      <label
                        htmlFor={`share-email-${idx}`}
                        className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
                      >
                        {t('shares.fields.email')}
                      </label>
                      <input
                        id={`share-email-${idx}`}
                        type="email"
                        maxLength={255}
                        value={row.participantEmail}
                        onChange={(e) => updateRow(row.key, { participantEmail: e.target.value })}
                        placeholder={t('shares.fields.emailPlaceholder')}
                        className="ui-input text-xs"
                      />
                    </div>
                  </div>

                  <div className="flex flex-wrap items-end justify-between gap-2">
                    <div className="flex flex-wrap items-end gap-2">
                      <div>
                        <label
                          htmlFor={`share-type-${idx}`}
                          className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
                        >
                          {t('shares.fields.splitType')}
                        </label>
                        <select
                          id={`share-type-${idx}`}
                          value={row.splitType}
                          onChange={(e) =>
                            updateRow(row.key, {
                              splitType: e.target.value as ShareSplitType,
                              splitValue: e.target.value === 'Equal' ? '' : row.splitValue,
                            })
                          }
                          className="ui-input text-xs"
                        >
                          {SPLIT_TYPES.map((type) => (
                            <option key={type} value={type}>
                              {t(`shares.splitTypes.${type}`)}
                            </option>
                          ))}
                        </select>
                      </div>

                      {row.splitType !== 'Equal' ? (
                        <div className="w-28">
                          <label
                            htmlFor={`share-val-${idx}`}
                            className="mb-1 block text-[11px] font-medium text-[var(--ui-text-secondary)]"
                          >
                            {row.splitType === 'Percentage'
                              ? t('shares.fields.percent')
                              : t('shares.fields.fixedAmount', { currency })}
                          </label>
                          <input
                            id={`share-val-${idx}`}
                            type="number"
                            step="0.01"
                            min="0.01"
                            max={row.splitType === 'Percentage' ? '100' : undefined}
                            inputMode="decimal"
                            value={row.splitValue}
                            onChange={(e) => updateRow(row.key, { splitValue: e.target.value })}
                            className="ui-input text-xs tabular-nums"
                          />
                        </div>
                      ) : null}

                      {row.linkedUserId ? (
                        <span className="inline-flex items-center rounded-full bg-[var(--ui-accent-soft)] px-2 py-0.5 text-[11px] font-medium text-[var(--ui-accent-soft-text)]">
                          {t('shares.linkedAccount')}
                        </span>
                      ) : null}
                    </div>

                    <button
                      type="button"
                      onClick={() => handleRemoveRow(row.key)}
                      aria-label={t('shares.removeAria', {
                        name: row.participantName || `#${idx + 1}`,
                      })}
                      className="ui-btn-ghost min-h-8 px-2 text-xs text-[var(--ui-danger)]"
                    >
                      <Trash2 size={13} strokeWidth={1.5} aria-hidden="true" />
                      <span>{t('shares.remove')}</span>
                    </button>
                  </div>
                </div>
              ))}
            </div>
          )}

          <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-[var(--ui-border)] bg-[var(--ui-surface)] px-3.5 py-2.5 text-xs">
            <span className="text-[var(--ui-text-secondary)]">
              {t('shares.yourSharePreview')}:{' '}
              <strong className="font-medium text-[var(--ui-text)]">
                <MaskedMoney
                  amount={previewOwnerAmount}
                  currency={currency}
                  locale={i18n.language}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                />
              </strong>{' '}
              <span className="text-[var(--ui-text-muted)]">
                ({t('shares.outOf')}{' '}
                <MaskedMoney
                  amount={fullAmount}
                  currency={currency}
                  locale={i18n.language}
                  privacyMode={privacyMode}
                  hiddenLabel={hiddenLabel}
                />
                )
              </span>
            </span>

            <button
              type="button"
              disabled={upsertMutation.isPending}
              onClick={handleSave}
              className="ui-btn-secondary min-h-8 px-3 text-xs"
            >
              {upsertMutation.isPending ? t('shares.saving') : t('shares.save')}
            </button>
          </div>

          {feedback ? (
            <p
              role={feedback.kind === 'error' ? 'alert' : 'status'}
              className={
                feedback.kind === 'error'
                  ? 'ui-alert-error px-3 py-2 text-xs'
                  : 'ui-alert-success px-3 py-2 text-xs'
              }
            >
              {feedback.message}
            </p>
          ) : null}
        </div>
      )}
    </section>
  );
}
