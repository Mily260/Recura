import { Copy } from 'lucide-react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  useCalendarFeedStatusQuery,
  useCreateCalendarFeedMutation,
  useDeleteCalendarFeedMutation,
} from '../../api/calendar';

export function ManageCalendarFeed() {
  const { t } = useTranslation();
  const statusQuery = useCalendarFeedStatusQuery();
  const createMutation = useCreateCalendarFeedMutation();
  const deleteMutation = useDeleteCalendarFeedMutation();
  const [revealedUrl, setRevealedUrl] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);

  const enabled = statusQuery.data?.enabled ?? false;
  const isBusy = createMutation.isPending || deleteMutation.isPending;

  const handleCreate = () => {
    createMutation.mutate(undefined, {
      onSuccess: ({ url }) => {
        setCopied(false);
        // The API returns a relative path when PUBLIC_BASE_URL is not configured.
        setRevealedUrl(url.startsWith('/') ? `${window.location.origin}${url}` : url);
      },
    });
  };

  const handleDelete = () => {
    deleteMutation.mutate(undefined, { onSuccess: () => setRevealedUrl(null) });
  };

  const handleCopy = async () => {
    if (!revealedUrl) {
      return;
    }
    try {
      await navigator.clipboard.writeText(revealedUrl);
      setCopied(true);
    } catch {
      setCopied(false);
    }
  };

  return (
    <section aria-labelledby="calendar-feed-title" className="space-y-4">
      <div className="border-b border-[var(--ui-border)] pb-4">
        <h2 id="calendar-feed-title" className="text-lg font-medium text-[var(--ui-text)]">
          {t('calendar.feed.title')}
        </h2>
        <p className="mt-1 text-sm text-[var(--ui-text-muted)]">{t('calendar.feed.subtitle')}</p>
      </div>

      {statusQuery.isError || createMutation.isError || deleteMutation.isError ? (
        <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
          {t('calendar.feed.error')}
        </p>
      ) : null}

      {revealedUrl ? (
        <div className="space-y-2">
          <label
            htmlFor="calendar-feed-url"
            className="block text-sm font-medium text-[var(--ui-text-secondary)]"
          >
            {t('calendar.feed.urlLabel')}
          </label>
          <div className="flex gap-2">
            <input
              id="calendar-feed-url"
              readOnly
              value={revealedUrl}
              onFocus={(event) => event.currentTarget.select()}
              className="ui-input min-w-0 flex-1 py-2 text-xs"
            />
            <button type="button" onClick={() => void handleCopy()} className="ui-btn-secondary">
              <Copy className="h-4 w-4" strokeWidth={1.5} aria-hidden="true" />
              {copied ? t('calendar.feed.copied') : t('calendar.feed.copy')}
            </button>
          </div>
          <p className="text-xs text-[var(--ui-text-muted)]">{t('calendar.feed.shownOnce')}</p>
        </div>
      ) : null}

      <div className="flex flex-wrap gap-2">
        <button type="button" disabled={isBusy} onClick={handleCreate} className="ui-btn-primary">
          {enabled ? t('calendar.feed.rotate') : t('calendar.feed.enable')}
        </button>
        {enabled ? (
          <button
            type="button"
            disabled={isBusy}
            onClick={handleDelete}
            className="ui-btn-secondary"
          >
            {t('calendar.feed.disable')}
          </button>
        ) : null}
      </div>
    </section>
  );
}
