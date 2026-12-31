import { Copy } from 'lucide-react';
import { useEffect, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import {
  useApiTokensQuery,
  useCreateApiTokenMutation,
  useRevokeApiTokenMutation,
  type ApiTokenScope,
} from '../../api/apiTokens';
import { ConfirmDeleteButton } from '../../components/ConfirmDeleteButton';
import { formatDateTimeUtc } from '../../utils/formatMoney';

export interface ManageApiTokensProps {
  isActive?: boolean;
}

export function ManageApiTokens({ isActive = true }: ManageApiTokensProps) {
  const { t, i18n } = useTranslation();
  const tokensQuery = useApiTokensQuery(isActive);
  const createMutation = useCreateApiTokenMutation();
  const revokeMutation = useRevokeApiTokenMutation();

  const [name, setName] = useState('');
  const [scope, setScope] = useState<ApiTokenScope>('ReadOnly');
  const [expiresInDays, setExpiresInDays] = useState('90');
  const [revealedToken, setRevealedToken] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);
  const [confirmRevokeId, setConfirmRevokeId] = useState<string | null>(null);

  useEffect(() => {
    if (!isActive) {
      setRevealedToken(null);
      setCopied(false);
    }
  }, [isActive]);

  const tokens = tokensQuery.data ?? [];

  const handleCreate = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const trimmed = name.trim();
    if (!trimmed) {
      return;
    }
    const parsedDays = expiresInDays.trim() === '' ? null : Number.parseInt(expiresInDays, 10);
    createMutation.mutate(
      {
        name: trimmed,
        scope,
        expiresInDays: parsedDays && parsedDays > 0 ? parsedDays : null,
      },
      {
        onSuccess: (res) => {
          setName('');
          setRevealedToken(res.plaintextToken);
          setCopied(false);
        },
      },
    );
  };

  const handleCopy = async () => {
    if (!revealedToken) {
      return;
    }
    try {
      await navigator.clipboard.writeText(revealedToken);
      setCopied(true);
    } catch {
      setCopied(false);
    }
  };

  return (
    <section aria-labelledby="api-tokens-title" className="space-y-6">
      <div className="border-b border-[var(--ui-border)] pb-4">
        <h2 id="api-tokens-title" className="text-lg font-medium text-[var(--ui-text)]">
          {t('apiTokens.title')}
        </h2>
        <p className="mt-1 text-sm text-[var(--ui-text-muted)]">{t('apiTokens.subtitle')}</p>
      </div>

      {revealedToken ? (
        <div className="ui-inset space-y-2 p-4">
          <label
            htmlFor="api-token-revealed"
            className="block text-sm font-medium text-[var(--ui-text)]"
          >
            {t('apiTokens.createdLabel')}
          </label>
          <div className="flex gap-2">
            <input
              id="api-token-revealed"
              readOnly
              value={revealedToken}
              onFocus={(event) => event.currentTarget.select()}
              className="ui-input mono-code min-w-0 flex-1 py-2 text-xs"
            />
            <button type="button" onClick={() => void handleCopy()} className="ui-btn-secondary">
              <Copy className="h-4 w-4" strokeWidth={1.5} aria-hidden="true" />
              {copied ? t('apiTokens.copied') : t('apiTokens.copy')}
            </button>
            <button
              type="button"
              onClick={() => {
                setRevealedToken(null);
                setCopied(false);
              }}
              className="ui-btn-ghost"
            >
              {t('apiTokens.dismiss')}
            </button>
          </div>
          <p className="text-xs text-[var(--ui-text-muted)]">{t('apiTokens.shownOnce')}</p>
        </div>
      ) : null}

      <form onSubmit={handleCreate} className="grid grid-cols-1 gap-3 sm:grid-cols-3">
        <div className="min-w-0">
          <label
            htmlFor="api-token-name"
            className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
          >
            {t('apiTokens.nameLabel')}
          </label>
          <input
            id="api-token-name"
            type="text"
            required
            maxLength={100}
            value={name}
            onChange={(event) => setName(event.target.value)}
            placeholder={t('apiTokens.namePlaceholder')}
            className="ui-input"
          />
        </div>
        <div>
          <label
            htmlFor="api-token-scope"
            className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
          >
            {t('apiTokens.scopeLabel')}
          </label>
          <select
            id="api-token-scope"
            value={scope}
            onChange={(event) => setScope(event.target.value as ApiTokenScope)}
            className="ui-input"
          >
            <option value="ReadOnly">{t('apiTokens.scopes.ReadOnly')}</option>
            <option value="ReadWrite">{t('apiTokens.scopes.ReadWrite')}</option>
          </select>
        </div>
        <div>
          <label
            htmlFor="api-token-expiry"
            className="mb-1 block text-xs font-medium text-[var(--ui-text-secondary)]"
          >
            {t('apiTokens.expiryLabel')}
          </label>
          <select
            id="api-token-expiry"
            value={expiresInDays}
            onChange={(event) => setExpiresInDays(event.target.value)}
            className="ui-input"
          >
            <option value="30">{t('apiTokens.expiryOptions.days30')}</option>
            <option value="90">{t('apiTokens.expiryOptions.days90')}</option>
            <option value="365">{t('apiTokens.expiryOptions.days365')}</option>
            <option value="">{t('apiTokens.expiryOptions.never')}</option>
          </select>
        </div>
        <div className="flex justify-end sm:col-span-3">
          <button type="submit" disabled={createMutation.isPending} className="ui-btn-primary">
            {t('apiTokens.createButton')}
          </button>
        </div>
      </form>

      {createMutation.isError || revokeMutation.isError ? (
        <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
          {t('apiTokens.error')}
        </p>
      ) : null}

      {tokens.length === 0 ? (
        <p className="text-xs text-[var(--ui-text-muted)]">{t('apiTokens.empty')}</p>
      ) : (
        <ul className="ui-ledger-list">
          {tokens.map((token) => (
            <li
              key={token.id}
              className="flex flex-wrap items-center justify-between gap-3 py-3 text-xs"
            >
              <div className="min-w-0 flex-1 space-y-0.5">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-medium text-[var(--ui-text)]">{token.name}</span>
                  <span className="mono-code text-[var(--ui-text-muted)]">
                    {token.tokenPrefix}…
                  </span>
                  <span className="rounded bg-[var(--ui-raised)] px-1.5 py-0.5 text-[11px] font-medium text-[var(--ui-text-secondary)]">
                    {t(`apiTokens.scopes.${token.scope}`)}
                  </span>
                </div>
                <p className="text-[var(--ui-text-muted)]">
                  {token.lastUsedAt
                    ? t('apiTokens.lastUsed', {
                        date: formatDateTimeUtc(token.lastUsedAt, i18n.language),
                      })
                    : t('apiTokens.neverUsed')}
                  {token.expiresAt
                    ? ` · ${t('apiTokens.expiresAt', {
                        date: formatDateTimeUtc(token.expiresAt, i18n.language),
                      })}`
                    : ''}
                </p>
              </div>
              <ConfirmDeleteButton
                itemName={token.name}
                deleteLabel={t('apiTokens.revoke')}
                deleteAriaLabel={t('apiTokens.revokeAria', { name: token.name })}
                confirmLabel={t('apiTokens.confirmRevoke')}
                confirmAriaLabel={t('apiTokens.confirmRevokeAria', { name: token.name })}
                cancelLabel={t('taxonomies.cancelDelete')}
                isConfirming={confirmRevokeId === token.id}
                isPending={revokeMutation.isPending && confirmRevokeId === token.id}
                onStartConfirm={() => setConfirmRevokeId(token.id)}
                onCancel={() => setConfirmRevokeId(null)}
                onConfirm={() => {
                  revokeMutation.mutate(token.id, {
                    onSuccess: () => setConfirmRevokeId(null),
                  });
                }}
              />
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
