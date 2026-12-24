import { useTranslation } from 'react-i18next';
import { useSubscriptionPriceHistoryQuery } from '../../api/priceHistory';
import { MaskedMoney } from '../../components/MaskedMoney';
import { PriceChangeBadge } from '../../components/PriceChangeBadge';
import { formatDateOnly, formatMoney, formatShortDate } from '../../utils/formatMoney';

export interface SubscriptionPriceHistorySectionProps {
  subscriptionId: string;
  privacyMode: boolean;
}

const CHART_W = 320;
const CHART_H = 88;
const PAD_X = 10;
const PAD_Y = 12;

export function SubscriptionPriceHistorySection({
  subscriptionId,
  privacyMode,
}: SubscriptionPriceHistorySectionProps) {
  const { t, i18n } = useTranslation();
  const query = useSubscriptionPriceHistoryQuery(subscriptionId);
  const hiddenLabel = t('privacy.hiddenValue');

  if (query.isLoading) {
    return (
      <section aria-busy="true" className="border-t border-[var(--ui-border)] pt-5">
        <div className="h-4 w-32 rounded bg-[var(--ui-raised)]" />
      </section>
    );
  }

  if (query.isError || !query.data) {
    return null;
  }

  const history = query.data;
  const points = history.points;

  const amounts = points.map((p) => p.amountOriginal);
  const minVal = amounts.length > 0 ? Math.min(...amounts) : 0;
  const maxVal = amounts.length > 0 ? Math.max(...amounts) : 0;
  const span = maxVal - minVal;

  const coords = points.map((point, index) => {
    const x =
      points.length > 1
        ? PAD_X + (index / (points.length - 1)) * (CHART_W - PAD_X * 2)
        : CHART_W / 2;
    const normalizedY = span > 0 ? (point.amountOriginal - minVal) / span : 0.5;
    const y = CHART_H - PAD_Y - normalizedY * (CHART_H - PAD_Y * 2);
    return { x, y, point };
  });

  const polylinePoints = coords.map((c) => `${c.x.toFixed(1)},${c.y.toFixed(1)}`).join(' ');
  const chartCurrency = points.length > 0 ? points[points.length - 1].currencyOriginal : '';

  return (
    <section
      aria-labelledby="sub-price-history-title"
      className="space-y-4 border-t border-[var(--ui-border)] pt-5"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3
          id="sub-price-history-title"
          className="text-xs font-medium tracking-wide text-[var(--ui-text-muted)] uppercase"
        >
          {t('priceHistory.title')}
        </h3>
        {history.latestChange ? (
          <PriceChangeBadge change={history.latestChange} privacyMode={privacyMode} />
        ) : null}
      </div>

      <div className="flex flex-wrap items-baseline justify-between gap-3 rounded-lg border border-[var(--ui-border)] bg-[var(--ui-surface-low)] px-3.5 py-2.5">
        <div>
          <p className="text-xs text-[var(--ui-text-muted)]">{t('priceHistory.lifetimeSpend')}</p>
          <p className="mt-0.5 text-base font-medium text-[var(--ui-text)]">
            <MaskedMoney
              amount={history.lifetimeSpendBase}
              currency={history.baseCurrency}
              locale={i18n.language}
              privacyMode={privacyMode}
              hiddenLabel={hiddenLabel}
            />
          </p>
        </div>
        <p className="text-xs text-[var(--ui-text-muted)] tabular-nums">
          {t('priceHistory.paymentsCount', { count: history.paymentCount })}
        </p>
      </div>

      {history.skippedOtherBaseCurrencyCount > 0 ? (
        <p className="text-xs text-[var(--ui-text-muted)]">
          {t('priceHistory.skippedOtherBase', { count: history.skippedOtherBaseCurrencyCount })}
        </p>
      ) : null}

      {points.length === 0 ? (
        <p className="text-xs text-[var(--ui-text-muted)]">{t('priceHistory.empty')}</p>
      ) : points.length === 1 ? (
        <p className="text-xs text-[var(--ui-text-secondary)]">
          {formatDateOnly(points[0].billingDate, i18n.language)}
          {' · '}
          <MaskedMoney
            amount={points[0].amountOriginal}
            currency={points[0].currencyOriginal}
            locale={i18n.language}
            privacyMode={privacyMode}
            hiddenLabel={hiddenLabel}
            className="font-medium text-[var(--ui-text)]"
          />
        </p>
      ) : privacyMode ? (
        <p className="text-xs text-[var(--ui-text-muted)]">{t('priceHistory.chartHidden')}</p>
      ) : (
        <div className="space-y-1.5">
          <div className="flex items-center justify-between text-[11px] text-[var(--ui-text-muted)] tabular-nums">
            <span>
              {t('priceHistory.rangeMin', {
                value: formatMoney(minVal, chartCurrency, i18n.language),
              })}
            </span>
            <span>
              {t('priceHistory.rangeMax', {
                value: formatMoney(maxVal, chartCurrency, i18n.language),
              })}
            </span>
          </div>
          <svg
            viewBox={`0 0 ${CHART_W} ${CHART_H}`}
            role="img"
            aria-label={t('priceHistory.chartAria', { count: points.length })}
            className="h-24 w-full rounded-md border border-[var(--ui-border)] bg-[var(--ui-surface)]"
          >
            <polyline
              fill="none"
              stroke="var(--ui-accent)"
              strokeWidth="2"
              strokeLinecap="round"
              strokeLinejoin="round"
              points={polylinePoints}
            />
            {coords.map(({ x, y, point }, idx) => (
              <circle
                key={`${point.billingDate}-${idx}`}
                cx={x}
                cy={y}
                r="3.2"
                fill="var(--ui-surface)"
                stroke="var(--ui-accent)"
                strokeWidth="2"
              >
                <title>
                  {`${formatDateOnly(point.billingDate, i18n.language)}: ${formatMoney(point.amountOriginal, point.currencyOriginal, i18n.language)}`}
                </title>
              </circle>
            ))}
          </svg>
          <div className="flex items-center justify-between text-[11px] text-[var(--ui-text-muted)] tabular-nums">
            <span>{formatShortDate(points[0].billingDate, i18n.language)}</span>
            <span>{formatShortDate(points[points.length - 1].billingDate, i18n.language)}</span>
          </div>
        </div>
      )}
    </section>
  );
}
