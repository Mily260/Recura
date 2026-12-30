import { useEffect, useId, useRef, type ReactNode } from 'react';

export interface AdminConfirmDialogProps {
  open: boolean;
  title: string;
  description: string;
  confirmLabel: string;
  cancelLabel: string;
  tone?: 'danger' | 'primary';
  isPending?: boolean;
  children?: ReactNode;
  onConfirm: () => void;
  onClose: () => void;
}

export function AdminConfirmDialog({
  open,
  title,
  description,
  confirmLabel,
  cancelLabel,
  tone = 'danger',
  isPending = false,
  children,
  onConfirm,
  onClose,
}: AdminConfirmDialogProps) {
  const titleId = useId();
  const dialogRef = useRef<HTMLDialogElement>(null);
  const cancelRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) {
      return;
    }

    const handleCancel = (event: Event) => {
      event.preventDefault();
      if (!isPending) {
        onClose();
      }
    };

    dialog.addEventListener('cancel', handleCancel);
    return () => {
      dialog.removeEventListener('cancel', handleCancel);
    };
  }, [isPending, onClose]);

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) {
      return;
    }

    if (open) {
      if (!dialog.open) {
        if (typeof dialog.showModal === 'function') {
          dialog.showModal();
        } else {
          dialog.setAttribute('open', '');
        }
        cancelRef.current?.focus();
      }
    } else if (dialog.open) {
      if (typeof dialog.close === 'function') {
        dialog.close();
      } else {
        dialog.removeAttribute('open');
      }
    }
  }, [open]);

  if (!open) {
    return null;
  }

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      className="m-auto w-[calc(100%-2rem)] max-w-md rounded-xl border border-[var(--ui-border-strong)] bg-[var(--ui-surface)] p-6 text-[var(--ui-text)]"
    >
      <div className="space-y-4">
        <div className="space-y-1.5">
          <h3 id={titleId} className="font-display text-xl font-medium text-[var(--ui-text)]">
            {title}
          </h3>
          <p className="text-sm leading-relaxed text-[var(--ui-text-secondary)]">{description}</p>
        </div>

        {children}

        <div className="flex flex-wrap justify-end gap-2 pt-2">
          <button
            ref={cancelRef}
            type="button"
            disabled={isPending}
            onClick={onClose}
            className="ui-btn-secondary"
          >
            {cancelLabel}
          </button>
          <button
            type="button"
            disabled={isPending}
            onClick={onConfirm}
            className={tone === 'danger' ? 'ui-btn-danger' : 'ui-btn-primary'}
          >
            {confirmLabel}
          </button>
        </div>
      </div>
    </dialog>
  );
}
