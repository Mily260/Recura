import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import {
  useDeleteNotificationChannelMutation,
  useNotificationChannelsQuery,
  useNotificationConfigQuery,
  useNotificationLogsQuery,
  useNotificationSummaryPreferencesQuery,
  useTestNotificationChannelMutation,
  useUpdateNotificationChannelMutation,
  useUpdateNotificationSummaryPreferencesMutation,
  useUpsertNotificationChannelMutation,
  type NotificationChannel,
} from '../../api/notifications';
import { ConfirmDeleteButton } from '../../components/ConfirmDeleteButton';
import { formatDateOnly } from '../../utils/formatMoney';

interface ParsedEmailConfig {
  email?: string | null;
}

type WebhookPreset = 'Generic' | 'Discord' | 'Ntfy' | 'Gotify' | 'Telegram' | 'HomeAssistant';

const WEBHOOK_PRESETS: readonly WebhookPreset[] = [
  'Generic',
  'Discord',
  'Ntfy',
  'Gotify',
  'Telegram',
  'HomeAssistant',
];

const WEBHOOK_PLACEHOLDERS: Record<WebhookPreset, string> = {
  Generic: 'https://hooks.example.com/recura',
  Discord: 'https://discord.com/api/webhooks/123456/token',
  Ntfy: 'https://ntfy.sh/my-recura-topic',
  Gotify: 'https://gotify.example.com/message',
  Telegram: 'https://api.telegram.org/bot<TOKEN>/sendMessage',
  HomeAssistant: 'https://homeassistant.local:8123/api/webhook/recura',
};

interface ParsedWebhookConfig {
  url?: string;
  preset?: WebhookPreset;
  chatId?: string | null;
  hasToken?: boolean;
}

function parseJsonObject<T>(raw: string): T | null {
  try {
    return JSON.parse(raw) as T;
  } catch {
    return null;
  }
}

