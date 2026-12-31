import { Copy } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import {
  useAdminOidcProvidersQuery,
  useCreateOidcProviderMutation,
  useDeleteOidcProviderMutation,
  useUpdateOidcProviderMutation,
  type AdminOidcProvider,
} from '../../api/oidc';
import { ConfirmDeleteButton } from '../../components/ConfirmDeleteButton';

export interface ManageOidcProvidersProps {
  enabled?: boolean;
}

export function ManageOidcProviders({ enabled = true }: ManageOidcProvidersProps) {
  const { t } = useTranslation();
  const providersQuery = useAdminOidcProvidersQuery(enabled);
  const createMutation = useCreateOidcProviderMutation();
  const updateMutation = useUpdateOidcProviderMutation();
  const deleteMutation = useDeleteOidcProviderMutation();

  const [editingId, setEditingId] = useState<string | null>(null);
  const [slug, setSlug] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [issuer, setIssuer] = useState('');
  const [clientId, setClientId] = useState('');
  const [clientSecret, setClientSecret] = useState('');
  const [scopes, setScopes] = useState('openid profile email');
  const [isEnabled, setIsEnabled] = useState(true);
  const [autoRegister, setAutoRegister] = useState(true);
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);
  const [copiedSlug, setCopiedSlug] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const providers = providersQuery.data ?? [];
  const origin = typeof window !== 'undefined' ? window.location.origin : '';
  const callbackPreview = slug.trim()
    ? `${origin}/api/v1/auth/oidc/${encodeURIComponent(slug.trim().toLowerCase())}/callback`
    : `${origin}/api/v1/auth/oidc/<slug>/callback`;

  const resetForm = () => {
    setEditingId(null);
    setSlug('');
    setDisplayName('');
    setIssuer('');
    setClientId('');
    setClientSecret('');
    setScopes('openid profile email');
    setIsEnabled(true);
    setAutoRegister(true);
    setErrorMessage(null);
  };

  const startEdit = (provider: AdminOidcProvider) => {
    setEditingId(provider.id);
    setSlug(provider.slug);
    setDisplayName(provider.displayName);
    setIssuer(provider.issuer);
    setClientId(provider.clientId);
    setClientSecret('');
    setScopes(provider.scopes);
    setIsEnabled(provider.isEnabled);
    setAutoRegister(provider.autoRegister);
    setErrorMessage(null);
  };

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setErrorMessage(null);
    const payload = {
      slug: slug.trim().toLowerCase(),
      displayName: displayName.trim(),
      issuer: issuer.trim(),
      clientId: clientId.trim(),
      clientSecret: clientSecret.trim() || null,
      scopes: scopes.trim() || 'openid profile email',
      isEnabled,
      autoRegister,
    };

    const onError = (err: unknown) => {
      if (err instanceof ApiError && err.detail) {
        setErrorMessage(err.detail);
      } else {
        setErrorMessage(t('oidcAdmin.saveError'));
      }
    };

    if (editingId) {
      updateMutation.mutate({ id: editingId, payload }, { onSuccess: resetForm, onError });
    } else {
      createMutation.mutate(payload, { onSuccess: resetForm, onError });
    }
  };

  const copyCallback = async (providerSlug: string) => {
    try {
      await navigator.clipboard.writeText(
        `${origin}/api/v1/auth/oidc/${encodeURIComponent(providerSlug)}/callback`,
      );
      setCopiedSlug(providerSlug);
    } catch {
      setCopiedSlug(null);
    }
  };

  const isBusy = createMutation.isPending || updateMutation.isPending;

  return (
    <section aria-labelledby="oidc-admin-title" className="space-y-8">
      <div className="border-b border-[var(--ui-border)] pb-4">
        <h2 id="oidc-admin-title" className="text-lg font-medium text-[var(--ui-text)]">
          {t('oidcAdmin.title')}
        </h2>
        <p className="mt-1 text-sm text-[var(--ui-text-muted)]">{t('oidcAdmin.subtitle')}</p>
      </div>

      <form onSubmit={handleSubmit} className="space-y-4">
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <div>
            <label
              htmlFor="oidc-display-name"
              className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
            >
              {t('oidcAdmin.displayNameLabel')}
            </label>
            <input
              id="oidc-display-name"
              type="text"
              required
              maxLength={100}
              value={displayName}
              onChange={(event) => setDisplayName(event.target.value)}
              placeholder="Authentik"
              className="ui-input"
            />
          </div>
          <div>
            <label
              htmlFor="oidc-slug"
              className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
            >
              {t('oidcAdmin.slugLabel')}
            </label>
            <input
              id="oidc-slug"
              type="text"
              required
              maxLength={64}
              value={slug}
              onChange={(event) => setSlug(event.target.value)}
              placeholder="authentik"
              className="ui-input mono-code"
            />
          </div>
          <div className="sm:col-span-2">
            <label
              htmlFor="oidc-issuer"
              className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
            >
              {t('oidcAdmin.issuerLabel')}
            </label>
            <input
              id="oidc-issuer"
              type="url"
              required
              maxLength={500}
              value={issuer}
              onChange={(event) => setIssuer(event.target.value)}
              placeholder="https://auth.example.com/application/o/recura"
              className="ui-input mono-code"
            />
          </div>
          <div>
            <label
              htmlFor="oidc-client-id"
              className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
            >
              {t('oidcAdmin.clientIdLabel')}
            </label>
            <input
              id="oidc-client-id"
              type="text"
              required
              maxLength={255}
              value={clientId}
              onChange={(event) => setClientId(event.target.value)}
              className="ui-input mono-code"
            />
          </div>
          <div>
            <label
              htmlFor="oidc-client-secret"
              className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
            >
              {t('oidcAdmin.clientSecretLabel')}
            </label>
            <input
              id="oidc-client-secret"
              type="password"
              autoComplete="new-password"
              value={clientSecret}
              onChange={(event) => setClientSecret(event.target.value)}
              placeholder={
                editingId
                  ? t('oidcAdmin.clientSecretKeepPlaceholder')
                  : t('oidcAdmin.clientSecretOptional')
              }
              className="ui-input mono-code"
            />
          </div>
          <div className="sm:col-span-2">
            <label
              htmlFor="oidc-scopes"
              className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
            >
              {t('oidcAdmin.scopesLabel')}
            </label>
            <input
              id="oidc-scopes"
              type="text"
              required
              maxLength={255}
              value={scopes}
              onChange={(event) => setScopes(event.target.value)}
              className="ui-input mono-code"
            />
          </div>
        </div>

        <p className="ui-inset px-3 py-2 text-xs text-[var(--ui-text-secondary)]">
          {t('oidcAdmin.callbackHint')}:{' '}
          <code className="mono-code text-[var(--ui-text)]">{callbackPreview}</code>
        </p>

        <div className="flex flex-wrap gap-5 text-sm text-[var(--ui-text-secondary)]">
          <label className="inline-flex items-center gap-2">
            <input
              type="checkbox"
              checked={isEnabled}
              onChange={(event) => setIsEnabled(event.target.checked)}
            />
            <span>{t('oidcAdmin.enabledLabel')}</span>
          </label>
          <label className="inline-flex items-center gap-2">
            <input
              type="checkbox"
              checked={autoRegister}
              onChange={(event) => setAutoRegister(event.target.checked)}
            />
            <span>{t('oidcAdmin.autoRegisterLabel')}</span>
          </label>
        </div>

        {errorMessage ? (
          <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
            {errorMessage}
          </p>
        ) : null}

        <div className="flex flex-wrap justify-end gap-2">
          {editingId ? (
            <button type="button" onClick={resetForm} className="ui-btn-secondary">
              {t('oidcAdmin.cancelEdit')}
            </button>
          ) : null}
          <button type="submit" disabled={isBusy} className="ui-btn-primary">
            {editingId ? t('oidcAdmin.updateButton') : t('oidcAdmin.addButton')}
          </button>
        </div>
      </form>

      {providers.length === 0 ? (
        <p className="text-xs text-[var(--ui-text-muted)]">{t('oidcAdmin.empty')}</p>
      ) : (
        <ul className="ui-ledger-list">
          {providers.map((provider) => (
            <li
              key={provider.id}
              className="flex flex-wrap items-center justify-between gap-3 py-3 text-xs"
            >
              <div className="min-w-0 flex-1 space-y-0.5">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-medium text-[var(--ui-text)]">{provider.displayName}</span>
                  <span className="mono-code text-[var(--ui-text-muted)]">{provider.slug}</span>
                  <span className="rounded bg-[var(--ui-raised)] px-1.5 py-0.5 text-[11px] text-[var(--ui-text-secondary)]">
                    {provider.isEnabled ? t('notifications.enabled') : t('notifications.disabled')}
                  </span>
                </div>
                <p className="mono-code truncate text-[var(--ui-text-muted)]">{provider.issuer}</p>
              </div>
              <div className="flex shrink-0 flex-wrap items-center gap-1.5">
                <button
                  type="button"
                  onClick={() => void copyCallback(provider.slug)}
                  className="ui-btn-ghost px-2 text-xs"
                >
                  <Copy className="h-3.5 w-3.5" strokeWidth={1.5} aria-hidden="true" />
                  {copiedSlug === provider.slug
                    ? t('oidcAdmin.copiedCallback')
                    : t('oidcAdmin.copyCallback')}
                </button>
                <button
                  type="button"
                  onClick={() => startEdit(provider)}
                  className="ui-btn-secondary px-2.5 text-xs"
                >
                  {t('dashboard.subscriptions.edit')}
                </button>
                <ConfirmDeleteButton
                  itemName={provider.displayName}
                  deleteLabel={t('dashboard.subscriptions.delete')}
                  deleteAriaLabel={t('oidcAdmin.deleteAria', { name: provider.displayName })}
                  confirmLabel={t('dashboard.subscriptions.confirmDelete')}
                  confirmAriaLabel={t('oidcAdmin.confirmDeleteAria', {
                    name: provider.displayName,
                  })}
                  cancelLabel={t('taxonomies.cancelDelete')}
                  isConfirming={confirmDeleteId === provider.id}
                  isPending={deleteMutation.isPending && confirmDeleteId === provider.id}
                  onStartConfirm={() => setConfirmDeleteId(provider.id)}
                  onCancel={() => setConfirmDeleteId(null)}
                  onConfirm={() => {
                    deleteMutation.mutate(provider.id, {
                      onSuccess: () => {
                        setConfirmDeleteId(null);
                        if (editingId === provider.id) {
                          resetForm();
                        }
                      },
                    });
                  }}
                />
              </div>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
