import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useForgotPasswordMutation, useResetPasswordMutation } from '../../api/auth';
import { ApiError } from '../../api/client';

interface PasswordResetPanelProps {
  /** Reset token from the e-mail link; absent means the "request a link" step. */
  token: string | null;
  onBack: () => void;
}

export function PasswordResetPanel({ token, onBack }: PasswordResetPanelProps) {
  const { t } = useTranslation();
  const forgotMutation = useForgotPasswordMutation();
  const resetMutation = useResetPasswordMutation();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (token) {
      resetMutation.mutate({ token, newPassword: password });
    } else {
      forgotMutation.mutate({ email });
    }
  };

  const backButton = (
    <button type="button" onClick={onBack} className="ui-btn-secondary mt-2 w-full py-2.5">
      {t('auth.backToLogin')}
    </button>
  );

  if (resetMutation.isSuccess) {
    return (
      <div className="space-y-4">
        <p role="status" className="ui-inset px-3 py-2 text-sm text-[var(--ui-text-secondary)]">
          {t('auth.reset.done')}
        </p>
        {backButton}
      </div>
    );
  }

  if (forgotMutation.isSuccess) {
    return (
      <div className="space-y-4">
        <p role="status" className="ui-inset px-3 py-2 text-sm text-[var(--ui-text-secondary)]">
          {t('auth.forgot.sent')}
        </p>
        {backButton}
      </div>
    );
  }

  const isPending = forgotMutation.isPending || resetMutation.isPending;
  const error = token ? resetMutation.error : forgotMutation.error;
  const errorMessage = !error
    ? null
    : token && error instanceof ApiError && error.status === 400
      ? t('auth.reset.invalid')
      : t('auth.errors.generic');

  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      {token ? (
        <div>
          <label
            htmlFor="reset-password"
            className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
          >
            {t('auth.reset.passwordLabel')}
          </label>
          <p id="reset-password-hint" className="mb-1.5 text-xs text-[var(--ui-text-muted)]">
            {t('auth.passwordHint')}
          </p>
          <input
            id="reset-password"
            type="password"
            autoComplete="new-password"
            minLength={8}
            maxLength={128}
            required
            aria-describedby="reset-password-hint"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            className="ui-input py-2.5"
          />
        </div>
      ) : (
        <div>
          <p className="mb-3 text-sm text-[var(--ui-text-secondary)]">{t('auth.forgot.hint')}</p>
          <label
            htmlFor="forgot-email"
            className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
          >
            {t('auth.emailLabel')}
          </label>
          <input
            id="forgot-email"
            type="email"
            autoComplete="username"
            spellCheck={false}
            required
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            placeholder={t('auth.emailPlaceholder')}
            className="ui-input py-2.5"
          />
        </div>
      )}

      {errorMessage ? (
        <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-sm">
          {errorMessage}
        </p>
      ) : null}

      <button type="submit" disabled={isPending} className="ui-btn-primary mt-2 w-full py-2.5">
        {token
          ? isPending
            ? t('auth.reset.submitting')
            : t('auth.reset.submit')
          : isPending
            ? t('auth.forgot.submitting')
            : t('auth.forgot.submit')}
      </button>
      {backButton}
    </form>
  );
}
