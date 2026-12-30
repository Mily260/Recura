import { KeyRound, LogOut, Mail, Shield, Trash2, UserPlus } from 'lucide-react';
import { useMemo, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import {
  useAdminCreateUserMutation,
  useAdminDeleteUserMutation,
  useAdminRevokeUserSessionsMutation,
  useAdminSendPasswordResetMutation,
  useAdminUpdateUserRoleMutation,
  useAdminUsersQuery,
  type AdminUserSummary,
} from '../../api/admin';
import { ApiError } from '../../api/client';
import { AdminConfirmDialog } from './AdminConfirmDialog';

const CURRENCY_OPTIONS = ['PLN', 'EUR', 'USD', 'GBP', 'CHF', 'CZK'] as const;

export interface AdminUsersSectionProps {
  currentUserId: string;
  enabled: boolean;
}

export function AdminUsersSection({ currentUserId, enabled }: AdminUsersSectionProps) {
  const { t, i18n } = useTranslation();
  const usersQuery = useAdminUsersQuery(enabled);
  const createUserMutation = useAdminCreateUserMutation();
  const updateRoleMutation = useAdminUpdateUserRoleMutation();
  const revokeSessionsMutation = useAdminRevokeUserSessionsMutation();
  const sendResetMutation = useAdminSendPasswordResetMutation();
  const deleteUserMutation = useAdminDeleteUserMutation();

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [useInviteEmail, setUseInviteEmail] = useState<boolean | null>(null);
  const [isAdmin, setIsAdmin] = useState(false);
  const [baseCurrency, setBaseCurrency] = useState('PLN');
  const [locale, setLocale] = useState<'en' | 'pl'>(i18n.language.startsWith('pl') ? 'pl' : 'en');
  const [feedback, setFeedback] = useState<{ kind: 'success' | 'error'; message: string } | null>(
    null,
  );

  const [revokeTarget, setRevokeTarget] = useState<AdminUserSummary | null>(null);
  const [includeApiTokens, setIncludeApiTokens] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState<AdminUserSummary | null>(null);

  const users = useMemo(() => usersQuery.data?.users ?? [], [usersQuery.data?.users]);
  const emailInviteAvailable = usersQuery.data?.emailInviteAvailable ?? false;
  const effectiveSendInvite = emailInviteAvailable && (useInviteEmail ?? true);

  const stats = useMemo(() => {
    let admins = 0;
    let activeSessions = 0;
    let activeApiTokens = 0;
    for (const user of users) {
      if (user.isAdmin) admins += 1;
      activeSessions += user.activeSessionCount;
      activeApiTokens += user.activeApiTokenCount;
    }
    return { total: users.length, admins, activeSessions, activeApiTokens };
  }, [users]);

  const dateFormatter = useMemo(
    () =>
      new Intl.DateTimeFormat(i18n.language, {
        year: 'numeric',
        month: 'short',
        day: 'numeric',
      }),
    [i18n.language],
  );

  const extractError = (err: unknown, fallbackKey: string) => {
    if (err instanceof ApiError && err.detail) {
      return err.detail;
    }
    return t(fallbackKey);
  };

  const handleCreateSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setFeedback(null);

    const detectedTimezone =
      typeof Intl !== 'undefined'
        ? Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC'
        : 'UTC';

    createUserMutation.mutate(
      {
        email: email.trim(),
        password: effectiveSendInvite ? null : password,
        sendInviteEmail: effectiveSendInvite,
        isAdmin,
        baseCurrency,
        locale,
        timezone: detectedTimezone,
      },
      {
        onSuccess: (response) => {
          setEmail('');
          setPassword('');
          setIsAdmin(false);
          setFeedback({
            kind: 'success',
            message: response.inviteEmailSent
              ? t('admin.users.createdInvited', { email: response.user.email })
              : t('admin.users.createdWithPassword', { email: response.user.email }),
          });
        },
        onError: (err) => {
          setFeedback({
            kind: 'error',
            message: extractError(err, 'admin.users.createError'),
          });
        },
      },
    );
  };

  const handleToggleRole = (target: AdminUserSummary) => {
    setFeedback(null);
    updateRoleMutation.mutate(
      { id: target.id, isAdmin: !target.isAdmin },
      {
        onSuccess: (updated) => {
          setFeedback({
            kind: 'success',
            message: updated.isAdmin
              ? t('admin.users.roleGranted', { email: updated.email })
              : t('admin.users.roleRevoked', { email: updated.email }),
          });
        },
        onError: (err) => {
          setFeedback({
            kind: 'error',
            message: extractError(err, 'admin.users.actionError'),
          });
        },
      },
    );
  };

  const handleSendReset = (target: AdminUserSummary) => {
    setFeedback(null);
    sendResetMutation.mutate(target.id, {
      onSuccess: () => {
        setFeedback({
          kind: 'success',
          message: t('admin.users.resetEmailSent', { email: target.email }),
        });
      },
      onError: (err) => {
        setFeedback({
          kind: 'error',
          message: extractError(err, 'admin.users.actionError'),
        });
      },
    });
  };

  const handleConfirmRevoke = () => {
    if (!revokeTarget) return;
    setFeedback(null);
    const targetEmail = revokeTarget.email;
    revokeSessionsMutation.mutate(
      { id: revokeTarget.id, includeApiTokens },
      {
        onSuccess: (result) => {
          setRevokeTarget(null);
          setIncludeApiTokens(false);
          setFeedback({
            kind: 'success',
            message: t('admin.users.sessionsRevoked', {
              email: targetEmail,
              sessions: result.revokedRefreshTokens,
              tokens: result.revokedApiTokens,
            }),
          });
        },
        onError: (err) => {
          setRevokeTarget(null);
          setFeedback({
            kind: 'error',
            message: extractError(err, 'admin.users.actionError'),
          });
        },
      },
    );
  };

  const handleConfirmDelete = () => {
    if (!deleteTarget) return;
    setFeedback(null);
    const targetEmail = deleteTarget.email;
    deleteUserMutation.mutate(deleteTarget.id, {
      onSuccess: () => {
        setDeleteTarget(null);
        setFeedback({
          kind: 'success',
          message: t('admin.users.deleted', { email: targetEmail }),
        });
      },
      onError: (err) => {
        setDeleteTarget(null);
        setFeedback({
          kind: 'error',
          message: extractError(err, 'admin.users.actionError'),
        });
      },
    });
  };

  return (
    <section aria-labelledby="admin-users-heading" className="space-y-8">
      <div className="space-y-1">
        <h2 id="admin-users-heading" className="text-lg font-medium text-[var(--ui-text)]">
          {t('admin.users.title')}
        </h2>
        <p className="text-sm text-[var(--ui-text-secondary)]">{t('admin.users.subtitle')}</p>
      </div>

      <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        <div className="ui-inset p-3.5">
          <dt className="text-xs text-[var(--ui-text-muted)]">{t('admin.users.stats.total')}</dt>
          <dd className="tabular-nums mt-1 font-display text-2xl font-medium text-[var(--ui-text)]">
            {stats.total}
          </dd>
        </div>
        <div className="ui-inset p-3.5">
          <dt className="text-xs text-[var(--ui-text-muted)]">{t('admin.users.stats.admins')}</dt>
          <dd className="tabular-nums mt-1 font-display text-2xl font-medium text-[var(--ui-text)]">
            {stats.admins}
          </dd>
        </div>
        <div className="ui-inset p-3.5">
          <dt className="text-xs text-[var(--ui-text-muted)]">{t('admin.users.stats.sessions')}</dt>
          <dd className="tabular-nums mt-1 font-display text-2xl font-medium text-[var(--ui-text)]">
            {stats.activeSessions}
          </dd>
        </div>
        <div className="ui-inset p-3.5">
          <dt className="text-xs text-[var(--ui-text-muted)]">
            {t('admin.users.stats.apiTokens')}
          </dt>
          <dd className="tabular-nums mt-1 font-display text-2xl font-medium text-[var(--ui-text)]">
            {stats.activeApiTokens}
          </dd>
        </div>
      </dl>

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

      <form onSubmit={handleCreateSubmit} className="ui-surface-card space-y-4 p-5">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 className="flex items-center gap-2 text-sm font-medium text-[var(--ui-text)]">
            <UserPlus size={16} strokeWidth={1.5} aria-hidden="true" />
            <span>{t('admin.users.createTitle')}</span>
          </h3>

          {emailInviteAvailable ? (
            <div className="ui-segmented" role="group" aria-label={t('admin.users.onboardingMode')}>
              <button
                type="button"
                aria-pressed={effectiveSendInvite}
                onClick={() => setUseInviteEmail(true)}
                className="ui-segmented-btn"
              >
                {t('admin.users.modeInvite')}
              </button>
              <button
                type="button"
                aria-pressed={!effectiveSendInvite}
                onClick={() => setUseInviteEmail(false)}
                className="ui-segmented-btn"
              >
                {t('admin.users.modePassword')}
              </button>
            </div>
          ) : (
            <span className="text-xs text-[var(--ui-text-muted)]">
              {t('admin.users.smtpFallbackNote')}
            </span>
          )}
        </div>

        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <div className="sm:col-span-2">
            <label
              htmlFor="admin-create-email"
              className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
            >
              {t('admin.users.emailLabel')}
            </label>
            <input
              id="admin-create-email"
              type="email"
              required
              autoComplete="off"
              value={email}
              onChange={(event) => setEmail(event.target.value)}
              placeholder="name@example.com"
              className="ui-input"
            />
          </div>

          {!effectiveSendInvite ? (
            <div className="sm:col-span-2">
              <label
                htmlFor="admin-create-password"
                className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
              >
                {t('admin.users.passwordLabel')}
              </label>
              <input
                id="admin-create-password"
                type="password"
                required
                minLength={8}
                maxLength={128}
                autoComplete="new-password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                placeholder={t('admin.users.passwordPlaceholder')}
                className="ui-input"
              />
            </div>
          ) : (
            <div className="flex items-end sm:col-span-2">
              <p className="text-xs leading-relaxed text-[var(--ui-text-secondary)]">
                {t('admin.users.inviteLinkHint')}
              </p>
            </div>
          )}

          <div>
            <label
              htmlFor="admin-create-currency"
              className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
            >
              {t('admin.users.currencyLabel')}
            </label>
            <select
              id="admin-create-currency"
              value={baseCurrency}
              onChange={(event) => setBaseCurrency(event.target.value)}
              className="ui-input"
            >
              {CURRENCY_OPTIONS.map((code) => (
                <option key={code} value={code}>
                  {code}
                </option>
              ))}
            </select>
          </div>

          <div>
            <label
              htmlFor="admin-create-locale"
              className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
            >
              {t('admin.users.localeLabel')}
            </label>
            <select
              id="admin-create-locale"
              value={locale}
              onChange={(event) => setLocale(event.target.value === 'pl' ? 'pl' : 'en')}
              className="ui-input"
            >
              <option value="en">English (EN)</option>
              <option value="pl">Polski (PL)</option>
            </select>
          </div>

          <div className="flex items-end sm:col-span-2">
            <label className="inline-flex cursor-pointer items-center gap-2 text-sm text-[var(--ui-text)]">
              <input
                type="checkbox"
                checked={isAdmin}
                onChange={(event) => setIsAdmin(event.target.checked)}
                className="h-4 w-4 rounded border-[var(--ui-border-strong)]"
              />
              <span>{t('admin.users.grantAdminLabel')}</span>
            </label>
          </div>
        </div>

        <div className="flex justify-end">
          <button type="submit" disabled={createUserMutation.isPending} className="ui-btn-primary">
            {createUserMutation.isPending
              ? t('admin.users.creating')
              : effectiveSendInvite
                ? t('admin.users.inviteButton')
                : t('admin.users.createButton')}
          </button>
        </div>
      </form>

      {usersQuery.isLoading ? (
        <p className="text-sm text-[var(--ui-text-muted)]">{t('admin.loading')}</p>
      ) : usersQuery.isError ? (
        <div role="alert" className="ui-alert-error px-4 py-3 text-sm">
          {t('admin.users.loadError')}
        </div>
      ) : (
        <div
          tabIndex={0}
          role="region"
          aria-labelledby="admin-users-table-caption"
          className="ui-surface-card overflow-x-auto"
        >
          <table className="w-full min-w-[44rem] border-collapse text-left text-sm">
            <caption id="admin-users-table-caption" className="sr-only">
              {t('admin.users.title')}
            </caption>
            <thead className="border-b border-[var(--ui-border)] bg-[var(--ui-surface-low)] text-xs font-medium text-[var(--ui-text-muted)]">
              <tr>
                <th scope="col" className="px-4 py-3">
                  {t('admin.users.columns.user')}
                </th>
                <th scope="col" className="px-4 py-3">
                  {t('admin.users.columns.auth')}
                </th>
                <th scope="col" className="px-4 py-3">
                  {t('admin.users.columns.usage')}
                </th>
                <th scope="col" className="px-4 py-3">
                  {t('admin.users.columns.created')}
                </th>
                <th scope="col" className="px-4 py-3 text-right">
                  {t('admin.users.columns.actions')}
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[var(--ui-border)]">
              {users.map((user) => {
                const isSelf = user.id === currentUserId;
                const roleLocked = isSelf || (user.isAdmin && user.isConfiguredAdmin);
                return (
                  <tr key={user.id} className="align-top">
                    <th scope="row" className="px-4 py-3.5 font-normal">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="font-medium text-[var(--ui-text)]">{user.email}</span>
                        {user.isAdmin ? (
                          <span className="inline-flex items-center rounded-full bg-[var(--ui-accent-soft)] px-2 py-0.5 text-[11px] font-medium text-[var(--ui-accent-soft-text)]">
                            {t('admin.users.badgeAdmin')}
                          </span>
                        ) : null}
                        {isSelf ? (
                          <span className="inline-flex items-center rounded-full border border-[var(--ui-border)] px-2 py-0.5 text-[11px] text-[var(--ui-text-muted)]">
                            {t('admin.users.badgeYou')}
                          </span>
                        ) : null}
                        {user.isConfiguredAdmin ? (
                          <span className="mono-code text-[11px] text-[var(--ui-text-muted)]">
                            ADMIN_EMAIL
                          </span>
                        ) : null}
                      </div>
                      <p className="mt-0.5 text-xs text-[var(--ui-text-muted)]">
                        {user.baseCurrency} · {user.locale.toUpperCase()} · {user.timezone}
                      </p>
                    </th>
                    <td className="px-4 py-3.5 text-xs text-[var(--ui-text-secondary)]">
                      <div className="flex flex-wrap gap-1.5">
                        {user.hasPassword ? (
                          <span className="rounded border border-[var(--ui-border)] px-2 py-0.5">
                            {t('admin.users.authPassword')}
                          </span>
                        ) : null}
                        {user.oidcProviders.map((provider) => (
                          <span
                            key={provider}
                            className="rounded border border-[var(--ui-border)] bg-[var(--ui-surface-low)] px-2 py-0.5"
                          >
                            {provider}
                          </span>
                        ))}
                        {!user.hasPassword && user.oidcProviders.length === 0 ? (
                          <span className="text-[var(--ui-warning)]">
                            {t('admin.users.authPendingInvite')}
                          </span>
                        ) : null}
                      </div>
                    </td>
                    <td className="tabular-nums px-4 py-3.5 text-xs text-[var(--ui-text-secondary)]">
                      <div>
                        {t('admin.users.usageSubs', { count: user.activeSubscriptionCount })} ·{' '}
                        {t('admin.users.usageChannels', {
                          count: user.enabledNotificationChannelCount,
                        })}
                      </div>
                      <div className="mt-0.5 text-[var(--ui-text-muted)]">
                        {t('admin.users.usageSessions', { count: user.activeSessionCount })} ·{' '}
                        {t('admin.users.usageTokens', { count: user.activeApiTokenCount })}
                      </div>
                    </td>
                    <td className="tabular-nums px-4 py-3.5 text-xs whitespace-nowrap text-[var(--ui-text-muted)]">
                      {dateFormatter.format(new Date(user.createdAt))}
                    </td>
                    <td className="px-4 py-3.5">
                      <div className="flex flex-wrap justify-end gap-1">
                        <button
                          type="button"
                          disabled={roleLocked || updateRoleMutation.isPending}
                          title={
                            isSelf
                              ? t('admin.users.cannotChangeOwnRole')
                              : user.isConfiguredAdmin && user.isAdmin
                                ? t('admin.users.pinnedAdminHint')
                                : undefined
                          }
                          aria-label={
                            user.isAdmin
                              ? t('admin.users.revokeAdminAria', { email: user.email })
                              : t('admin.users.grantAdminAria', { email: user.email })
                          }
                          onClick={() => handleToggleRole(user)}
                          className="ui-btn-ghost px-2 text-xs"
                        >
                          <Shield size={14} strokeWidth={1.5} aria-hidden="true" />
                          <span>
                            {user.isAdmin
                              ? t('admin.users.demoteButton')
                              : t('admin.users.promoteButton')}
                          </span>
                        </button>

                        {emailInviteAvailable ? (
                          <button
                            type="button"
                            disabled={sendResetMutation.isPending}
                            aria-label={t('admin.users.sendResetAria', { email: user.email })}
                            onClick={() => handleSendReset(user)}
                            className="ui-btn-ghost px-2 text-xs"
                          >
                            <Mail size={14} strokeWidth={1.5} aria-hidden="true" />
                            <span>{t('admin.users.sendResetButton')}</span>
                          </button>
                        ) : null}

                        <button
                          type="button"
                          aria-label={t('admin.users.revokeSessionsAria', { email: user.email })}
                          onClick={() => {
                            setIncludeApiTokens(false);
                            setRevokeTarget(user);
                          }}
                          className="ui-btn-ghost px-2 text-xs"
                        >
                          <LogOut size={14} strokeWidth={1.5} aria-hidden="true" />
                          <span>{t('admin.users.revokeSessionsButton')}</span>
                        </button>

                        <button
                          type="button"
                          disabled={isSelf}
                          title={isSelf ? t('admin.users.cannotDeleteSelf') : undefined}
                          aria-label={t('admin.users.deleteAria', { email: user.email })}
                          onClick={() => setDeleteTarget(user)}
                          className="ui-btn-ghost px-2 text-xs text-[var(--ui-danger)] hover:bg-[var(--ui-danger-bg)] hover:text-[var(--ui-danger-text)]"
                        >
                          <Trash2 size={14} strokeWidth={1.5} aria-hidden="true" />
                          <span>{t('admin.users.deleteButton')}</span>
                        </button>
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      <AdminConfirmDialog
        open={revokeTarget !== null}
        title={t('admin.users.revokeDialog.title')}
        description={t('admin.users.revokeDialog.description', {
          email: revokeTarget?.email ?? '',
        })}
        confirmLabel={
          revokeSessionsMutation.isPending
            ? t('admin.users.revokeDialog.confirming')
            : t('admin.users.revokeDialog.confirm')
        }
        cancelLabel={t('admin.cancel')}
        tone="primary"
        isPending={revokeSessionsMutation.isPending}
        onConfirm={handleConfirmRevoke}
        onClose={() => setRevokeTarget(null)}
      >
        <label className="ui-inset flex cursor-pointer items-start gap-2.5 p-3 text-sm text-[var(--ui-text)]">
          <input
            type="checkbox"
            checked={includeApiTokens}
            onChange={(event) => setIncludeApiTokens(event.target.checked)}
            className="mt-0.5 h-4 w-4 shrink-0 rounded border-[var(--ui-border-strong)]"
          />
          <span className="space-y-0.5">
            <span className="flex items-center gap-1.5 font-medium">
              <KeyRound size={14} strokeWidth={1.5} aria-hidden="true" />
              <span>{t('admin.users.revokeDialog.includePatLabel')}</span>
            </span>
            <span className="block text-xs text-[var(--ui-text-muted)]">
              {t('admin.users.revokeDialog.includePatHint', {
                count: revokeTarget?.activeApiTokenCount ?? 0,
              })}
            </span>
          </span>
        </label>
      </AdminConfirmDialog>

      <AdminConfirmDialog
        open={deleteTarget !== null}
        title={t('admin.users.deleteDialog.title')}
        description={t('admin.users.deleteDialog.description', {
          email: deleteTarget?.email ?? '',
        })}
        confirmLabel={
          deleteUserMutation.isPending
            ? t('admin.users.deleteDialog.confirming')
            : t('admin.users.deleteDialog.confirm')
        }
        cancelLabel={t('admin.cancel')}
        tone="danger"
        isPending={deleteUserMutation.isPending}
        onConfirm={handleConfirmDelete}
        onClose={() => setDeleteTarget(null)}
      />
    </section>
  );
}
