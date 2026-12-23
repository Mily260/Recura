import { useEffect, useRef } from 'react';

export interface ConfirmDeleteButtonProps {
  itemName: string;
  deleteLabel: string;
  deleteAriaLabel: string;
  confirmLabel: string;
  confirmAriaLabel?: string;
  cancelLabel: string;
  deletingLabel?: string;
  isConfirming: boolean;
  isPending: boolean;
  onStartConfirm: () => void;
  onConfirm: () => void;
  onCancel: () => void;
}

export function ConfirmDeleteButton({
  itemName,
  deleteLabel,
  deleteAriaLabel,
  confirmLabel,
  confirmAriaLabel,
  cancelLabel,
  deletingLabel,
  isConfirming,
  isPending,
  onStartConfirm,
  onConfirm,
  onCancel,
}: ConfirmDeleteButtonProps) {
  const cancelRef = useRef<HTMLButtonElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const wasConfirmingRef = useRef(false);

  useEffect(() => {
    if (isConfirming && !wasConfirmingRef.current) {
      cancelRef.current?.focus();
    } else if (!isConfirming && wasConfirmingRef.current) {
      triggerRef.current?.focus();
    }
    wasConfirmingRef.current = isConfirming;
  }, [isConfirming]);

  if (isConfirming) {
    return (
      <div className="inline-flex shrink-0 items-center gap-1.5">
        <button
          ref={cancelRef}
          type="button"
          disabled={isPending}
          onClick={onCancel}
          className="ui-btn-ghost px-2.5 text-xs"
        >
          {cancelLabel}
        </button>
        <button
          type="button"
          disabled={isPending}
          aria-label={confirmAriaLabel ?? `${confirmLabel} ${itemName}`}
          onClick={onConfirm}
          className="ui-btn-danger px-2.5 text-xs"
        >
          {isPending && deletingLabel ? deletingLabel : confirmLabel}
        </button>
      </div>
    );
  }

  return (
    <button
      ref={triggerRef}
      type="button"
      aria-label={deleteAriaLabel}
      onClick={onStartConfirm}
      className="ui-btn-ghost px-2.5 text-xs text-[var(--ui-text-secondary)] hover:bg-[var(--ui-danger-bg)] hover:text-[var(--ui-danger)]"
    >
      {deleteLabel}
    </button>
  );
}
