import { useMutation, useQuery, useQueryClient, type QueryKey } from '@tanstack/react-query';
import { apiRequest } from './client';
import type { BudgetSummaryResponse, DashboardResponse } from './coreTypes';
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

interface SettlementOptimisticContext {
  previousSettlements: Array<[QueryKey, SettlementsListResponse | undefined]>;
  previousDashboard: DashboardResponse | undefined;
}

export function useUpdateSettlementMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, isPaid }: { id: string; isPaid: boolean }) =>
      apiRequest<ShareSettlement>(`/api/v1/settlements/${id}`, {
        method: 'PATCH',
        body: { isPaid },
      }),
    onMutate: async ({ id, isPaid }): Promise<SettlementOptimisticContext> => {
      await queryClient.cancelQueries({ queryKey: ['settlements'] });
      await queryClient.cancelQueries({ queryKey: CORE_QUERY_KEYS.dashboard });

      const previousSettlements = queryClient.getQueriesData<SettlementsListResponse>({
        queryKey: ['settlements'],
      });
      const previousDashboard = queryClient.getQueryData<DashboardResponse>(
        CORE_QUERY_KEYS.dashboard,
      );

      let matched: ShareSettlement | undefined;
      for (const [queryKey, response] of previousSettlements) {
        if (!response) {
          continue;
        }
        const item = response.items.find((entry) => entry.id === id);
        if (!item) {
          continue;
        }
        if (!matched) {
          matched = item;
        }
        const params =
          queryKey.length > 1 && typeof queryKey[1] === 'object' && queryKey[1] !== null
            ? (queryKey[1] as { unpaidOnly?: boolean })
            : undefined;
        const statusChanged = item.isPaid !== isPaid;
        const deltaCount = statusChanged ? (isPaid ? -1 : 1) : 0;
        const deltaTotal = statusChanged ? (isPaid ? -item.amountBase : item.amountBase) : 0;
        const items =
          params?.unpaidOnly && isPaid
            ? response.items.filter((entry) => entry.id !== id)
            : response.items.map((entry) => (entry.id === id ? { ...entry, isPaid } : entry));

        queryClient.setQueryData<SettlementsListResponse>(queryKey, {
          ...response,
          pendingCount: Math.max(0, response.pendingCount + deltaCount),
          pendingTotalBase: Math.max(
            0,
            Math.round((response.pendingTotalBase + deltaTotal) * 100) / 100,
          ),
          items,
        });
      }

      if (previousDashboard && matched && matched.isPaid !== isPaid) {
        const deltaCount = isPaid ? -1 : 1;
        const deltaTotal = isPaid ? -matched.amountBase : matched.amountBase;
        queryClient.setQueryData<DashboardResponse>(CORE_QUERY_KEYS.dashboard, {
          ...previousDashboard,
          pendingSettlementsCount: Math.max(
            0,
            (previousDashboard.pendingSettlementsCount ?? 0) + deltaCount,
          ),
          pendingSettlementsTotal: Math.max(
            0,
            Math.round(((previousDashboard.pendingSettlementsTotal ?? 0) + deltaTotal) * 100) / 100,
          ),
        });
      }

      return { previousSettlements, previousDashboard };
    },
    onError: (_error, _variables, context) => {
      if (!context) {
        return;
      }
      for (const [queryKey, data] of context.previousSettlements) {
        queryClient.setQueryData<SettlementsListResponse | undefined>(queryKey, data);
      }
      if (context.previousDashboard !== undefined) {
        queryClient.setQueryData<DashboardResponse>(
          CORE_QUERY_KEYS.dashboard,
          context.previousDashboard,
        );
      }
    },
    onSettled: () => {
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
