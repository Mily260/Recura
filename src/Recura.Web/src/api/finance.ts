import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiRequest } from './client';
import type { BudgetSummaryResponse } from './coreTypes';
import { PRICE_HISTORY_QUERY_KEYS } from './priceHistory';
import { CORE_QUERY_KEYS } from './subscriptions';

export type ShareSplitType = 'Equal' | 'FixedAmount' | 'Percentage';

export interface SubscriptionShareInput {
  participantName: string;
  participantEmail?: string | null;
  splitType: ShareSplitType;
  splitValue: number;
  isActive: boolean;
}

export interface SubscriptionShare {
  id: string;
  participantName: string;
  participantEmail: string | null;
  linkedUserId: string | null;
  splitType: ShareSplitType;
  splitValue: number;
  isActive: boolean;
  calculatedAmountOriginal: number;
}

export interface SubscriptionSharesResponse {
  subscriptionId: string;
  fullAmountOriginal: number;
  ownerAmountOriginal: number;
  currency: string;
  shares: SubscriptionShare[];
}

export interface ShareSettlement {
  id: string;
  paymentRecordId: string;
  subscriptionId: string;
  subscriptionName: string;
  billingDate: string;
  participantName: string;
  amountOriginal: number;
  currencyOriginal: string;
  amountBase: number;
  currencyBase: string;
  isPaid: boolean;
  paidAt: string | null;
}

export interface SettlementsListResponse {
  baseCurrency: string;
  pendingTotalBase: number;
  pendingCount: number;
  items: ShareSettlement[];
}

export interface PaymentRecord {
  id: string;
  subscriptionId: string;
  subscriptionName: string;
  billingDate: string;
  amountOriginal: number;
  currencyOriginal: string;
  exchangeRateUsed: number;
  amountBase: number;
  currencyBase: string;
  createdAt: string;
  isManualOverride: boolean;
  isManualEntry: boolean;
  isRefunded: boolean;
  refundedAmountBase: number | null;
  netAmountBase: number;
  notes: string | null;
  settlements: ShareSettlement[];
}

export interface CreateManualPaymentRecordRequest {
  subscriptionId: string;
  billingDate: string;
  amountOriginal: number;
  currencyOriginal: string;
  exchangeRateUsed?: number | null;
  amountBase?: number | null;
  notes?: string | null;
}

export interface UpdatePaymentRecordRequest {
  amountOriginal?: number | null;
  exchangeRateUsed?: number | null;
  amountBase?: number | null;
  isRefunded: boolean;
  refundedAmountBase?: number | null;
  notes?: string | null;
}

export interface UpdateBudgetsRequest {
  overallMonthlyLimit: number | null;
  categoryLimits: Array<{ categoryId: string; monthlyBudgetLimit: number | null }>;
}

export const FINANCE_QUERY_KEYS = {
  budgets: ['budgets'] as const,
  shares: (subscriptionId: string) => ['shares', subscriptionId] as const,
  settlements: (params?: { subscriptionId?: string; unpaidOnly?: boolean }) =>
    ['settlements', params ?? {}] as const,
  paymentRecords: (subscriptionId?: string) =>
    ['payment-records', subscriptionId ?? 'all'] as const,
};

export function useBudgetsQuery(enabled = true) {
  return useQuery({
    queryKey: FINANCE_QUERY_KEYS.budgets,
    queryFn: ({ signal }) => apiRequest<BudgetSummaryResponse>('/api/v1/budgets', { signal }),
    enabled,
    staleTime: 30_000,
    retry: false,
  });
}

export function useUpdateBudgetsMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: UpdateBudgetsRequest) =>
      apiRequest<BudgetSummaryResponse>('/api/v1/budgets', {
        method: 'PUT',
        body: payload,
      }),
    onSuccess: (data) => {
      queryClient.setQueryData(FINANCE_QUERY_KEYS.budgets, data);
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.categories });
    },
  });
}

export function useSubscriptionSharesQuery(subscriptionId: string | null) {
  return useQuery({
    queryKey: FINANCE_QUERY_KEYS.shares(subscriptionId ?? ''),
    queryFn: ({ signal }) =>
      apiRequest<SubscriptionSharesResponse>(`/api/v1/subscriptions/${subscriptionId}/shares`, {
        signal,
      }),
    enabled: Boolean(subscriptionId),
    retry: false,
  });
}

export function useUpsertSubscriptionSharesMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      subscriptionId,
      shares,
    }: {
      subscriptionId: string;
      shares: SubscriptionShareInput[];
    }) =>
      apiRequest<SubscriptionSharesResponse>(`/api/v1/subscriptions/${subscriptionId}/shares`, {
        method: 'PUT',
        body: { shares },
      }),
    onSuccess: (data, variables) => {
      queryClient.setQueryData(FINANCE_QUERY_KEYS.shares(variables.subscriptionId), data);
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: FINANCE_QUERY_KEYS.budgets });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
    },
  });
}

export function useSettlementsQuery(
  params?: { subscriptionId?: string; unpaidOnly?: boolean },
  enabled = true,
) {
  const search = new URLSearchParams();
  if (params?.subscriptionId) {
    search.set('subscriptionId', params.subscriptionId);
  }
  if (params?.unpaidOnly) {
    search.set('unpaidOnly', 'true');
  }
  const qs = search.toString();
  const url = qs ? `/api/v1/settlements?${qs}` : '/api/v1/settlements';

  return useQuery({
    queryKey: FINANCE_QUERY_KEYS.settlements(params),
    queryFn: ({ signal }) => apiRequest<SettlementsListResponse>(url, { signal }),
    enabled,
    retry: false,
  });
}

export function useUpdateSettlementMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, isPaid }: { id: string; isPaid: boolean }) =>
      apiRequest<ShareSettlement>(`/api/v1/settlements/${id}`, {
        method: 'PATCH',
        body: { isPaid },
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['settlements'] });
      void queryClient.invalidateQueries({ queryKey: ['payment-records'] });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
    },
  });
}

export function usePaymentRecordsQuery(subscriptionId: string | null) {
  const url = subscriptionId
    ? `/api/v1/payment-records?subscriptionId=${encodeURIComponent(subscriptionId)}`
    : '/api/v1/payment-records';

  return useQuery({
    queryKey: FINANCE_QUERY_KEYS.paymentRecords(subscriptionId ?? undefined),
    queryFn: ({ signal }) => apiRequest<PaymentRecord[]>(url, { signal }),
    enabled: Boolean(subscriptionId),
    retry: false,
  });
}

export function useCreateManualPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: CreateManualPaymentRecordRequest) =>
      apiRequest<PaymentRecord>('/api/v1/payment-records', {
        method: 'POST',
        body: payload,
      }),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({
        queryKey: FINANCE_QUERY_KEYS.paymentRecords(variables.subscriptionId),
      });
      void queryClient.invalidateQueries({
        queryKey: PRICE_HISTORY_QUERY_KEYS.subscription(variables.subscriptionId),
      });
      void queryClient.invalidateQueries({ queryKey: PRICE_HISTORY_QUERY_KEYS.changes });
      void queryClient.invalidateQueries({ queryKey: ['settlements'] });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['calendar'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
    },
  });
}

export function useUpdatePaymentRecordMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      payload,
    }: {
      id: string;
      subscriptionId: string;
      payload: UpdatePaymentRecordRequest;
    }) =>
      apiRequest<PaymentRecord>(`/api/v1/payment-records/${id}`, {
        method: 'PUT',
        body: payload,
      }),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({
        queryKey: FINANCE_QUERY_KEYS.paymentRecords(variables.subscriptionId),
      });
      void queryClient.invalidateQueries({
        queryKey: PRICE_HISTORY_QUERY_KEYS.subscription(variables.subscriptionId),
      });
      void queryClient.invalidateQueries({ queryKey: PRICE_HISTORY_QUERY_KEYS.changes });
      void queryClient.invalidateQueries({ queryKey: ['settlements'] });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['calendar'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
    },
  });
}

export function useDeleteManualPaymentMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id }: { id: string; subscriptionId: string }) =>
      apiRequest<void>(`/api/v1/payment-records/${id}`, {
        method: 'DELETE',
      }),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({
        queryKey: FINANCE_QUERY_KEYS.paymentRecords(variables.subscriptionId),
      });
      void queryClient.invalidateQueries({
        queryKey: PRICE_HISTORY_QUERY_KEYS.subscription(variables.subscriptionId),
      });
      void queryClient.invalidateQueries({ queryKey: PRICE_HISTORY_QUERY_KEYS.changes });
      void queryClient.invalidateQueries({ queryKey: ['settlements'] });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['calendar'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
    },
  });
}
