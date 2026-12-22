import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import {
  useDeleteNotificationChannelMutation,
  useNotificationChannelsQuery,
  useNotificationConfigQuery,
  useNotificationLogsQuery,
  useTestNotificationChannelMutation,
  useUpdateNotificationChannelMutation,
  useUpsertNotificationChannelMutation,
  type NotificationChannel,
} from '../../api/notifications';

interface ParsedEmailConfig {
  email?: string | null;
}

interface ParsedWebhookConfig {
  url?: string;
}

function parseJsonObject<T>(raw: string): T | null {
  try {
    return JSON.parse(raw) as T;
  } catch {
    return null;
  }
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

export function ManageNotifications() {
  const { t } = useTranslation();
  const configQuery = useNotificationConfigQuery();
  const channelsQuery = useNotificationChannelsQuery();
  const logsQuery = useNotificationLogsQuery();
  const upsertMutation = useUpsertNotificationChannelMutation();
  const updateMutation = useUpdateNotificationChannelMutation();
  const deleteMutation = useDeleteNotificationChannelMutation();
  const testMutation = useTestNotificationChannelMutation();

  const [webhookUrl, setWebhookUrl] = useState('');
  const [emailOverride, setEmailOverride] = useState('');
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'error'; message: string } | null>(null);
  const [pushBusy, setPushBusy] = useState(false);

  const channels = channelsQuery.data ?? [];
  const emailChannel = channels.find((c) => c.type === 'Email');
  const webhookChannels = channels.filter((c) => c.type === 'Webhook');
  const webPushChannels = channels.filter((c) => c.type === 'WebPush');
  const config = configQuery.data;

  const currentEmailOverride =
    emailOverride ||
    (parseJsonObject<ParsedEmailConfig>(emailChannel?.configJson ?? '{}')?.email ?? '');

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
        onSuccess: () => setFeedback({ kind: 'ok', message: t('notifications.saved') }),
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
        configJson: JSON.stringify({ url: webhookUrl.trim() }),
      },
      {
        onSuccess: () => {
          setWebhookUrl('');
          setFeedback({ kind: 'ok', message: t('notifications.saved') });
        },
        onError: (err) => showError(err, 'notifications.webhookError'),
      },
    );
  };

  const handleToggleChannel = (channel: NotificationChannel) => {
    setFeedback(null);
    updateMutation.mutate(
      { id: channel.id, payload: { isEnabled: !channel.isEnabled } },
      {
        onSuccess: () => setFeedback({ kind: 'ok', message: t('notifications.saved') }),
        onError: (err) => showError(err, 'notifications.saveError'),
      },
    );
  };

  const handleDeleteChannel = (id: string) => {
    setFeedback(null);
    deleteMutation.mutate(id, {
      onSuccess: () => setFeedback({ kind: 'ok', message: t('notifications.deleted') }),
      onError: (err) => showError(err, 'notifications.saveError'),
    });
  };

  const handleTestChannel = (id: string) => {
    setFeedback(null);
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

  return (
    <section className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-6 shadow-xl">
      <h2 className="text-lg font-semibold text-recura-white">{t('notifications.title')}</h2>
      <p className="mt-1 text-sm text-recura-slate-muted">{t('notifications.subtitle')}</p>

      {feedback ? (
        <p
          role={feedback.kind === 'error' ? 'alert' : 'status'}
          className={`mt-4 rounded-lg border px-3 py-2 text-sm ${
            feedback.kind === 'error'
              ? 'border-rose-500/40 bg-rose-950/40 text-rose-200'
              : 'border-recura-mint/30 bg-emerald-950/30 text-recura-mint'
          }`}
        >
          {feedback.message}
        </p>
      ) : null}

      <div className="mt-6 space-y-6">
        {/* Email (SMTP) */}
        <div className="rounded-xl border border-recura-surface-elevated bg-recura-navy/60 p-4">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h3 className="text-sm font-semibold text-recura-white">
                {t('notifications.emailTitle')}
              </h3>
              <p className="text-xs text-recura-slate-muted">
                {config?.smtpConfigured
                  ? t('notifications.emailReady')
                  : t('notifications.smtpNotConfigured')}
              </p>
            </div>
            <div className="flex items-center gap-2">
              {emailChannel ? (
                <button
                  type="button"
                  disabled={testMutation.isPending}
                  onClick={() => handleTestChannel(emailChannel.id)}
                  className="rounded-lg border border-recura-surface-elevated bg-recura-surface px-2.5 py-1.5 text-xs font-semibold text-recura-slate-muted hover:text-recura-white disabled:opacity-60"
                >
                  {t('notifications.sendTest')}
                </button>
              ) : null}
              <button
                type="button"
                aria-pressed={emailChannel?.isEnabled ?? false}
                disabled={upsertMutation.isPending}
                onClick={() => handleSaveEmail(!(emailChannel?.isEnabled ?? false))}
                className={`rounded-lg px-3 py-1.5 text-xs font-semibold transition-colors disabled:opacity-60 ${
                  emailChannel?.isEnabled
                    ? 'bg-recura-mint text-recura-navy'
                    : 'border border-recura-surface-elevated bg-recura-surface text-recura-slate-muted hover:text-recura-white'
                }`}
              >
                {emailChannel?.isEnabled ? t('notifications.enabled') : t('notifications.enable')}
              </button>
            </div>
          </div>

          <div className="mt-3 flex flex-col gap-2 sm:flex-row">
            <label htmlFor="notification-email-override" className="sr-only">
              {t('notifications.emailOverrideLabel')}
            </label>
            <input
              id="notification-email-override"
              type="email"
              value={currentEmailOverride}
              onChange={(event) => setEmailOverride(event.target.value)}
              placeholder={t('notifications.emailOverridePlaceholder')}
              className="flex-1 rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-sm text-recura-white placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none"
            />
            <button
              type="button"
              disabled={upsertMutation.isPending}
              onClick={() => handleSaveEmail(emailChannel?.isEnabled ?? true)}
              className="rounded-lg border border-recura-surface-elevated bg-recura-surface px-3 py-2 text-xs font-semibold text-recura-white hover:border-recura-cyan disabled:opacity-60"
            >
              {t('notifications.saveEmail')}
            </button>
          </div>
        </div>

        {/* Webhooks */}
        <div className="rounded-xl border border-recura-surface-elevated bg-recura-navy/60 p-4">
          <h3 className="text-sm font-semibold text-recura-white">
            {t('notifications.webhooksTitle')}
          </h3>
          <p className="mt-0.5 text-xs text-recura-slate-muted">
            {config?.allowLanHttpWebhooks
              ? t('notifications.webhookLanHint')
              : t('notifications.webhookHttpsHint')}
          </p>

          <form onSubmit={handleAddWebhook} className="mt-3 flex flex-col gap-2 sm:flex-row">
            <label htmlFor="notification-webhook-url" className="sr-only">
              {t('notifications.webhookUrlLabel')}
            </label>
            <input
              id="notification-webhook-url"
              type="url"
              required
              value={webhookUrl}
              onChange={(event) => setWebhookUrl(event.target.value)}
              placeholder={t('notifications.webhookUrlPlaceholder')}
              className="flex-1 rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-sm text-recura-white placeholder:text-recura-slate focus:border-recura-cyan focus:outline-none"
            />
            <button
              type="submit"
              disabled={upsertMutation.isPending}
              className="rounded-lg px-4 py-2 text-xs font-semibold text-recura-navy disabled:opacity-60"
              style={{ background: 'var(--recura-gradient)' }}
            >
              {t('notifications.addWebhook')}
            </button>
          </form>

          {webhookChannels.length > 0 ? (
            <ul className="mt-3 space-y-2">
              {webhookChannels.map((channel) => {
                const parsed = parseJsonObject<ParsedWebhookConfig>(channel.configJson);
                return (
                  <li
                    key={channel.id}
                    className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-xs"
                  >
                    <span className="min-w-0 flex-1 truncate font-mono text-recura-white">
                      {parsed?.url ?? channel.configJson}
                    </span>
                    <div className="flex items-center gap-1.5">
                      <button
                        type="button"
                        onClick={() => handleToggleChannel(channel)}
                        className={`rounded-md px-2 py-1 font-semibold ${
                          channel.isEnabled
                            ? 'bg-emerald-950/60 text-recura-mint'
                            : 'bg-recura-surface text-recura-slate-muted'
                        }`}
                      >
                        {channel.isEnabled
                          ? t('notifications.enabled')
                          : t('notifications.disabled')}
                      </button>
                      <button
                        type="button"
                        onClick={() => handleTestChannel(channel.id)}
                        className="rounded-md bg-recura-surface px-2 py-1 font-semibold text-recura-slate-muted hover:text-recura-white"
                      >
                        {t('notifications.sendTest')}
                      </button>
                      <button
                        type="button"
                        onClick={() => handleDeleteChannel(channel.id)}
                        className="rounded-md bg-recura-surface px-2 py-1 font-semibold text-rose-300 hover:text-rose-200"
                      >
                        {t('taxonomies.delete')}
                      </button>
                    </div>
                  </li>
                );
              })}
            </ul>
          ) : (
            <p className="mt-3 text-xs text-recura-slate-muted">
              {t('notifications.webhooksEmpty')}
            </p>
          )}
        </div>

        {/* Web Push */}
        <div className="rounded-xl border border-recura-surface-elevated bg-recura-navy/60 p-4">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h3 className="text-sm font-semibold text-recura-white">
                {t('notifications.webPushTitle')}
              </h3>
              <p className="text-xs text-recura-slate-muted">
                {!config?.webPushConfigured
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
              className="rounded-lg border border-recura-surface-elevated bg-recura-surface px-3 py-1.5 text-xs font-semibold text-recura-white hover:border-recura-cyan disabled:opacity-50"
            >
              {t('notifications.subscribePush')}
            </button>
          </div>

          {webPushChannels.length > 0 ? (
            <ul className="mt-3 space-y-2">
              {webPushChannels.map((channel) => (
                <li
                  key={channel.id}
                  className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-xs"
                >
                  <span className="text-recura-white">{t('notifications.pushDeviceLabel')}</span>
                  <div className="flex items-center gap-1.5">
                    <button
                      type="button"
                      onClick={() => handleTestChannel(channel.id)}
                      className="rounded-md bg-recura-surface px-2 py-1 font-semibold text-recura-slate-muted hover:text-recura-white"
                    >
                      {t('notifications.sendTest')}
                    </button>
                    <button
                      type="button"
                      onClick={() => handleDeleteChannel(channel.id)}
                      className="rounded-md bg-recura-surface px-2 py-1 font-semibold text-rose-300 hover:text-rose-200"
                    >
                      {t('taxonomies.delete')}
                    </button>
                  </div>
                </li>
              ))}
            </ul>
          ) : null}
        </div>

        {/* Recent Logs */}
        <div>
          <h3 className="text-sm font-semibold text-recura-white">
            {t('notifications.logsTitle')}
          </h3>
          {(logsQuery.data ?? []).length === 0 ? (
            <p className="mt-2 text-xs text-recura-slate-muted">{t('notifications.logsEmpty')}</p>
          ) : (
            <ul className="mt-2 space-y-1.5">
              {(logsQuery.data ?? []).slice(0, 10).map((log) => (
                <li
                  key={log.id}
                  className="flex flex-wrap items-center justify-between gap-2 rounded-lg bg-recura-navy px-3 py-2 text-xs"
                >
                  <div className="flex items-center gap-2">
                    <span
                      className={`rounded px-1.5 py-0.5 font-semibold ${
                        log.status === 'Sent'
                          ? 'bg-emerald-950/60 text-recura-mint'
                          : 'bg-rose-950/60 text-rose-200'
                      }`}
                    >
                      {t(`notifications.status.${log.status}`)}
                    </span>
                    <span className="text-recura-white">
                      {t(`notifications.kind.${log.notificationKind}`)}
                    </span>
                    <span className="text-recura-slate-muted">{log.channelType}</span>
                  </div>
                  <span className="text-recura-slate-muted tabular-nums">{log.targetDate}</span>
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </section>
  );
}
