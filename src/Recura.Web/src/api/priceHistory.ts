import { useQuery } from '@tanstack/react-query';
import { apiRequest } from './client';

export interface PricePoint {
  billingDate: string;
  amountOriginal: number;
  currencyOriginal: string;
  paymentRecordId?: string | null;
  amountBase?: number | null;
  netAmountBase?: number | null;
  isManualOverride?: boolean;
  isManualEntry?: boolean;
  isRefunded?: boolean;
}

export interface PriceChangeSummary {
  subscriptionId: string;
  subscriptionName: string;
  previousAmount: number;
  currentAmount: number;
  currency: string;
  percentChange: number;
  changedOn: string;
}

export interface SubscriptionPriceHistoryResponse {
  subscriptionId: string;
  subscriptionName: string;
  baseCurrency: string;
  lifetimeSpendBase: number;
  paymentCount: number;
  skippedOtherBaseCurrencyCount: number;
  points: PricePoint[];
  latestChange: PriceChangeSummary | null;
}

export const PRICE_HISTORY_QUERY_KEYS = {
  all: ['price-history'] as const,
  changes: ['price-history', 'changes'] as const,
  subscription: (id: string) => ['price-history', 'subscription', id] as const,
};

export function usePriceChangesQuery(enabled = true) {
  return useQuery({
    queryKey: PRICE_HISTORY_QUERY_KEYS.changes,
    queryFn: ({ signal }) => apiRequest<PriceChangeSummary[]>('/api/v1/price-changes', { signal }),
    enabled,
    staleTime: 60_000,
    retry: false,
  });
}

export function useSubscriptionPriceHistoryQuery(subscriptionId: string | null) {
  return useQuery({
    queryKey: PRICE_HISTORY_QUERY_KEYS.subscription(subscriptionId ?? ''),
    queryFn: ({ signal }) =>
      apiRequest<SubscriptionPriceHistoryResponse>(
        `/api/v1/subscriptions/${subscriptionId}/price-history`,
        { signal },
      ),
    enabled: Boolean(subscriptionId),
    retry: false,
  });
}
