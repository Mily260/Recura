import { useTranslation } from 'react-i18next';
import type { PriceChangeSummary } from '../api/priceHistory';
import { formatDateOnly, formatMoney, formatPercent } from '../utils/formatMoney';

export interface PriceChangeBadgeProps {
  change: PriceChangeSummary;
  privacyMode: boolean;
}

export function PriceChangeBadge({ change, privacyMode }: PriceChangeBadgeProps) {
  const { t, i18n } = useTranslation();
  const isIncrease = change.percentChange > 0;
  const percent = formatPercent(Math.abs(change.percentChange), i18n.language, 1);

  const label = privacyMode
    ? isIncrease
      ? t('priceHistory.badgeUpHidden')
      : t('priceHistory.badgeDownHidden')
    : isIncrease
      ? t('priceHistory.badgeUp', { percent })
      : t('priceHistory.badgeDown', { percent });

  const title = privacyMode
    ? undefined
    : t('priceHistory.badgeTooltip', {
        from: formatMoney(change.previousAmount, change.currency, i18n.language),
        to: formatMoney(change.currentAmount, change.currency, i18n.language),
        date: formatDateOnly(change.changedOn, i18n.language),
      });

  return (
    <span
      title={title}
      className={`inline-flex shrink-0 items-center rounded px-1.5 py-0.5 text-[11px] font-medium tabular-nums ${
        isIncrease
          ? 'bg-[var(--ui-danger-bg)] text-[var(--ui-danger-text)]'
          : 'bg-[var(--ui-accent-soft)] text-[var(--ui-accent-soft-text)]'
      }`}
    >
      {label}
    </span>
  );
}