function maskWebhookDisplayUrl(url: string): string {
  return url
    .replace(/(\/api\/webhooks\/[^/]+\/)[^/?#]+/i, '$1••••')
    .replace(/(\/bot)[^/]+(\/)/i, '$1••••$2');
}

function urlBase64ToUint8Array(base64String: string): Uint8Array<ArrayBuffer> {
  const padding = '='.repeat((4 - (base64String.length % 4)) % 4);
  const base64 = (base64String + padding).replace(/-/g, '+').replace(/_/g, '/');
  const rawData = window.atob(base64);
  const outputArray = new Uint8Array(new ArrayBuffer(rawData.length));
  for (let i = 0; i < rawData.length; i += 1) {
    outputArray[i] = rawData.charCodeAt(i);
  }
  return outputArray;
}

function bytesToBase64(bytes: ArrayBuffer | null): string {
  if (!bytes) {
    return '';
  }
  const view = new Uint8Array(bytes);
  let binary = '';
  for (let i = 0; i < view.length; i += 1) {
    binary += String.fromCharCode(view[i]);
  }
  return window.btoa(binary);
}

export interface ManageNotificationsProps {
  isActive?: boolean;
}

export function ManageNotifications({ isActive = true }: ManageNotificationsProps) {
  const { t, i18n } = useTranslation();
  const configQuery = useNotificationConfigQuery(isActive);
  const channelsQuery = useNotificationChannelsQuery(isActive);
  const logsQuery = useNotificationLogsQuery(isActive);
  const summaryPrefsQuery = useNotificationSummaryPreferencesQuery(isActive);
  const updateSummaryPrefsMutation = useUpdateNotificationSummaryPreferencesMutation();
  const upsertMutation = useUpsertNotificationChannelMutation();
  const updateMutation = useUpdateNotificationChannelMutation();
  const deleteMutation = useDeleteNotificationChannelMutation();
  const testMutation = useTestNotificationChannelMutation();

  const [webhookPreset, setWebhookPreset] = useState<WebhookPreset>('Generic');
  const [webhookUrl, setWebhookUrl] = useState('');
  const [webhookChatId, setWebhookChatId] = useState('');
  const [webhookToken, setWebhookToken] = useState('');
  // null = untouched (display saved override); '' = explicitly cleared by user.
  const [emailOverrideDraft, setEmailOverrideDraft] = useState<string | null>(null);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'error'; message: string } | null>(null);
  const [pushBusy, setPushBusy] = useState(false);
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);
  const [busyChannelId, setBusyChannelId] = useState<string | null>(null);

  const channels = channelsQuery.data ?? [];
  const emailChannel = channels.find((c) => c.type === 'Email');
  const webhookChannels = channels.filter((c) => c.type === 'Webhook');
  const webPushChannels = channels.filter((c) => c.type === 'WebPush');
  const config = configQuery.data;

  const savedEmail =
    parseJsonObject<ParsedEmailConfig>(emailChannel?.configJson ?? '{}')?.email ?? '';
  const currentEmailOverride = emailOverrideDraft ?? savedEmail;

  const showError = (err: unknown, fallbackKey: string) => {
    if (err instanceof ApiError && err.errors?.configJson?.[0]) {
      setFeedback({ kind: 'error', message: err.errors.configJson[0] });
      return;
    }
    if (err instanceof ApiError && err.detail) {
      setFeedback({ kind: 'error', message: err.detail });
      return;
    }
    setFeedback({ kind: 'error', message: t(fallbackKey) });
  };

  const handleSaveEmail = (isEnabled: boolean) => {
    setFeedback(null);
    const trimmed = currentEmailOverride.trim();
    upsertMutation.mutate(
      {
        type: 'Email',
        isEnabled,
        configJson: JSON.stringify({ email: trimmed.length > 0 ? trimmed : null }),
      },
      {
        onSuccess: () => {
          setEmailOverrideDraft(null);
          setFeedback({ kind: 'ok', message: t('notifications.saved') });
        },
        onError: (err) => showError(err, 'notifications.saveError'),
      },
    );
  };

  const handleAddWebhook = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setFeedback(null);
    upsertMutation.mutate(
      {
        type: 'Webhook',
        isEnabled: true,
        configJson: JSON.stringify({
          url: webhookUrl.trim(),
          preset: webhookPreset,
          chatId: webhookPreset === 'Telegram' ? webhookChatId.trim() || null : null,
          token:
            webhookPreset === 'Ntfy' ||
            webhookPreset === 'Gotify' ||
            webhookPreset === 'HomeAssistant'
              ? webhookToken.trim() || null
              : null,
        }),
      },
      {
        onSuccess: () => {
          setWebhookUrl('');
          setWebhookChatId('');
          setWebhookToken('');
          setFeedback({ kind: 'ok', message: t('notifications.saved') });
        },
        onError: (err) => showError(err, 'notifications.webhookError'),
      },
    );
  };

  const handleToggleChannel = (channel: NotificationChannel) => {
    setFeedback(null);
    setBusyChannelId(channel.id);
    updateMutation.mutate(
      { id: channel.id, payload: { isEnabled: !channel.isEnabled } },
      {
        onSuccess: () => setFeedback({ kind: 'ok', message: t('notifications.saved') }),
        onError: (err) => showError(err, 'notifications.saveError'),
        onSettled: () => setBusyChannelId(null),
      },
    );
  };

  const handleDeleteChannel = (id: string) => {
    setFeedback(null);
    setBusyChannelId(id);
    deleteMutation.mutate(id, {
      onSuccess: () => {
        setConfirmDeleteId(null);
        setFeedback({ kind: 'ok', message: t('notifications.deleted') });
      },
      onError: (err) => showError(err, 'notifications.saveError'),
      onSettled: () => setBusyChannelId(null),
    });
  };

  const handleTestChannel = (id: string) => {
    setFeedback(null);
    setBusyChannelId(id);
    testMutation.mutate(id, {
      onSuccess: (res) => {
        if (res.success) {
          setFeedback({ kind: 'ok', message: t('notifications.testSuccess') });
        } else {
          setFeedback({
            kind: 'error',
            message: res.errorMessage ?? t('notifications.testFailed'),
          });
        }
      },
      onError: (err) => showError(err, 'notifications.testFailed'),
      onSettled: () => setBusyChannelId(null),
    });
  };

  const pushSupported =
    typeof window !== 'undefined' &&
    'serviceWorker' in navigator &&
    'PushManager' in window &&
    'Notification' in window;

  const handleSubscribeWebPush = async () => {
    if (!pushSupported || !config?.webPushPublicKey) {
      return;
    }

    setFeedback(null);
    setPushBusy(true);
    try {
      const permission = await Notification.requestPermission();
      if (permission !== 'granted') {
        setFeedback({ kind: 'error', message: t('notifications.pushDenied') });
        return;
      }

      const registration = await navigator.serviceWorker.ready;
      const subscription = await registration.pushManager.subscribe({
        userVisibleOnly: true,
        applicationServerKey: urlBase64ToUint8Array(config.webPushPublicKey),
      });

      const p256dh = bytesToBase64(subscription.getKey('p256dh'));
      const auth = bytesToBase64(subscription.getKey('auth'));

      await upsertMutation.mutateAsync({
        type: 'WebPush',
        isEnabled: true,
        configJson: JSON.stringify({
          endpoint: subscription.endpoint,
          p256dh,
          auth,
        }),
      });
      setFeedback({ kind: 'ok', message: t('notifications.pushEnabled') });
    } catch (err) {
      showError(err, 'notifications.saveError');
    } finally {
      setPushBusy(false);
    }
  };

  const logs = logsQuery.data ?? [];

  if (configQuery.isLoading || channelsQuery.isLoading) {
    return (
      <section aria-busy="true" className="space-y-4">
        <div className="h-6 w-40 rounded bg-[var(--ui-raised)]" />
        <div className="h-24 w-full rounded bg-[var(--ui-raised)]" />
        <p className="text-sm text-[var(--ui-text-muted)]">{t('notifications.loading')}</p>
      </section>
    );
  }

  return (
    <section aria-labelledby="notifications-settings-title" className="space-y-10">
      <div className="border-b border-[var(--ui-border)] pb-4">
        <h2 id="notifications-settings-title" className="text-lg font-medium text-[var(--ui-text)]">
          {t('notifications.title')}
        </h2>
        <p className="mt-1 text-sm text-[var(--ui-text-muted)]">{t('notifications.subtitle')}</p>
      </div>

      {configQuery.isError ? (
        <div
          role="alert"
          className="ui-alert-error flex items-center justify-between gap-3 px-4 py-3 text-sm"
        >
          <span>{t('notifications.loadError')}</span>
          <button
            type="button"
            onClick={() => void configQuery.refetch()}
            className="ui-btn-secondary px-3 text-xs"
          >
            {t('dashboard.retry')}
          </button>
        </div>
      ) : null}

      {channelsQuery.isError ? (
        <div
          role="alert"
          className="ui-alert-error flex items-center justify-between gap-3 px-4 py-3 text-sm"
        >
          <span>{t('notifications.channelsLoadError')}</span>
          <button
            type="button"
            onClick={() => void channelsQuery.refetch()}
            className="ui-btn-secondary px-3 text-xs"
          >
            {t('dashboard.retry')}
          </button>
        </div>
      ) : null}

      {feedback ? (
        <p
          role={feedback.kind === 'error' ? 'alert' : 'status'}
          className={
            feedback.kind === 'error'
              ? 'ui-alert-error px-3.5 py-2.5 text-sm'
              : 'ui-alert-success px-3.5 py-2.5 text-sm'
          }
        >
          {feedback.message}
        </p>
      ) : null}

      <div className="space-y-10 divide-y divide-[var(--ui-border)]">
        <div className="space-y-4">
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="min-w-0">
              <h3 className="text-sm font-medium text-[var(--ui-text)]">
                {t('notifications.emailTitle')}
              </h3>
              <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
                {configQuery.isError
                  ? t('notifications.loadError')
                  : config?.smtpConfigured
                    ? t('notifications.emailReady')
                    : t('notifications.smtpNotConfigured')}
              </p>
            </div>
            <div className="flex flex-wrap items-center gap-2">
              {emailChannel ? (
                <button
                  type="button"
                  disabled={testMutation.isPending && busyChannelId === emailChannel.id}
                  onClick={() => handleTestChannel(emailChannel.id)}
                  className="ui-btn-secondary px-3 text-xs"
                >
                  {t('notifications.sendTest')}
                </button>
              ) : null}
              <button
                type="button"
                aria-pressed={emailChannel?.isEnabled ?? false}
                disabled={upsertMutation.isPending || channelsQuery.isError}
                onClick={() => handleSaveEmail(!(emailChannel?.isEnabled ?? false))}
                className="ui-btn-secondary px-3 text-xs"
              >
                <span
                  className={`h-2 w-2 rounded-full ${
                    emailChannel?.isEnabled ? 'bg-[var(--ui-accent)]' : 'bg-[var(--ui-text-muted)]'
                  }`}
                  aria-hidden="true"
                />
                {emailChannel?.isEnabled ? t('notifications.enabled') : t('notifications.enable')}
              </button>
            </div>
          </div>

          <div className="space-y-1.5">
            <label
              htmlFor="notification-email-override"
              className="block text-sm font-medium text-[var(--ui-text-secondary)]"
            >
              {t('notifications.emailOverrideLabel')}
            </label>
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-[minmax(0,1fr)_auto] sm:items-center">
              <input
                id="notification-email-override"
                type="email"
                value={currentEmailOverride}
                onChange={(event) => setEmailOverrideDraft(event.target.value)}
                placeholder={t('notifications.emailOverridePlaceholder')}
                className="ui-input min-w-0"
              />
              <button
                type="button"
                disabled={upsertMutation.isPending || channelsQuery.isError}
                onClick={() => handleSaveEmail(emailChannel?.isEnabled ?? true)}
                className="ui-btn-secondary shrink-0"
              >
                {t('notifications.saveEmail')}
              </button>
            </div>
          </div>
        </div>

        <div className="space-y-4 pt-8">
          <div>
            <h3 className="text-sm font-medium text-[var(--ui-text)]">
              {t('notifications.webhooksTitle')}
            </h3>
            <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
              {config?.allowLanHttpWebhooks
                ? t('notifications.webhookLanHint')
                : t('notifications.webhookHttpsHint')}
            </p>
          </div>

          <form onSubmit={handleAddWebhook} className="space-y-3">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-[12rem_minmax(0,1fr)]">
              <div>
                <label
                  htmlFor="notification-webhook-preset"
                  className="mb-1 block text-sm font-medium text-[var(--ui-text-secondary)]"
                >
                  {t('notifications.webhookPresetLabel')}
                </label>
                <select
                  id="notification-webhook-preset"
                  value={webhookPreset}
                  onChange={(event) => setWebhookPreset(event.target.value as WebhookPreset)}
                  className="ui-input"
                >
                  {WEBHOOK_PRESETS.map((preset) => (
                    <option key={preset} value={preset}>
                      {t(`notifications.presets.${preset}`)}
                    </option>
                  ))}
                </select>
              </div>
              <div className="min-w-0">
                <label
                  htmlFor="notification-webhook-url"
                  className="mb-1 block text-sm font-medium text-[var(--ui-text-secondary)]"
                >
                  {t('notifications.webhookUrlLabel')}
                </label>
                <input
                  id="notification-webhook-url"
                  type="url"
                  required
                  value={webhookUrl}
                  onChange={(event) => setWebhookUrl(event.target.value)}
                  placeholder={WEBHOOK_PLACEHOLDERS[webhookPreset]}
                  className="ui-input mono-code min-w-0"
                />
              </div>
            </div>

            {webhookPreset === 'Telegram' ? (
              <div>
                <label
                  htmlFor="notification-webhook-chat-id"
                  className="mb-1 block text-sm font-medium text-[var(--ui-text-secondary)]"
                >
                  {t('notifications.webhookChatIdLabel')}
                </label>
                <input
                  id="notification-webhook-chat-id"
                  type="text"
                  required
                  value={webhookChatId}
                  onChange={(event) => setWebhookChatId(event.target.value)}
                  placeholder="123456789"
                  className="ui-input mono-code sm:max-w-xs"
                />
              </div>
            ) : null}

            {webhookPreset === 'Ntfy' ||
            webhookPreset === 'Gotify' ||
            webhookPreset === 'HomeAssistant' ? (
              <div>
                <label
                  htmlFor="notification-webhook-token"
                  className="mb-1 block text-sm font-medium text-[var(--ui-text-secondary)]"
                >
                  {t('notifications.webhookTokenLabel')}
                </label>
                <input
                  id="notification-webhook-token"
                  type="password"
                  autoComplete="off"
                  value={webhookToken}
                  onChange={(event) => setWebhookToken(event.target.value)}
                  placeholder={t('notifications.webhookTokenPlaceholder')}
                  className="ui-input mono-code sm:max-w-md"
                />
              </div>
            ) : null}

            <div className="flex justify-end">
              <button
                type="submit"
                disabled={upsertMutation.isPending || channelsQuery.isError}
                className="ui-btn-primary shrink-0"
              >
                {t('notifications.addWebhook')}
              </button>
            </div>
          </form>

          {webhookChannels.length > 0 ? (
            <ul className="ui-ledger-list">
              {webhookChannels.map((channel) => {
                const parsed = parseJsonObject<ParsedWebhookConfig>(channel.configJson);
                const label = parsed?.url ? maskWebhookDisplayUrl(parsed.url) : channel.configJson;
                const preset: WebhookPreset = parsed?.preset ?? 'Generic';
                const isBusy = busyChannelId === channel.id;
                return (
                  <li
                    key={channel.id}
                    className="flex flex-wrap items-center justify-between gap-3 py-3 text-xs"
                  >
                    <span className="flex min-w-0 flex-1 items-center gap-2">
                      <span className="shrink-0 rounded bg-[var(--ui-raised)] px-1.5 py-0.5 text-[11px] font-medium text-[var(--ui-text-secondary)]">
                        {t(`notifications.presets.${preset}`)}
                      </span>
                      <span className="mono-code min-w-0 truncate text-[var(--ui-text)]">
                        {label}
                      </span>
                    </span>
                    <div className="flex shrink-0 flex-wrap items-center gap-1.5">
                      <button
                        type="button"
                        disabled={isBusy}
                        onClick={() => handleToggleChannel(channel)}
                        className="ui-btn-ghost px-2.5 text-xs"
                      >
                        <span
                          className={`h-2 w-2 rounded-full ${
                            channel.isEnabled
                              ? 'bg-[var(--ui-accent)]'
                              : 'bg-[var(--ui-text-muted)]'
                          }`}
                          aria-hidden="true"
                        />
                        {channel.isEnabled
                          ? t('notifications.enabled')
                          : t('notifications.disabled')}
                      </button>
                      <button
                        type="button"
                        disabled={isBusy}
                        onClick={() => handleTestChannel(channel.id)}
                        className="ui-btn-secondary px-2.5 text-xs"
                      >
                        {t('notifications.sendTest')}
                      </button>
                      <ConfirmDeleteButton
                        itemName={label}
                        deleteLabel={t('notifications.deleteChannel')}
                        deleteAriaLabel={t('notifications.deleteChannelAria', { name: label })}
                        confirmLabel={t('notifications.deleteChannel')}
                        confirmAriaLabel={t('notifications.confirmDeleteChannelAria', {
                          name: label,
                        })}
                        cancelLabel={t('taxonomies.cancelDelete')}
                        isConfirming={confirmDeleteId === channel.id}
                        isPending={deleteMutation.isPending && isBusy}
                        onStartConfirm={() => setConfirmDeleteId(channel.id)}
                        onCancel={() => setConfirmDeleteId(null)}
                        onConfirm={() => handleDeleteChannel(channel.id)}
                      />
                    </div>
                  </li>
                );
              })}
            </ul>
          ) : !channelsQuery.isError ? (
            <p className="text-xs text-[var(--ui-text-muted)]">
              {t('notifications.webhooksEmpty')}
            </p>
          ) : null}
        </div>

        <div className="space-y-4 pt-8">
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="min-w-0">
              <h3 className="text-sm font-medium text-[var(--ui-text)]">
                {t('notifications.webPushTitle')}
              </h3>
              <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
                {configQuery.isError
                  ? t('notifications.loadError')
                  : !config?.webPushConfigured
                    ? t('notifications.webPushNotConfigured')
                    : !pushSupported
                      ? t('notifications.webPushUnsupported')
                      : t('notifications.webPushReady')}
              </p>
            </div>
            <button
              type="button"
              disabled={!config?.webPushConfigured || !pushSupported || pushBusy}
              onClick={() => void handleSubscribeWebPush()}
              className="ui-btn-secondary px-3 text-xs"
            >
              {t('notifications.subscribePush')}
            </button>
          </div>

          {webPushChannels.length > 0 ? (
            <ul className="ui-ledger-list">
              {webPushChannels.map((channel) => {
                const isBusy = busyChannelId === channel.id;
                const label = t('notifications.pushDeviceLabel');
                return (
                  <li
                    key={channel.id}
                    className="flex flex-wrap items-center justify-between gap-3 py-3 text-xs"
                  >
                    <span className="text-[var(--ui-text)]">{label}</span>
                    <div className="flex shrink-0 items-center gap-1.5">
                      <button
                        type="button"
                        disabled={isBusy}
                        onClick={() => handleTestChannel(channel.id)}
                        className="ui-btn-secondary px-2.5 text-xs"
                      >
                        {t('notifications.sendTest')}
                      </button>
                      <ConfirmDeleteButton
                        itemName={label}
                        deleteLabel={t('notifications.deleteChannel')}
                        deleteAriaLabel={t('notifications.deleteChannelAria', { name: label })}
                        confirmLabel={t('notifications.deleteChannel')}
                        confirmAriaLabel={t('notifications.confirmDeleteChannelAria', {
                          name: label,
                        })}
                        cancelLabel={t('taxonomies.cancelDelete')}
                        isConfirming={confirmDeleteId === channel.id}
                        isPending={deleteMutation.isPending && isBusy}
                        onStartConfirm={() => setConfirmDeleteId(channel.id)}
                        onCancel={() => setConfirmDeleteId(null)}
                        onConfirm={() => handleDeleteChannel(channel.id)}
                      />
                    </div>
                  </li>
                );
              })}
            </ul>
          ) : null}
        </div>

        <div className="space-y-4 pt-8">
          <div className="space-y-1">
            <h3 className="text-sm font-medium text-[var(--ui-text)]">
              {t('notifications.summaries.title')}
            </h3>
            <p className="text-xs text-[var(--ui-text-muted)]">
              {t('notifications.summaries.subtitle')}
            </p>
          </div>

          {summaryPrefsQuery.isError ? (
            <div
              role="alert"
              className="ui-alert-error flex items-center justify-between gap-3 px-4 py-3 text-sm"
            >
              <span>{t('notifications.summaries.loadError')}</span>
              <button
                type="button"
                onClick={() => void summaryPrefsQuery.refetch()}
                className="ui-btn-secondary px-3 text-xs"
              >
                {t('dashboard.retry')}
              </button>
            </div>
          ) : null}

          <div className="space-y-3">
            <label className="ui-inset flex cursor-pointer items-start gap-3 p-3.5 text-sm">
              <input
                type="checkbox"
                checked={summaryPrefsQuery.data?.monthlySummaryEnabled ?? true}
                disabled={
                  summaryPrefsQuery.isLoading ||
                  summaryPrefsQuery.isError ||
                  updateSummaryPrefsMutation.isPending
                }
                onChange={(event) => {
                  if (!summaryPrefsQuery.data) {
                    return;
                  }
                  updateSummaryPrefsMutation.mutate({
                    monthlySummaryEnabled: event.target.checked,
                    yearlySummaryEnabled: summaryPrefsQuery.data.yearlySummaryEnabled,
                  });
                }}
                className="mt-0.5 h-4 w-4 shrink-0 rounded border-[var(--ui-border-strong)]"
              />
              <span className="space-y-0.5">
                <span className="block font-medium text-[var(--ui-text)]">
                  {t('notifications.summaries.monthlyLabel')}
                </span>
                <span className="block text-xs text-[var(--ui-text-muted)]">
                  {t('notifications.summaries.monthlyHint')}
                </span>
              </span>
            </label>

            <label className="ui-inset flex cursor-pointer items-start gap-3 p-3.5 text-sm">
              <input
                type="checkbox"
                checked={summaryPrefsQuery.data?.yearlySummaryEnabled ?? true}
                disabled={
                  summaryPrefsQuery.isLoading ||
                  summaryPrefsQuery.isError ||
                  updateSummaryPrefsMutation.isPending
                }
                onChange={(event) => {
                  if (!summaryPrefsQuery.data) {
                    return;
                  }
                  updateSummaryPrefsMutation.mutate({
                    monthlySummaryEnabled: summaryPrefsQuery.data.monthlySummaryEnabled,
                    yearlySummaryEnabled: event.target.checked,
                  });
                }}
                className="mt-0.5 h-4 w-4 shrink-0 rounded border-[var(--ui-border-strong)]"
              />
              <span className="space-y-0.5">
                <span className="block font-medium text-[var(--ui-text)]">
                  {t('notifications.summaries.yearlyLabel')}
                </span>
                <span className="block text-xs text-[var(--ui-text-muted)]">
                  {t('notifications.summaries.yearlyHint')}
                </span>
              </span>
            </label>
          </div>
        </div>

        <div className="space-y-3 pt-8">
          <h3 className="text-sm font-medium text-[var(--ui-text)]">
            {t('notifications.logsTitle')}
          </h3>

          {logsQuery.isError ? (
            <div
              role="alert"
              className="ui-alert-error flex items-center justify-between gap-3 px-4 py-3 text-sm"
            >
              <span>{t('notifications.logsLoadError')}</span>
              <button
                type="button"
                onClick={() => void logsQuery.refetch()}
                className="ui-btn-secondary px-3 text-xs"
              >
                {t('dashboard.retry')}
              </button>
            </div>
          ) : logs.length === 0 ? (
            <p className="text-xs text-[var(--ui-text-muted)]">{t('notifications.logsEmpty')}</p>
          ) : (
            <ul className="ui-ledger-list">
              {logs.slice(0, 10).map((log) => (
                <li key={log.id} className="space-y-1.5 py-3 text-xs">
                  <div className="flex flex-wrap items-center justify-between gap-3">
                    <div className="flex min-w-0 flex-wrap items-center gap-2.5">
                      <span
                        className={`inline-flex items-center gap-1.5 font-medium ${
                          log.status === 'Sent'
                            ? 'text-[var(--ui-accent)]'
                            : log.status === 'Pending'
                              ? 'text-[var(--ui-text-muted)]'
                              : 'text-[var(--ui-danger)]'
                        }`}
                      >
                        <span
                          className={`h-1.5 w-1.5 rounded-full ${
                            log.status === 'Sent'
                              ? 'bg-[var(--ui-accent)]'
                              : log.status === 'Pending'
                                ? 'bg-[var(--ui-text-muted)]'
                                : 'bg-[var(--ui-danger)]'
                          }`}
                          aria-hidden="true"
                        />
                        {t(`notifications.status.${log.status}`)}
                      </span>
                      <span className="text-[var(--ui-text)]">
                        {t(`notifications.kind.${log.notificationKind}`)}
                      </span>
                      <span className="text-[var(--ui-text-muted)]">
                        {t(`notifications.channelType.${log.channelType}`)}
                      </span>
                    </div>
                    <span className="shrink-0 text-[var(--ui-text-muted)] tabular-nums">
                      {formatDateOnly(log.targetDate, i18n.language)}
                    </span>
                  </div>
                  {log.errorMessage ? (
                    <details className="text-[var(--ui-text-muted)]">
                      <summary className="cursor-pointer hover:text-[var(--ui-text)]">
                        {t('notifications.showErrorDetails')}
                      </summary>
                      <p className="mono-code mt-1 break-words text-[11px] text-[var(--ui-danger)]">
                        {log.errorMessage}
                      </p>
                    </details>
                  ) : null}
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </section>
  );
}
