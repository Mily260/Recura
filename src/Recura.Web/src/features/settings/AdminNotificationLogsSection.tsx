import { Play, Search, Trash2 } from 'lucide-react';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  useAdminNotificationLogsQuery,
  useAdminPurgeFailedNotificationLogsMutation,
  useAdminTriggerWorkerMutation,
  type AdminNotificationLogsQueryParams,
} from '../../api/admin';
import { ApiError } from '../../api/client';
import type { NotificationChannelType } from '../../api/notifications';
import { useDebouncedValue } from '../../hooks/useDebouncedValue';
import { AdminConfirmDialog } from './AdminConfirmDialog';

const PAGE_SIZE = 25;

export interface AdminNotificationLogsSectionProps {
  enabled: boolean;
  timezone?: string;
}

export function AdminNotificationLogsSection({
  enabled,
  timezone,
}: AdminNotificationLogsSectionProps) {
  const { t, i18n } = useTranslation();

  const [statusFilter, setStatusFilter] =
    useState<AdminNotificationLogsQueryParams['status']>('Failed');
  const [channelFilter, setChannelFilter] = useState<'' | NotificationChannelType>('');
  const [searchInput, setSearchInput] = useState('');
  const debouncedSearch = useDebouncedValue(searchInput, 250);
  const [page, setPage] = useState(1);
  const [purgeDialogOpen, setPurgeDialogOpen] = useState(false);
  const [feedback, setFeedback] = useState<{ kind: 'success' | 'error'; message: string } | null>(
    null,
  );

  const logsQuery = useAdminNotificationLogsQuery(
    {
      status: statusFilter,
      channel: channelFilter,
      search: debouncedSearch,
      page,
      pageSize: PAGE_SIZE,
    },
    enabled,
  );

  const triggerWorkerMutation = useAdminTriggerWorkerMutation();
  const purgeMutation = useAdminPurgeFailedNotificationLogsMutation();

  const dateTimeFormatter = useMemo(() => {
    try {
      return new Intl.DateTimeFormat(i18n.language, {
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
        timeZone: timezone || undefined,
      });
    } catch {
      return new Intl.DateTimeFormat(i18n.language, {
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
      });
    }
  }, [i18n.language, timezone]);

  const totalCount = logsQuery.data?.totalCount ?? 0;
  const failedCount = logsQuery.data?.failedCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));
  const items = logsQuery.data?.items ?? [];

  const handleRunNotificationWorker = () => {
    setFeedback(null);
    triggerWorkerMutation.mutate('notification', {
      onSuccess: (run) => {
        if (run.status === 'Failed') {
          setFeedback({
            kind: 'error',
            message: t('admin.workers.runFailed', {
              name: t('admin.workers.names.notification'),
              error: run.errorMessage ?? t('admin.workers.unknownError'),
            }),
          });
        } else {
          setFeedback({
            kind: 'success',
            message: t('admin.logs.workerTriggered', {
              sent: run.summary?.sentCount ?? 0,
              failed: run.summary?.failedCount ?? 0,
            }),
          });
        }
      },
      onError: (err) => {
        setFeedback({
          kind: 'error',
          message:
            err instanceof ApiError && err.detail ? err.detail : t('admin.workers.triggerError'),
        });
      },
    });
  };

  const handleConfirmPurge = () => {
    setFeedback(null);
    purgeMutation.mutate(30, {
      onSuccess: (result) => {
        setPurgeDialogOpen(false);
        setPage(1);
        setFeedback({
          kind: 'success',
          message: t('admin.logs.purgedSuccess', {
            count: result.deletedCount,
            days: result.olderThanDays,
          }),
        });
      },
      onError: (err) => {
        setPurgeDialogOpen(false);
        setFeedback({
          kind: 'error',
          message: err instanceof ApiError && err.detail ? err.detail : t('admin.logs.purgeError'),
        });
      },
    });
  };

  return (
    <section aria-labelledby="admin-logs-heading" className="space-y-6">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="space-y-1">
          <div className="flex flex-wrap items-center gap-2">
            <h2 id="admin-logs-heading" className="text-lg font-medium text-[var(--ui-text)]">
              {t('admin.logs.title')}
            </h2>
            {failedCount > 0 ? (
              <span className="tabular-nums inline-flex items-center rounded-full bg-[var(--ui-danger-bg)] px-2.5 py-0.5 text-xs font-medium text-[var(--ui-danger-text)]">
                {t('admin.logs.failedBadge', { count: failedCount })}
              </span>
            ) : null}
          </div>
          <p className="text-sm text-[var(--ui-text-secondary)]">{t('admin.logs.subtitle')}</p>
        </div>

        <div className="flex flex-wrap gap-2">
          <button
            type="button"
            disabled={triggerWorkerMutation.isPending}
            onClick={handleRunNotificationWorker}
            className="ui-btn-secondary text-xs"
          >
            <Play size={14} strokeWidth={1.5} aria-hidden="true" />
            <span>
              {triggerWorkerMutation.isPending
                ? t('admin.workers.runningNow')
                : t('admin.logs.runWorkerButton')}
            </span>
          </button>
          <button
            type="button"
            onClick={() => setPurgeDialogOpen(true)}
            className="ui-btn-ghost text-xs text-[var(--ui-danger)] hover:bg-[var(--ui-danger-bg)] hover:text-[var(--ui-danger-text)]"
          >
            <Trash2 size={14} strokeWidth={1.5} aria-hidden="true" />
            <span>{t('admin.logs.purgeButton')}</span>
          </button>
        </div>
      </div>

      {feedback ? (
        <div
          role={feedback.kind === 'error' ? 'alert' : 'status'}
          className={`px-4 py-3 text-sm ${
            feedback.kind === 'error' ? 'ui-alert-error' : 'ui-alert-success'
          }`}
        >
          {feedback.message}
        </div>
      ) : null}

      <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
        <div>
          <label
            htmlFor="admin-logs-status"
            className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
          >
            {t('admin.logs.filters.statusLabel')}
          </label>
          <select
            id="admin-logs-status"
            value={statusFilter}
            onChange={(event) => {
              setStatusFilter(event.target.value as AdminNotificationLogsQueryParams['status']);
              setPage(1);
            }}
            className="ui-input"
          >
            <option value="Failed">{t('admin.logs.status.Failed')}</option>
            <option value="All">{t('admin.logs.status.All')}</option>
            <option value="Sent">{t('admin.logs.status.Sent')}</option>
            <option value="Pending">{t('admin.logs.status.Pending')}</option>
          </select>
        </div>

        <div>
          <label
            htmlFor="admin-logs-channel"
            className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
          >
            {t('admin.logs.filters.channelLabel')}
          </label>
          <select
            id="admin-logs-channel"
            value={channelFilter}
            onChange={(event) => {
              setChannelFilter(event.target.value as '' | NotificationChannelType);
              setPage(1);
            }}
            className="ui-input"
          >
            <option value="">{t('admin.logs.filters.allChannels')}</option>
            <option value="Email">{t('admin.logs.channels.Email')}</option>
            <option value="Webhook">{t('admin.logs.channels.Webhook')}</option>
            <option value="WebPush">{t('admin.logs.channels.WebPush')}</option>
          </select>
        </div>

        <div>
          <label
            htmlFor="admin-logs-search"
            className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
          >
            {t('admin.logs.filters.searchLabel')}
          </label>
          <div className="relative">
            <Search
              size={14}
              strokeWidth={1.5}
              aria-hidden="true"
              className="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-[var(--ui-text-muted)]"
            />
            <input
              id="admin-logs-search"
              type="search"
              value={searchInput}
              onChange={(event) => {
                setSearchInput(event.target.value);
                setPage(1);
              }}
              placeholder={t('admin.logs.filters.searchPlaceholder')}
              className="ui-input pl-8"
            />
          </div>
        </div>
      </div>

      {logsQuery.isLoading ? (
        <p className="text-sm text-[var(--ui-text-muted)]">{t('admin.loading')}</p>
      ) : logsQuery.isError ? (
        <div role="alert" className="ui-alert-error px-4 py-3 text-sm">
          {t('admin.logs.loadError')}
        </div>
      ) : items.length === 0 ? (
        <p className="ui-inset p-5 text-sm text-[var(--ui-text-muted)]">{t('admin.logs.empty')}</p>
      ) : (
        <>
          <div
            tabIndex={0}
            role="region"
            aria-labelledby="admin-logs-table-caption"
            className="ui-surface-card overflow-x-auto"
          >
            <table className="w-full min-w-[44rem] border-collapse text-left text-xs">
              <caption id="admin-logs-table-caption" className="sr-only">
                {t('admin.logs.title')}
              </caption>
              <thead className="border-b border-[var(--ui-border)] bg-[var(--ui-surface-low)] font-medium text-[var(--ui-text-muted)]">
                <tr>
                  <th scope="col" className="px-3.5 py-2.5">
                    {t('admin.logs.columns.time')}
                  </th>
                  <th scope="col" className="px-3.5 py-2.5">
                    {t('admin.logs.columns.user')}
                  </th>
                  <th scope="col" className="px-3.5 py-2.5">
                    {t('admin.logs.columns.target')}
                  </th>
                  <th scope="col" className="px-3.5 py-2.5">
                    {t('admin.logs.columns.channel')}
                  </th>
                  <th scope="col" className="px-3.5 py-2.5">
                    {t('admin.logs.columns.status')}
                  </th>
                  <th scope="col" className="px-3.5 py-2.5">
                    {t('admin.logs.columns.error')}
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--ui-border)]">
                {items.map((item) => (
                  <tr key={item.id} className="align-top">
                    <td className="tabular-nums px-3.5 py-2.5 whitespace-nowrap text-[var(--ui-text-secondary)]">
                      {dateTimeFormatter.format(new Date(item.sentAt))}
                    </td>
                    <th scope="row" className="px-3.5 py-2.5 font-medium text-[var(--ui-text)]">
                      {item.userEmail}
                    </th>
                    <td className="px-3.5 py-2.5 text-[var(--ui-text-secondary)]">
                      <span className="font-medium text-[var(--ui-text)]">
                        {item.subscriptionName ??
                          item.paymentMethodName ??
                          t('admin.logs.targetFallback')}
                      </span>
                      <span className="block text-[11px] text-[var(--ui-text-muted)]">
                        {t(`admin.logs.kind.${item.notificationKind}`)} · {item.targetDate}
                      </span>
                    </td>
                    <td className="px-3.5 py-2.5 whitespace-nowrap text-[var(--ui-text-secondary)]">
                      {t(`admin.logs.channels.${item.channelType}`)}
                    </td>
                    <td className="px-3.5 py-2.5">
                      <span
                        className={`inline-flex rounded-full px-2 py-0.5 text-[11px] font-medium ${
                          item.status === 'Failed'
                            ? 'bg-[var(--ui-danger-bg)] text-[var(--ui-danger-text)]'
                            : item.status === 'Sent'
                              ? 'bg-[var(--ui-accent-soft)] text-[var(--ui-accent-soft-text)]'
                              : 'bg-[var(--ui-warning-bg)] text-[var(--ui-warning-text)]'
                        }`}
                      >
                        {t(`admin.logs.status.${item.status}`)}
                      </span>
                    </td>
                    <td className="px-3.5 py-2.5">
                      {item.errorMessage ? (
                        item.errorMessage.length > 90 ? (
                          <details>
                            <summary className="cursor-pointer text-[var(--ui-danger)]">
                              {item.errorMessage.slice(0, 90)}…
                            </summary>
                            <p className="mono-code mt-1.5 break-words whitespace-pre-wrap text-[11px] text-[var(--ui-danger-text)]">
                              {item.errorMessage}
                            </p>
                          </details>
                        ) : (
                          <span className="mono-code break-words text-[11px] text-[var(--ui-danger-text)]">
                            {item.errorMessage}
                          </span>
                        )
                      ) : (
                        <span className="text-[var(--ui-text-muted)]">—</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-[var(--ui-text-secondary)]">
            <span className="tabular-nums">
              {t('admin.logs.paginationSummary', {
                page,
                totalPages,
                totalCount,
              })}
            </span>
            <div className="flex gap-2">
              <button
                type="button"
                disabled={page <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
                className="ui-btn-secondary text-xs"
              >
                {t('admin.logs.prevPage')}
              </button>
              <button
                type="button"
                disabled={page >= totalPages}
                onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                className="ui-btn-secondary text-xs"
              >
                {t('admin.logs.nextPage')}
              </button>
            </div>
          </div>
        </>
      )}

      <AdminConfirmDialog
        open={purgeDialogOpen}
        title={t('admin.logs.purgeDialog.title')}
        description={t('admin.logs.purgeDialog.description')}
        confirmLabel={
          purgeMutation.isPending
            ? t('admin.logs.purgeDialog.confirming')
            : t('admin.logs.purgeDialog.confirm')
        }
        cancelLabel={t('admin.cancel')}
        tone="danger"
        isPending={purgeMutation.isPending}
        onConfirm={handleConfirmPurge}
        onClose={() => setPurgeDialogOpen(false)}
      />
    </section>
  );
}
