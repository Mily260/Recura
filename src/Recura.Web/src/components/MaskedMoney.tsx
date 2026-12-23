import { formatMoney } from '../utils/formatMoney';

export interface MaskedMoneyProps {
  amount: number;
  currency: string;
  locale: string;
  privacyMode: boolean;
  hiddenLabel: string;
  className?: string;
}

export function MaskedMoney({
  amount,
  currency,
  locale,
  privacyMode,
  hiddenLabel,
  className,
}: MaskedMoneyProps) {
  if (privacyMode) {
    return (
      <span className={className ? `${className} tabular-nums` : 'tabular-nums'}>
        <span aria-hidden="true" className="select-none tracking-[0.12em]">
          ••••
        </span>
        <span className="sr-only">{hiddenLabel}</span>
      </span>
    );
  }

  const formatted = formatMoney(amount, currency, locale);
  return (
    <span className={className ? `${className} tabular-nums` : 'tabular-nums'}>{formatted}</span>
  );
}
