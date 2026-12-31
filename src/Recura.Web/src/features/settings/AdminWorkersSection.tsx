import { Play, RefreshCw } from 'lucide-react';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  useAdminTriggerWorkerMutation,
  useAdminWorkersQuery,
  type AdminWorkerRun,
  type WorkerName,
} from '../../api/admin';
import { ApiError } from '../../api/client';

export interface AdminWorkersSectionProps {
  enabled: boolean;
  timezone?: string;
}

function formatDuration(durationMs: number | null): string {
  if (durationMs === null) return '—';
  if (durationMs < 1000) return `${durationMs} ms`;
  return `${(durationMs / 1000).toFixed(2)} s`;
}

export function AdminWorkersSection({ enabled, timezone }: AdminWorkersSectionProps) {
  const { t, i18n } = useTranslation();
  const workersQuery = useAdminWorkersQuery(enabled);
  const triggerMutation = useAdminTriggerWorkerMutation();

  const [selectedFilter, setSelectedFilter] = useState<'all' | WorkerName>('all');
  const [runningWorker, setRunningWorker] = useState<WorkerName | null>(null);
  const [feedback, setFeedback] = useState<{ kind: 'success' | 'error'; message: string } | null>(
    null,
  );

  const workers = useMemo(() => workersQuery.data?.workers ?? [], [workersQuery.data?.workers]);

  const dateTimeFormatter = useMemo(() => {
    try {
      return new Intl.DateTimeFormat(i18n.language, {
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit',
        timeZone: timezone || undefined,
      });
    } catch {
      return new Intl.DateTimeFormat(i18n.language, {
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit',
      });
    }
  }, [i18n.language, timezone]);

  const combinedRuns = useMemo(() => {
    const all: AdminWorkerRun[] = [];
    for (const worker of workers) {
      if (selectedFilter === 'all' || selectedFilter === worker.name) {
        all.push(...worker.recentRuns);
      }
    }
    return all.sort((a, b) => new Date(b.startedAt).getTime() - new Date(a.startedAt).getTime());
  }, [workers, selectedFilter]);

  const formatSummary = (summary: Record<string, number> | null): string => {
    if (!summary) return '—';
    const parts = Object.entries(summary).map(([key, value]) => {
      const label = t(`admin.workers.metrics.${key}`, { defaultValue: key });
      return `${label}: ${value}`;
    });
    return parts.length > 0 ? parts.join(' · ') : '—';
  };

  const formatInterval = (minutes: number): string => {
    if (minutes % 60 === 0 && minutes >= 60) {
      return t('admin.workers.intervalHours', { count: minutes / 60 });
    }
    return t('admin.workers.intervalMinutes', { count: minutes });
  };

  const handleRunWorker = (workerName: WorkerName) => {
    setFeedback(null);
    setRunningWorker(workerName);
    triggerMutation.mutate(workerName, {
      onSuccess: (run) => {
        setRunningWorker(null);
        const name = t(`admin.workers.names.${workerName}`);
        if (run.status === 'Failed') {
          setFeedback({
            kind: 'error',
            message: t('admin.workers.runFailed', {
              name,
              error: run.errorMessage ?? t('admin.workers.unknownError'),
            }),
          });
        } else {
          setFeedback({
            kind: 'success',
            message: t('admin.workers.runSucceeded', {
              name,
              summary: formatSummary(run.summary),
            }),
          });
        }
      },
      onError: (err) => {
        setRunningWorker(null);
        setFeedback({
          kind: 'error',
          message:
            err instanceof ApiError && err.detail ? err.detail : t('admin.workers.triggerError'),
        });
      },
    });
  };

  return (
    <section aria-labelledby="admin-workers-heading" className="space-y-8">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="space-y-1">
          <h2 id="admin-workers-heading" className="text-lg font-medium text-[var(--ui-text)]">
            {t('admin.workers.title')}
          </h2>
          <p className="text-sm text-[var(--ui-text-secondary)]">{t('admin.workers.subtitle')}</p>
        </div>

        <button
          type="button"
          disabled={workersQuery.isFetching}
          onClick={() => void workersQuery.refetch()}
          className="ui-btn-secondary text-xs"
        >
          <RefreshCw size={14} strokeWidth={1.5} aria-hidden="true" />
          <span>{t('admin.refresh')}</span>
        </button>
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

      {workersQuery.isLoading ? (
        <p className="text-sm text-[var(--ui-text-muted)]">{t('admin.loading')}</p>
      ) : workersQuery.isError ? (
        <div role="alert" className="ui-alert-error px-4 py-3 text-sm">
          {t('admin.workers.loadError')}
        </div>
      ) : (
        <>
          <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
            {workers.map((worker) => {
              const isBusy = worker.isRunning || runningWorker === worker.name;
              const status = isBusy ? 'Running' : (worker.lastRun?.status ?? 'Idle');
              const statusBadgeClass =
                status === 'Failed'
                  ? 'bg-[var(--ui-danger-bg)] text-[var(--ui-danger-text)]'
                  : status === 'Succeeded'
                    ? 'bg-[var(--ui-accent-soft)] text-[var(--ui-accent-soft-text)]'
                    : status === 'Running'
                      ? 'bg-[var(--ui-warning-bg)] text-[var(--ui-warning-text)]'
                      : 'bg-[var(--ui-raised)] text-[var(--ui-text-muted)]';

              return (
                <article
                  key={worker.name}
                  className="ui-surface-card flex flex-col justify-between gap-4 p-4"
                >
                  <div className="space-y-2.5">
                    <div className="flex items-start justify-between gap-2">
                      <div>
                        <h3 className="text-sm font-medium text-[var(--ui-text)]">
                          {t(`admin.workers.names.${worker.name}`)}
                        </h3>
                        <p className="mono-code text-[11px] text-[var(--ui-text-muted)]">
                          {worker.name}
                        </p>
                      </div>
                      <span
                        className={`inline-flex shrink-0 items-center rounded-full px-2 py-0.5 text-[11px] font-medium ${statusBadgeClass}`}
                      >
                        {t(`admin.workers.status.${status}`)}
                      </span>
                    </div>

                    <dl className="space-y-1 text-xs text-[var(--ui-text-secondary)]">
                      <div className="flex items-center justify-between gap-2">
                        <dt className="text-[var(--ui-text-muted)]">
                          {t('admin.workers.scheduleLabel')}
                        </dt>
                        <dd className="tabular-nums">
                          {worker.isEnabled
                            ? formatInterval(worker.intervalMinutes)
                            : t('admin.workers.disabledInConfig')}
                        </dd>
                      </div>
                      <div className="flex items-center justify-between gap-2">
                        <dt className="text-[var(--ui-text-muted)]">
                          {t('admin.workers.lastRunLabel')}
                        </dt>
                        <dd className="tabular-nums">
                          {worker.lastRun
                            ? dateTimeFormatter.format(new Date(worker.lastRun.startedAt))
                            : t('admin.workers.neverRun')}
                        </dd>
                      </div>
                      <div className="flex items-center justify-between gap-2">
                        <dt className="text-[var(--ui-text-muted)]">
                          {t('admin.workers.durationLabel')}
                        </dt>
                        <dd className="tabular-nums">
                          {formatDuration(worker.lastRun?.durationMs ?? null)}
                        </dd>
                      </div>
                    </dl>

                    {worker.lastRun?.summary ? (
                      <p className="ui-inset tabular-nums px-2.5 py-1.5 text-xs text-[var(--ui-text-secondary)]">
                        {formatSummary(worker.lastRun.summary)}
                      </p>
                    ) : null}

                    {worker.lastRun?.errorMessage ? (
                      <p className="ui-alert-error px-2.5 py-1.5 text-xs">
                        {worker.lastRun.errorMessage}
                      </p>
                    ) : null}
                  </div>

                  <button
                    type="button"
                    disabled={isBusy}
                    aria-label={t('admin.workers.runNowAria', {
                      name: t(`admin.workers.names.${worker.name}`),
                    })}
                    onClick={() => handleRunWorker(worker.name)}
                    className="ui-btn-secondary w-full text-xs"
                  >
                    <Play size={14} strokeWidth={1.5} aria-hidden="true" />
                    <span>
                      {isBusy ? t('admin.workers.runningNow') : t('admin.workers.runNow')}
                    </span>
                  </button>
                </article>
              );
            })}
          </div>

          <div className="space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 className="text-sm font-medium text-[var(--ui-text)]">
                {t('admin.workers.historyTitle')}
              </h3>
              <div
                className="ui-segmented overflow-x-auto"
                role="group"
                aria-label={t('admin.workers.filterLabel')}
              >
                <button
                  type="button"
                  aria-pressed={selectedFilter === 'all'}
                  onClick={() => setSelectedFilter('all')}
                  className="ui-segmented-btn"
                >
                  {t('admin.workers.filterAll')}
                </button>
                {workers.map((w) => (
                  <button
                    key={w.name}
                    type="button"
                    aria-pressed={selectedFilter === w.name}
                    onClick={() => setSelectedFilter(w.name)}
                    className="ui-segmented-btn"
                  >
                    {t(`admin.workers.shortNames.${w.name}`)}
                  </button>
                ))}
              </div>
            </div>

            {combinedRuns.length === 0 ? (
              <p className="ui-inset p-4 text-sm text-[var(--ui-text-muted)]">
                {t('admin.workers.historyEmpty')}
              </p>
            ) : (
              <div
                tabIndex={0}
                role="region"
                aria-labelledby="admin-worker-history-caption"
                className="ui-surface-card overflow-x-auto"
              >
                <table className="w-full min-w-[42rem] border-collapse text-left text-xs">
                  <caption id="admin-worker-history-caption" className="sr-only">
                    {t('admin.workers.historyTitle')}
                  </caption>
                  <thead className="border-b border-[var(--ui-border)] bg-[var(--ui-surface-low)] font-medium text-[var(--ui-text-muted)]">
                    <tr>
                      <th scope="col" className="px-3.5 py-2.5">
                        {t('admin.workers.columns.started')}
                      </th>
                      <th scope="col" className="px-3.5 py-2.5">
                        {t('admin.workers.columns.worker')}
                      </th>
                      <th scope="col" className="px-3.5 py-2.5">
                        {t('admin.workers.columns.trigger')}
                      </th>
                      <th scope="col" className="px-3.5 py-2.5">
                        {t('admin.workers.columns.status')}
                      </th>
                      <th scope="col" className="px-3.5 py-2.5">
                        {t('admin.workers.columns.duration')}
                      </th>
                      <th scope="col" className="px-3.5 py-2.5">
                        {t('admin.workers.columns.details')}
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--ui-border)]">
                    {combinedRuns.map((run) => (
                      <tr key={run.id} className="align-top">
                        <td className="tabular-nums px-3.5 py-2.5 whitespace-nowrap text-[var(--ui-text-secondary)]">
                          {dateTimeFormatter.format(new Date(run.startedAt))}
                        </td>
                        <th scope="row" className="px-3.5 py-2.5 font-medium text-[var(--ui-text)]">
                          {t(`admin.workers.shortNames.${run.workerName}`)}
                        </th>
                        <td className="px-3.5 py-2.5 text-[var(--ui-text-secondary)]">
                          <span>{t(`admin.workers.trigger.${run.triggerSource}`)}</span>
                          {run.triggeredByEmail ? (
                            <span className="block text-[11px] text-[var(--ui-text-muted)]">
                              {run.triggeredByEmail}
                            </span>
                          ) : null}
                        </td>
                        <td className="px-3.5 py-2.5">
                          <span
                            className={`inline-flex rounded-full px-2 py-0.5 text-[11px] font-medium ${
                              run.status === 'Failed'
                                ? 'bg-[var(--ui-danger-bg)] text-[var(--ui-danger-text)]'
                                : run.status === 'Succeeded'
                                  ? 'bg-[var(--ui-accent-soft)] text-[var(--ui-accent-soft-text)]'
                                  : 'bg-[var(--ui-warning-bg)] text-[var(--ui-warning-text)]'
                            }`}
                          >
                            {t(`admin.workers.status.${run.status}`)}
                          </span>
                        </td>
                        <td className="tabular-nums px-3.5 py-2.5 whitespace-nowrap text-[var(--ui-text-muted)]">
                          {formatDuration(run.durationMs)}
                        </td>
                        <td className="px-3.5 py-2.5 text-[var(--ui-text-secondary)]">
                          {run.errorMessage ? (
                            <details>
                              <summary className="cursor-pointer text-[var(--ui-danger)]">
                                {run.errorMessage.length > 80
                                  ? `${run.errorMessage.slice(0, 80)}…`
                                  : run.errorMessage}
                              </summary>
                              <p className="mono-code mt-1.5 break-words whitespace-pre-wrap text-[11px] text-[var(--ui-danger-text)]">
                                {run.errorMessage}
                              </p>
                            </details>
                          ) : (
                            <span className="tabular-nums">{formatSummary(run.summary)}</span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        </>
      )}
    </section>
  );
}
